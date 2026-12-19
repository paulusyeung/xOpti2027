using Microsoft.EntityFrameworkCore;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Purchasing.RejectStock;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfRejectStockStore(XOptiDbContext context) : IRejectStockStore
{
    public async Task<int> AvailableQuantityAsync(string sku, string lotNo, CancellationToken ct)
    {
        var lot = await context.LotRecords.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Sku == sku && row.LotNo == lotNo, ct);
        return lot?.QtyOnHand ?? 0;
    }

    public Task<string> NextInventoryControlNumberAsync(CancellationToken ct) =>
        ControlNumberSequencer.NextAsync(context, ct);

    /// <summary>Immediate posting path kept for the original one-shot rejection endpoint.</summary>
    public async Task PostAsync(RejectPosting posting, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var lspBySku = await LeastSellingPricesAsync(posting.Lines.Select(line => line.Sku), ct);
        context.TxHeaders.Add(new TxHeader
        {
            ControlNumber = posting.ControlNumber,
            TxType = TransactionType.StockRejected,
            TxNumber = posting.TxNumber,
            DateOfEntry = now,
            DateOfCreation = now,
            SupplierCode = posting.SupplierCode,
            RefNumber = posting.OriginalTxNumber,
            TotalCost = Money.From(-posting.TotalCost),
            TotalSale = Money.From(-posting.TotalCost),
            TaxA = Money.From(-decimal.Round(posting.Lines.Sum(l => l.GstAmount), 4)),
            TaxB = Money.From(-decimal.Round(posting.Lines.Sum(l => l.PstAmount), 4)),
            GrossSale = Money.From(-decimal.Round(posting.TotalCost + posting.TotalTax, 4)),
            TotalAmount = Money.From(-decimal.Round(posting.TotalCost + posting.TotalTax, 4)),
            TotalQty = -posting.TotalQuantity,
            Status = TxStatus.Posted,
        });

        for (var index = 0; index < posting.Lines.Count; index++)
        {
            var line = posting.Lines[index];
            var amount = decimal.Round(line.UnitCost * line.Quantity, 4);
            context.TxDetails.Add(new TxDetail
            {
                ControlNumber = posting.ControlNumber,
                TxType = TransactionType.StockRejected,
                TxNumber = posting.TxNumber,
                DateOfEntry = now,
                RowNo = index + 1,
                Sku = line.Sku,
                Qty = -line.Quantity,
                UnitCost = Money.From(-line.UnitCost),
                UnitLsp = Money.From(lspBySku.GetValueOrDefault(line.Sku)),
                Amount = Money.From(-amount),
                TaxCode = line.TaxCode,
            });

            var lot = await context.LotRecords.SingleAsync(
                row => row.Sku == line.Sku && row.LotNo == line.LotNo, ct);
            lot.QtyOnHand -= line.Quantity;
            lot.QtyUsed += line.Quantity;

            var inventory = await context.InventoryItems.SingleAsync(row => row.Sku == line.Sku, ct);
            inventory.QtyTotalOnHand -= line.Quantity;
            inventory.DateLastIssued = now;

            var branch = await context.BranchInventory.SingleAsync(
                row => row.BranchCode == posting.BranchCode && row.Sku == line.Sku, ct);
            branch.QtyOnHand -= line.Quantity;
        }

        await StockSummaryPosting.ApplyAsync(context, TransactionType.StockRejected,
            posting.SupplierCode, DateOnly.FromDateTime(DateTime.Now),
            posting.Lines.Select(line => new StockSummaryPosting.SummaryLine(
                line.Sku, -line.Quantity,
                -decimal.Round(line.UnitCost * line.Quantity, 4))).ToList(),
            ct);

        await context.SaveChangesAsync(ct);
    }

    public Task<bool> SupplierExistsAsync(string supplierCode, CancellationToken ct) =>
        context.Suppliers.AnyAsync(row => row.SupplierCode == supplierCode, ct);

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

    public async Task<RejectDocumentDto?> FindDocumentAsync(string txNumber, CancellationToken ct)
    {
        var header = await context.TxHeaders.AsNoTracking().SingleOrDefaultAsync(row =>
            row.TxNumber == txNumber && row.TxType == TransactionType.StockRejected, ct);
        if (header is null) return null;

        var details = await context.TxDetails.AsNoTracking()
            .Where(row => row.TxNumber == txNumber && row.TxType == TransactionType.StockRejected)
            .OrderBy(row => row.RowNo)
            .ToListAsync(ct);
        var staffCode = await context.TxSalePersons.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .Select(row => row.StaffCode)
            .FirstOrDefaultAsync(ct);
        return Map(header, details, staffCode);
    }

    public async Task<RejectDocumentDto> SaveDraftAsync(RejectDraft draft, CancellationToken ct)
    {
        var rejectedAt = TimestampFor(draft.RejectedOn);
        TxHeader header;
        if (draft.ControlNumber is not null)
        {
            header = new TxHeader
            {
                TxNumber = draft.TxNumber,
                ControlNumber = draft.ControlNumber,
                TxType = TransactionType.StockRejected,
                DateOfEntry = rejectedAt,
                DateOfCreation = DateTimeOffset.UtcNow,
                Status = TxStatus.Draft,
            };
            context.TxHeaders.Add(header);
        }
        else
        {
            header = await context.TxHeaders.SingleOrDefaultAsync(row =>
                row.TxNumber == draft.TxNumber && row.TxType == TransactionType.StockRejected, ct)
                ?? throw NotFound(draft.TxNumber);
            if (header.Status == TxStatus.Posted || header.Status is null)
            {
                throw new DomainRuleException(
                    $"Stock rejected document '{draft.TxNumber}' is already posted and cannot be changed.");
            }

            var oldDetails = await context.TxDetails.Where(row =>
                row.TxNumber == draft.TxNumber && row.TxType == TransactionType.StockRejected)
                .ToListAsync(ct);
            context.TxDetails.RemoveRange(oldDetails);
            var oldStaff = await context.TxSalePersons
                .Where(row => row.TxNumber == draft.TxNumber).ToListAsync(ct);
            context.TxSalePersons.RemoveRange(oldStaff);
            await context.SaveChangesAsync(ct);
            header.DateOfEntry = rejectedAt;
            header.DateOfCreation = DateTimeOffset.UtcNow;
        }

        var totalQty = draft.Lines.Sum(line => line.Qty);
        var totalAmount = decimal.Round(draft.Lines.Sum(line => line.UnitAmount * line.Qty), 4);
        header.SupplierCode = draft.SupplierCode;
        header.RefNumber = draft.OriginalInvoiceNumber;
        header.Particulars = draft.Particulars;
        header.Status = TxStatus.Draft;
        header.TotalCost = Money.From(-totalAmount);
        header.TotalSale = Money.From(-totalAmount);
        header.TaxA = Money.Zero;
        header.TaxB = Money.Zero;
        header.GrossSale = Money.From(-totalAmount);
        header.TotalAmount = Money.From(-totalAmount);
        header.TotalQty = -totalQty;
        if (!string.IsNullOrWhiteSpace(draft.StaffCode))
        {
            context.TxSalePersons.Add(new TxSalePerson
            {
                TxNumber = draft.TxNumber, SalesRowNo = 1, StaffCode = draft.StaffCode,
            });
        }

        var details = new List<TxDetail>();
        var lspBySku = await LeastSellingPricesAsync(draft.Lines.Select(line => line.Sku), ct);
        for (var index = 0; index < draft.Lines.Count; index++)
        {
            var line = draft.Lines[index];
            var detail = new TxDetail
            {
                ControlNumber = header.ControlNumber,
                TxType = TransactionType.StockRejected,
                TxNumber = header.TxNumber,
                DateOfEntry = header.DateOfEntry,
                RowNo = index + 1,
                Sku = line.Sku,
                Qty = -line.Qty,
                UnitCost = Money.From(-line.UnitAmount),
                UnitLsp = Money.From(lspBySku.GetValueOrDefault(line.Sku)),
                Amount = Money.From(-decimal.Round(line.UnitAmount * line.Qty, 4)),
                TaxCode = "N",
            };
            context.TxDetails.Add(detail);
            details.Add(detail);
        }

        await context.SaveChangesAsync(ct);
        return Map(header, details, draft.StaffCode);
    }

    public async Task<RejectDocumentDto> PostDraftAsync(
        string txNumber, string branchCode, CancellationToken ct)
    {
        var header = await context.TxHeaders.SingleOrDefaultAsync(row =>
            row.TxNumber == txNumber && row.TxType == TransactionType.StockRejected, ct)
            ?? throw NotFound(txNumber);
        var details = await context.TxDetails
            .Where(row => row.TxNumber == txNumber && row.TxType == TransactionType.StockRejected)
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
                $"Stock rejected document '{txNumber}' is not a draft and cannot be posted.");
        }

        if (details.Count == 0)
        {
            throw new DomainRuleException($"Stock rejected document '{txNumber}' has no lines.");
        }

        foreach (var detail in details)
        {
            await ApplyRejectionAsync(branchCode, detail.Sku, -detail.Qty, ct);
        }

        header.Status = TxStatus.Posted;
        await StockSummaryPosting.ApplyAsync(context, TransactionType.StockRejected,
            header.SupplierCode, DateOnly.FromDateTime(header.DateOfEntry.UtcDateTime),
            details.Select(detail => new StockSummaryPosting.SummaryLine(
                detail.Sku, detail.Qty, detail.Amount.Amount)).ToList(),
            ct);
        await context.SaveChangesAsync(ct);
        return Map(header, details, staffCode);
    }

    public async Task<IReadOnlyList<RecentRejectDocumentDto>> ListRecentAsync(
        int limit, CancellationToken ct)
    {
        var rows = await (from header in context.TxHeaders.AsNoTracking()
                          join supplier in context.Suppliers.AsNoTracking()
                              on header.SupplierCode equals supplier.SupplierCode into suppliers
                          from supplier in suppliers.DefaultIfEmpty()
                          where header.TxType == TransactionType.StockRejected
                          orderby header.DateOfEntry descending, header.TxNumber descending
                          select new
                          {
                              header.TxNumber,
                              header.Status,
                              header.DateOfEntry,
                              header.TotalCost,
                              header.SupplierCode,
                              SupplierName = supplier.SupplierName,
                          }).Take(limit).ToListAsync(ct);

        return rows.Select(row => new RecentRejectDocumentDto(
            row.TxNumber,
            row.Status ?? string.Empty,
            TxStatus.Describe("RJ", row.Status),
            DateOnly.FromDateTime(row.DateOfEntry.UtcDateTime),
            -row.TotalCost.Amount,
            row.SupplierCode,
            row.SupplierName)).ToList();
    }

    /// <summary>
    /// Consumes the rejected quantity from available lots by the category
    /// costing method: FIFO/average from the oldest lot, LIFO from the newest.
    /// </summary>
    private async Task ApplyRejectionAsync(
        string branchCode, string sku, int quantity, CancellationToken ct)
    {
        var costing = await (from item in context.InventoryItems.AsNoTracking()
                             join category in context.Categories.AsNoTracking()
                                 on new { item.DepartmentCode, item.ClassCode, item.CategoryCode }
                                 equals new { category.DepartmentCode, category.ClassCode, category.CategoryCode }
                             where item.Sku == sku
                             select category.CostingMethod).SingleOrDefaultAsync(ct);
        var lifo = costing?.Trim() == "2";
        var query = context.LotRecords.Where(row => row.Sku == sku && row.QtyOnHand > 0);
        var lots = lifo
            ? await query.OrderByDescending(row => row.DateReceived)
                .ThenByDescending(row => row.LotNo).ToListAsync(ct)
            : await query.OrderBy(row => row.DateReceived)
                .ThenBy(row => row.LotNo).ToListAsync(ct);

        var remaining = quantity;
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
                    $"Only {quantity - remaining} unit(s) available for SKU '{sku}'."),
            });
        }

        var inventory = await context.InventoryItems.SingleAsync(row => row.Sku == sku, ct);
        inventory.QtyTotalOnHand -= quantity;
        inventory.DateLastIssued = DateTimeOffset.UtcNow;

        var branch = await context.BranchInventory.SingleOrDefaultAsync(
            row => row.BranchCode == branchCode && row.Sku == sku, ct);
        if (branch is not null) branch.QtyOnHand -= quantity;
    }

    private async Task<Dictionary<string, decimal>> LeastSellingPricesAsync(
        IEnumerable<string> skus, CancellationToken ct)
    {
        var requested = skus.Distinct().ToList();
        return await context.RetailPrices.AsNoTracking()
            .Where(row => requested.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, row => row.LeastSellingPrice ?? 0m, ct);
    }

    private static RejectDocumentDto Map(
        TxHeader header, IReadOnlyList<TxDetail> details, string? staffCode)
    {
        var lines = details
            .Select(detail => new RejectDocumentLineDto(
                (int)detail.RowNo, detail.Sku, Math.Abs(detail.Qty),
                Math.Abs(detail.UnitCost.Amount), Math.Abs(detail.Amount.Amount)))
            .ToList();
        return new RejectDocumentDto(
            header.TxNumber,
            header.ControlNumber,
            header.Status ?? string.Empty,
            TxStatus.Describe("RJ", header.Status),
            DateOnly.FromDateTime(header.DateOfEntry.UtcDateTime),
            staffCode,
            header.SupplierCode,
            header.RefNumber,
            header.Particulars,
            -header.TotalQty,
            -header.TotalCost.Amount,
            lines);
    }

    private static DateTimeOffset TimestampFor(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static ValidationFailedException NotFound(string txNumber) =>
        new(new[]
        {
            new ValidationFieldError(
                "TxNumber", "not-found",
                $"Stock rejected document '{txNumber}' was not found."),
        });
}
