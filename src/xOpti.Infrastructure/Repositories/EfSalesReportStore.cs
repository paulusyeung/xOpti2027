using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Sales Report: RC invoices plus RS refunds against RC invoices
/// (frmAskDateRange), one row per invoice grouped by header date, with
/// the Crystal Per Invoice / Minus Refund / Actual Amount daily footer
/// breakdown.
/// </summary>
public sealed class EfSalesReportStore(XOptiDbContext context) : ISalesReportStore
{
    private const string DetailSql = """
        SELECT h.tx_type AS "tx_type",
               h.tx_number AS "tx_number",
               h.date_of_entry AS "date",
               h.ref_number AS "ref_number",
               h.total_sale AS "sales_amount",
               h.tax_a AS "tax_a",
               h.tax_b AS "tax_b",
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
        WHERE (h.tx_type = 'RC'
               OR (h.tx_type = 'RS' AND h.ref_number LIKE 'RC%'))
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
          AND EXISTS (
              SELECT 1
              FROM public.tx_sale_person AS sp
              INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
              WHERE sp.tx_number = h.tx_number)
        ORDER BY h.date_of_entry, h.tx_type, h.tx_number, d.row_no
        """;

    private static readonly DateOnly TaxCutover = new(2010, 7, 1);

    public async Task<SalesReportDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var postCutoverByRange = dateFrom >= TaxCutover;
        var invoices = details
            .GroupBy(row => row.TxNumber)
            .Select(group => BuildInvoice(group.Key, group.ToList(), postCutoverByRange))
            .ToList();

        var rows = new List<SalesReportRowDto>();
        var sequence = 0;
        var grandSales = new Totals();
        var grandRefunds = new Totals();
        var invoiceCount = 0;
        var refundCount = 0;

        foreach (var day in invoices.GroupBy(invoice => invoice.Date.Date).OrderBy(group => group.Key))
        {
            var dailySales = new Totals();
            var dailyRefunds = new Totals();
            foreach (var invoice in day)
            {
                if (invoice.IsRefund)
                {
                    dailyRefunds.Add(invoice.Values);
                    grandRefunds.Add(invoice.Values);
                    refundCount++;
                }
                else
                {
                    dailySales.Add(invoice.Values);
                    grandSales.Add(invoice.Values);
                    invoiceCount++;
                }
                rows.Add(new SalesReportRowDto(
                    "detail", Next(ref sequence),
                    invoice.Date.ToString("yyyy-MM-dd"),
                    invoice.InvoiceNumber,
                    invoice.StaffCode,
                    invoice.OrderNumber,
                    invoice.Particulars,
                    invoice.Skus,
                    invoice.Values.Sales,
                    invoice.Values.Gst,
                    invoice.Values.Pst,
                    invoice.Values.GrossSales,
                    invoice.Values.DepositToSales,
                    invoice.Values.PaymentReceived));
            }

            var dayKey = day.Key.ToString("yyyy-MM-dd");
            rows.Add(TotalRow("dailyPerInvoice", Next(ref sequence), string.Empty, "Per Invoice:", dailySales));
            rows.Add(TotalRow("dailyRefund", Next(ref sequence), string.Empty, "Minus Refund:", dailyRefunds));
            rows.Add(TotalRow("dailyActual", Next(ref sequence), dayKey, "Actual Amount:", dailySales.Plus(dailyRefunds)));
        }

        rows.Add(TotalRow("total", Next(ref sequence), string.Empty, "Grand Total: Per Invoice:", grandSales));
        rows.Add(TotalRow("total", Next(ref sequence), string.Empty, "Minus Refund:", grandRefunds));
        var actual = grandSales.Plus(grandRefunds);
        rows.Add(TotalRow("total", Next(ref sequence), string.Empty, "Actual Amount:", actual));

        return new SalesReportDto(
            dateFrom, dateTo, rows,
            actual.Sales, actual.Gst, actual.Pst, actual.GrossSales,
            actual.DepositToSales, actual.PaymentReceived,
            invoiceCount, refundCount,
            invoiceCount == 0 ? 0m : grandSales.GrossSales / invoiceCount);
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
        string txNumber, IReadOnlyList<DetailRow> group, bool postCutoverByRange)
    {
        var first = group[0];
        var isRefund = first.TxType == "RS";
        // @GetGST follows each invoice's own date; @GetPST follows the
        // range start (AskDateFrom), as in Crystal.
        var postCutover = DateOnly.FromDateTime(first.Date) >= TaxCutover;
        var gst = postCutover ? first.TaxA + first.TaxB : first.TaxA;
        var pst = postCutoverByRange ? 0m : first.TaxB;
        var (particulars, skus) = isRefund
            ? (string.Empty, (IReadOnlyList<string>)Array.Empty<string>())
            : Particulars(group);

        return new InvoiceData(
            first.Date,
            InvoiceNumber(first),
            isRefund ? string.Empty : first.StaffCode ?? string.Empty,
            isRefund ? string.Empty : first.RefNumber ?? string.Empty,
            particulars,
            skus,
            isRefund,
            (first.SalesAmount, gst, pst, first.TotalAmount,
                first.DepositToSales, first.PaymentReceived));
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    // @GetInvoiceNumber (RC) / @GetRefundInvoiceNumber (RS): unmatched
    // amount invoices are flagged "??".
    private static string InvoiceNumber(DetailRow row)
    {
        var matches = row.TotalAmount == row.DepositToSales + row.PaymentReceived;
        if (row.TxType == "RS")
        {
            var refund = (row.RefNumber ?? string.Empty) + ",  Refund as per " + row.TxNumber;
            return matches ? refund : "??" + refund;
        }
        return matches ? row.TxNumber : "?? " + row.TxNumber;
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

    private static SalesReportRowDto TotalRow(
        string kind, string sortOrder, string date, string label, Totals totals) => new(
            kind, sortOrder,
            date, string.Empty, string.Empty, string.Empty, label,
            Array.Empty<string>(),
            totals.Sales, totals.Gst, totals.Pst, totals.GrossSales,
            totals.DepositToSales, totals.PaymentReceived);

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

        public Totals Plus(Totals other) => new()
        {
            Sales = Sales + other.Sales,
            Gst = Gst + other.Gst,
            Pst = Pst + other.Pst,
            GrossSales = GrossSales + other.GrossSales,
            DepositToSales = DepositToSales + other.DepositToSales,
            PaymentReceived = PaymentReceived + other.PaymentReceived,
        };
    }

    private sealed class DetailRow
    {
        public string TxType { get; set; } = string.Empty;
        public string TxNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string? RefNumber { get; set; }
        public decimal SalesAmount { get; set; }
        public decimal TaxA { get; set; }
        public decimal TaxB { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal DepositToSales { get; set; }
        public decimal PaymentReceived { get; set; }
        public string? StaffCode { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string? BrandDescription { get; set; }
        public double RowNo { get; set; }
    }
}
