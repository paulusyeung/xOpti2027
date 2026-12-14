using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class OutstandingOrdersReportTests(ApiPostgresFixture fixture)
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
            INSERT INTO public.department (department_code, department_name)
            VALUES ('GL', 'Glasses') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('GL', 'FM', 'Frame') ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('GL', 'FM', '12', 'LOCAL')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZT01', 'OUTSTANDING BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZOUT01', 'GL', 'FM', '12', '0001', 'ZT01', 0, 0),
                   ('ZOUT02', 'GL', 'FM', '12', '0001', 'ZT01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.country (country_code, country_name, country_phone_code)
            VALUES ('CA', 'CANADA', '1')
            ON CONFLICT (country_code) DO NOTHING;
            INSERT INTO public.city (code, city_phone_code, city_name, province_code, country_code)
            VALUES (9201, '604', 'TESTHOME', 'BC', 'CA'),
                   (9202, '778', 'TESTBIZ', 'BC', 'CA')
            ON CONFLICT (code) DO UPDATE SET
                city_phone_code = EXCLUDED.city_phone_code,
                country_code = EXCLUDED.country_code;
            INSERT INTO public.customer (id, salutation, first_name, last_name,
                home_city, home_phone, biz_city, biz_phone)
            VALUES (920001, 'MR', 'TEST', 'CUSTOMER', 9201, '7161320', 9202, '5551234')
            ON CONFLICT (id) DO UPDATE SET
                salutation = EXCLUDED.salutation,
                first_name = EXCLUDED.first_name,
                last_name = EXCLUDED.last_name,
                home_city = EXCLUDED.home_city,
                home_phone = EXCLUDED.home_phone,
                biz_city = EXCLUDED.biz_city,
                biz_phone = EXCLUDED.biz_phone;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_amount, previous_paid, this_paid, customer_id)
            VALUES
                ('ZTCTRL01', 'SA', 'SA92000001', '2024-06-17', NULL, '1', 300.00, 50.00, 100.00, 920001),
                ('ZTCTRL02', 'SA', 'SA92000002', '2024-06-18', NULL, '1', 380.00, 50.00, 330.00, 920001),
                ('ZTCTRL03', 'SA', 'SA92000003', '2024-06-17', NULL, '3', 999.00, 0.00, 999.00, 920001),
                ('ZTCTRL04', 'SA', 'SA92000004', '2024-06-17', NULL, '1', 100.00, 0.00, 100.00, 999999),
                ('ZTCTRL05', 'SA', 'SA92000005', '2024-06-17', NULL, '1', 100.00, 0.00, 100.00, 920001)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                status = EXCLUDED.status,
                total_amount = EXCLUDED.total_amount,
                previous_paid = EXCLUDED.previous_paid,
                this_paid = EXCLUDED.this_paid,
                customer_id = EXCLUDED.customer_id;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZTCTRL01', 'SA', 'SA92000001', '2024-06-17', 1, 'ZOUT01', 1, 10.00, 100.00),
                ('ZTCTRL01', 'SA', 'SA92000001', '2024-06-17', 2, 'ZOUT02', 1, 10.00, 100.00),
                ('ZTCTRL02', 'SA', 'SA92000002', '2024-06-18', 1, 'ZOUT01', 1, 10.00, 380.00),
                ('ZTCTRL03', 'SA', 'SA92000003', '2024-06-17', 1, 'ZOUT01', 1, 10.00, 999.00),
                ('ZTCTRL04', 'SA', 'SA92000004', '2024-06-17', 1, 'ZOUT01', 1, 10.00, 100.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
            INSERT INTO public.payment_methods (payment_code, payment_name_short, payment_name_long)
            VALUES ('0', 'CAS', 'CASH'), ('1', 'VIS', 'VISA')
            ON CONFLICT (payment_code) DO NOTHING;
            INSERT INTO public.tx_payment (tx_number, payment_line_no, type, total_this_pay)
            VALUES ('SA92000001', 1, '0', 100.00),
                   ('SA92000001', 2, '1', 50.00)
            ON CONFLICT (tx_number, payment_line_no, type) DO UPDATE SET
                total_this_pay = EXCLUDED.total_this_pay;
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
    public async Task OutstandingOrders_ListsConfirmedOrdersWithCustomerPhones()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/outstanding-orders"
            + "?dateFrom=2024-06-01&dateTo=2024-06-30"));
        Assert.Equal(680.00m, body.GetProperty("totalGrossSales").GetDecimal());
        Assert.Equal(530.00m, body.GetProperty("totalDepositReceived").GetDecimal());
        Assert.Equal(150.00m, body.GetProperty("totalBalanceDue").GetDecimal());
        Assert.Equal(2, body.GetProperty("orderCount").GetInt32());
        Assert.Equal(340.00m, body.GetProperty("averageGrossSalesPerOrder").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(2, details.Length);

        var first = details[0];
        Assert.Equal("SA92000001", first.GetProperty("orderNumber").GetString());
        Assert.Equal("2024-06-17", first.GetProperty("date").GetString());
        Assert.Equal("ZOUT01/OUTSTANDING BRAND & ZOUT02/OUTSTANDING BRAND",
            first.GetProperty("particulars").GetString());
        Assert.Equal(new[] { "ZOUT01", "ZOUT02" },
            first.GetProperty("skus").EnumerateArray().Select(sku => sku.GetString()));
        Assert.Equal("MR TEST, CUSTOMER", first.GetProperty("customerName").GetString());
        Assert.Equal("1-604-7161320", first.GetProperty("homePhone").GetString());
        Assert.Equal("1-778-5551234", first.GetProperty("officePhone").GetString());
        Assert.Equal("CASH & VISA", first.GetProperty("depositMethod").GetString());
        Assert.Equal(300.00m, first.GetProperty("grossSales").GetDecimal());
        Assert.Equal(150.00m, first.GetProperty("depositReceived").GetDecimal());
        Assert.Equal(150.00m, first.GetProperty("balanceDue").GetDecimal());

        var second = details[1];
        Assert.Equal(380.00m, second.GetProperty("grossSales").GetDecimal());
        Assert.Equal(380.00m, second.GetProperty("depositReceived").GetDecimal());
        Assert.Equal(0m, second.GetProperty("balanceDue").GetDecimal());
        Assert.Equal("", second.GetProperty("depositMethod").GetString());

        // Excluded: invoiced status (SA92000003), missing customer
        // (SA92000004), and no detail rows (SA92000005).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("orderNumber").GetString()!.Contains("SA92000003")
            || row.GetProperty("orderNumber").GetString()!.Contains("SA92000004")
            || row.GetProperty("orderNumber").GetString()!.Contains("SA92000005"));

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("particulars").GetString());
        Assert.Equal(680.00m, grandTotal.GetProperty("grossSales").GetDecimal());
    }

    [Fact]
    public async Task OutstandingOrders_ExcelExportHasAverageFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/outstanding-orders/export"
            + "?dateFrom=2024-06-01&dateTo=2024-06-30");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Outstanding Orders on hand", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:J1", sheetXml);
        Assert.Contains("A2:J2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between 2024-06-01 and 2024-06-30", strings);
        Assert.Contains("ZOUT01/OUTSTANDING BRAND", strings);
        Assert.Contains("1-604-7161320", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("(Average Gross Sales per Order : $340.00)", strings);
    }
}
