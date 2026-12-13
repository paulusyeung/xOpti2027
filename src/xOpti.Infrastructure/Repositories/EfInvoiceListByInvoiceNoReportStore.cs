using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Invoice List (By Invoice No.): RC invoices whose invoice number lies in
/// the selected range (frmAskTxNumber), one row per invoice, following the
/// Crystal SQL joins — an invoice needs a salesperson, a detail with
/// inventory/brand, and a payment whose method exists to appear at all.
/// </summary>
public sealed class EfInvoiceListByInvoiceNoReportStore(XOptiDbContext context)
    : IInvoiceListByInvoiceNoReportStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "invoice_number",
               h.date_of_entry AS "date",
               h.ref_number AS "order_number",
               h.status AS "status",
               h.total_sale AS "sales_amount",
               h.tax_a AS "tax_a",
               h.tax_b AS "tax_b",
               h.gross_sale AS "gross_sales",
               h.total_amount AS "total_amount",
               h.previous_paid AS "deposit_to_sales",
               h.this_paid AS "payment_received",
               (SELECT sp.staff_code
                FROM public.tx_sale_person AS sp
                INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
                WHERE sp.tx_number = h.tx_number
                ORDER BY sp.sales_row_no
                LIMIT 1) AS "staff_code",
               d.sku AS "sku",
               b.brand_description AS "brand_description",
               d.row_no AS "row_no"
        FROM public.tx_header AS h
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        WHERE h.tx_type = 'RC'
          AND h.tx_number >= {0} AND h.tx_number <= {1}
          AND EXISTS (
              SELECT 1
              FROM public.tx_sale_person AS sp
              INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
              WHERE sp.tx_number = h.tx_number)
          AND EXISTS (
              SELECT 1
              FROM public.tx_payment AS p
              INNER JOIN public.payment_methods AS pm ON pm.payment_code = p.type
              WHERE p.tx_number = h.tx_number)
        ORDER BY h.tx_type, h.tx_number, d.row_no
        """;

    private static readonly DateOnly TaxCutover = new(2010, 7, 1);

    public async Task<InvoiceListByInvoiceNoDto> QueryAsync(
        string txNumberFrom, string txNumberTo, CancellationToken cancellationToken)
    {
        txNumberFrom = NormalizeTxNumber(txNumberFrom);
        txNumberTo = NormalizeTxNumber(txNumberTo);
        if (string.CompareOrdinal(txNumberFrom, txNumberTo) > 0)
        {
            (txNumberFrom, txNumberTo) = (txNumberTo, txNumberFrom);
        }

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(DetailSql, txNumberFrom, txNumberTo)
            .ToListAsync(cancellationToken);

        var invoices = details
            .GroupBy(row => row.InvoiceNumber)
            .Select(group => BuildInvoice(group.Key, group.ToList()))
            .ToList();

        var rows = new List<InvoiceListByInvoiceNoRowDto>();
        var sequence = 0;
        var grand = new Totals();
        var invoiceCount = 0;
        var refundCount = 0;

        foreach (var invoice in invoices)
        {
            var values = invoice.Values;
            grand.Add(values);
            if (invoice.IsRefund) refundCount++;
            else invoiceCount++;
            rows.Add(new InvoiceListByInvoiceNoRowDto(
                "detail", Next(ref sequence),
                invoice.InvoiceNumber,
                invoice.Date.ToString("yyyy-MM-dd"),
                invoice.StaffCode,
                invoice.OrderNumber,
                invoice.Particulars,
                invoice.Skus,
                values.Sales, values.Gst, values.Pst, values.GrossSales,
                values.DepositToSales, values.PaymentReceived));
        }

        rows.Add(new InvoiceListByInvoiceNoRowDto(
            "total", Next(ref sequence),
            string.Empty, string.Empty, string.Empty, string.Empty, "Grand Total",
            Array.Empty<string>(),
            grand.Sales, grand.Gst, grand.Pst, grand.GrossSales,
            grand.DepositToSales, grand.PaymentReceived));

        return new InvoiceListByInvoiceNoDto(
            txNumberFrom, txNumberTo,
            invoices.Any(invoice => DateOnly.FromDateTime(invoice.Date) < TaxCutover),
            rows,
            grand.Sales, grand.Gst, grand.Pst, grand.GrossSales,
            grand.DepositToSales, grand.PaymentReceived,
            invoiceCount, refundCount,
            invoiceCount == 0 ? 0m : grand.GrossSales / invoiceCount);
    }

    /// <summary>
    /// Mirrors frmAskTxNumber: a bare number (or "RC" plus digits) becomes
    /// "RC" followed by the number zero-padded to eight digits.
    /// </summary>
    private static string NormalizeTxNumber(string? value)
    {
        var text = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (text.Length == 0) return text;
        var digits = text.StartsWith("RC", StringComparison.Ordinal)
            ? text[2..]
            : text;
        if (digits.Length > 0 && digits.All(char.IsDigit))
        {
            return "RC" + digits.PadLeft(8, '0');
        }
        return text;
    }

    private sealed record InvoiceData(
        DateTime Date,
        string InvoiceNumber,
        string StaffCode,
        string OrderNumber,
        string Particulars,
        IReadOnlyList<string> Skus,
        bool IsRefund,
        (decimal Sales, decimal Gst, decimal Pst, decimal GrossSales,
            decimal DepositToSales, decimal PaymentReceived) Values);

    private static InvoiceData BuildInvoice(
        string txNumber, IReadOnlyList<DetailRow> group)
    {
        var first = group[0];
        // Tax labelling follows each invoice's own date (see @lblTaxA/@GetGST):
        // on/after the cutover TaxA+TaxB is reported as HST and PST is zero.
        var postCutover = DateOnly.FromDateTime(first.Date) >= TaxCutover;
        var gst = postCutover ? first.TaxA + first.TaxB : first.TaxA;
        var pst = postCutover ? 0m : first.TaxB;
        var (particulars, skus) = Particulars(group);
        return new InvoiceData(
            first.Date,
            InvoiceNumber(first),
            first.StaffCode ?? string.Empty,
            first.OrderNumber ?? string.Empty,
            particulars,
            skus,
            first.Status == "1",
            (first.SalesAmount, gst, pst, first.GrossSales,
                first.DepositToSales, first.PaymentReceived));
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    // @GetInvoiceNumber: refunds are annotated, and invoices whose total
    // does not match deposits plus payments received are flagged "?? ".
    private static string InvoiceNumber(DetailRow row)
    {
        if (row.Status == "1") return row.InvoiceNumber + "\n  * Refund *";
        if (row.TotalAmount != row.DepositToSales + row.PaymentReceived)
        {
            return "?? " + row.InvoiceNumber;
        }
        return row.InvoiceNumber;
    }

    // @BuildSKU: SKUs (with brands) accumulated across the invoice's
    // details, capped at 254 characters as in Crystal. Also returns the
    // SKUs actually shown, so the grid can link each one.
    private static (string Particulars, IReadOnlyList<string> Skus) Particulars(
        IReadOnlyList<DetailRow> group)
    {
        var skus = string.Empty;
        var shown = new List<string>();
        foreach (var detail in group)
        {
            if (string.IsNullOrEmpty(detail.Sku)) continue;
            var segment = skus == string.Empty ? detail.Sku : " & " + detail.Sku;
            if (skus == string.Empty || skus.Length + segment.Length <= 254)
            {
                skus += segment;
                shown.Add(detail.Sku);
            }
            if (detail.BrandDescription is not null)
            {
                var brand = "/" + detail.BrandDescription;
                if (skus.Length + brand.Length <= 254) skus += brand;
            }
        }
        return (skus, shown);
    }

    private sealed class Totals
    {
        public decimal Sales { get; private set; }
        public decimal Gst { get; private set; }
        public decimal Pst { get; private set; }
        public decimal GrossSales { get; private set; }
        public decimal DepositToSales { get; private set; }
        public decimal PaymentReceived { get; private set; }

        public void Add((decimal Sales, decimal Gst, decimal Pst, decimal GrossSales,
            decimal DepositToSales, decimal PaymentReceived) values)
        {
            Sales += values.Sales;
            Gst += values.Gst;
            Pst += values.Pst;
            GrossSales += values.GrossSales;
            DepositToSales += values.DepositToSales;
            PaymentReceived += values.PaymentReceived;
        }
    }

    private sealed class DetailRow
    {
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string? OrderNumber { get; set; }
        public string? Status { get; set; }
        public decimal SalesAmount { get; set; }
        public decimal TaxA { get; set; }
        public decimal TaxB { get; set; }
        public decimal GrossSales { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal DepositToSales { get; set; }
        public decimal PaymentReceived { get; set; }
        public string? StaffCode { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string? BrandDescription { get; set; }
        public double RowNo { get; set; }
    }
}
