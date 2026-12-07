using System.Globalization;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>Builds the legacy Employee Listing from the migrated staff tables.</summary>
public sealed class EfEmployeeReportStore(XOptiDbContext context) : IEmployeeReportStore
{
    private const string FromClause = """
        FROM public.staff AS s
        LEFT JOIN public.job_title AS jt ON jt.job_title_code = s.job_title
        LEFT JOIN public.job_status AS js ON js.code = s.job_status
        LEFT JOIN public.sex AS sx ON sx.code = s.sex
        LEFT JOIN public.marital_status AS ms ON ms.code = s.marital_status
        LEFT JOIN public.pay_per AS sp ON sp.code = s.salary_per
        LEFT JOIN public.pay_period AS pp ON pp.code = s.salary_pay_period
        LEFT JOIN public.city AS c ON c.code = s.home_city
        LEFT JOIN public.province AS p ON p.province_code = s.home_province
        LEFT JOIN public.country AS co ON co.country_code = s.home_country
        """;

    public async Task<EmployeeReportPageDto> PageAsync(
        string? search,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken)
    {
        var pattern = string.IsNullOrWhiteSpace(search)
            ? string.Empty
            : $"%{search.Trim()}%";
        var where = """
            WHERE {0} = ''
               OR s.staff_code ILIKE {0}
               OR s.staff_full_name ILIKE {0}
               OR s.staff_first_name ILIKE {0}
               OR s.staff_last_name ILIKE {0}
               OR COALESCE(jt.job_title, s.job_title) ILIKE {0}
               OR js.name ILIKE {0}
               OR sx.sex ILIKE {0}
               OR ms.marital_status ILIKE {0}
               OR s.sin ILIKE {0}
               OR s.home_address ILIKE {0}
               OR s.home_phone ILIKE {0}
               OR s.home_fax ILIKE {0}
               OR s.bank_account ILIKE {0}
            """;

        var countSql = $"SELECT COUNT(*) AS \"Value\" {FromClause} {where}";
        var total = await context.Database
            .SqlQueryRaw<int>(countSql, pattern)
            .SingleAsync(cancellationToken);

        var direction = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "DESC"
            : "ASC";
        var orderColumn = SortColumn(sortBy);
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + where + "\n"
            + $"ORDER BY {orderColumn} {direction}, s.staff_code ASC\nLIMIT {{1}} OFFSET {{2}}";
        var rows = await context.Database
            .SqlQueryRaw<EmployeeRow>(rowsSql, pattern, pageSize, (page - 1) * pageSize)
            .ToListAsync(cancellationToken);

        return new EmployeeReportPageDto(rows.Select(Map).ToList(), total);
    }

    private const string SelectClause = """
        SELECT s.staff_code AS "staff_code",
               CASE WHEN s.staff_full_name IS NOT NULL AND trim(s.staff_full_name) <> ''
                    THEN trim(s.staff_full_name)
                    WHEN s.staff_first_name IS NOT NULL AND s.staff_last_name IS NOT NULL
                    THEN trim(s.staff_first_name) || '  ' || trim(s.staff_last_name)
                    WHEN s.staff_first_name IS NOT NULL THEN trim(s.staff_first_name)
                    WHEN s.staff_last_name IS NOT NULL THEN trim(s.staff_last_name)
                    ELSE '' END AS "name",
               s.staff_first_name AS "first_name",
               s.staff_last_name AS "last_name",
               s.staff_initial AS "initial",
               COALESCE(jt.job_title, s.job_title) AS "job_title",
               js.name AS "status",
               sx.sex AS "sex",
               ms.marital_status AS "marital_status",
               s.security_level AS "level",
               s.sin AS "sin",
               s.birthday AS "birthday",
               s.date_hired AS "hired",
               s.date_leaved AS "leaved",
               s.home_address AS "home_address",
               s.home_postal_code AS "home_postal_code",
               c.city_name AS "city_name",
               c.city_phone_code AS "city_phone_code",
               p.province_name AS "province_name",
               co.country_phone_code AS "country_phone_code",
               s.home_phone AS "home_phone",
               s.home_fax AS "home_fax",
               s.salary_basic AS "salary_basic",
               s.bank_account AS "bank_account",
               sp.name AS "salary",
               pp.name AS "pay",
               s.commission_rate AS "commission_rate",
               s.commission_bonus AS "commission_bonus"
        """;

    private static string SortColumn(string? sortBy) => (sortBy ?? "name").ToLowerInvariant() switch
    {
        "code" => "s.staff_code",
        "jobtitle" => "COALESCE(jt.job_title, s.job_title)",
        "hired" => "s.date_hired",
        "initial" => "s.staff_initial",
        "status" => "js.name",
        "sex" => "sx.sex",
        "maritalstatus" => "ms.marital_status",
        "level" => "s.security_level",
        "birthday" => "s.birthday",
        "sin" => "s.sin",
        "salary" => "sp.name",
        "address" => "s.home_address",
        "pay" => "pp.name",
        "homephone" => "s.home_phone",
        "homefax" => "s.home_fax",
        "salarybasic" => "s.salary_basic",
        "bankaccount" => "s.bank_account",
        "commissionrate" => "s.commission_rate",
        "commissionbonus" => "s.commission_bonus",
        "leaved" => "s.date_leaved",
        _ => "s.staff_full_name",
    };

    private static EmployeeReportRowDto Map(EmployeeRow row) => new(
        row.StaffCode,
        row.Name,
        row.FirstName,
        row.LastName,
        row.Initial,
        row.JobTitle,
        row.Status,
        row.Sex,
        row.MaritalStatus,
        row.Level,
        row.Sin,
        FormatDate(row.Birthday),
        FormatDate(row.Hired),
        FormatDate(row.Leaved),
        Address(row),
        Phone(row.HomePhone, row.CountryPhoneCode, row.CityPhoneCode),
        Phone(row.HomeFax, row.CountryPhoneCode, row.CityPhoneCode),
        row.SalaryBasic,
        row.BankAccount,
        row.Salary,
        row.Pay,
        row.CommissionRate,
        row.CommissionBonus);

    private static string? FormatDate(DateTime? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Phone(string? phone, string? countryCode, string? cityCode)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var value = phone.Trim();
        var prefix = string.Empty;
        if (!string.IsNullOrWhiteSpace(countryCode)) prefix += countryCode.Trim() + "-";
        if (!string.IsNullOrWhiteSpace(cityCode) && char.IsDigit(cityCode.Trim()[0]))
        {
            prefix += cityCode.Trim() + "-";
        }

        return prefix + value;
    }

    private static string? Address(EmployeeRow row)
    {
        var parts = new List<string>();
        Add(parts, row.HomeAddress);
        Add(parts, row.CityName);
        Add(parts, row.ProvinceName);
        Add(parts, row.HomePostalCode);
        return parts.Count == 0 ? null : string.Join(", ", parts);

        static void Add(List<string> values, string? value)
        {
            var trimmed = value?.Trim().TrimEnd(';', ',');
            if (!string.IsNullOrWhiteSpace(trimmed)
                && !string.Equals(trimmed, "<N/A>", StringComparison.OrdinalIgnoreCase)
                && !trimmed.Contains('/'))
            {
                values.Add(trimmed);
            }
        }
    }

    private sealed class EmployeeRow
    {
        public string StaffCode { get; set; } = string.Empty;

        public string? Name { get; set; }

        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        public string? Initial { get; set; }

        public string? JobTitle { get; set; }

        public string? Status { get; set; }

        public string? Sex { get; set; }

        public string? MaritalStatus { get; set; }

        public int Level { get; set; }

        public string? Sin { get; set; }

        public DateTime? Birthday { get; set; }

        public DateTime? Hired { get; set; }

        public DateTime? Leaved { get; set; }

        public string? HomeAddress { get; set; }

        public string? HomePostalCode { get; set; }

        public string? CityName { get; set; }

        public string? CityPhoneCode { get; set; }

        public string? ProvinceName { get; set; }

        public string? CountryPhoneCode { get; set; }

        public string? HomePhone { get; set; }

        public string? HomeFax { get; set; }

        public decimal SalaryBasic { get; set; }

        public string? BankAccount { get; set; }

        public string? Salary { get; set; }

        public string? Pay { get; set; }

        public int CommissionRate { get; set; }

        public int CommissionBonus { get; set; }
    }
}
