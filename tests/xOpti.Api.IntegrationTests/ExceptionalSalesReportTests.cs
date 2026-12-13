using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class ExceptionalSalesReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZE01', 'EXCEPTIONAL BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZEXC01', 'GL', 'FM', '12', '0001', 'ZE01', 0, 0),
                   ('ZEXC02', 'GL', 'FM', '12', '0001', 'ZE01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZEA1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.customer (id, salutation, first_name, last_name)
            VALUES (999002, 'MR', 'TEST', 'CUSTOMER')
            ON CONFLICT (id) DO UPDATE SET
                salutation = EXCLUDED.salutation,
                first_name = EXCLUDED.first_name,
                last_name = EXCLUDED.last_name;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, customer_id)
            VALUES
                ('ZECTRL01', 'RC', 'ZEINV001', '2021-06-15', 'SAEXC001', '0', 999002),
                ('ZEIN002X', 'RC', 'ZEINV002', '2021-06-16', 'SAEXC002', '0', 999002),
                ('ZEIN003X', 'RC', 'ZEINV003', '2021-06-15', 'SAEXC003', '1', 999002),
                ('ZEIN004X', 'SA', 'ZEINV004', '2021-06-15', NULL,       '0', 999002),
                ('ZEIN005X', 'RC', 'ZEINV005', '2021-06-17', 'SAEXC005', '0', 999002),
                ('ZEIN006X', 'RC', 'ZEINV006', '2021-06-15', 'SAEXC006', '0', 999002)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                status = EXCLUDED.status,
                customer_id = EXCLUDED.customer_id;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZEINV001', 1, 'ZEA1'), ('ZEINV002', 1, 'ZEA1'),
                   ('ZEINV003', 1, 'ZEA1'), ('ZEINV004', 1, 'ZEA1'),
                   ('ZEINV005', 1, 'ZEA1'), ('ZEINV006', 1, 'ZEA1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZECTRL01', 'RC', 'ZEINV001', '2021-06-15', 1, 'ZEXC01', 4, 67.25, 380.00),
                ('ZECTRL01', 'RC', 'ZEINV001', '2021-06-15', 2, 'ZEXC02', 1, 5.64,   35.00),
                ('ZECTRL01', 'RC', 'ZEINV001', '2021-06-15', 3, 'ZEXC01', 1, 125.00, 80.00),
                ('ZEIN002X', 'RC', 'ZEINV002', '2021-06-16', 1, 'ZEXC01', 1, 50.00, 100.00),
                ('ZEIN003X', 'RC', 'ZEINV003', '2021-06-15', 1, 'ZEXC01', 1, 10.00, 100.00),
                ('ZEIN004X', 'SA', 'ZEINV004', '2021-06-15', 1, 'ZEXC01', 1, 10.00, 100.00),
                ('ZEIN005X', 'RC', 'ZEINV005', '2021-06-17', 1, 'ZEXC02', 1, 0.00,    0.00),
                ('ZEIN006X', 'RC', 'ZEINV006', '2021-06-15', 1, 'ZEXC01', 1, 70.00, 100.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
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
    public async Task ExceptionalSales_AppliesXQualifyMarginBandsAndSelection()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/exceptional-sales"
            + "?dateFrom=2021-06-01&dateTo=2021-06-30&pctBelow=30&pctAbove=80"));
        Assert.Equal(30m, body.GetProperty("pctBelow").GetDecimal());
        Assert.Equal(80m, body.GetProperty("pctAbove").GetDecimal());
        Assert.Equal(4, body.GetProperty("recordsPrinted").GetInt32());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        Assert.Equal(4, rows.Length);
        Assert.All(rows, row =>
            Assert.Equal("detail", row.GetProperty("rowKind").GetString()));

        // Ordered by invoice, then SKU, then row number (Crystal SQL order).
        var below = rows[0];
        Assert.Equal("ZEINV001", below.GetProperty("invoiceNumber").GetString());
        Assert.Equal("2021-06-15", below.GetProperty("date").GetString());
        Assert.Equal("ZEA1", below.GetProperty("staffCode").GetString());
        Assert.Equal("SAEXC001", below.GetProperty("orderNumber").GetString());
        Assert.Equal("MR TEST  CUSTOMER", below.GetProperty("customerName").GetString());
        Assert.Equal("ZEXC01/EXCEPTIONAL BRAND", below.GetProperty("particulars").GetString());
        Assert.Equal("ZEXC01", below.GetProperty("sku").GetString());
        Assert.Equal(4m, below.GetProperty("units").GetDecimal());
        Assert.Equal(380.00m, below.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(269.00m, below.GetProperty("costAmounts").GetDecimal());
        Assert.Equal(111.00m, below.GetProperty("margin").GetDecimal());
        Assert.Equal(29.21m, below.GetProperty("marginPct").GetDecimal());

        var negative = rows[1];
        Assert.Equal(-45.00m, negative.GetProperty("margin").GetDecimal());
        Assert.Equal(-56.25m, negative.GetProperty("marginPct").GetDecimal());

        var above = rows[2];
        Assert.Equal("ZEXC02", above.GetProperty("sku").GetString());
        Assert.Equal(83.89m, above.GetProperty("marginPct").GetDecimal());

        // Zero sales amount: margin percentage is 0, which is below 30%.
        var zero = rows[3];
        Assert.Equal("ZEINV005", zero.GetProperty("invoiceNumber").GetString());
        Assert.Equal(0m, zero.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(0m, zero.GetProperty("marginPct").GetDecimal());

        // Excluded: 50% margin (ZEINV002), refund status (ZEINV003),
        // non-C transaction type (ZEINV004) and exactly 30% (ZEINV006).
        Assert.DoesNotContain(rows, row =>
            new[] { "ZEINV002", "ZEINV003", "ZEINV004", "ZEINV006" }
                .Contains(row.GetProperty("invoiceNumber").GetString()));

        // Reversed thresholds are swapped, as the legacy form swaps them.
        var swapped = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/exceptional-sales"
            + "?dateFrom=2021-06-01&dateTo=2021-06-30&pctBelow=80&pctAbove=30"));
        Assert.Equal(30m, swapped.GetProperty("pctBelow").GetDecimal());
        Assert.Equal(80m, swapped.GetProperty("pctAbove").GetDecimal());
        Assert.Equal(4, swapped.GetProperty("recordsPrinted").GetInt32());
    }

    [Fact]
    public async Task ExceptionalSales_ExcelExportHasSubtitlesAndRecordsPrintedFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/exceptional-sales/export"
            + "?dateFrom=2021-06-01&dateTo=2021-06-30&pctBelow=30&pctAbove=80");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Exceptional Sales Report", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:K1", sheetXml);
        Assert.Contains("A2:K2", sheetXml);
        Assert.Contains("A3:K3", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between 2021-06-01 and 2021-06-30", strings);
        Assert.Contains("Gross Margin below 30% or above 80%", strings);
        Assert.Contains("ZEXC01/EXCEPTIONAL BRAND", strings);
        Assert.Contains("Records printed: 4", strings);
    }
}
