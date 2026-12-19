using Microsoft.EntityFrameworkCore;
using xOpti.Application.Common;
using xOpti.Application.Inventory.AdjustStock;
using xOpti.Application.Pipeline;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfAdjustmentStore(XOptiDbContext context) : IAdjustmentStore
{
    public async Task<int> OnHandAsync(string sku, string branchCode, CancellationToken ct) =>
        await context.BranchInventory.AsNoTracking()
            .Where(row => row.BranchCode == branchCode && row.Sku == sku)
            .Select(row => row.QtyOnHand)
            .SingleOrDefaultAsync(ct);

    public Task<string> NextInventoryControlNumberAsync(CancellationToken ct) =>
        ControlNumberSequencer.NextAsync(context, ct);

    /// <summary>Immediate posting path kept for the original one-shot adjustment endpoint.</summary>
    public async Task PostAsync(AdjustmentPosting posting, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var unitCost = await AverageCostAsync(posting.Sku, ct);
        var qty = posting.QuantityDelta;
        var amount = decimal.Round(qty * unitCost, 4);

        context.TxHeaders.Add(new TxHeader
        {
            ControlNumber = posting.ControlNumber,
            TxType = TransactionType.StockAdjustment,
            TxNumber = posting.TxNumber,
            DateOfEntry = now,
            DateOfCreation = now,
            Particulars = posting.ReasonCode,
            TotalQty = qty,
            Status = TxStatus.Posted,
        });
        context.TxDetails.Add(new TxDetail
        {
            ControlNumber = posting.ControlNumber,
            TxType = TransactionType.StockAdjustment,
            TxNumber = posting.TxNumber,
            DateOfEntry = now,
            RowNo = 1,
            Sku = posting.Sku,
            Qty = qty,
            UnitAmount = Money.From(unitCost),
            UnitCost = Money.From(unitCost),
            UnitLsp = Money.From(await LeastSellingPriceAsync(posting.Sku, ct)),
            Amount = Money.From(amount),
            Remarks = posting.ReasonCode,
        });

        await ApplyStockAsync(posting.BranchCode, posting.Sku, qty, unitCost,
            posting.ControlNumber, now, ct);
        await StockSummaryPosting.ApplyAsync(context, TransactionType.StockAdjustment, null,
            DateOnly.FromDateTime(DateTime.Now),
            new[] { new StockSummaryPosting.SummaryLine(posting.Sku, qty, amount) }, ct);
        await context.SaveChangesAsync(ct);
    }

    public Task<bool> BranchExistsAsync(string branchCode, CancellationToken ct)
    {
        var retired = context.EntityRetirements
            .Where(row => row.EntityType == "Branch").Select(row => row.EntityKey);
        return context.Branches.AnyAsync(row =>
            row.BranchCode == branchCode && !retired.Contains(row.BranchCode), ct);
    }

    public Task<bool> StaffExistsAsync(string staffCode, CancellationToken ct) =>
        context.LegacyStaff.AnyAsync(row => row.StaffCode == staffCode, ct);

    public async Task<IReadOnlyList<string>> MissingSkusAsync(
        IEnumerable<string> skus, CancellationToken ct)
    {
        var requested = skus.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var found = await context.InventoryItems.AsNoTracking()
            .Where(row => requested.Contains(row.Sku))
            .Select(row => row.Sku)
            .ToListAsync(ct);
        var known = found.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return requested.Where(sku => !known.Contains(sku)).ToList();
    }

    public async Task<AdjustmentDocumentDto?> FindDocumentAsync(string txNumber, CancellationToken ct)
    {
        var header = await context.TxHeaders.AsNoTracking().SingleOrDefaultAsync(row =>
            row.TxNumber == txNumber && row.TxType == TransactionType.StockAdjustment, ct);
        if (header is null) return null;

        var details = await context.TxDetails.AsNoTracking()
            .Where(row => row.TxNumber == txNumber && row.TxType == TransactionType.StockAdjustment)
            .OrderBy(row => row.RowNo)
            .ToListAsync(ct);
        var staffCode = await context.TxSalePersons.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .Select(row => row.StaffCode)
            .FirstOrDefaultAsync(ct);
        return Map(header, details, staffCode);
    }

    public async Task<AdjustmentDocumentDto> SaveDraftAsync(AdjustmentDraft draft, CancellationToken ct)
    {
        var adjustedAt = TimestampFor(draft.AdjustedOn);
        TxHeader header;
        if (draft.ControlNumber is not null)
        {
            header = new TxHeader
            {
                TxNumber = draft.TxNumber,
                ControlNumber = draft.ControlNumber,
                TxType = TransactionType.StockAdjustment,
                DateOfEntry = adjustedAt,
                DateOfCreation = DateTimeOffset.UtcNow,
                Status = TxStatus.Draft,
            };
            context.TxHeaders.Add(header);
        }
        else
        {
            header = await context.TxHeaders.SingleOrDefaultAsync(row =>
                row.TxNumber == draft.TxNumber && row.TxType == TransactionType.StockAdjustment, ct)
                ?? throw NotFound(draft.TxNumber);
            if (header.Status == TxStatus.Posted || header.Status is null)
            {
                throw new DomainRuleException(
                    $"Stock adjustment '{draft.TxNumber}' is already posted and cannot be changed.");
            }

            var oldDetails = await context.TxDetails.Where(row =>
                row.TxNumber == draft.TxNumber && row.TxType == TransactionType.StockAdjustment)
                .ToListAsync(ct);
            context.TxDetails.RemoveRange(oldDetails);
            var oldStaff = await context.TxSalePersons
                .Where(row => row.TxNumber == draft.TxNumber).ToListAsync(ct);
            context.TxSalePersons.RemoveRange(oldStaff);
            await context.SaveChangesAsync(ct);
            header.DateOfEntry = adjustedAt;
            header.DateOfCreation = DateTimeOffset.UtcNow;
        }

        var totalIncr = draft.Lines.Sum(line => line.QtyIncr);
        var totalDecr = draft.Lines.Sum(line => line.QtyDecr);
        header.RefNumber = draft.ReferenceNumber;
        header.Particulars = draft.Particulars;
        header.TotalQty = totalIncr - totalDecr;
        header.Status = TxStatus.Draft;
        if (!string.IsNullOrWhiteSpace(draft.StaffCode))
        {
            context.TxSalePersons.Add(new TxSalePerson
            {
                TxNumber = draft.TxNumber, SalesRowNo = 1, StaffCode = draft.StaffCode,
            });
        }

        var unitCosts = await AverageCostsAsync(draft.Lines.Select(line => line.Sku), ct);
        var lspBySku = await LeastSellingPricesAsync(draft.Lines.Select(line => line.Sku), ct);
        var details = new List<TxDetail>();
        for (var index = 0; index < draft.Lines.Count; index++)
        {
            var line = draft.Lines[index];
            var qty = line.QtyIncr > 0 ? line.QtyIncr : -line.QtyDecr;
            var cost = unitCosts.GetValueOrDefault(line.Sku);
            var detail = new TxDetail
            {
                ControlNumber = header.ControlNumber,
                TxType = header.TxType,
                TxNumber = header.TxNumber,
                DateOfEntry = header.DateOfEntry,
                RowNo = index + 1,
                Sku = line.Sku,
                Qty = qty,
                UnitAmount = Money.From(cost),
                UnitCost = Money.From(cost),
                UnitLsp = Money.From(lspBySku.GetValueOrDefault(line.Sku)),
                Amount = Money.From(decimal.Round(qty * cost, 4)),
                Remarks = line.Remarks,
            };
            context.TxDetails.Add(detail);
            details.Add(detail);
        }

        await context.SaveChangesAsync(ct);
        return Map(header, details, draft.StaffCode);
    }

    public async Task<AdjustmentDocumentDto> PostDraftAsync(
        string txNumber, string branchCode, CancellationToken ct)
    {
        var header = await context.TxHeaders.SingleOrDefaultAsync(row =>
            row.TxNumber == txNumber && row.TxType == TransactionType.StockAdjustment, ct)
            ?? throw NotFound(txNumber);
        var details = await context.TxDetails
            .Where(row => row.TxNumber == txNumber && row.TxType == TransactionType.StockAdjustment)
            .OrderBy(row => row.RowNo)
            .ToListAsync(ct);
        var staffCode = await context.TxSalePersons
            .Where(row => row.TxNumber == txNumber)
            .Select(row => row.StaffCode)
            .FirstOrDefaultAsync(ct);

        if (header.Status == TxStatus.Posted) return Map(header, details, staffCode);
        if (header.Status != TxStatus.Draft)
        {
            throw new DomainRuleException(
                $"Stock adjustment '{txNumber}' is not a draft and cannot be posted.");
        }
        if (details.Count == 0)
        {
            throw new DomainRuleException($"Stock adjustment '{txNumber}' has no lines.");
        }

        var lines = details
            .Select(detail => new StockSummaryPosting.SummaryLine(
                detail.Sku, detail.Qty, detail.Amount.Amount))
            .ToList();
        var now = DateTimeOffset.UtcNow;
        foreach (var detail in details)
        {
            await ApplyStockAsync(branchCode, detail.Sku, detail.Qty, detail.UnitCost.Amount,
                header.ControlNumber, now, ct);
        }

        header.Status = TxStatus.Posted;
        await StockSummaryPosting.ApplyAsync(context, TransactionType.StockAdjustment, null,
            DateOnly.FromDateTime(header.DateOfEntry.UtcDateTime), lines, ct);
        await context.SaveChangesAsync(ct);
        return Map(header, details, staffCode);
    }

    public async Task<IReadOnlyList<RecentAdjustmentDocumentDto>> ListRecentAsync(
        int limit, CancellationToken ct)
    {
        var rows = await context.TxHeaders.AsNoTracking()
            .Where(row => row.TxType == TransactionType.StockAdjustment)
            .OrderByDescending(row => row.DateOfEntry).ThenByDescending(row => row.TxNumber)
            .Take(limit)
            .ToListAsync(ct);
        return rows.Select(row => new RecentAdjustmentDocumentDto(
            row.TxNumber,
            row.Status ?? string.Empty,
            TxStatus.Describe("SJ", row.Status),
            DateOnly.FromDateTime(row.DateOfEntry.UtcDateTime),
            row.TotalQty,
            row.RefNumber)).ToList();
    }

    private async Task ApplyStockAsync(
        string branchCode, string sku, int quantity, decimal unitCost,
        string controlNumber, DateTimeOffset now, CancellationToken ct)
    {
        var inventory = await context.InventoryItems.SingleAsync(row => row.Sku == sku, ct);
        inventory.QtyTotalOnHand += quantity;
        if (quantity < 0) inventory.DateLastIssued = now;
        else inventory.DateLastReceived = now;

        var branch = await context.BranchInventory.SingleOrDefaultAsync(
            row => row.BranchCode == branchCode && row.Sku == sku, ct);
        if (branch is null)
        {
            context.BranchInventory.Add(new BranchInventory
            {
                BranchCode = branchCode, Sku = sku, QtyOnHand = quantity,
            });
        }
        else
        {
            branch.QtyOnHand += quantity;
        }

        if (quantity > 0)
        {
            var lot = new InvtLotRecord
            {
                Sku = sku,
                LotNo = "ADJ" + controlNumber[^7..],
                DateReceived = now,
                SupplierCode = inventory.SupplierCode ?? string.Empty,
                QtyPurchased = quantity,
                QtyUsed = 0,
                QtyOnHand = quantity,
                UnitAmountPurchased = Money.From(unitCost),
                TotalAmountPurchased = Money.From(decimal.Round(unitCost * quantity, 4)),
            };
            context.LotRecords.Add(lot);
            return;
        }

        // Decrement: consume from the earliest lot (FIFO/average) or the
        // latest lot (LIFO), like OLTP_IC_InvtLotRecord.
        var costing = await (from item in context.InventoryItems.AsNoTracking()
                             join category in context.Categories.AsNoTracking()
                                 on new { item.DepartmentCode, item.ClassCode, item.CategoryCode }
                                 equals new { category.DepartmentCode, category.ClassCode, category.CategoryCode }
                             where item.Sku == sku
                             select category.CostingMethod).SingleOrDefaultAsync(ct);
        var query = context.LotRecords.Where(row => row.Sku == sku && row.QtyOnHand > 0);
        var lots = costing?.Trim() == "2"
            ? await query.OrderByDescending(row => row.DateReceived)
                .ThenByDescending(row => row.LotNo).ToListAsync(ct)
            : await query.OrderBy(row => row.DateReceived)
                .ThenBy(row => row.LotNo).ToListAsync(ct);

        var remaining = -quantity;
        foreach (var lot in lots)
        {
            if (remaining <= 0) break;
            var take = Math.Min(remaining, lot.QtyOnHand);
            lot.QtyOnHand -= take;
            lot.QtyUsed += take;
            remaining -= take;
        }

        if (remaining > 0)
        {
            throw new ValidationFailedException(new[]
            {
                new ValidationFieldError(
                    "Quantity", "insufficient",
                    $"Only {-quantity - remaining} unit(s) available for SKU '{sku}'."),
            });
        }
    }

    private Task<decimal> AverageCostAsync(string sku, CancellationToken ct) =>
        context.InventoryItems.AsNoTracking()
            .Where(row => row.Sku == sku)
            .Select(row => row.AverageCost.Amount)
            .FirstOrDefaultAsync(ct);

    private Task<decimal> LeastSellingPriceAsync(string sku, CancellationToken ct) =>
        context.RetailPrices.AsNoTracking()
            .Where(row => row.Sku == sku)
            .Select(row => row.LeastSellingPrice ?? 0m)
            .FirstOrDefaultAsync(ct);

    private async Task<Dictionary<string, decimal>> LeastSellingPricesAsync(
        IEnumerable<string> skus, CancellationToken ct)
    {
        var requested = skus.Distinct().ToList();
        return await context.RetailPrices.AsNoTracking()
            .Where(row => requested.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, row => row.LeastSellingPrice ?? 0m, ct);
    }

    private async Task<Dictionary<string, decimal>> AverageCostsAsync(
        IEnumerable<string> skus, CancellationToken ct)
    {
        var requested = skus.Distinct().ToList();
        return await context.InventoryItems.AsNoTracking()
            .Where(row => requested.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, row => row.AverageCost.Amount, ct);
    }

    private static AdjustmentDocumentDto Map(
        TxHeader header, IReadOnlyList<TxDetail> details, string? staffCode)
    {
        var lines = details.Select(detail => new AdjustmentDocumentLineDto(
            (int)detail.RowNo,
            detail.Sku,
            Math.Max(0, detail.Qty),
            Math.Max(0, -detail.Qty),
            detail.Remarks ?? string.Empty,
            detail.UnitCost.Amount,
            detail.Amount.Amount)).ToList();
        return new AdjustmentDocumentDto(
            header.TxNumber,
            header.ControlNumber,
            header.Status ?? string.Empty,
            TxStatus.Describe("SJ", header.Status),
            DateOnly.FromDateTime(header.DateOfEntry.UtcDateTime),
            staffCode,
            header.RefNumber,
            header.Particulars,
            lines.Sum(line => line.QtyIncr),
            lines.Sum(line => line.QtyDecr),
            lines);
    }

    private static DateTimeOffset TimestampFor(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static ValidationFailedException NotFound(string txNumber) =>
        new(new[]
        {
            new ValidationFieldError(
                "TxNumber", "not-found",
                $"Stock adjustment '{txNumber}' was not found."),
        });
}
