using System.Globalization;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the seven legacy Report &gt; Customer listings from the migrated
/// customer, account, medical and address tables.
/// </summary>
public sealed class EfCustomerReportStore(XOptiDbContext context) : ICustomerReportStore
{
    public async Task<CustomerReportPageDto> QueryAsync(
        CustomerReportKind kind,
        int days,
        bool includeZeroPurchase,
        string? country,
        string? lastName,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken)
    {
        var today = DateTime.Now.Date;
        var cutoff = UtcMidnight(today.AddDays(-days));
        var descending = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);

        IQueryable<Customer> customers;
        if (kind == CustomerReportKind.PrescriptionReminder)
        {
            var customerIds = await PrescriptionReminderCustomerIdsAsync(cancellationToken);
            customers = BaseCustomers().Where(customer => customerIds.Contains(customer.Id));
        }
        else
        {
            customers = BaseCustomers();
            customers = kind switch
            {
                CustomerReportKind.BirthdayReminder => ApplyBirthdayFilter(
                    today, days, includeZeroPurchase),
                CustomerReportKind.CustomerListingActive => ApplyActiveFilter(
                    cutoff, includeZeroPurchase),
                CustomerReportKind.CustomerListingInactive => ApplyInactiveFilter(
                    cutoff, includeZeroPurchase),
                CustomerReportKind.VipListingInactive => ApplyVipFilter(
                    cutoff, includeZeroPurchase),
                CustomerReportKind.CustomerListingGeneral => ApplyGeneralFilter(
                    customers, country, lastName),
                CustomerReportKind.InsuranceReminder => ApplyInsuranceWindow(
                    today, days, includeZeroPurchase),
                _ => customers,
            };
        }

        if (kind == CustomerReportKind.InsuranceReminder)
        {
            return await QueryInsuranceAsync(customers, today,
                page, pageSize, sortBy, descending, cancellationToken);
        }

        var rows = Project(customers);
        var total = await rows.CountAsync(cancellationToken);
        var ordered = Order(rows, kind, sortBy, descending);
        var paged = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return new CustomerReportPageDto(paged.Select(Map).ToList(), total);
    }

    public async Task<CustomerReportOptionsDto> GetOptionsAsync(
        bool includeLastNames, CancellationToken cancellationToken)
    {
        var countryCodes = await context.Customers.AsNoTracking()
            .Where(row => row.HomeCountry != null && row.HomeCountry != "")
            .Select(row => row.HomeCountry!)
            .Distinct()
            .ToListAsync(cancellationToken);

        var known = await context.Countries.AsNoTracking()
            .Where(row => countryCodes.Contains(row.CountryCode))
            .OrderBy(row => row.CountryName)
            .Select(row => new CustomerReportCountryDto(row.CountryCode, row.CountryName))
            .ToListAsync(cancellationToken);

        var countries = known
            .Concat(countryCodes
                .Where(code => known.All(item => item.Code != code))
                .OrderBy(code => code)
                .Select(code => new CustomerReportCountryDto(code, code)))
            .ToList();

        var lastNames = new List<string>();
        if (includeLastNames)
        {
            lastNames = await context.Customers.AsNoTracking()
                .Where(row => row.LastName != null && row.LastName != "")
                .Select(row => row.LastName!)
                .Distinct()
                .OrderBy(name => name)
                .ToListAsync(cancellationToken);
        }

        return new CustomerReportOptionsDto(countries, lastNames);
    }

    private IQueryable<Customer> BaseCustomers() =>
        context.Customers.AsNoTracking()
            .Where(customer =>
                !context.CustomerAliases.Any(alias => alias.AliasId == customer.Id));

    private IQueryable<Customer> ApplyBirthdayFilter(
        DateTime today, int days, bool includeZeroPurchase)
    {
        var fromMonth = today.AddDays(-days).Month;
        var toMonth = today.AddDays(days).Month;
        return context.Customers.FromSqlInterpolated($"""
            SELECT c.*
            FROM customer AS c
            WHERE NOT EXISTS (
                SELECT 1 FROM platform.customer_alias AS a WHERE a.alias_id = c.id)
              AND c.birthday IS NOT NULL
              AND (CASE WHEN {fromMonth} > {toMonth}
                    THEN EXTRACT(MONTH FROM c.birthday) >= {fromMonth}
                        OR EXTRACT(MONTH FROM c.birthday) <= {toMonth}
                    ELSE EXTRACT(MONTH FROM c.birthday) >= {fromMonth}
                        AND EXTRACT(MONTH FROM c.birthday) <= {toMonth}
                  END)
              AND ({includeZeroPurchase} OR EXISTS (
                    SELECT 1 FROM customer_accounts AS a
                    WHERE a.customer_id = c.id
                      AND a.ytd_amt_purchased - a.ytd_amt_refund > 0))
            """);
    }

    private IQueryable<Customer> ApplyActiveFilter(
        DateTimeOffset cutoff, bool includeZeroPurchase) =>
        context.Customers.FromSqlInterpolated($"""
            SELECT c.*
            FROM customer AS c
            WHERE NOT EXISTS (
                SELECT 1 FROM platform.customer_alias AS a WHERE a.alias_id = c.id)
              AND EXISTS (
                SELECT 1 FROM customer_accounts AS a
                WHERE a.customer_id = c.id
                  AND a.last_purchase_date IS NOT NULL
                  AND a.last_purchase_date >= {cutoff})
              AND ({includeZeroPurchase} OR EXISTS (
                SELECT 1 FROM customer_accounts AS a
                WHERE a.customer_id = c.id
                  AND a.ytd_amt_purchased - a.ytd_amt_refund > 0))
            """);

    private IQueryable<Customer> ApplyInactiveFilter(
        DateTimeOffset cutoff, bool includeZeroPurchase)
    {
        var earliest = UtcMidnight(new DateTime(1996, 7, 1));
        return context.Customers.FromSqlInterpolated($"""
            SELECT c.*
            FROM customer AS c
            WHERE NOT EXISTS (
                SELECT 1 FROM platform.customer_alias AS a WHERE a.alias_id = c.id)
              AND EXISTS (
                SELECT 1 FROM customer_accounts AS a
                WHERE a.customer_id = c.id
                  AND ((a.last_purchase_date IS NOT NULL
                        AND a.last_purchase_date >= {earliest}
                        AND a.last_purchase_date <= {cutoff})
                    OR ({includeZeroPurchase}
                        AND a.ytd_amt_purchased - a.ytd_amt_refund <= 0)))
            """);
    }

    private IQueryable<Customer> ApplyVipFilter(
        DateTimeOffset cutoff, bool includeZeroPurchase) =>
        context.Customers.FromSqlInterpolated($"""
            SELECT c.*
            FROM customer AS c
            WHERE NOT EXISTS (
                SELECT 1 FROM platform.customer_alias AS a WHERE a.alias_id = c.id)
              AND c.vip_code IS NOT NULL
              AND c.vip_code <> ''
              AND EXISTS (
                SELECT 1 FROM customer_accounts AS a
                WHERE a.customer_id = c.id
                  AND (a.last_purchase_date <= {cutoff}
                    OR ({includeZeroPurchase}
                        AND a.ytd_amt_purchased - a.ytd_amt_refund <= 0)))
            """);

    private async Task<List<int>> PrescriptionReminderCustomerIdsAsync(
        CancellationToken cancellationToken)
    {
        // Outstanding lens/contact orders whose customer has no current
        // prescription. Spectacle prescriptions are valid for 24 months and
        // contact-lens prescriptions for 12 months.
        return await context.Database
            .SqlQuery<int>($"""
                SELECT DISTINCT h.customer_id AS "Value"
                FROM tx_header AS h
                JOIN tx_details AS d ON d.tx_number = h.tx_number
                JOIN inventory AS i ON i.sku = d.sku
                WHERE h.tx_type = 'SA'
                  AND h.status IN ('0', '1')
                  AND i.department_code = 'GL'
                  AND (
                    (i.class_code = 'LN'
                      AND NOT EXISTS (
                        SELECT 1 FROM customer_pres_lens AS p
                        WHERE p.customer_id = h.customer_id
                          AND p.issued_on IS NOT NULL
                          AND p.issued_on <= CURRENT_DATE
                          AND p.issued_on >= CURRENT_DATE - INTERVAL '24 months'
                          AND (p.right_sphere IS NOT NULL OR p.left_sphere IS NOT NULL))
                      AND NOT EXISTS (
                        SELECT 1 FROM platform.rx_spectacle_version AS v
                        WHERE v.customer_id = h.customer_id
                          AND v.is_current
                          AND v.issued_on <= CURRENT_DATE
                          AND v.issued_on >= CURRENT_DATE - INTERVAL '24 months'
                          AND (v.right_sphere IS NOT NULL OR v.left_sphere IS NOT NULL)))
                    OR
                    (i.class_code = 'CN'
                      AND NOT EXISTS (
                        SELECT 1 FROM customer_pres_contact AS p
                        WHERE p.customer_id = h.customer_id
                          AND p.issued_on IS NOT NULL
                          AND p.issued_on <= CURRENT_DATE
                          AND p.issued_on >= CURRENT_DATE - INTERVAL '12 months'
                          AND (p.right_sphere IS NOT NULL OR p.left_sphere IS NOT NULL))
                      AND NOT EXISTS (
                        SELECT 1 FROM platform.rx_contact_version AS v
                        WHERE v.customer_id = h.customer_id
                          AND v.is_current
                          AND v.issued_on <= CURRENT_DATE
                          AND v.issued_on >= CURRENT_DATE - INTERVAL '12 months'
                          AND (v.right_power IS NOT NULL OR v.left_power IS NOT NULL)))
                  )
                """)
            .ToListAsync(cancellationToken);
    }

    private static IQueryable<Customer> ApplyGeneralFilter(
        IQueryable<Customer> customers, string? country, string? lastName)
    {
        if (!string.IsNullOrWhiteSpace(country))
        {
            var code = country.Trim();
            customers = customers.Where(customer => customer.HomeCountry == code);
        }

        if (!string.IsNullOrWhiteSpace(lastName))
        {
            var name = lastName.Trim();
            customers = customers.Where(customer => customer.LastName == name);
        }

        return customers;
    }

    private IQueryable<Customer> ApplyInsuranceWindow(
        DateTime today, int days, bool includeZeroPurchase)
    {
        var fromMonth = today.AddDays(-days).Month;
        var toMonth = today.AddDays(days).Month;
        var thisYear = today.Year;

        return context.Customers.FromSqlInterpolated($"""
            SELECT c.*
            FROM customer AS c
            WHERE NOT EXISTS (
                SELECT 1 FROM platform.customer_alias AS a WHERE a.alias_id = c.id)
              AND EXISTS (
                SELECT 1 FROM customer_medical AS m
                WHERE m.customer_id = c.id
                  AND m.ins_maturity_date IS NOT NULL
                  AND EXTRACT(MONTH FROM m.ins_maturity_date) >= {fromMonth}
                  AND EXTRACT(MONTH FROM m.ins_maturity_date) <= {toMonth}
                  AND EXTRACT(YEAR FROM m.ins_maturity_date) <= {thisYear})
              AND ({includeZeroPurchase} OR EXISTS (
                SELECT 1 FROM customer_accounts AS a
                WHERE a.customer_id = c.id
                  AND a.ytd_amt_purchased - a.ytd_amt_refund > 0))
            """);
    }

    private async Task<CustomerReportPageDto> QueryInsuranceAsync(
        IQueryable<Customer> customers,
        DateTime today,
        int page,
        int pageSize,
        string? sortBy,
        bool descending,
        CancellationToken cancellationToken)
    {
        var thisYear = today.Year;
        var rows = await Project(customers).ToListAsync(cancellationToken);
        var qualified = rows.Where(row =>
        {
            if (row.InsMaturityDate is null) return false;
            if (row.InsMaturityDate.Value.Year < thisYear)
            {
                return row.LastPurchaseDate is not null
                    && (row.LastPurchaseDate.Value - row.InsMaturityDate.Value) < TimeSpan.FromDays(365);
            }

            return row.InsMaturityDate.Value.Year == thisYear
                && row.LastPurchaseDate is not null
                && row.LastPurchaseDate < row.InsMaturityDate;
        }).ToList();

        var ordered = OrderRows(qualified, sortBy, descending);
        var total = ordered.Count;
        var paged = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new CustomerReportPageDto(paged.Select(Map).ToList(), total);
    }

    private IQueryable<CustomerReportRow> Project(IQueryable<Customer> customers) =>
        from customer in customers
        join account in context.CustomerAccounts.AsNoTracking()
            on customer.Id equals account.CustomerId into accounts
        from account in accounts.DefaultIfEmpty()
        join medical in context.CustomerMedicals.AsNoTracking()
            on customer.Id equals medical.CustomerId into medicals
        from medical in medicals.DefaultIfEmpty()
        join city in context.Cities.AsNoTracking()
            on customer.HomeCity equals city.Code into cities
        from city in cities.DefaultIfEmpty()
        join province in context.Provinces.AsNoTracking()
            on customer.HomeProvince equals province.ProvinceCode into provinces
        from province in provinces.DefaultIfEmpty()
        join homeCountry in context.Countries.AsNoTracking()
            on customer.HomeCountry equals homeCountry.CountryCode into homeCountries
        from homeCountry in homeCountries.DefaultIfEmpty()
        join bizCity in context.Cities.AsNoTracking()
            on customer.BizCity equals bizCity.Code into bizCities
        from bizCity in bizCities.DefaultIfEmpty()
        join bizCountry in context.Countries.AsNoTracking()
            on customer.BizCountry equals bizCountry.CountryCode into bizCountries
        from bizCountry in bizCountries.DefaultIfEmpty()
        select new CustomerReportRow
        {
            Id = customer.Id,
            VipCode = customer.VipCode,
            Salutation = customer.Salutation,
            FirstName = customer.FirstName,
            LastName = customer.LastName,
            Birthday = customer.Birthday,
            HomeAddress = customer.HomeAddress,
            HomeCountry = customer.HomeCountry,
            HomeCountryName = homeCountry == null ? null : homeCountry.CountryName,
            HomeCountryPhoneCode = homeCountry == null ? null : homeCountry.CountryPhoneCode,
            HomeProvinceName = province == null ? null : province.ProvinceName,
            HomePostalCode = customer.HomePostalCode,
            HomeCityName = city == null ? null : city.CityName,
            HomeCityPhoneCode = city == null ? null : city.CityPhoneCode,
            HomePhone = customer.HomePhone,
            BizCityPhoneCode = bizCity == null ? null : bizCity.CityPhoneCode,
            BizCountryPhoneCode = bizCountry == null ? null : bizCountry.CountryPhoneCode,
            BizPhone = customer.BizPhone,
            VipMarkDownPct = customer.VipMarkDownPct,
            JointDate = account == null ? null : account.JointDate,
            LastPurchaseDate = account == null ? null : account.LastPurchaseDate,
            YtdPurchased = account == null ? null : account.YtdAmtPurchased.Amount,
            YtdRefund = account == null ? null : account.YtdAmtRefund.Amount,
            YtdMarkdown = account == null ? null : account.YtdAmtMrkdwnApplied.Amount,
            YtdCoupon = account == null ? null : account.YtdAmtCpnUsed.Amount,
            InsMaturityDate = medical == null ? null : medical.InsMaturityDate,
            PrescriptionLensFlag = medical == null ? null : medical.PrescriptionLensFlag,
            PrescriptionContactFlag = medical == null ? null : medical.PrescriptionContactFlag,
            HasLensPrescription = context.CustomerPresLenses
                .Any(prescription => prescription.CustomerId == customer.Id),
            HasContactPrescription = context.CustomerPresContacts
                .Any(prescription => prescription.CustomerId == customer.Id),
        };

    private static IOrderedQueryable<CustomerReportRow> Order(
        IQueryable<CustomerReportRow> rows,
        CustomerReportKind kind,
        string? sortBy,
        bool descending)
    {
        var key = (sortBy ?? DefaultSort(kind)).ToLowerInvariant();
        if (kind == CustomerReportKind.BirthdayReminder && key == "birthday")
        {
            // The legacy report groups birthdays by month, so default to
            // month/day order instead of the birth year.
            var byMonth = descending
                ? rows.OrderByDescending(row => row.Birthday!.Value.Month)
                    .ThenByDescending(row => row.Birthday!.Value.Day)
                : rows.OrderBy(row => row.Birthday!.Value.Month)
                    .ThenBy(row => row.Birthday!.Value.Day);
            return byMonth
                .ThenBy(row => row.LastName)
                .ThenBy(row => row.FirstName)
                .ThenBy(row => row.Id);
        }

        IOrderedQueryable<CustomerReportRow> ordered = key switch
        {
            "birthday" => descending
                ? rows.OrderByDescending(row => row.Birthday)
                : rows.OrderBy(row => row.Birthday),
            "joindate" => descending
                ? rows.OrderByDescending(row => row.JointDate)
                : rows.OrderBy(row => row.JointDate),
            "lastpurchase" => descending
                ? rows.OrderByDescending(row => row.LastPurchaseDate)
                : rows.OrderBy(row => row.LastPurchaseDate),
            "insurancedate" => descending
                ? rows.OrderByDescending(row => row.InsMaturityDate)
                : rows.OrderBy(row => row.InsMaturityDate),
            "country" => descending
                ? rows.OrderByDescending(row => row.HomeCountry)
                : rows.OrderBy(row => row.HomeCountry),
            "ytdpurchase" or "netpurchase" => descending
                ? rows.OrderByDescending(row =>
                    (row.YtdPurchased ?? 0m) - (row.YtdRefund ?? 0m))
                : rows.OrderBy(row =>
                    (row.YtdPurchased ?? 0m) - (row.YtdRefund ?? 0m)),
            "purchaseamount" => descending
                ? rows.OrderByDescending(row => row.YtdPurchased ?? 0m)
                : rows.OrderBy(row => row.YtdPurchased ?? 0m),
            "refundamount" => descending
                ? rows.OrderByDescending(row => row.YtdRefund ?? 0m)
                : rows.OrderBy(row => row.YtdRefund ?? 0m),
            "markdownsave" => descending
                ? rows.OrderByDescending(row => row.YtdMarkdown ?? 0m)
                : rows.OrderBy(row => row.YtdMarkdown ?? 0m),
            "couponsave" => descending
                ? rows.OrderByDescending(row => row.YtdCoupon ?? 0m)
                : rows.OrderBy(row => row.YtdCoupon ?? 0m),
            "disc" or "vipdiscountpct" => descending
                ? rows.OrderByDescending(row => row.VipMarkDownPct)
                : rows.OrderBy(row => row.VipMarkDownPct),
            "address" => descending
                ? rows.OrderByDescending(row => row.HomeAddress)
                : rows.OrderBy(row => row.HomeAddress),
            "home" or "homephone" => descending
                ? rows.OrderByDescending(row => row.HomePhone)
                : rows.OrderBy(row => row.HomePhone),
            "office" or "officephone" => descending
                ? rows.OrderByDescending(row => row.BizPhone)
                : rows.OrderBy(row => row.BizPhone),
            "id" or "customerid" => descending
                ? rows.OrderByDescending(row => row.Id)
                : rows.OrderBy(row => row.Id),
            "vipcard" => descending
                ? rows.OrderByDescending(row => row.VipCode)
                : rows.OrderBy(row => row.VipCode),
            _ => descending
                ? rows.OrderByDescending(row => row.LastName).ThenByDescending(row => row.FirstName)
                : rows.OrderBy(row => row.LastName).ThenBy(row => row.FirstName),
        };
        return ordered.ThenBy(row => row.Id);
    }

    private static List<CustomerReportRow> OrderRows(
        List<CustomerReportRow> rows, string? sortBy, bool descending)
    {
        var key = (sortBy ?? "insurancedate").ToLowerInvariant();
        Func<CustomerReportRow, object?> selector = key switch
        {
            "birthday" => row => row.Birthday,
            "joindate" => row => row.JointDate,
            "lastpurchase" => row => row.LastPurchaseDate,
            "country" => row => row.HomeCountry,
            "ytdpurchase" or "netpurchase" => row => (row.YtdPurchased ?? 0m) - (row.YtdRefund ?? 0m),
            "purchaseamount" => row => row.YtdPurchased ?? 0m,
            "refundamount" => row => row.YtdRefund ?? 0m,
            "markdownsave" => row => row.YtdMarkdown ?? 0m,
            "couponsave" => row => row.YtdCoupon ?? 0m,
            "disc" or "vipdiscountpct" => row => row.VipMarkDownPct,
            "address" => row => row.HomeAddress,
            "home" or "homephone" => row => row.HomePhone,
            "office" or "officephone" => row => row.BizPhone,
            "id" or "customerid" => row => row.Id,
            "vipcard" => row => row.VipCode,
            "name" => row => row.LastName,
            _ => row => row.InsMaturityDate,
        };

        var ordered = descending
            ? rows.OrderByDescending(selector, ObjectComparer.Instance)
            : rows.OrderBy(selector, ObjectComparer.Instance);
        return ordered
            .ThenBy(row => row.LastName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.FirstName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Id)
            .ToList();
    }

    private static string DefaultSort(CustomerReportKind kind) => kind switch
    {
        CustomerReportKind.BirthdayReminder => "birthday",
        CustomerReportKind.InsuranceReminder => "insurancedate",
        _ => "name",
    };

    private static CustomerReportRowDto Map(CustomerReportRow row)
    {
        var purchased = row.YtdPurchased ?? 0m;
        var refund = row.YtdRefund ?? 0m;
        return new CustomerReportRowDto(
            row.Id,
            VipCard(row.VipCode),
            purchased - refund,
            purchased,
            refund,
            row.YtdMarkdown ?? 0m,
            row.YtdCoupon ?? 0m,
            CustomerName(row.Salutation, row.FirstName, row.LastName),
            FormatDate(row.Birthday),
            CountryName(row.HomeCountry, row.HomeCountryName),
            Address(row),
            Phone(row.HomePhone, row.HomeCountryPhoneCode, row.HomeCityPhoneCode),
            Phone(row.BizPhone, row.BizCountryPhoneCode, row.BizCityPhoneCode),
            FormatDate(row.JointDate),
            FormatDate(row.LastPurchaseDate),
            FormatDate(row.InsMaturityDate),
            row.VipMarkDownPct,
            PrescriptionReminder(row));
    }

    private static string? CustomerName(string? salutation, string? firstName, string? lastName)
    {
        var name = string.Empty;
        if (!string.IsNullOrWhiteSpace(salutation)) name += salutation.Trim() + " ";
        if (string.IsNullOrWhiteSpace(firstName))
        {
            name += lastName?.Trim();
        }
        else if (string.IsNullOrWhiteSpace(lastName))
        {
            name += firstName.Trim();
        }
        else
        {
            name += firstName.Trim() + " " + lastName.Trim();
        }

        return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }

    private static string? VipCard(string? vipCode) => vipCode is null
        ? "N/A"
        : vipCode.StartsWith("388", StringComparison.Ordinal)
            ? "*** " + vipCode
            : "*   " + vipCode;

    private static string? Address(CustomerReportRow row)
    {
        var parts = new List<string>();
        Add(parts, row.HomeAddress);
        Add(parts, CleanPlace(row.HomeCityName));
        Add(parts, CleanPlace(row.HomeProvinceName));
        Add(parts, row.HomePostalCode);
        var country = CountryName(row.HomeCountry, row.HomeCountryName);
        if (country is not null && country != row.HomeCountry)
        {
            Add(parts, country);
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);

        static void Add(List<string> values, string? value)
        {
            var trimmed = value?.Trim().TrimEnd(';', ',');
            if (!string.IsNullOrWhiteSpace(trimmed)
                && !string.Equals(trimmed, "<N/A>", StringComparison.OrdinalIgnoreCase))
            {
                values.Add(trimmed);
            }
        }
    }

    private static string? CleanPlace(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Contains('/') ? null : value;

    private static string? CountryName(string? code, string? name) =>
        string.IsNullOrWhiteSpace(name) || name == "<N/A>" ? code : name;

    private static string? Phone(string? phone, string? countryCode, string? cityCode)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var value = phone.Trim();

        // Mirrors the legacy BuildHomePhone/BuildBizPhone formulas.
        var prefix = string.Empty;
        if (!string.IsNullOrWhiteSpace(countryCode)) prefix += countryCode.Trim() + "-";
        if (!string.IsNullOrWhiteSpace(cityCode) && char.IsDigit(cityCode.Trim()[0]))
        {
            prefix += cityCode.Trim() + "-";
        }

        return prefix + value;
    }

    private static DateTimeOffset UtcMidnight(DateTime value) =>
        new(DateTime.SpecifyKind(value.Date, DateTimeKind.Utc));

    private static string? FormatDate(DateTimeOffset? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? PrescriptionReminder(CustomerReportRow row)
    {
        var missing = new List<string>();
        if (row.PrescriptionLensFlag == true && !row.HasLensPrescription)
        {
            missing.Add("Lens");
        }

        if (row.PrescriptionContactFlag == true && !row.HasContactPrescription)
        {
            missing.Add("Contact Lens");
        }

        if (missing.Count == 0) return null;
        return "Missing Prescription for " + string.Join(" and ", missing);
    }

    private sealed class ObjectComparer : IComparer<object?>
    {
        public static readonly ObjectComparer Instance = new();

        public int Compare(object? x, object? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            if (x is string left && y is string right)
            {
                return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
            }

            return x is IComparable comparable
                ? comparable.CompareTo(y)
                : string.Compare(x.ToString(), y.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class CustomerReportRow
    {
        public int Id { get; set; }

        public string? VipCode { get; set; }

        public string? Salutation { get; set; }

        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        public DateTimeOffset? Birthday { get; set; }

        public string? HomeAddress { get; set; }

        public string? HomeCountry { get; set; }

        public string? HomeCountryName { get; set; }

        public string? HomeCountryPhoneCode { get; set; }

        public string? HomeProvinceName { get; set; }

        public string? HomePostalCode { get; set; }

        public string? HomeCityName { get; set; }

        public string? HomeCityPhoneCode { get; set; }

        public string? HomePhone { get; set; }

        public string? BizCityPhoneCode { get; set; }

        public string? BizCountryPhoneCode { get; set; }

        public string? BizPhone { get; set; }

        public double VipMarkDownPct { get; set; }

        public DateTimeOffset? JointDate { get; set; }

        public DateTimeOffset? LastPurchaseDate { get; set; }

        public decimal? YtdPurchased { get; set; }

        public decimal? YtdRefund { get; set; }

        public decimal? YtdMarkdown { get; set; }

        public decimal? YtdCoupon { get; set; }

        public DateTimeOffset? InsMaturityDate { get; set; }

        public bool? PrescriptionLensFlag { get; set; }

        public bool? PrescriptionContactFlag { get; set; }

        public bool HasLensPrescription { get; set; }

        public bool HasContactPrescription { get; set; }
    }
}
