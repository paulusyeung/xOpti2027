using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Receipts Report: RC/RS/SA payments by header date (frmAskDateRange),
/// grouped by date and payment method, with the Crystal deposit/balance
/// formulas per payment row, plus the tender cross-tab summary
/// (original/equivalent/change/net amounts by date and method).
/// </summary>
public sealed class EfReceiptsReportStore(XOptiDbContext context) : IReceiptsReportStore
{
    private const string DetailSql = """
        SELECT h.tx_type AS "tx_type",
               h.tx_number AS "tx_number",
               h.date_of_entry AS "date",
               h.ref_number AS "ref_number",
               h.payment_link AS "payment_link",
               h.previous_paid AS "previous_paid",
               COALESCE(pm.payment_name_long, pm.payment_name_short, '') AS "payment_method",
               p.payment_line_no AS "payment_line_no",
               p.amount_tender AS "amount_tender",
               p.eq_amount AS "eq_amount",
               p.total_this_pay AS "total_this_pay"
        FROM public.tx_header AS h
        INNER JOIN public.tx_payment AS p ON p.tx_number = h.tx_number
        INNER JOIN public.payment_methods AS pm ON pm.payment_code = p.type
        WHERE h.tx_type IN ('RC', 'RS', 'SA')
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
        ORDER BY h.date_of_entry, COALESCE(pm.payment_name_long, pm.payment_name_short, ''),
                 h.tx_number, p.payment_line_no
        """;

    public async Task<ReceiptsReportDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var rows = new List<ReceiptsReportRowDto>();
        var sequence = 0;
        var grand = new Totals();

        foreach (var day in details.GroupBy(row => row.Date.Date).OrderBy(group => group.Key))
        {
            var daily = new Totals();
            foreach (var method in day.GroupBy(row => row.PaymentMethod ?? string.Empty))
            {
                var methodTotals = new Totals();
                foreach (var detail in method)
                {
                    var values = Values(detail);
                    methodTotals.Add(values);
                    daily.Add(values);
                    grand.Add(values);
                    rows.Add(new ReceiptsReportRowDto(
                        "detail", Next(ref sequence),
                        detail.Date.ToString("yyyy-MM-dd"),
                        OrderNumber(detail),
                        InvoiceNumber(detail),
                        Particulars(detail),
                        values.DepositToSales,
                        values.BalanceReceived,
                        values.DepositReceived,
                        values.RowTotal));
                }

                rows.Add(TotalRow("paymentMethodTotal", Next(ref sequence),
                    string.Empty, method.Key, methodTotals));
            }

            rows.Add(TotalRow("daily", Next(ref sequence),
                day.Key.ToString("yyyy-MM-dd"), string.Empty, daily));
        }

        rows.Add(TotalRow("total", Next(ref sequence),
            string.Empty, "Grand Total", grand));

        return new ReceiptsReportDto(
            dateFrom, dateTo, rows, SummaryRows(details),
            grand.DepositToSales, grand.BalanceReceived,
            grand.DepositReceived, grand.RowTotal);
    }

    // Tender cross-tab (Crystal report-footer page): per date and payment
    // method, Original Tender = sum(AmountTender), Equivalent Amounts =
    // sum(EqAmount), Net Equivalent Tender = sum(TotalThisPay), and
    // Change Amounts = Net - Equivalent.
    private static List<ReceiptsSummaryRowDto> SummaryRows(IReadOnlyList<DetailRow> details)
    {
        var rows = new List<ReceiptsSummaryRowDto>();
        var sequence = 0;
        var grand = new SummaryTotals();

        foreach (var day in details.GroupBy(row => row.Date.Date).OrderBy(group => group.Key))
        {
            var daily = new SummaryTotals();
            foreach (var method in day.GroupBy(row => row.PaymentMethod ?? string.Empty))
            {
                var totals = new SummaryTotals();
                foreach (var detail in method)
                {
                    totals.Add(detail);
                    daily.Add(detail);
                    grand.Add(detail);
                }
                rows.Add(SummaryRow("detail", Next(ref sequence),
                    day.Key.ToString("yyyy-MM-dd"), method.Key, totals));
            }

            rows.Add(SummaryRow("daily", Next(ref sequence),
                day.Key.ToString("yyyy-MM-dd"), "Total", daily));
        }

        rows.Add(SummaryRow("total", Next(ref sequence),
            string.Empty, "Total", grand));
        return rows;
    }

    private static ReceiptsSummaryRowDto SummaryRow(
        string kind, string sortOrder, string date, string method, SummaryTotals totals) => new(
            kind, sortOrder, date, method,
            totals.Original, totals.Equivalent, totals.Net - totals.Equivalent, totals.Net);

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    private static bool EndsWithC(string? value) =>
        !string.IsNullOrEmpty(value) && value.EndsWith("C", StringComparison.Ordinal);

    private static bool ContainsC(string? value) =>
        !string.IsNullOrEmpty(value) && value.Contains('C');

    // @GetInvoiceNumber
    private static string InvoiceNumber(DetailRow detail)
    {
        if (EndsWithC(detail.TxType)) return "* " + detail.TxNumber;
        if (ContainsC(detail.RefNumber)) return "   " + detail.RefNumber;
        return " ";
    }

    // @GetOrderNumber
    private static string OrderNumber(DetailRow detail)
    {
        if (detail.TxType == "SA") return "* " + detail.TxNumber;
        if (!string.IsNullOrEmpty(detail.RefNumber)
            && detail.RefNumber.StartsWith("SA", StringComparison.Ordinal))
        {
            return "   " + detail.RefNumber;
        }
        return " ";
    }

    // @GetParticulars (Crystal spells the split-payment label "Spilt").
    private static string Particulars(DetailRow detail)
    {
        if (detail.TxType == "RS" && ContainsC(detail.RefNumber))
        {
            return "Refund Invoice as per " + detail.TxNumber;
        }
        if (detail.TxType == "RS"
            && !string.IsNullOrEmpty(detail.RefNumber)
            && detail.RefNumber.StartsWith("SA", StringComparison.Ordinal))
        {
            return "Void Order as per " + detail.TxNumber;
        }
        if (detail.PaymentLink > 1)
        {
            var line = detail.PaymentLineNo is null
                ? "0"
                : ((int)Math.Truncate(detail.PaymentLineNo.Value)).ToString();
            return "Spilt payment of " + line + "/" + detail.PaymentLink;
        }
        return " ";
    }

    private static (decimal DepositToSales, decimal BalanceReceived,
        decimal DepositReceived, decimal RowTotal) Values(DetailRow detail)
    {
        var depositToSales = EndsWithC(detail.TxType)
            && detail.PaymentLineNo is not null && detail.PaymentLineNo.Value == 1
                ? detail.PreviousPaid
                : 0m;

        var thisPay = detail.TotalThisPay ?? 0m;
        var balanceReceived = detail.PaymentLink == 0
            ? 0m
            : EndsWithC(detail.TxType)
                ? thisPay
                : detail.TxType == "RS" && ContainsC(detail.RefNumber)
                    ? thisPay
                    : 0m;

        var depositReceived = detail.TxType == "SA"
            ? thisPay
            : detail.TxType == "RS"
                && !string.IsNullOrEmpty(detail.RefNumber)
                && detail.RefNumber.StartsWith("SA", StringComparison.Ordinal)
                ? thisPay
                : 0m;

        // @GetRowTotal excludes DepositToSales in this report.
        return (depositToSales, balanceReceived, depositReceived,
            depositReceived + balanceReceived);
    }

    private static ReceiptsReportRowDto TotalRow(
        string kind, string sortOrder, string date, string label, Totals totals) => new(
            kind, sortOrder,
            date, string.Empty, string.Empty, label,
            totals.DepositToSales, totals.BalanceReceived, totals.DepositReceived,
            totals.RowTotal);

    private sealed class Totals
    {
        public decimal DepositToSales { get; private set; }
        public decimal BalanceReceived { get; private set; }
        public decimal DepositReceived { get; private set; }
        public decimal RowTotal { get; private set; }

        public void Add((decimal DepositToSales, decimal BalanceReceived,
            decimal DepositReceived, decimal RowTotal) values)
        {
            DepositToSales += values.DepositToSales;
            BalanceReceived += values.BalanceReceived;
            DepositReceived += values.DepositReceived;
            RowTotal += values.RowTotal;
        }
    }

    private sealed class SummaryTotals
    {
        public decimal Original { get; private set; }
        public decimal Equivalent { get; private set; }
        public decimal Net { get; private set; }

        public void Add(DetailRow detail)
        {
            Original += detail.AmountTender ?? 0m;
            Equivalent += detail.EqAmount ?? 0m;
            Net += detail.TotalThisPay ?? 0m;
        }
    }

    private sealed class DetailRow
    {
        public string TxType { get; set; } = string.Empty;
        public string TxNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string? RefNumber { get; set; }
        public int PaymentLink { get; set; }
        public decimal PreviousPaid { get; set; }
        public string? PaymentMethod { get; set; }
        public double? PaymentLineNo { get; set; }
        public decimal? AmountTender { get; set; }
        public decimal? EqAmount { get; set; }
        public decimal? TotalThisPay { get; set; }
    }
}
