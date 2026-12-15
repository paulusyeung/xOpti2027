using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Wholesales Summary (By No.): wholesale invoices (WC) and credit
/// returns (WR) whose full transaction number lies in the selected
/// lexicographic range between the From and To transaction numbers
/// (frmAskTxNumber, with user-selectable WC/WR prefixes), sorted
/// by transaction type then number, one row per transaction with a
/// single Grand Total footer. Same Crystal grouping, counts and
/// amounts as the By Date summary.
/// </summary>
public sealed class EfWholesalesSummaryByNoStore(XOptiDbContext context)
    : IWholesalesSummaryByNoStore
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
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        WHERE h.tx_type LIKE 'W%'
          AND h.tx_number >= {0} AND h.tx_number <= {1}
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
        ORDER BY h.tx_type, h.tx_number, h.date_of_entry, d.sku, d.row_no
        """;

    public async Task<WholesalesSummaryByNoDto> QueryAsync(
        string txNumberFrom, string txNumberTo, CancellationToken cancellationToken)
    {
        var (from, to) = NormalizeBounds(txNumberFrom, txNumberTo);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(DetailSql, from, to)
            .ToListAsync(cancellationToken);

        var invoices = details
            .GroupBy(row => row.TxNumber)
            .Select(group => BuildInvoice(group.Key, group.ToList()))
            .ToList();

        var rows = new List<WholesalesSummaryByNoRowDto>();
        var sequence = 0;
        var grand = new Totals();
        // Crystal @GetInvoiceCounts is an unconditional 1 per invoice
        // group, so returns are counted in Invoice(s) counted as well
        // as in Credit Return(s) counted (WR), as in the By Date report.
        var invoiceCount = 0;
        var refundCount = 0;

        foreach (var invoice in invoices)
        {
            grand.Add(invoice.Values);
            invoiceCount++;
            if (invoice.IsReturn) refundCount++;
            rows.Add(new WholesalesSummaryByNoRowDto(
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

        rows.Add(TotalRow(Next(ref sequence), grand));

        return new WholesalesSummaryByNoDto(
            from, to, rows,
            grand.Sales, grand.Tax, grand.Freight, grand.Gross,
            invoiceCount, refundCount,
            invoiceCount == 0 ? 0m : grand.Gross / invoiceCount);
    }

    /// <summary>
    /// Mirrors frmAskTxNumber for the Wholesales form: the number part
    /// of each bound is zero-padded to eight digits. The legacy form
    /// fixed the From prefix to WC and the To prefix to WR; the xOpti
    /// page lets the user pick WC or WR for either bound instead, so
    /// a range can be narrowed to wholesale invoices only, credit
    /// returns only, or any span between two full transaction
    /// numbers. Bounds are swapped when reversed. The range test in
    /// SQL is a plain lexicographic string comparison, exactly as
    /// Crystal's IN selection behaved — which is why legacy short
    /// numbers such as WC52 sort after WC00000790 and appear in
    /// ranges that look as if they should exclude them (until the To
    /// prefix is set to WC, which does exclude them).
    /// </summary>
    private static (string From, string To) NormalizeBounds(string? from, string? to)
    {
        var fromBound = Bound(from, "WC", "00000790");
        var toBound = Bound(to, "WR", "00000791");
        if (string.CompareOrdinal(fromBound, toBound) > 0)
        {
            (fromBound, toBound) = (toBound, fromBound);
        }
        return (fromBound, toBound);
    }

    private static string Bound(string? value, string defaultPrefix, string fallbackDigits)
    {
        var text = (value ?? string.Empty).Trim().ToUpperInvariant();
        var prefix = text.StartsWith("WR", StringComparison.Ordinal) ? "WR"
            : text.StartsWith("WC", StringComparison.Ordinal) ? "WC"
            : defaultPrefix;
        var digits = new string(text.Where(char.IsDigit).ToArray());
        if (digits.Length == 0) digits = fallbackDigits;
        digits = digits.Length > 8 ? digits[^8..] : digits.PadLeft(8, '0');
        return prefix + digits;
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

    private static WholesalesSummaryByNoRowDto TotalRow(string sortOrder, Totals totals) => new(
        "total", sortOrder,
        string.Empty, string.Empty, string.Empty, string.Empty, "Grand Total:",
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
