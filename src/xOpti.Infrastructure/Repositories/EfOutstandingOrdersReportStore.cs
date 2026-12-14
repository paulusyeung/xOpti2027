using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Outstanding Orders on hand: confirmed SA orders (status 1) selected by
/// header date (frmAskDateRange), with customer contact details and the
/// deposit/balance amounts still outstanding.
/// </summary>
public sealed class EfOutstandingOrdersReportStore(XOptiDbContext context)
    : IOutstandingOrdersReportStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "order_number",
               h.date_of_entry AS "date",
               h.total_amount AS "gross_sales",
               h.previous_paid AS "previous_paid",
               h.this_paid AS "this_paid",
               c.salutation AS "salutation",
               c.first_name AS "first_name",
               c.last_name AS "last_name",
               c.home_phone AS "home_phone",
               c.biz_phone AS "biz_phone",
               ch.city_phone_code AS "home_city_phone_code",
               coh.country_code AS "home_country_code",
               coh.country_phone_code AS "home_country_phone_code",
               cb.city_phone_code AS "biz_city_phone_code",
               cob.country_code AS "biz_country_code",
               cob.country_phone_code AS "biz_country_phone_code",
               d.sku AS "sku",
               b.brand_description AS "brand_description",
               d.row_no AS "row_no"
        FROM public.tx_header AS h
        INNER JOIN public.customer AS c ON c.id = h.customer_id
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        LEFT JOIN public.city AS ch ON ch.code = c.home_city
        LEFT JOIN public.country AS coh ON coh.country_code = ch.country_code
        LEFT JOIN public.city AS cb ON cb.code = c.biz_city
        LEFT JOIN public.country AS cob ON cob.country_code = cb.country_code
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        WHERE h.tx_type = 'SA'
          AND h.status = '1'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
        ORDER BY h.tx_type, h.status, h.tx_number, d.date_of_entry, d.row_no
        """;

    private const string PaymentSql = """
        SELECT p.tx_number AS "order_number",
               pm.payment_name_long AS "payment_method"
        FROM public.tx_payment AS p
        INNER JOIN public.payment_methods AS pm ON pm.payment_code = p.type
        WHERE p.tx_number >= {0} AND p.tx_number <= {1}
        ORDER BY p.tx_number, p.payment_line_no
        """;

    public async Task<OutstandingOrdersDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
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

        var rows = new List<OutstandingOrdersRowDto>();
        var sequence = 0;
        var gross = 0m;
        var deposit = 0m;
        var due = 0m;

        foreach (var order in orders)
        {
            gross += order.GrossSales;
            deposit += order.DepositReceived;
            due += order.BalanceDue;
            rows.Add(new OutstandingOrdersRowDto(
                "detail", Next(ref sequence),
                order.OrderNumber,
                order.Date.ToString("yyyy-MM-dd"),
                order.Particulars,
                order.Skus,
                order.CustomerName,
                order.HomePhone,
                order.OfficePhone,
                order.DepositMethod,
                order.GrossSales,
                order.DepositReceived,
                order.BalanceDue));
        }

        rows.Add(new OutstandingOrdersRowDto(
            "total", Next(ref sequence),
            string.Empty, string.Empty, "Grand Total",
            Array.Empty<string>(), string.Empty, string.Empty, string.Empty, string.Empty,
            gross, deposit, due));

        return new OutstandingOrdersDto(
            dateFrom, dateTo, rows,
            gross, deposit, due,
            orders.Count,
            orders.Count == 0 ? 0m : gross / orders.Count);
    }

    private sealed record OrderData(
        DateTime Date,
        string OrderNumber,
        string Particulars,
        IReadOnlyList<string> Skus,
        string CustomerName,
        string HomePhone,
        string OfficePhone,
        string DepositMethod,
        decimal GrossSales,
        decimal DepositReceived,
        decimal BalanceDue);

    private static OrderData BuildOrder(
        string txNumber,
        IReadOnlyList<DetailRow> group,
        IReadOnlyDictionary<string, List<string>> paymentMethods)
    {
        var first = group[0];
        var deposit = first.PreviousPaid + first.ThisPaid;
        var (particulars, skus) = Particulars(group);
        return new OrderData(
            first.Date,
            txNumber,
            particulars,
            skus,
            CustomerName(first.Salutation, first.FirstName, first.LastName),
            BuildPhone(first.HomePhone, first.HomeCityPhoneCode, first.HomeCountryCode,
                first.HomeCountryPhoneCode),
            BuildPhone(first.BizPhone, first.BizCityPhoneCode, first.BizCountryCode,
                first.BizCountryPhoneCode),
            paymentMethods.TryGetValue(txNumber, out var methods)
                ? string.Join(" & ", methods)
                : string.Empty,
            first.GrossSales,
            deposit,
            first.GrossSales - deposit);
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

    // @GetCustomerName for this report joins first and last names with ", ".
    private static string CustomerName(string? salutation, string? firstName, string? lastName)
    {
        var name = salutation is null ? string.Empty : salutation.Trim() + " ";
        if (string.IsNullOrWhiteSpace(firstName)) name += (lastName ?? string.Empty).Trim();
        else if (string.IsNullOrWhiteSpace(lastName)) name += firstName.Trim();
        else name += firstName.Trim() + ", " + lastName.Trim();
        return name.Trim();
    }

    // @BuildHomePhone/@BuildBizPhone: country code, then area code when it
    // starts with a digit, then the number itself.
    private static string BuildPhone(
        string? phone, string? cityPhoneCode, string? countryCode, string? countryPhoneCode)
    {
        if (phone is null || phone.Trim().Length == 0) return string.Empty;
        var number = string.Empty;
        if (countryCode is not null) number += (countryPhoneCode ?? string.Empty) + "-";
        if (!string.IsNullOrEmpty(cityPhoneCode)
            && cityPhoneCode[0] is >= '0' and <= '9')
        {
            number += cityPhoneCode + "-";
        }
        return number + phone;
    }

    private sealed class DetailRow
    {
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public decimal GrossSales { get; set; }
        public decimal PreviousPaid { get; set; }
        public decimal ThisPaid { get; set; }
        public string? Salutation { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? HomePhone { get; set; }
        public string? BizPhone { get; set; }
        public string? HomeCityPhoneCode { get; set; }
        public string? HomeCountryCode { get; set; }
        public string? HomeCountryPhoneCode { get; set; }
        public string? BizCityPhoneCode { get; set; }
        public string? BizCountryCode { get; set; }
        public string? BizCountryPhoneCode { get; set; }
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
