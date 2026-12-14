using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Sales Return Journal (Void Orders and Refund Invoices Journal): RS
/// returns by header date, grouped by date, with the Crystal
/// refund/advance-deposit split by reference type.
/// </summary>
public sealed class EfSalesReturnJournalReportStore(XOptiDbContext context)
    : ISalesReturnJournalReportStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "return_number",
               h.date_of_entry AS "date",
               h.ref_number AS "reference_number",
               h.particulars AS "particulars",
               h.total_sale AS "sales",
               h.tax_a AS "tax_a",
               h.tax_b AS "tax_b",
               h.gross_sale AS "gross_sales",
               h.previous_paid AS "deposit_to_sales",
               h.this_paid AS "this_paid",
               (SELECT sp.staff_code
                FROM public.tx_sale_person AS sp
                INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
                WHERE sp.tx_number = h.tx_number
                ORDER BY sp.sales_row_no
                LIMIT 1) AS "staff_code"
        FROM public.tx_header AS h
        WHERE h.tx_type = 'RS'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
          AND EXISTS (
              SELECT 1
              FROM public.tx_sale_person AS sp
              INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
              WHERE sp.tx_number = h.tx_number)
        ORDER BY h.date_of_entry, h.tx_number
        """;

    private static readonly DateOnly TaxCutover = new(2010, 7, 1);

    public async Task<SalesReturnJournalDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var postCutover = dateFrom >= TaxCutover;
        var rows = new List<SalesReturnJournalRowDto>();
        var sequence = 0;
        var grand = new Totals();

        foreach (var day in details.GroupBy(row => row.Date.Date).OrderBy(group => group.Key))
        {
            var daily = new Totals();
            foreach (var detail in day)
            {
                var values = Values(detail, postCutover);
                daily.Add(values);
                grand.Add(values);
                rows.Add(new SalesReturnJournalRowDto(
                    "detail", Next(ref sequence),
                    detail.Date.ToString("yyyy-MM-dd"),
                    detail.StaffCode ?? string.Empty,
                    detail.ReturnNumber,
                    detail.ReferenceNumber ?? string.Empty,
                    detail.Particulars ?? string.Empty,
                    values.Sales,
                    values.Gst,
                    values.Pst,
                    values.GrossSales,
                    values.DepositToSales,
                    values.RefundSales,
                    values.AdvancedDeposit));
            }

            rows.Add(TotalRow("daily", Next(ref sequence),
                day.Key.ToString("yyyy-MM-dd"), daily));
        }

        rows.Add(TotalRow("total", Next(ref sequence), string.Empty, grand));

        return new SalesReturnJournalDto(
            dateFrom, dateTo, rows,
            grand.Sales, grand.Gst, grand.Pst, grand.GrossSales,
            grand.DepositToSales, grand.RefundSales, grand.AdvancedDeposit);
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    // @GetSaleAmounts / @GetDepositAmounts split ThisPaid by reference
    // type; @ShowGST/@ShowPST report tax only for RC references.
    private static (decimal Sales, decimal Gst, decimal Pst, decimal GrossSales,
        decimal DepositToSales, decimal RefundSales, decimal AdvancedDeposit) Values(
        DetailRow detail, bool postCutover)
    {
        var isRcReference = detail.ReferenceNumber is not null
            && detail.ReferenceNumber.StartsWith("RC", StringComparison.Ordinal);
        var gst = isRcReference
            ? postCutover ? detail.TaxA + detail.TaxB : detail.TaxA
            : 0m;
        var pst = !postCutover && isRcReference ? detail.TaxB : 0m;
        var refundSales = detail.ReferenceNumber is not null
            && detail.ReferenceNumber.Contains('C')
                ? detail.ThisPaid
                : 0m;
        var advancedDeposit = detail.ReferenceNumber is not null
            && detail.ReferenceNumber.StartsWith("SA", StringComparison.Ordinal)
                ? detail.ThisPaid
                : 0m;

        return (detail.Sales, gst, pst, detail.GrossSales,
            detail.DepositToSales, refundSales, advancedDeposit);
    }

    private static SalesReturnJournalRowDto TotalRow(
        string kind, string sortOrder, string date, Totals totals) => new(
            kind, sortOrder,
            date, string.Empty, string.Empty, string.Empty,
            kind == "total" ? "Grand Total" : string.Empty,
            totals.Sales, totals.Gst, totals.Pst, totals.GrossSales,
            totals.DepositToSales, totals.RefundSales, totals.AdvancedDeposit);

    private sealed class Totals
    {
        public decimal Sales { get; private set; }
        public decimal Gst { get; private set; }
        public decimal Pst { get; private set; }
        public decimal GrossSales { get; private set; }
        public decimal DepositToSales { get; private set; }
        public decimal RefundSales { get; private set; }
        public decimal AdvancedDeposit { get; private set; }

        public void Add((decimal Sales, decimal Gst, decimal Pst, decimal GrossSales,
            decimal DepositToSales, decimal RefundSales, decimal AdvancedDeposit) values)
        {
            Sales += values.Sales;
            Gst += values.Gst;
            Pst += values.Pst;
            GrossSales += values.GrossSales;
            DepositToSales += values.DepositToSales;
            RefundSales += values.RefundSales;
            AdvancedDeposit += values.AdvancedDeposit;
        }
    }

    private sealed class DetailRow
    {
        public string ReturnNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? Particulars { get; set; }
        public decimal Sales { get; set; }
        public decimal TaxA { get; set; }
        public decimal TaxB { get; set; }
        public decimal GrossSales { get; set; }
        public decimal DepositToSales { get; set; }
        public decimal ThisPaid { get; set; }
        public string? StaffCode { get; set; }
    }
}
