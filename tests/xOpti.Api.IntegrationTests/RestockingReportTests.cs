using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class RestockingReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZR01', 'RESTOCK BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZRESTOCK01', 'GL', 'FM', '12', '0001', 'ZR01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZR03', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.customer (id, first_name, last_name)
            VALUES (999001, 'TEST', 'CUSTOMER')
            ON CONFLICT (id) DO UPDATE SET
                first_name = EXCLUDED.first_name, last_name = EXCLUDED.last_name;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, customer_id)
            VALUES ('ZRCTRL01', 'RS', 'ZRESTK01', '2019-12-10', 'RC99900001', 999001),
                   ('ZRCTRL02', 'RS', 'ZRESTK02', '2020-01-10', 'RC99900002', 999001)
            ON CONFLICT (tx_number) DO UPDATE SET
                ref_number = EXCLUDED.ref_number,
                date_of_entry = EXCLUDED.date_of_entry;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZRESTK01', 1, 'ZR03'), ('ZRESTK02', 1, 'ZR03')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES ('ZRCTRL01', 'RS', 'ZRESTK01', '2019-12-02', 1, 'ZRESTOCK01', -2, 12.50, -25.00),
                   ('ZRCTRL01', 'RS', 'ZRESTK01', '2019-12-02', 2, 'ZRESTOCK01', -1, 10.00, -10.00),
                   ('ZRCTRL02', 'RS', 'ZRESTK02', '2019-12-20', 1, 'ZRESTOCK01', -5, 10.00, -50.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost;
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
    public async Task Restocking_ListsReturnDetailsWithDailyAndGrandTotals()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/restocking"
            + "?dateFrom=2019-12-01&dateTo=2019-12-31"));
        Assert.Equal("2019-12-01", body.GetProperty("dateFrom").GetString());
        Assert.Equal("2019-12-31", body.GetProperty("dateTo").GetString());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        Assert.Equal(4, rows.Length); // two details, one daily subtotal, one grand total
        Assert.Equal(new[] { "detail", "detail", "daily", "total" },
            rows.Select(row => row.GetProperty("rowKind").GetString()));
        Assert.Equal("ZRESTK01", rows[0].GetProperty("number").GetString());
        Assert.Equal("RC99900001", rows[0].GetProperty("invoiceNumber").GetString());
        Assert.Equal("ZR03", rows[0].GetProperty("staffCode").GetString());
        Assert.Equal("TEST  CUSTOMER", rows[0].GetProperty("customer").GetString());
        Assert.Equal("LOCAL    :   SKU# ZRESTOCK01 / RESTOCK BRAND",
            rows[0].GetProperty("particular").GetString());
        Assert.Equal("ZRESTOCK01", rows[0].GetProperty("sku").GetString());
        Assert.Equal(2m, rows[0].GetProperty("quantity").GetDecimal());
        Assert.Equal(12.50m, rows[0].GetProperty("unitCost").GetDecimal());
        Assert.Equal(25.00m, rows[0].GetProperty("costAmounts").GetDecimal());
        Assert.Equal(1m, rows[1].GetProperty("quantity").GetDecimal());
        Assert.Equal(3m, rows[2].GetProperty("quantity").GetDecimal());
        Assert.Equal(35.00m, rows[2].GetProperty("costAmounts").GetDecimal());
        Assert.Equal("Grand Total", rows[3].GetProperty("number").GetString());
        Assert.Equal(3m, body.GetProperty("totalQuantity").GetDecimal());
        Assert.Equal(35.00m, body.GetProperty("totalCost").GetDecimal());

        var otherDates = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/restocking"
            + "?dateFrom=2020-01-01&dateTo=2020-01-31"));
        Assert.Equal(0m, otherDates.GetProperty("totalQuantity").GetDecimal());
    }

    [Fact]
    public async Task Restocking_ExcelExportHasTitleAndDetailColumns()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/restocking/export"
            + "?dateFrom=2019-12-01&dateTo=2019-12-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Re-stocking Report", await reader.ReadToEndAsync());

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Cost Amounts", strings);
        Assert.Contains("RC99900001", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("December 01, 2019", strings);
    }
}
