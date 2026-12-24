using Microsoft.EntityFrameworkCore;
using xOpti.Application.Customers;
using xOpti.Application.Sales.Documents;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfSalesDocumentStore(XOptiDbContext context) : ISalesDocumentStore
{
    public async Task<IReadOnlyList<OrderPlannerItemDto>> ListOrderPlannerAsync(
        DateOnly from, DateOnly to, IReadOnlyList<string> statuses, CancellationToken ct)
    {
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var headers = await context.TxHeaders.AsNoTracking()
            .Where(row => row.TxType == TransactionType.SalesOrder
                && row.DateOfEntry >= start && row.DateOfEntry < end
                && statuses.Contains(row.Status ?? string.Empty))
            .OrderBy(row => row.TxNumber)
            .ToListAsync(ct);
        if (headers.Count == 0) return Array.Empty<OrderPlannerItemDto>();

        var customerIds = headers.Select(row => row.CustomerId).Distinct().ToList();
        var customers = await context.Customers.AsNoTracking()
            .Where(row => customerIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new { row.FullName, row.HomePhone }, ct);
        var numbers = headers.Select(row => row.TxNumber).ToList();
        var salesPeople = await
            (from link in context.TxSalePersons.AsNoTracking()
             join staff in context.LegacyStaff.AsNoTracking()
                 on link.StaffCode equals staff.StaffCode into matches
             from staff in matches.DefaultIfEmpty()
             where numbers.Contains(link.TxNumber)
             select new { link.TxNumber, Name = staff.StaffFullName })
            .ToListAsync(ct);
        var staffByTx = salesPeople
            .GroupBy(row => row.TxNumber)
            .ToDictionary(row => row.Key, row => row.First().Name);

        return headers.Select(header =>
        {
            customers.TryGetValue(header.CustomerId, out var customer);
            return new OrderPlannerItemDto(
                header.TxNumber,
                header.DateOfEntry,
                header.SecondDate,
                header.Particulars,
                header.TotalAmount.Amount,
                header.Status,
                SalesDocumentStatus.Describe("SA", header.Status),
                staffByTx.GetValueOrDefault(header.TxNumber),
                customer?.FullName,
                customer?.HomePhone);
        }).ToList();
    }

    public async Task<SalesDocumentDto?> GetAsync(string txNumber, CancellationToken ct)
    {
        var header = await context.TxHeaders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TxNumber == txNumber, ct);
        return header is null ? null : await MapAsync(header, ct);
    }

    public async Task<PosDocumentRenderDto?> GetRenderAsync(
        string txNumber, CancellationToken ct)
    {
        var header = await context.TxHeaders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TxNumber == txNumber, ct);
        if (header is null) return null;

        var customerName = await context.Customers.AsNoTracking()
            .Where(row => row.Id == header.CustomerId).Select(row => row.FullName)
            .SingleOrDefaultAsync(ct);
        var staffCode = await context.TxSalePersons.AsNoTracking()
            .Where(row => row.TxNumber == txNumber).Select(row => row.StaffCode)
            .FirstOrDefaultAsync(ct);
        var details = await context.TxDetails.AsNoTracking()
            .Where(row => row.TxNumber == txNumber).OrderBy(row => row.RowNo).ToListAsync(ct);
        var skus = details.Select(row => row.Sku).Distinct().ToList();
        var names = await context.InventoryItems.AsNoTracking()
            .Where(row => skus.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, row => row.Name, ct);
        var payments = await context.TxPayments.AsNoTracking()
            .Where(row => row.TxNumber == txNumber).OrderBy(row => row.PaymentLineNo)
            .ToListAsync(ct);

        var (documentType, title) = header.TxType switch
        {
            TransactionType.RetailInvoice => ("Invoice", "Retail invoice"),
            TransactionType.RetailRefund => ("Refund", "Refund / exchange"),
            TransactionType.SalesOrder => ("Order", "Sale order"),
            _ => ("Document", "Document"),
        };
        var frames = await context.TxSOrderFrames.AsNoTracking()
            .Where(row => row.TxNumber == txNumber).OrderBy(row => row.LineNumber).ToListAsync(ct);
        var lenses = await context.TxSOrderLenses.AsNoTracking()
            .Where(row => row.TxNumber == txNumber).OrderBy(row => row.LineNumber).ToListAsync(ct);
        var contacts = await context.TxSOrderConts.AsNoTracking()
            .Where(row => row.TxNumber == txNumber).OrderBy(row => row.LineNumber).ToListAsync(ct);
        var opticalLines = new List<string>();
        opticalLines.AddRange(frames.Select(row =>
            $"Frame line {(int)row.LineNumber}: {row.Mode} · eye {row.EyeSize} · bridge {row.Bridge} · temple {row.Temple}"));
        opticalLines.AddRange(lenses.Select(row =>
            $"Lens line {(int)row.LineNumber}: R {row.RightSphere:0.00}/{row.RightCylinder:0.00} x{row.RightAxis}"
            + $" · L {row.LeftSphere:0.00}/{row.LeftCylinder:0.00} x{row.LeftAxis} · {row.Type}"));
        opticalLines.AddRange(contacts.Select(row =>
            $"Contact line {(int)row.LineNumber}: R {row.RightSphere:0.00}/{row.RightCylinder:0.00} x{row.RightAxis}"
            + $" · L {row.LeftSphere:0.00}/{row.LeftCylinder:0.00} x{row.LeftAxis}"));

        var paid = payments.Sum(row => row.TotalThisPay.Amount);
        return new PosDocumentRenderDto(header.TxNumber, documentType, title, false,
            header.DateOfEntry, header.CustomerId, customerName, staffCode,
            header.TrackingNumber ?? header.RefNumber, header.Status,
            header.TotalSale.Amount, header.TaxA.Amount, header.TaxB.Amount,
            header.TotalAmount.Amount, header.Change.Amount, paid,
            details.Select(row => new PosRenderLine((int)row.RowNo, row.Sku,
                names.GetValueOrDefault(row.Sku), row.Qty, row.UnitAmount.Amount,
                row.MarkDownAmount.Amount, row.Amount.Amount, row.TaxCode)).ToList(),
            payments.Select(row => new PosRenderTender(row.PaymentLineNo, row.Type,
                row.AmountTender.Amount, row.TotalThisPay.Amount, row.AuthorizationCode)).ToList(),
            new[] { header.TxNumber }, opticalLines);
    }

    public async Task<IReadOnlyList<SalesDocumentDto>> PageAsync(
        int? customerId, string? status, string? afterTxNumber, int limit, CancellationToken ct)
    {
        var query = context.TxHeaders.AsNoTracking().Where(row =>
            row.TxType == TransactionType.SalesOrder
            || row.TxType == TransactionType.RetailInvoice
            || row.TxType == TransactionType.RetailRefund);
        if (customerId is not null) query = query.Where(row => row.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(row => row.Status == status.Trim());
        if (!string.IsNullOrEmpty(afterTxNumber))
            query = query.Where(row => row.TxNumber.CompareTo(afterTxNumber) > 0);

        var headers = await query.OrderBy(row => row.TxNumber).Take(limit).ToListAsync(ct);
        var results = new List<SalesDocumentDto>(headers.Count);
        foreach (var header in headers) results.Add(await MapAsync(header, ct));
        return results;
    }

    private async Task<SalesDocumentDto> MapAsync(Persistence.Entities.TxHeader header, CancellationToken ct)
    {
        var customerName = await context.Customers.AsNoTracking()
            .Where(row => row.Id == header.CustomerId).Select(row => row.FullName)
            .SingleOrDefaultAsync(ct);
        var lines = await context.TxDetails.AsNoTracking()
            .Where(row => row.TxNumber == header.TxNumber)
            .OrderBy(row => row.RowNo)
            .Select(row => new SalesDocumentLineDto((int)row.RowNo, row.Sku, row.Qty,
                row.UnitAmount.Amount, row.MarkDownAmount.Amount, row.UnitCost.Amount,
                row.Amount.Amount, row.TaxCode))
            .ToListAsync(ct);
        var payments = await context.TxPayments.AsNoTracking()
            .Where(row => row.TxNumber == header.TxNumber)
            .OrderBy(row => row.PaymentLineNo)
            .Select(row => new SalesDocumentPaymentDto(row.PaymentLineNo, row.Type,
                row.AmountTender.Amount, row.TotalThisPay.Amount,
                row.AuthorizationCode ?? (row.CardNumber == null ? null : "CARD-REF"),
                row.ExchangeRate))
            .ToListAsync(ct);

        var paid = payments.Sum(row => row.AppliedAmount);
        var extra = await context.TxSOrderExtras.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TxNumber == header.TxNumber, ct);
        return new SalesDocumentDto(header.TxNumber, header.TxType.ToLegacyCode(), Kind(header.TxType),
            header.ControlNumber, header.DateOfEntry, header.CustomerId, customerName,
            header.Status, StatusLabel(header.TxType, header.Status), header.RefNumber,
            header.TotalSale.Amount, header.TaxA.Amount, header.TaxB.Amount,
            header.GrossSale.Amount, header.Change.Amount, header.TotalAmount.Amount,
            header.TotalQty, paid,
            decimal.Round(header.TotalAmount.Amount - paid, 2), lines, payments,
            header.SecondDate, header.Particulars, extra?.Mail ?? false, extra?.Msd ?? false,
            extra?.Redo ?? false, extra?.Warranty ?? false);
    }

    private static string Kind(TransactionType type) => type switch
    {
        TransactionType.SalesOrder => "Order",
        TransactionType.RetailInvoice => "Invoice",
        TransactionType.RetailRefund => "Refund",
        _ => "Other",
    };

    private static string StatusLabel(TransactionType type, string? status) =>
        (type, status?.Trim()) switch
        {
            (TransactionType.SalesOrder, "0") => "Draft",
            (TransactionType.SalesOrder, "1") => "Confirmed",
            (TransactionType.SalesOrder, "2") => "Cancelled",
            (TransactionType.SalesOrder, "3") => "Invoiced",
            (TransactionType.RetailInvoice, "1") => "Refunded",
            (TransactionType.RetailRefund, "0") => "Posted",
            (_, "0") => "Open",
            (_, "2") => "Voided",
            (_, "3") => "Completed",
            _ => status ?? "Unknown",
        };
}
