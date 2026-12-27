using System.Globalization;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Identity.Staff;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Identity;

/// <summary>Reads and updates the migrated public.staff directory.</summary>
public sealed class EfLegacyStaffDirectory(XOptiDbContext context) : ILegacyStaffDirectory
{
    public async Task<IReadOnlyList<LegacyStaffDto>> PageAsync(
        string? search,
        string? afterCode,
        int limit,
        CancellationToken cancellationToken)
    {
        var term = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";

        var query =
            from staff in context.LegacyStaff.AsNoTracking()
            join title in context.JobTitles.AsNoTracking()
                on staff.JobTitle equals title.JobTitleCode into titles
            from title in titles.DefaultIfEmpty()
            where afterCode == null || staff.StaffCode.CompareTo(afterCode) > 0
            where term == null
                || EF.Functions.ILike(staff.StaffCode, term)
                || EF.Functions.ILike(staff.FirstName ?? string.Empty, term)
                || EF.Functions.ILike(staff.LastName ?? string.Empty, term)
                || EF.Functions.ILike(staff.JobTitle ?? string.Empty, term)
                || EF.Functions.ILike(title == null ? string.Empty : title.JobTitleName, term)
            orderby staff.StaffCode
            select new LegacyStaffDto(
                staff.StaffCode,
                staff.FirstName,
                staff.LastName,
                staff.JobTitle,
                title == null ? null : title.JobTitleName);

        return await query.Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<LegacyStaffDetailsDto?> GetDetailsAsync(
        string code, CancellationToken cancellationToken)
    {
        var sql = SelectSql + " WHERE s.staff_code = {0}";
        var rows = await context.Database
            .SqlQueryRaw<LegacyStaffRow>(sql, code)
            .ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : Map(rows[0]);
    }

    public async Task<StaffFormOptionsDto> GetOptionsAsync(CancellationToken cancellationToken)
    {
        Task<List<StaffOption>> Options(string sql) => context.Database
            .SqlQueryRaw<StaffOptionRow>(sql)
            .Select(row => new StaffOption(row.Code, row.Name))
            .ToListAsync(cancellationToken);
        Task<List<StaffOption>> LocationOptions(string sql) => context.Database
            .SqlQueryRaw<StaffOptionRow>(sql)
            .Select(row => new StaffOption(row.Code, row.Name, row.Parent, row.PhoneCode))
            .ToListAsync(cancellationToken);

        var jobTitles = await Options("SELECT job_title_code AS code, job_title AS name FROM public.job_title ORDER BY job_title");
        var jobNatures = await Options("SELECT code, name FROM public.job_nature ORDER BY name");
        var sexes = await Options("SELECT code, sex AS name FROM public.sex ORDER BY sex");
        var maritalStatuses = await Options("SELECT code, marital_status AS name FROM public.marital_status ORDER BY marital_status");
        var payPers = await Options("SELECT code, name FROM public.pay_per ORDER BY name");
        var payPeriods = await Options("SELECT code, name FROM public.pay_period ORDER BY name");
        var cities = await LocationOptions("""
            SELECT code::text AS code, city_name AS name,
                   province_code || '/' || country_code AS parent,
                   city_phone_code AS phone_code
            FROM public.city ORDER BY city_name
            """);
        var provinces = await Options("SELECT province_code AS code, province_name AS name FROM public.province ORDER BY province_name");
        var countries = await LocationOptions("""
            SELECT country_code AS code, country_name AS name,
                   NULL::text AS parent,
                   country_phone_code AS phone_code
            FROM public.country ORDER BY country_name
            """);

        return new StaffFormOptionsDto(jobTitles, jobNatures, sexes, maritalStatuses,
            payPers, payPeriods, cities, provinces, countries);
    }

    public async Task<bool> CreateAsync(
        LegacyStaffUpdate update, CancellationToken cancellationToken)
    {
        if (await context.LegacyStaff.AnyAsync(row => row.StaffCode == update.Code, cancellationToken))
            return false;

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.staff (
                staff_code, staff_full_name, staff_first_name, staff_initial, staff_last_name,
                job_title, job_nature, security_level, password, date_hired, date_leaved,
                salary_basic, salary_per, salary_pay_period, commission_rate, commission_bonus,
                commission_general, sin, sex, marital_status, birthday, home_address, home_city,
                home_province, home_postal_code, home_country, home_phone, home_fax)
            VALUES (
                {update.Code}, {update.FullName}, {update.FirstName}, {update.Initial}, {update.LastName},
                {update.JobTitle}, {update.JobNature}, {update.SecurityLevel}, {update.Password},
                CAST(COALESCE({update.DateHired}, '1900-01-01') AS timestamp without time zone),
                CAST({update.DateLeaved} AS timestamp without time zone),
                {update.SalaryBasic}, {update.SalaryPer}, {update.SalaryPayPeriod},
                {update.CommissionRate}, {update.CommissionBonus}, {update.CommissionGeneral},
                COALESCE({update.Sin}, ''), {update.Sex}, {update.MaritalStatus},
                CAST({update.Birthday} AS timestamp without time zone),
                {update.HomeAddress}, {update.HomeCity}, {update.HomeProvince},
                {update.HomePostalCode}, {update.HomeCountry}, {update.HomePhone}, {update.HomeFax})
            """, cancellationToken);
        return true;
    }

    public async Task<LegacyStaffDetailsDto?> UpdateAsync(
        LegacyStaffUpdate update, CancellationToken cancellationToken)
    {
        var affected = await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE public.staff SET
                staff_full_name = {update.FullName},
                staff_first_name = {update.FirstName},
                staff_initial = {update.Initial},
                staff_last_name = {update.LastName},
                job_title = {update.JobTitle},
                job_nature = {update.JobNature},
                security_level = {update.SecurityLevel},
                password = {update.Password},
                date_hired = CAST({update.DateHired} AS timestamp without time zone),
                date_leaved = CAST({update.DateLeaved} AS timestamp without time zone),
                salary_basic = {update.SalaryBasic},
                salary_per = {update.SalaryPer},
                salary_pay_period = {update.SalaryPayPeriod},
                commission_rate = {update.CommissionRate},
                commission_bonus = {update.CommissionBonus},
                commission_general = {update.CommissionGeneral},
                sin = {update.Sin},
                sex = {update.Sex},
                marital_status = {update.MaritalStatus},
                birthday = CAST({update.Birthday} AS timestamp without time zone),
                home_address = {update.HomeAddress},
                home_city = {update.HomeCity},
                home_province = {update.HomeProvince},
                home_postal_code = {update.HomePostalCode},
                home_country = {update.HomeCountry},
                home_phone = {update.HomePhone},
                home_fax = {update.HomeFax}
            WHERE staff_code = {update.Code}
            """, cancellationToken);
        return affected == 0 ? null : await GetDetailsAsync(update.Code, cancellationToken);
    }

    private const string SelectSql = """
        SELECT s.staff_code AS "staff_code",
               s.staff_full_name AS "staff_full_name",
               s.staff_first_name AS "staff_first_name",
               s.staff_initial AS "staff_initial",
               s.staff_last_name AS "staff_last_name",
               s.job_title AS "job_title",
               jt.job_title AS "job_title_name",
               s.job_nature AS "job_nature",
               jn.name AS "job_nature_name",
               s.security_level AS "security_level",
               s.password AS "password",
               s.date_hired AS "date_hired",
               s.date_leaved AS "date_leaved",
               s.salary_basic AS "salary_basic",
               s.salary_per AS "salary_per",
               sp.name AS "salary_per_name",
               s.salary_pay_period AS "salary_pay_period",
               pp.name AS "salary_pay_period_name",
               s.commission_rate AS "commission_rate",
               s.commission_bonus AS "commission_bonus",
               s.commission_general AS "commission_general",
               s.sin AS "sin",
               s.sex AS "sex",
               sx.sex AS "sex_name",
               s.marital_status AS "marital_status",
               ms.marital_status AS "marital_status_name",
               s.birthday AS "birthday",
               s.home_address AS "home_address",
               s.home_city AS "home_city",
               c.city_name AS "home_city_name",
               c.city_phone_code AS "home_city_phone_code",
               s.home_province AS "home_province",
               p.province_name AS "home_province_name",
               s.home_postal_code AS "home_postal_code",
               s.home_country AS "home_country",
               co.country_name AS "home_country_name",
               co.country_phone_code AS "home_country_phone_code",
               s.home_phone AS "home_phone",
               s.home_fax AS "home_fax"
        FROM public.staff AS s
        LEFT JOIN public.job_title AS jt ON jt.job_title_code = s.job_title
        LEFT JOIN public.job_nature AS jn ON jn.code = s.job_nature
        LEFT JOIN public.pay_per AS sp ON sp.code = s.salary_per
        LEFT JOIN public.pay_period AS pp ON pp.code = s.salary_pay_period
        LEFT JOIN public.sex AS sx ON sx.code = s.sex
        LEFT JOIN public.marital_status AS ms ON ms.code = s.marital_status
        LEFT JOIN public.city AS c ON c.code = s.home_city
        LEFT JOIN public.province AS p ON p.province_code = s.home_province
        LEFT JOIN public.country AS co ON co.country_code = s.home_country
        """;

    private static LegacyStaffDetailsDto Map(LegacyStaffRow row) => new(
        row.StaffCode,
        row.StaffFullName,
        row.StaffFirstName,
        row.StaffInitial,
        row.StaffLastName,
        row.JobTitle,
        row.JobTitleName,
        row.JobNature,
        row.JobNatureName,
        row.SecurityLevel,
        row.Password,
        Format(row.DateHired),
        Format(row.DateLeaved),
        row.SalaryBasic,
        row.SalaryPer,
        row.SalaryPerName,
        row.SalaryPayPeriod,
        row.SalaryPayPeriodName,
        row.CommissionRate,
        row.CommissionBonus,
        row.CommissionGeneral,
        row.Sin,
        row.Sex,
        row.SexName,
        row.MaritalStatus,
        row.MaritalStatusName,
        Format(row.Birthday),
        row.HomeAddress,
        row.HomeCity,
        row.HomeCityName,
        row.HomeProvince,
        row.HomeProvinceName,
        row.HomePostalCode,
        row.HomeCountry,
        row.HomeCountryName,
        row.HomeCountryPhoneCode,
        row.HomeCityPhoneCode,
        row.HomePhone,
        row.HomeFax);

    private static string? Format(DateTime? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed class StaffOptionRow
    {
        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string? Parent { get; set; }

        public string? PhoneCode { get; set; }
    }

    private sealed class LegacyStaffRow
    {
        public string StaffCode { get; set; } = string.Empty;

        public string? StaffFullName { get; set; }

        public string? StaffFirstName { get; set; }

        public string? StaffInitial { get; set; }

        public string? StaffLastName { get; set; }

        public string? JobTitle { get; set; }

        public string? JobTitleName { get; set; }

        public string? JobNature { get; set; }

        public string? JobNatureName { get; set; }

        public int SecurityLevel { get; set; }

        public string? Password { get; set; }

        public DateTime? DateHired { get; set; }

        public DateTime? DateLeaved { get; set; }

        public decimal SalaryBasic { get; set; }

        public string? SalaryPer { get; set; }

        public string? SalaryPerName { get; set; }

        public string? SalaryPayPeriod { get; set; }

        public string? SalaryPayPeriodName { get; set; }

        public int CommissionRate { get; set; }

        public int CommissionBonus { get; set; }

        public int CommissionGeneral { get; set; }

        public string? Sin { get; set; }

        public string? Sex { get; set; }

        public string? SexName { get; set; }

        public string? MaritalStatus { get; set; }

        public string? MaritalStatusName { get; set; }

        public DateTime? Birthday { get; set; }

        public string? HomeAddress { get; set; }

        public int HomeCity { get; set; }

        public string? HomeCityName { get; set; }

        public string? HomeCityPhoneCode { get; set; }

        public string? HomeProvince { get; set; }

        public string? HomeProvinceName { get; set; }

        public string? HomePostalCode { get; set; }

        public string? HomeCountry { get; set; }

        public string? HomeCountryName { get; set; }

        public string? HomeCountryPhoneCode { get; set; }

        public string? HomePhone { get; set; }

        public string? HomeFax { get; set; }
    }
}
