using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Wholesales Summary (By Date): wholesale invoices (WC) and credit
/// returns (WR) from the RptWholesalesHeader view (TxType like W*),
/// selected by header date (frmAskDateRange) and detail date
/// (Crystal @XQualify), one row per transaction grouped by header
/// date, with a net daily footer per date.
/// </summary>
public sealed class EfWholesalesSummaryByDateStore(XOptiDbContext context)
    : IWholesalesSummaryByDateStore
{
    private const string DetailSql = """
        SELECT h.tx_type AS "tx_type",
               h.tx_number AS "tx_number",
               h.date_of_entry AS "date",
               h.ref_number AS "ref_number",
               h.total_sale AS "sales_amount",
               h.tax_a AS "total_tax",
               h.other_charges AS "freight",
               h.total_amount AS "total_amount",
               h.previous_paid AS "previous_paid",
               h.this_paid AS "this_paid",
               (SELECT sp.staff_code
                FROM public.tx_sale_person AS sp
                INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
                WHERE sp.tx_number = h.tx_number
                ORDER BY sp.sales_row_no
                LIMIT 1) AS "staff_code",
               d.sku AS "sku",
               b.brand_description AS "brand_description",
               i.model AS "model",
               i.color AS "color",
               d.row_no AS "row_no"
        FROM public.tx_header AS h
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
          AND d.date_of_entry >= {0} AND d.date_of_entry < {1}
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        WHERE h.tx_type LIKE 'W%'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
          AND EXISTS (
              SELECT 1
              FROM public.tx_sale_person AS sp
              INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
              WHERE sp.tx_number = h.tx_number)
          AND EXISTS (
              SELECT 1
              FROM public.tx_payment AS p
              INNER JOIN public.payment_methods AS pm
                  ON pm.payment_code = p.type
              WHERE p.tx_number = h.tx_number)
        ORDER BY h.date_of_entry, h.tx_type, h.tx_number, d.sku, d.row_no
        """;

    public async Task<WholesalesSummaryByDateDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var invoices = details
            .GroupBy(row => row.TxNumber)
            .Select(group => BuildInvoice(group.Key, group.ToList()))
            .ToList();

        var rows = new List<WholesalesSummaryRowDto>();
        var sequence = 0;
        var grand = new Totals();
        // Crystal @GetInvoiceCounts is an unconditional 1 per invoice
        // group, so returns are counted in Invoice(s) counted as well
        // as in Credit Return(s) counted (WR). The average divides by
        // that combined count.
        var invoiceCount = 0;
        var refundCount = 0;

        foreach (var day in invoices.GroupBy(invoice => invoice.Date.Date).OrderBy(group => group.Key))
        {
            var daily = new Totals();
            foreach (var invoice in day)
            {
                daily.Add(invoice.Values);
                grand.Add(invoice.Values);
                invoiceCount++;
                if (invoice.IsReturn) refundCount++;
                rows.Add(new WholesalesSummaryRowDto(
                    "detail", Next(ref sequence),
                    invoice.Date.ToString("yyyy-MM-dd"),
                    invoice.WholesalesNumber,
                    invoice.StaffCode,
                    invoice.ReferenceNumber,
                    invoice.Particulars,
                    invoice.Skus,
                    invoice.Values.Sales,
                    invoice.Values.Tax,
                    invoice.Values.Freight,
                    invoice.Values.Gross));
            }

            rows.Add(TotalRow(
                "daily", Next(ref sequence),
                day.Key.ToString("yyyy-MM-dd"), string.Empty, daily));
        }

        rows.Add(TotalRow(
            "total", Next(ref sequence), string.Empty, "Grand Total:", grand));

        return new WholesalesSummaryByDateDto(
            dateFrom, dateTo, rows,
            grand.Sales, grand.Tax, grand.Freight, grand.Gross,
            invoiceCount, refundCount,
            invoiceCount == 0 ? 0m : grand.Gross / invoiceCount);
    }

    private sealed record InvoiceData(
        DateTime Date,
        string WholesalesNumber,
        string StaffCode,
        string ReferenceNumber,
        string Particulars,
        IReadOnlyList<string> Skus,
        bool IsReturn,
        (decimal Sales, decimal Tax, decimal Freight, decimal Gross) Values);

    private static InvoiceData BuildInvoice(
        string txNumber, IReadOnlyList<DetailRow> group)
    {
        var first = group[0];
        var isReturn = first.TxType == "WR";
        var (particulars, skus) = Particulars(group);

        return new InvoiceData(
            first.Date,
            WholesalesNumber(first, isReturn),
            first.StaffCode ?? string.Empty,
            (first.RefNumber ?? string.Empty).Trim(),
            particulars,
            skus,
            isReturn,
            (first.SalesAmount, first.TotalTax, first.Freight, first.TotalAmount));
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    // @GetInvoiceNumber: returns are flagged on a second line; normal
    // invoices whose total does not match deposits plus payment are
    // flagged "??".
    private static string WholesalesNumber(DetailRow row, bool isReturn)
    {
        if (isReturn) return row.TxNumber + "\n  * Return *";
        var matches = row.TotalAmount == row.PreviousPaid + row.ThisPaid;
        return matches ? row.TxNumber : "?? " + row.TxNumber;
    }

    // @BuildSKU: SKUs accumulated across the transaction's details
    // (printed in SKU order), each followed by /Brand-Model-Color when
    // present, capped at 254 characters as in Crystal. Also returns
    // the SKUs actually shown, so the grid can link each one.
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
            var suffix = Suffix(detail);
            if (skus.Length + suffix.Length <= 254) skus += suffix;
        }
        return (skus, shown);
    }

    private static string Suffix(DetailRow detail)
    {
        var suffix = string.Empty;
        if (!string.IsNullOrEmpty(detail.BrandDescription))
            suffix = "/" + detail.BrandDescription;
        if (!string.IsNullOrEmpty(detail.Model))
            suffix += (suffix == string.Empty ? "/" : "-") + detail.Model;
        if (!string.IsNullOrEmpty(detail.Color))
            suffix += (suffix == string.Empty ? "/" : "-") + detail.Color;
        return suffix;
    }

    private static WholesalesSummaryRowDto TotalRow(
        string kind, string sortOrder, string date, string label, Totals totals) => new(
            kind, sortOrder,
            date, string.Empty, string.Empty, string.Empty, label,
            Array.Empty<string>(),
            totals.Sales, totals.Tax, totals.Freight, totals.Gross);

    private sealed class Totals
    {
        public decimal Sales { get; private set; }
        public decimal Tax { get; private set; }
        public decimal Freight { get; private set; }
        public decimal Gross { get; private set; }

        public void Add((decimal Sales, decimal Tax, decimal Freight, decimal Gross) values)
        {
            Sales += values.Sales;
            Tax += values.Tax;
            Freight += values.Freight;
            Gross += values.Gross;
        }
    }

    private sealed class DetailRow
    {
        public string TxType { get; set; } = string.Empty;
        public string TxNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string? RefNumber { get; set; }
        public decimal SalesAmount { get; set; }
        public decimal TotalTax { get; set; }
        public decimal Freight { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal PreviousPaid { get; set; }
        public decimal ThisPaid { get; set; }
        public string? StaffCode { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string? BrandDescription { get; set; }
        public string? Model { get; set; }
        public string? Color { get; set; }
        public double RowNo { get; set; }
    }
}
