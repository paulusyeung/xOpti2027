using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Daily Cash Receipts: RC/RS/SA headers by header date, grouped by date
/// and payment method, with the Crystal sales/tax/deposit formulas per
/// payment row.
/// </summary>
public sealed class EfDailyCashReceiptsStore(XOptiDbContext context) : IDailyCashReceiptsStore
{
    private const string DetailSql = """
        SELECT h.tx_type AS "tx_type",
               h.tx_number AS "tx_number",
               h.date_of_entry AS "date",
               h.ref_number AS "ref_number",
               h.payment_link AS "payment_link",
               h.previous_paid AS "previous_paid",
               h.total_sale AS "total_sale",
               h.tax_a AS "tax_a",
               h.tax_b AS "tax_b",
               h.total_amount AS "total_amount",
               sp.staff_code AS "staff_code",
               COALESCE(pm.payment_name_long, pm.payment_name_short, '') AS "payment_method",
               p.payment_line_no AS "payment_line_no",
               p.total_this_pay AS "total_this_pay"
        FROM public.tx_header AS h
        INNER JOIN public.tx_sale_person AS sp ON sp.tx_number = h.tx_number
        LEFT JOIN public.tx_payment AS p ON p.tx_number = h.tx_number
        LEFT JOIN public.payment_methods AS pm ON pm.payment_code = p.type
        WHERE h.tx_type IN ('RC', 'RS', 'SA')
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
        ORDER BY h.date_of_entry, COALESCE(pm.payment_name_long, pm.payment_name_short, ''),
                 h.tx_number, p.payment_line_no
        """;

    private static readonly DateOnly TaxCutover = new(2010, 7, 1);

    public async Task<DailyCashReceiptsDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var rows = new List<DailyCashReceiptsRowDto>();
        var sequence = 0;
        var grand = new Totals();

        foreach (var day in details.GroupBy(row => row.Date.Date).OrderBy(group => group.Key))
        {
            var daily = new Totals();
            foreach (var method in day.GroupBy(row => row.PaymentMethod ?? string.Empty))
            {
                var methodTotals = new Totals();
                if (!string.IsNullOrWhiteSpace(method.Key))
                {
                    rows.Add(LabelRow("paymentMethod", Next(ref sequence), method.Key));
                }

                foreach (var detail in method)
                {
                    var values = Values(detail, dateFrom);
                    methodTotals.Add(values);
                    daily.Add(values);
                    grand.Add(values);
                    rows.Add(new DailyCashReceiptsRowDto(
                        "detail", Next(ref sequence),
                        detail.Date.ToString("yyyy-MM-dd"),
                        InvoiceNumber(detail),
                        OrderNumber(detail),
                        detail.StaffCode,
                        Particulars(detail),
                        values.Sales,
                        values.Gst,
                        values.Pst,
                        values.GrossSales,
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

        return new DailyCashReceiptsDto(
            dateFrom, dateTo, rows,
            grand.Sales, grand.Gst, grand.Pst, grand.GrossSales,
            grand.DepositToSales, grand.BalanceReceived, grand.DepositReceived,
            grand.RowTotal,
            grand.GrossSales - grand.Gst - grand.Pst);
    }

    private static DailyCashReceiptsRowDto LabelRow(
        string kind, string sortOrder, string label) => new(
            kind, sortOrder,
            string.Empty, string.Empty, string.Empty, string.Empty, label,
            0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);

    private static DailyCashReceiptsRowDto TotalRow(
        string kind, string sortOrder, string date, string label, Totals totals) => new(
            kind, sortOrder,
            date, string.Empty, string.Empty, string.Empty, label,
            totals.Sales, totals.Gst, totals.Pst, totals.GrossSales,
            totals.DepositToSales, totals.BalanceReceived, totals.DepositReceived,
            totals.RowTotal);

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    private static bool EndsWithC(string? value) =>
        !string.IsNullOrEmpty(value) && value.EndsWith("C", StringComparison.Ordinal);

    private static bool ContainsC(string? value) =>
        !string.IsNullOrEmpty(value) && value.Contains('C');

    private static string InvoiceNumber(DetailRow detail)
    {
        if (EndsWithC(detail.TxType)) return "* " + detail.TxNumber;
        if (ContainsC(detail.RefNumber)) return detail.RefNumber!;
        return " ";
    }

    private static string OrderNumber(DetailRow detail)
    {
        if (detail.TxType == "SA") return "* " + detail.TxNumber;
        if (!string.IsNullOrEmpty(detail.RefNumber)
            && detail.RefNumber.StartsWith("SA", StringComparison.Ordinal))
        {
            return detail.RefNumber;
        }
        return " ";
    }

    private static string Particulars(DetailRow detail)
    {
        if (detail.TxType == "RS") return "Refund/Restock No." + detail.TxNumber;
        if (detail.PaymentLink > 1)
        {
            var line = detail.PaymentLineNo is null
                ? "0"
                : ((int)Math.Truncate(detail.PaymentLineNo.Value)).ToString();
            return "Split payment of " + line + "/" + detail.PaymentLink;
        }
        return " ";
    }

    private static (decimal Sales, decimal Gst, decimal Pst, decimal GrossSales,
        decimal DepositToSales, decimal BalanceReceived, decimal DepositReceived,
        decimal RowTotal) Values(DetailRow detail, DateOnly dateFrom) =>
        Compute(detail, dateFrom);

    private static (decimal Sales, decimal Gst, decimal Pst, decimal GrossSales,
        decimal DepositToSales, decimal BalanceReceived, decimal DepositReceived,
        decimal RowTotal) Compute(DetailRow detail, DateOnly dateFrom)
    {
        var orderNoForSales = detail.RefNumber ?? "CashSale";
        var sales = EndsWithC(detail.TxType)
                && orderNoForSales.StartsWith("SA", StringComparison.Ordinal)
            ? 0m
            : detail.PaymentLink == 0
                ? detail.TotalSale
                : detail.PaymentLineNo is not null && detail.PaymentLineNo.Value != 1
                    ? 0m
                    : detail.TotalSale;

        var postCutover = dateFrom >= TaxCutover;
        decimal Tax(bool first)
        {
            var amount = first
                ? (postCutover ? detail.TaxA + detail.TaxB : detail.TaxA)
                : detail.TaxB;
            if (detail.PaymentLineNo is null)
            {
                return detail.TxType != "SA" ? amount : 0m;
            }
            if (detail.PaymentLink == 0 && detail.TxType != "SA") return amount;
            if (detail.PaymentLineNo.Value != 1) return 0m;
            return detail.TxType != "SA" ? amount : 0m;
        }

        var gst = Tax(first: true);
        var pst = postCutover ? 0m : Tax(first: false);

        var grossSales =
            (ContainsC(detail.TxType) && detail.PaymentLink == 0)
            || (detail.TxType == "RS" && ContainsC(detail.RefNumber))
            || (EndsWithC(detail.TxType)
                && detail.PaymentLineNo is not null && detail.PaymentLineNo.Value < 2)
                ? detail.TotalAmount
                : 0m;

        var depositToSales = EndsWithC(detail.TxType)
            && detail.PaymentLineNo is not null && detail.PaymentLineNo.Value < 2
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
            ? (detail.PaymentLink == 0 ? 0m : thisPay)
            : detail.TxType == "RS"
                && !string.IsNullOrEmpty(detail.RefNumber)
                && detail.RefNumber.StartsWith("SA", StringComparison.Ordinal)
                ? thisPay
                : 0m;

        return (sales, gst, pst, grossSales, depositToSales,
            balanceReceived, depositReceived, depositReceived + balanceReceived);
    }

    private sealed class Totals
    {
        public decimal Sales { get; private set; }
        public decimal Gst { get; private set; }
        public decimal Pst { get; private set; }
        public decimal GrossSales { get; private set; }
        public decimal DepositToSales { get; private set; }
        public decimal BalanceReceived { get; private set; }
        public decimal DepositReceived { get; private set; }
        public decimal RowTotal { get; private set; }

        public void Add((decimal Sales, decimal Gst, decimal Pst, decimal GrossSales,
            decimal DepositToSales, decimal BalanceReceived, decimal DepositReceived,
            decimal RowTotal) values)
        {
            Sales += values.Sales;
            Gst += values.Gst;
            Pst += values.Pst;
            GrossSales += values.GrossSales;
            DepositToSales += values.DepositToSales;
            BalanceReceived += values.BalanceReceived;
            DepositReceived += values.DepositReceived;
            RowTotal += values.RowTotal;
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
        public decimal TotalSale { get; set; }
        public decimal TaxA { get; set; }
        public decimal TaxB { get; set; }
        public decimal TotalAmount { get; set; }
        public string StaffCode { get; set; } = string.Empty;
        public string? PaymentMethod { get; set; }
        public double? PaymentLineNo { get; set; }
        public decimal? TotalThisPay { get; set; }
    }
}
