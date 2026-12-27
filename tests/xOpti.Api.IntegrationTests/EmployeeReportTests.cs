using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class EmployeeReportTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> ManagerAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        var outcome = await client.SignInAsync("manager", SeedData.Password);
        Assert.Equal(HttpStatusCode.OK, outcome.Status);
        return client;
    }

    private async Task SeedAsync()
    {
        await using var context = fixture.NewContext();
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO public.country (country_code, country_name, country_phone_code)
            VALUES ('CA', 'CANADA', '1')
            ON CONFLICT (country_code) DO UPDATE SET country_phone_code = '1';
            INSERT INTO public.province (province_code, province_name)
            VALUES ('BC', 'BRITISH COLUMBIA') ON CONFLICT (province_code) DO NOTHING;
            INSERT INTO public.city (code, city_name, city_phone_code, province_code, country_code)
            VALUES (9902, 'REPORT CITY', '604', 'BC', 'CA')
            ON CONFLICT (code) DO UPDATE SET city_phone_code = '604';

            INSERT INTO public.job_title (job_title_code, job_title)
            VALUES ('ETST', 'REPORT TEST TITLE') ON CONFLICT (job_title_code) DO NOTHING;
            INSERT INTO public.job_nature (code, name)
            VALUES ('F', 'Full Time') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.sex (code, sex)
            VALUES ('F', 'Female') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.marital_status (code, marital_status)
            VALUES ('M', 'Married') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.pay_per (code, name)
            VALUES ('A', 'Annual') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.pay_period (code, name)
            VALUES ('M', 'Monthly') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.job_status (code, name)
            VALUES ('T', 'TEST STATUS') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.sex (code, sex)
            VALUES ('T', 'TEST SEX') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.marital_status (code, marital_status)
            VALUES ('T', 'TEST MARITAL') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.pay_per (code, name)
            VALUES ('T', 'ANNUAL') ON CONFLICT (code) DO NOTHING;
            INSERT INTO public.pay_period (code, name)
            VALUES ('T', 'MONTHLY') ON CONFLICT (code) DO NOTHING;

            INSERT INTO public.staff (staff_code, staff_full_name, staff_first_name, staff_last_name,
                staff_initial, job_title, job_status, security_level, date_hired, sin, birthday,
                sex, marital_status, home_address, home_city, home_province, home_postal_code,
                home_country, home_phone, home_fax, salary_basic, salary_per, salary_pay_period,
                bank_account, commission_rate, commission_bonus)
            VALUES ('9901', 'REPORT TESTER', 'REPORT', 'TESTER', 'RT', 'ETST', 'T', 3,
                '2020-01-01', '123456789', '1990-05-06', 'T', 'T', '1 REPORT ST', 9902,
                'BC', 'V6B1A1', 'CA', '5551234', '5559999', 1234.56, 'T', 'T',
                'BANK123', 7, 8)
            ON CONFLICT (staff_code) DO UPDATE SET
                staff_full_name = EXCLUDED.staff_full_name,
                salary_basic = EXCLUDED.salary_basic;
            """;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task EmployeeListing_ReportsAllLegacyFieldsAndSearches()
    {
        await SeedAsync();
        using var manager = await ManagerAsync();

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/reports/employees?search=REPORT%20TESTER&pageSize=50&sortBy=name&sortDirection=asc"));

        var row = Assert.Single(body.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("code").GetString() == "9901"));
        string[] fields =
        [
            "code", "name", "initial", "jobTitle", "status", "sex", "maritalStatus",
            "level", "sin", "birthday", "hired", "leaved", "address", "homePhone",
            "homeFax", "salaryBasic", "bankAccount", "salary", "pay",
            "commissionRate", "commissionBonus",
        ];
        foreach (var field in fields)
        {
            Assert.True(row.TryGetProperty(field, out _), $"Missing field {field}");
        }

        Assert.Equal("REPORT TESTER", row.GetProperty("name").GetString());
        Assert.Equal("REPORT TEST TITLE", row.GetProperty("jobTitle").GetString());
        Assert.Equal("TEST STATUS", row.GetProperty("status").GetString());
        Assert.Equal("TEST SEX", row.GetProperty("sex").GetString());
        Assert.Equal("TEST MARITAL", row.GetProperty("maritalStatus").GetString());
        Assert.Equal("ANNUAL", row.GetProperty("salary").GetString());
        Assert.Equal("MONTHLY", row.GetProperty("pay").GetString());
        Assert.Equal("1-604-5551234", row.GetProperty("homePhone").GetString());
        Assert.Equal("1-604-5559999", row.GetProperty("homeFax").GetString());
        Assert.Equal("1 REPORT ST, REPORT CITY, BRITISH COLUMBIA, V6B1A1",
            row.GetProperty("address").GetString());
        Assert.Equal("1990-05-06", row.GetProperty("birthday").GetString());
        Assert.Equal("2020-01-01", row.GetProperty("hired").GetString());
        Assert.Equal(1234.56m, row.GetProperty("salaryBasic").GetDecimal());
        Assert.Equal(7, row.GetProperty("commissionRate").GetInt32());
        Assert.Equal(8, row.GetProperty("commissionBonus").GetInt32());
    }

    [Fact]
    public async Task EmployeeListing_RequiresMasterDataPermission()
    {
        using var clerk = new TestClient(new XOptiApiFactory(fixture));
        await clerk.FetchCsrfTokenAsync();
        var outcome = await clerk.SignInAsync("clerk", SeedData.Password);
        Assert.Equal(HttpStatusCode.OK, outcome.Status);

        var response = await clerk.GetAsync("/api/v1/admin/reports/employees");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task LegacyStaffDetails_CanBeReadAndUpdated()
    {
        await SeedAsync();
        using var manager = await ManagerAsync();

        var before = await BodyAsync(await manager.GetAsync("/api/v1/admin/staff/legacy/9901"));
        Assert.Equal("9901", before.GetProperty("code").GetString());
        Assert.Equal("2020-01-01", before.GetProperty("dateHired").GetString());
        Assert.Equal("1990-05-06", before.GetProperty("birthday").GetString());

        var payload = new
        {
            fullName = "REPORT TESTER",
            firstName = "REPORT",
            initial = "ZZ",
            lastName = "TESTER",
            jobTitle = "ETST",
            jobNature = "F",
            securityLevel = 4,
            password = "TESTPW",
            dateHired = "2021-02-03",
            dateLeaved = (string?)null,
            salaryBasic = 2345.67m,
            salaryPer = "A",
            salaryPayPeriod = "M",
            commissionRate = 9,
            commissionBonus = 8,
            commissionGeneral = 7,
            sin = "987654321",
            sex = "F",
            maritalStatus = "M",
            birthday = "1988-04-05",
            homeAddress = "2 REPORT ST",
            homeCity = 9902,
            homeProvince = "BC",
            homePostalCode = "V6B1A1",
            homeCountry = "CA",
            homePhone = "5554321",
            homeFax = "5558765",
        };
        var response = await manager.PutAsync("/api/v1/admin/staff/legacy/9901", payload);
        if (response.StatusCode != System.Net.HttpStatusCode.OK)
        {
            Assert.Fail(await response.Content.ReadAsStringAsync());
        }

        var after = await BodyAsync(response);
        Assert.Equal("ZZ", after.GetProperty("initial").GetString());
        Assert.Equal("2021-02-03", after.GetProperty("dateHired").GetString());
        Assert.Equal("1988-04-05", after.GetProperty("birthday").GetString());
        Assert.Equal(2345.67m, after.GetProperty("salaryBasic").GetDecimal());
        Assert.Equal("TESTPW", after.GetProperty("password").GetString());
        Assert.Equal("5554321", after.GetProperty("homePhone").GetString());
        Assert.Equal(9, after.GetProperty("commissionRate").GetInt32());
    }

    [Fact]
    public async Task StaffFormOptions_AreAvailable()
    {
        using var manager = await ManagerAsync();
        var options = await BodyAsync(await manager.GetAsync("/api/v1/admin/staff/options"));
        Assert.NotEmpty(options.GetProperty("jobTitles").EnumerateArray());
        Assert.NotEmpty(options.GetProperty("sexes").EnumerateArray());
        Assert.NotEmpty(options.GetProperty("countries").EnumerateArray());
        var cities = options.GetProperty("cities").EnumerateArray().ToList();
        Assert.NotEmpty(cities);
        Assert.Contains(cities, city =>
            city.GetProperty("parent").GetString()?.Contains('/') == true);
    }

    [Fact]
    public async Task CreateLegacyStaff_InsertsRecord_AndRejectsDuplicate()
    {
        await SeedAsync();
        using var manager = await ManagerAsync();
        var code = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
        var payload = new
        {
            code,
            fullName = "New Legacy Staff",
            firstName = "New",
            lastName = "Staff",
            jobTitle = "ETST",
            jobNature = "F",
            securityLevel = 3,
            dateHired = "2026-01-15",
            salaryBasic = 100m,
            homeCity = 9902,
            homeProvince = "BC",
            homeCountry = "CA",
            reason = "create legacy staff",
        };

        var create = await manager.PostAsync("/api/v1/admin/staff/legacy", payload);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var detail = await BodyAsync(await manager.GetAsync($"/api/v1/admin/staff/legacy/{code}"));
        Assert.Equal("New Legacy Staff", detail.GetProperty("fullName").GetString());
        Assert.Equal("2026-01-15", detail.GetProperty("dateHired").GetDateTimeOffset().ToString("yyyy-MM-dd"));
        Assert.Equal(9902, detail.GetProperty("homeCity").GetInt32());

        var duplicate = await manager.PostAsync("/api/v1/admin/staff/legacy", payload);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }

    [Fact]
    public async Task EmployeeListing_ExportsWorkbookWithLegacyColumns()
    {
        await SeedAsync();
        using var manager = await ManagerAsync();

        var response = await manager.GetAsync(
            "/api/v1/admin/reports/employees/export?search=REPORT%20TESTER&sortBy=name&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using (var reader = new StreamReader(sharedStrings!.Open()))
        {
            var strings = await reader.ReadToEndAsync();
            Assert.Contains("Commission Bonus", strings);
            Assert.Contains("Salary Basic", strings);
            Assert.Contains("REPORT TESTER", strings);
        }

        var styles = archive.GetEntry("xl/styles.xml");
        Assert.NotNull(styles);
        using (var reader = new StreamReader(styles!.Open()))
        {
            Assert.Contains("&quot;$&quot;#,##0.00", await reader.ReadToEndAsync());
        }
    }
}
