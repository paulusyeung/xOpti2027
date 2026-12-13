using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Orders Report (By Order No.): SA orders whose order number lies in the
/// selected range (frmAskTxNumber), one row per order. Confirmed orders
/// (status 1) report under Orders in Progress; invoiced orders (status 3)
/// under Transferred to Sales; cancelled orders (status 2) are shown void
/// with "N/A" particulars and zero amounts.
/// </summary>
public sealed class EfOrdersByOrderNoReportStore(XOptiDbContext context)
    : IOrdersByOrderNoReportStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "order_number",
               h.date_of_entry AS "date",
               h.ref_number AS "invoice_number",
               h.status AS "status",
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
               d.row_no AS "row_no"
        FROM public.tx_header AS h
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        WHERE h.tx_type = 'SA'
          AND h.tx_number >= {0} AND h.tx_number <= {1}
          AND EXISTS (
              SELECT 1
              FROM public.tx_sale_person AS sp
              INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
              WHERE sp.tx_number = h.tx_number)
        ORDER BY h.tx_type, h.tx_number, d.row_no
        """;

    private const string PaymentSql = """
        SELECT p.tx_number AS "order_number",
               pm.payment_name_long AS "payment_method"
        FROM public.tx_payment AS p
        INNER JOIN public.payment_methods AS pm ON pm.payment_code = p.type
        WHERE p.tx_number >= {0} AND p.tx_number <= {1}
        ORDER BY p.tx_number, p.payment_line_no
        """;

    public async Task<OrdersByOrderNoDto> QueryAsync(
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

        var paymentMethods = new Dictionary<string, List<string>>();
        if (details.Count > 0)
        {
            var orderNumbers = details.Select(row => row.OrderNumber).Distinct().ToList();
            var from = orderNumbers.Min(StringComparer.Ordinal) ?? string.Empty;
            var to = orderNumbers.Max(StringComparer.Ordinal) ?? string.Empty;
            var payments = await context.Database
                .SqlQueryRaw<PaymentRow>(PaymentSql, from, to)
                .ToListAsync(cancellationToken);
            foreach (var payment in payments)
            {
                if (!paymentMethods.TryGetValue(payment.OrderNumber, out var methods))
                {
                    methods = new List<string>();
                    paymentMethods[payment.OrderNumber] = methods;
                }
                if (!methods.Contains(payment.PaymentMethod))
                {
                    methods.Add(payment.PaymentMethod);
                }
            }
        }

        var orders = details
            .GroupBy(row => row.OrderNumber)
            .Select(group => BuildOrder(group.Key, group.ToList(), paymentMethods))
            .ToList();

        var rows = new List<OrdersByOrderNoRowDto>();
        var sequence = 0;
        var grand = new Totals();
        var orderCount = 0;

        foreach (var order in orders)
        {
            grand.Add(order.Values);
            if (order.Counted) orderCount++;
            rows.Add(new OrdersByOrderNoRowDto(
                "detail", Next(ref sequence),
                order.OrderNumber,
                order.Date.ToString("yyyy-MM-dd"),
                order.StaffCode,
                order.Particulars,
                order.Skus,
                order.DepositMethod,
                order.InvoiceNumber,
                order.Values.OrderAmount,
                order.Values.DepositReceived,
                order.Values.BalanceDue,
                order.Values.SalesAmount,
                order.Values.SalesDeposit));
        }

        rows.Add(TotalRow("total", Next(ref sequence), "Grand Total", grand));

        var grossSalesTotal = grand.OrderAmount + grand.SalesAmount;
        return new OrdersByOrderNoDto(
            txNumberFrom, txNumberTo, rows,
            grand.OrderAmount, grand.DepositReceived, grand.BalanceDue,
            grand.SalesAmount, grand.SalesDeposit,
            orderCount,
            // Crystal: Void = distinct orders printed - orders counted
            // (status 1/3), so drafts count here as well.
            orders.Count - orderCount,
            orderCount == 0 ? 0m : grossSalesTotal / orderCount,
            grossSalesTotal);
    }

    private sealed record OrderData(
        DateTime Date,
        string OrderNumber,
        string StaffCode,
        string Particulars,
        IReadOnlyList<string> Skus,
        string DepositMethod,
        string InvoiceNumber,
        bool Counted,
        (decimal OrderAmount, decimal DepositReceived, decimal BalanceDue,
            decimal SalesAmount, decimal SalesDeposit) Values);

    private static OrderData BuildOrder(
        string txNumber,
        IReadOnlyList<DetailRow> group,
        IReadOnlyDictionary<string, List<string>> paymentMethods)
    {
        var first = group[0];
        var status = first.Status ?? string.Empty;
        var isVoid = status == "2";
        var deposit = first.PreviousPaid + first.ThisPaid;
        var values = status switch
        {
            "1" => (first.TotalAmount, deposit, first.TotalAmount - deposit, 0m, 0m),
            "3" => (0m, 0m, 0m, first.TotalAmount, deposit),
            _ => (0m, 0m, 0m, 0m, 0m),
        };

        var (particulars, skus) = isVoid
            ? ("N/A", (IReadOnlyList<string>)Array.Empty<string>())
            : Particulars(group);
        var depositMethod = isVoid
            ? "N/A"
            : paymentMethods.TryGetValue(txNumber, out var methods)
                ? string.Join(" & ", methods)
                : string.Empty;

        return new OrderData(
            first.Date,
            // @GetOrderNumber
            isVoid ? txNumber + "\n  * Void *" : txNumber,
            first.StaffCode ?? string.Empty,
            particulars,
            skus,
            depositMethod,
            first.InvoiceNumber ?? string.Empty,
            status is "1" or "3",
            values);
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    // @BuildSKU: SKUs (with brands) accumulated across the order's details,
    // capped at 254 characters as in Crystal. Also returns the SKUs
    // actually shown, so the grid can link each one.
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

    private static OrdersByOrderNoRowDto TotalRow(
        string kind, string sortOrder, string label, Totals totals) => new(
            kind, sortOrder,
            string.Empty, string.Empty, string.Empty, label,
            Array.Empty<string>(), string.Empty, string.Empty,
            totals.OrderAmount, totals.DepositReceived, totals.BalanceDue,
            totals.SalesAmount, totals.SalesDeposit);

    /// <summary>
    /// Mirrors frmAskTxNumber for orders: a bare number (or "SA" plus
    /// digits) becomes "SA" followed by the digits as typed (no padding
    /// for order numbers in the legacy form).
    /// </summary>
    private static string NormalizeTxNumber(string? value)
    {
        var text = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (text.Length == 0) return text;
        var digits = text.StartsWith("SA", StringComparison.Ordinal)
            ? text[2..]
            : text;
        return digits.Length > 0 && digits.All(char.IsDigit)
            ? "SA" + digits
            : text;
    }

    private sealed class Totals
    {
        public decimal OrderAmount { get; private set; }
        public decimal DepositReceived { get; private set; }
        public decimal BalanceDue { get; private set; }
        public decimal SalesAmount { get; private set; }
        public decimal SalesDeposit { get; private set; }

        public void Add((decimal OrderAmount, decimal DepositReceived, decimal BalanceDue,
            decimal SalesAmount, decimal SalesDeposit) values)
        {
            OrderAmount += values.OrderAmount;
            DepositReceived += values.DepositReceived;
            BalanceDue += values.BalanceDue;
            SalesAmount += values.SalesAmount;
            SalesDeposit += values.SalesDeposit;
        }
    }

    private sealed class DetailRow
    {
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string? InvoiceNumber { get; set; }
        public string? Status { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal PreviousPaid { get; set; }
        public decimal ThisPaid { get; set; }
        public string? StaffCode { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string? BrandDescription { get; set; }
        public double RowNo { get; set; }
    }

    private sealed class PaymentRow
    {
        public string OrderNumber { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = string.Empty;
    }
}
