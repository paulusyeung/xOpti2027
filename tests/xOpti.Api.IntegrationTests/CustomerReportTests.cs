using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class CustomerReportTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> SignInAsync(string user)
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        var outcome = await client.SignInAsync(user, SeedData.Password);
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
            VALUES ('CA', 'CANADA', '1') ON CONFLICT (country_code) DO NOTHING;
            INSERT INTO public.province (province_name, province_code)
            VALUES ('BRITISH COLUMBIA', 'BC') ON CONFLICT (province_code) DO NOTHING;
            INSERT INTO public.city (code, city_phone_code, city_name, province_code, country_code)
            VALUES (9901, '604', 'REPORTVILLE', 'BC', 'CA') ON CONFLICT (code) DO NOTHING;

            INSERT INTO public.customer (id, vip_code, salutation, first_name, last_name,
                full_name, birthday, home_address, home_city, home_province, home_postal_code,
                home_country, home_phone, biz_phone, biz_city, biz_province, biz_country,
                vip_mark_down_pct)
            VALUES
                (900001, '880000001', 'MR', 'AARON', 'REPORTTEST', 'AARON REPORTTEST',
                    date_trunc('month', now()) + interval '5 days', '1 REPORT ST', 9901,
                    'BC', 'V6B1A1', 'CA', '5551234', '5559999', 9901, 'BC', 'CA', 5),
                (900002, NULL, NULL, 'ZERO', 'REPORTTEST', 'ZERO REPORTTEST',
                    date_trunc('month', now()) + interval '6 days', '2 REPORT ST', 9901,
                    'BC', 'V6B1A1', 'CA', NULL, NULL, 0, NULL, NULL, 0),
                (900003, '880000003', NULL, 'VIP', 'REPORTTEST', 'VIP REPORTTEST',
                    NULL, '3 REPORT ST', 9901, 'BC', 'V6B1A1', 'CA', NULL, NULL,
                    0, NULL, NULL, 0),
                (900004, NULL, NULL, 'INSURED', 'REPORTTEST', 'INSURED REPORTTEST',
                    NULL, '4 REPORT ST', 9901, 'BC', 'V6B1A1', 'CA', NULL, NULL,
                    0, NULL, NULL, 0)
            ON CONFLICT (id) DO UPDATE SET
                vip_code = EXCLUDED.vip_code,
                first_name = EXCLUDED.first_name,
                last_name = EXCLUDED.last_name,
                full_name = EXCLUDED.full_name,
                birthday = EXCLUDED.birthday,
                home_address = EXCLUDED.home_address,
                home_city = EXCLUDED.home_city,
                home_province = EXCLUDED.home_province,
                home_country = EXCLUDED.home_country,
                home_phone = EXCLUDED.home_phone,
                biz_phone = EXCLUDED.biz_phone,
                vip_mark_down_pct = EXCLUDED.vip_mark_down_pct;

            INSERT INTO public.customer_accounts (customer_id, joint_date,
                ttl_amt_purchased, ttl_amt_refund, ttl_amt_mrkdwn_applied, ttl_amt_cpn_used,
                ytd_amt_purchased, ytd_amt_refund, ytd_amt_mrkdwn_applied, ytd_amt_cpn_used,
                last_purchase_date)
            VALUES
                (900001, now() - interval '2 years', 500, 0, 0, 0, 100, 10, 5, 2, now()),
                (900002, now() - interval '2 years', 0, 0, 0, 0, 0, 0, 0, 0, NULL),
                (900003, now() - interval '2 years', 50, 0, 0, 0, 0, 0, 0, 0,
                    now() - interval '1 year'),
                (900004, now() - interval '2 years', 50, 0, 0, 0, 60, 0, 0, 0,
                    date_trunc('month', now()) + interval '1 day')
            ON CONFLICT (customer_id) DO UPDATE SET
                ytd_amt_purchased = EXCLUDED.ytd_amt_purchased,
                ytd_amt_refund = EXCLUDED.ytd_amt_refund,
                ytd_amt_mrkdwn_applied = EXCLUDED.ytd_amt_mrkdwn_applied,
                ytd_amt_cpn_used = EXCLUDED.ytd_amt_cpn_used,
                last_purchase_date = EXCLUDED.last_purchase_date;

            INSERT INTO public.customer_medical (customer_id, ins_maturity_date,
                prescription_lens_flag, prescription_contact_flag)
            VALUES
                (900001, now() - interval '1 month', true, false),
                (900002, NULL, true, true),
                (900003, NULL, false, false),
                (900004, date_trunc('month', now()) + interval '4 days', false, false)
            ON CONFLICT (customer_id) DO UPDATE SET
                ins_maturity_date = EXCLUDED.ins_maturity_date,
                prescription_lens_flag = EXCLUDED.prescription_lens_flag,
                prescription_contact_flag = EXCLUDED.prescription_contact_flag;

            INSERT INTO public.customer_pres_lens (customer_id, issued_on,
                right_sphere, right_cylinder, right_axis,
                left_sphere, left_cylinder, left_axis)
            VALUES (900002, '2026-01-01', -1, 0, 0, -1, 0, 0)
            ON CONFLICT (customer_id) DO UPDATE SET
                right_sphere = EXCLUDED.right_sphere,
                left_sphere = EXCLUDED.left_sphere;

            INSERT INTO public.inventory (department_code, class_code, category_code,
                supplier_code, brand_code, sku, name)
            VALUES
                ('GL', 'LN', '20', '0001', '0001', 'ZGLLENS', 'Report test lens'),
                ('GL', 'CN', '30', '0001', '0001', 'ZGLCONTACT', 'Report test contact lens')
            ON CONFLICT (sku) DO NOTHING;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number,
                date_of_entry, customer_id, status, total_amount, total_sale)
            VALUES
                ('99000001', 'SA', 'SA90000001', '2026-01-01', 900001, '1', 100, 100),
                ('99000002', 'SA', 'SA90000002', '2026-01-01', 900002, '1', 100, 100),
                ('99000003', 'SA', 'SA90000003', '2026-01-01', 900003, '1', 100, 100),
                ('99000004', 'SA', 'SA90000004', '2026-01-01', 900004, '3', 100, 100)
            ON CONFLICT (tx_number) DO UPDATE SET
                customer_id = EXCLUDED.customer_id,
                status = EXCLUDED.status;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number,
                date_of_entry, row_no, sku, qty, unit_amount, amount)
            VALUES
                ('99000001', 'SA', 'SA90000001', '2026-01-01', 1, 'ZGLLENS', 1, 100, 100),
                ('99000002', 'SA', 'SA90000002', '2026-01-01', 1, 'ZGLLENS', 1, 100, 100),
                ('99000003', 'SA', 'SA90000003', '2026-01-01', 1, 'ZGLCONTACT', 1, 100, 100),
                ('99000004', 'SA', 'SA90000004', '2026-01-01', 1, 'ZGLLENS', 1, 100, 100)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty;
            """;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static HashSet<int> Ids(JsonElement body) =>
        body.GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("customerId").GetInt32())
            .ToHashSet();

    [Fact]
    public async Task CustomerReports_ApplyLegacyFiltersAndColumns()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var birthday = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/BirthdayReminder?days=0&includeZeroPurchase=true&pageSize=200&sortBy=name&sortDirection=asc"));
        Assert.Contains(900001, Ids(birthday));
        Assert.Contains(900002, Ids(birthday));

        var birthdayNonZero = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/BirthdayReminder?days=0&includeZeroPurchase=false&pageSize=200&sortBy=name&sortDirection=asc"));
        Assert.Contains(900001, Ids(birthdayNonZero));
        Assert.DoesNotContain(900002, Ids(birthdayNonZero));

        var active = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/CustomerListingActive?days=7&includeZeroPurchase=true&pageSize=200&sortBy=name&sortDirection=asc"));
        Assert.Contains(900001, Ids(active));
        Assert.DoesNotContain(900002, Ids(active));

        var inactive = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/CustomerListingInactive?days=0&includeZeroPurchase=true&pageSize=200&sortBy=name&sortDirection=asc"));
        Assert.Contains(900002, Ids(inactive));
        Assert.DoesNotContain(900001, Ids(inactive));

        var inactiveNonZero = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/CustomerListingInactive?days=0&includeZeroPurchase=false&pageSize=200&sortBy=name&sortDirection=asc"));
        Assert.DoesNotContain(900002, Ids(inactiveNonZero));

        var vip = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/VipListingInactive?days=0&includeZeroPurchase=true&pageSize=200&sortBy=name&sortDirection=asc"));
        Assert.Contains(900003, Ids(vip));
        Assert.DoesNotContain(900001, Ids(vip));
        Assert.DoesNotContain(900002, Ids(vip));

        var insurance = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/InsuranceReminder?days=0&includeZeroPurchase=true&pageSize=200&sortBy=insuranceDate&sortDirection=asc"));
        Assert.Contains(900004, Ids(insurance));
        Assert.DoesNotContain(900001, Ids(insurance));

        var prescription = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/PrescriptionReminder?pageSize=200&sortBy=name&sortDirection=asc"));
        // Outstanding lens/contact orders without a matching prescription.
        Assert.Contains(900001, Ids(prescription));
        Assert.DoesNotContain(900002, Ids(prescription));
        Assert.Contains(900003, Ids(prescription));
        Assert.DoesNotContain(900004, Ids(prescription));

        var general = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/CustomerListingGeneral?country=CA&lastName=REPORTTEST&pageSize=200&sortBy=name&sortDirection=asc"));
        Assert.Equal(4, general.GetProperty("totalCount").GetInt32());
        var first = general.GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("customerId").GetInt32() == 900001);
        Assert.Equal("MR AARON REPORTTEST", first.GetProperty("name").GetString());
        Assert.Equal("*   880000001", first.GetProperty("vipCard").GetString());
        Assert.Equal("1 REPORT ST, REPORTVILLE, BRITISH COLUMBIA, V6B1A1, CANADA",
            first.GetProperty("address").GetString());
        Assert.Equal("1-604-5551234", first.GetProperty("homePhone").GetString());
        Assert.Equal("1-604-5559999", first.GetProperty("officePhone").GetString());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$",
            first.GetProperty("joinDate").GetString()!);
        Assert.Equal(90m, first.GetProperty("netPurchase").GetDecimal());
        Assert.Equal("Missing Prescription for Lens",
            first.GetProperty("prescriptionReminder").GetString());
    }

    [Fact]
    public async Task CustomerReportOptions_ListCountriesAndLastNames()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var options = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/customer-reports/options"));
        Assert.Contains(options.GetProperty("countries").EnumerateArray(),
            country => country.GetProperty("code").GetString() == "CA");
        Assert.Contains(options.GetProperty("lastNames").EnumerateArray(),
            name => name.GetString() == "REPORTTEST");
    }

    [Fact]
    public async Task CustomerReportExport_ReturnsWorkbookWithLegacyColumns()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/customer-reports/CustomerListingGeneral/export?country=CA&lastName=REPORTTEST&sortBy=name&sortDirection=asc");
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
            Assert.Contains("Customer No.", strings);
            Assert.Contains("Country", strings);
            Assert.Contains("Prescription Reminder", strings);
            Assert.Contains("REPORTTEST", strings);
        }

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = XDocument.Parse(await sheetReader.ReadToEndAsync());
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        Assert.Equal(5, sheetXml.Descendants(ns + "row").Count());
    }
}
