using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Purchasing.ReceiveStock;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfReceiptStore(XOptiDbContext context) : IReceiptStore
{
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

    public Task<string> NextInventoryControlNumberAsync(CancellationToken ct) =>
        ControlNumberSequencer.NextAsync(context, ct);

    /// <summary>Immediate posting path kept for the original one-shot receipt endpoint.</summary>
    public async Task PostAsync(ReceiptPosting posting, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var header = new TxHeader
        {
            ControlNumber = posting.ControlNumber,
            TxType = TransactionType.StockReceived,
            TxNumber = posting.TxNumber,
            DateOfEntry = TimestampFor(posting.ReceivedOn),
            DateOfCreation = now,
            RefNumber = posting.InvoiceNumber,
            TrackingNumber = posting.PurchaseOrderNumber,
            Particulars = posting.Particulars,
            SupplierCode = posting.SupplierCode,
            Status = TxStatus.Posted,
        };
        SetTotals(header, posting.Lines.Sum(line =>
                decimal.Round((line.UnitCost - line.MarkDownAmount) * line.Quantity, 4)),
            posting.Lines.Sum(line => line.GstAmount),
            posting.Lines.Sum(line => line.PstAmount),
            posting.Freight);
        context.TxHeaders.Add(header);
        AddSalePerson(posting.TxNumber, posting.StaffCode);

        for (var index = 0; index < posting.Lines.Count; index++)
        {
            var line = posting.Lines[index];
            // Legacy parity: a blank lot falls back to the receipt's
            // control number (OLTP_IC_InvtLotRecord).
            var lotNo = string.IsNullOrWhiteSpace(line.LotNo) ? header.ControlNumber : line.LotNo;
            var detail = BuildDetail(header, index + 1, line.Sku, lotNo, line.Quantity,
                line.UnitCost, line.MarkDownAmount, line.MarkDownPercent, line.UnitLsp,
                line.TaxCode, line.GstAmount, line.PstAmount);
            context.TxDetails.Add(detail);
            await ApplyInventoryLineAsync(posting.BranchCode, posting.SupplierCode,
                line.Sku, lotNo, line.Quantity, line.UnitCost, detail.Amount.Amount, ct);
        }

        await StockSummaryPosting.ApplyAsync(context, TransactionType.StockReceived,
            posting.SupplierCode, posting.ReceivedOn,
            posting.Lines.Select(line => new StockSummaryPosting.SummaryLine(
                line.Sku, line.Quantity,
                decimal.Round((line.UnitCost - line.MarkDownAmount) * line.Quantity, 4))).ToList(),
            ct);

        await context.SaveChangesAsync(ct);
    }

    public async Task<StockReceiptDto?> FindReceiptAsync(string txNumber, CancellationToken ct)
    {
        var header = await context.TxHeaders.AsNoTracking().SingleOrDefaultAsync(row =>
            row.TxNumber == txNumber && row.TxType == TransactionType.StockReceived, ct);
        if (header is null) return null;

        var details = await context.TxDetails.AsNoTracking()
            .Where(row => row.TxNumber == txNumber && row.TxType == TransactionType.StockReceived)
            .OrderBy(row => row.RowNo)
            .ToListAsync(ct);
        var staffCode = await context.TxSalePersons.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .Select(row => row.StaffCode)
            .FirstOrDefaultAsync(ct);
        return MapReceipt(header, details, staffCode);
    }

    public async Task<IReadOnlyList<RecentStockReceiptDto>> ListRecentAsync(
        int limit, CancellationToken ct)
    {
        var rows = await (from header in context.TxHeaders.AsNoTracking()
                          join supplier in context.Suppliers.AsNoTracking()
                              on header.SupplierCode equals supplier.SupplierCode into suppliers
                          from supplier in suppliers.DefaultIfEmpty()
                          where header.TxType == TransactionType.StockReceived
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

        return rows.Select(row => new RecentStockReceiptDto(
            row.TxNumber,
            row.Status ?? string.Empty,
            TxStatus.Describe("SR", row.Status),
            DateOnly.FromDateTime(row.DateOfEntry.UtcDateTime),
            row.TotalCost.Amount,
            row.SupplierCode,
            row.SupplierName)).ToList();
    }

    public async Task<StockReceiptDto> SaveDraftAsync(ReceiptDraft draft, CancellationToken ct)
    {
        var receivedAt = TimestampFor(draft.ReceivedOn);
        TxHeader header;
        if (draft.ControlNumber is not null)
        {
            header = new TxHeader
            {
                TxNumber = draft.TxNumber,
                ControlNumber = draft.ControlNumber,
                TxType = TransactionType.StockReceived,
                DateOfEntry = receivedAt,
                DateOfCreation = DateTimeOffset.UtcNow,
                Status = TxStatus.Draft,
            };
            context.TxHeaders.Add(header);
        }
        else
        {
            header = await context.TxHeaders.SingleOrDefaultAsync(row =>
                row.TxNumber == draft.TxNumber && row.TxType == TransactionType.StockReceived, ct)
                ?? throw NotFound(draft.TxNumber);
            if (header.Status == TxStatus.Posted || header.Status is null)
            {
                throw new DomainRuleException(
                    $"Stock received document '{draft.TxNumber}' is already posted and cannot be changed.");
            }

            var oldDetails = await context.TxDetails.Where(row =>
                row.TxNumber == draft.TxNumber && row.TxType == TransactionType.StockReceived)
                .ToListAsync(ct);
            context.TxDetails.RemoveRange(oldDetails);
            var oldStaff = await context.TxSalePersons
                .Where(row => row.TxNumber == draft.TxNumber).ToListAsync(ct);
            context.TxSalePersons.RemoveRange(oldStaff);
            // The detail key includes the entry date, so commit the deletes
            // before the header date changes.
            await context.SaveChangesAsync(ct);
            header.DateOfEntry = receivedAt;
            header.DateOfCreation = DateTimeOffset.UtcNow;
        }

        header.SupplierCode = draft.SupplierCode;
        header.RefNumber = draft.InvoiceNumber;
        header.TrackingNumber = draft.PurchaseOrderNumber;
        header.Particulars = draft.Particulars;
        header.Status = TxStatus.Draft;
        SetTotals(header, draft.Lines.Sum(line =>
                decimal.Round((line.UnitCost - line.MarkDownAmount) * line.Qty, 4)),
            draft.TaxAmount,
            0,
            draft.Freight);
        AddSalePerson(draft.TxNumber, draft.StaffCode);

        var details = new List<TxDetail>();
        for (var index = 0; index < draft.Lines.Count; index++)
        {
            var line = draft.Lines[index];
            // The lot is always the receipt control number, matching
            // the legacy OLTP_IC_InvtLotRecord.
            var detail = BuildDetail(header, index + 1, line.Sku, header.ControlNumber, line.Qty,
                line.UnitCost, line.MarkDownAmount, line.MarkDownPercent, line.UnitLsp,
                line.TaxCode, line.GstAmount, line.PstAmount);
            context.TxDetails.Add(detail);
            details.Add(detail);
        }

        await context.SaveChangesAsync(ct);
        return MapReceipt(header, details, draft.StaffCode);
    }

    public async Task<StockReceiptDto> PostDraftAsync(
        string txNumber, string branchCode, CancellationToken ct)
    {
        var header = await context.TxHeaders.SingleOrDefaultAsync(row =>
            row.TxNumber == txNumber && row.TxType == TransactionType.StockReceived, ct)
            ?? throw NotFound(txNumber);
        var details = await context.TxDetails
            .Where(row => row.TxNumber == txNumber && row.TxType == TransactionType.StockReceived)
            .OrderBy(row => row.RowNo)
            .ToListAsync(ct);
        var staffCode = await context.TxSalePersons
            .Where(row => row.TxNumber == txNumber)
            .Select(row => row.StaffCode)
            .FirstOrDefaultAsync(ct);

        if (header.Status == TxStatus.Posted) return MapReceipt(header, details, staffCode);
        if (header.Status != TxStatus.Draft)
        {
            throw new DomainRuleException(
                $"Stock received document '{txNumber}' is not a draft and cannot be posted.");
        }

        if (details.Count == 0)
        {
            throw new DomainRuleException($"Stock received document '{txNumber}' has no lines.");
        }

        foreach (var detail in details)
        {
            // The lot is always the receipt control number, matching
            // the legacy OLTP_IC_InvtLotRecord.
            await ApplyInventoryLineAsync(branchCode, header.SupplierCode ?? string.Empty,
                detail.Sku, header.ControlNumber, detail.Qty, detail.UnitCost.Amount,
                detail.Amount.Amount, ct);
        }

        header.Status = TxStatus.Posted;
        await StockSummaryPosting.ApplyAsync(context, TransactionType.StockReceived,
            header.SupplierCode, DateOnly.FromDateTime(header.DateOfEntry.UtcDateTime),
            details.Select(detail => new StockSummaryPosting.SummaryLine(
                detail.Sku, detail.Qty, detail.Amount.Amount)).ToList(),
            ct);
        await context.SaveChangesAsync(ct);
        return MapReceipt(header, details, staffCode);
    }

    private async Task ApplyInventoryLineAsync(
        string branchCode,
        string supplierCode,
        string sku,
        string lotNo,
        int quantity,
        decimal unitCost,
        decimal amount,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var lot = await context.LotRecords.SingleOrDefaultAsync(
            row => row.Sku == sku && row.LotNo == lotNo, ct);
        if (lot is null)
        {
            context.LotRecords.Add(new InvtLotRecord
            {
                Sku = sku,
                LotNo = lotNo,
                DateReceived = now,
                SupplierCode = supplierCode,
                QtyPurchased = quantity,
                QtyUsed = 0,
                QtyOnHand = quantity,
                UnitAmountPurchased = Money.From(unitCost),
                TotalAmountPurchased = Money.From(amount),
            });
        }
        else
        {
            lot.QtyPurchased += quantity;
            lot.QtyOnHand += quantity;
            lot.TotalAmountPurchased += Money.From(amount);
        }

        var inventory = await context.InventoryItems.SingleAsync(row => row.Sku == sku, ct);
        var onHand = inventory.QtyTotalOnHand;
        if (onHand + quantity > 0 && inventory.AverageCost.Amount > 0)
        {
            var blended = (amount + inventory.AverageCost.Amount * onHand) / (onHand + quantity);
            inventory.AverageCost = Money.From(decimal.Round(Math.Abs(blended), 4));
        }
        else
        {
            inventory.AverageCost = Money.From(unitCost);
        }

        inventory.QtyTotalOnHand += quantity;
        inventory.DateLastReceived = now;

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
    }

    private void AddSalePerson(string txNumber, string? staffCode)
    {
        if (string.IsNullOrWhiteSpace(staffCode)) return;
        context.TxSalePersons.Add(new TxSalePerson
        {
            TxNumber = txNumber,
            SalesRowNo = 1,
            StaffCode = staffCode,
        });
    }

    private static TxDetail BuildDetail(
        TxHeader header, int rowNo, string sku, string lotNo, int qty,
        decimal unitCost, decimal markDownAmount, double markDownPercent,
        decimal unitLsp, string taxCode, decimal gst, decimal pst)
    {
        var amount = decimal.Round((unitCost - markDownAmount) * qty, 4);
        return new TxDetail
        {
            ControlNumber = header.ControlNumber,
            TxType = header.TxType,
            TxNumber = header.TxNumber,
            DateOfEntry = header.DateOfEntry,
            RowNo = rowNo,
            Sku = sku,
            Qty = qty,
            UnitAmount = Money.From(unitCost),
            UnitCost = Money.From(unitCost),
            UnitLsp = Money.From(unitLsp),
            MarkDownPercent = markDownPercent,
            MarkDownAmount = Money.From(markDownAmount),
            Amount = Money.From(amount),
            TaxCode = taxCode,
            Remarks = ExtrasJson(lotNo, gst, pst),
        };
    }

    private static void SetTotals(
        TxHeader header, decimal net, decimal taxA, decimal taxB, decimal freight)
    {
        header.TotalCost = Money.From(net);
        header.TotalSale = Money.From(net);
        header.TaxA = Money.From(decimal.Round(taxA, 4));
        header.TaxB = Money.From(decimal.Round(taxB, 4));
        header.GrossSale = Money.From(decimal.Round(net + taxA + taxB + freight, 4));
        header.TotalAmount = header.GrossSale;
        header.OtherCharges = Money.From(freight);
    }

    private static StockReceiptDto MapReceipt(
        TxHeader header, IReadOnlyList<TxDetail> details, string? staffCode)
    {
        var lines = details.Select(detail =>
        {
            var extras = ParseExtras(detail.Remarks);
            return new StockReceiptLineDto(
                (int)detail.RowNo, detail.Sku, extras.LotNo, detail.Qty,
                detail.UnitCost.Amount, detail.MarkDownAmount.Amount, detail.MarkDownPercent,
                detail.UnitLsp.Amount, detail.TaxCode ?? "N",
                extras.Gst, extras.Pst, detail.Amount.Amount);
        }).ToList();

        return new StockReceiptDto(
            header.TxNumber,
            header.ControlNumber,
            header.Status ?? string.Empty,
            TxStatus.Describe("SR", header.Status),
            DateOnly.FromDateTime(header.DateOfEntry.UtcDateTime),
            staffCode,
            header.SupplierCode,
            header.TrackingNumber,
            header.RefNumber,
            header.Particulars,
            header.OtherCharges.Amount,
            header.TotalQty,
            header.TotalCost.Amount,
            decimal.Round(header.TaxA.Amount + header.TaxB.Amount, 4),
            header.GrossSale.Amount,
            lines);
    }

    private static DateTimeOffset TimestampFor(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private sealed record LineExtras(string LotNo, decimal Gst, decimal Pst);

    private static string ExtrasJson(string lotNo, decimal gst, decimal pst) =>
        JsonSerializer.Serialize(new { lotNo, gst, pst });

    private static LineExtras ParseExtras(string? remarks)
    {
        if (string.IsNullOrWhiteSpace(remarks)) return new LineExtras("", 0, 0);
        try
        {
            using var document = JsonDocument.Parse(remarks);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("lotNo", out var lotNo))
            {
                return new LineExtras(
                    lotNo.GetString() ?? string.Empty,
                    root.TryGetProperty("gst", out var gst) ? gst.GetDecimal() : 0,
                    root.TryGetProperty("pst", out var pst) ? pst.GetDecimal() : 0);
            }
        }
        catch (JsonException)
        {
            // Legacy remarks are plain text.
        }

        return new LineExtras(remarks, 0, 0);
    }

    private static ValidationFailedException NotFound(string txNumber) =>
        new(new[]
        {
            new ValidationFieldError(
                "TxNumber", "not-found",
                $"Stock received document '{txNumber}' was not found."),
        });
}
