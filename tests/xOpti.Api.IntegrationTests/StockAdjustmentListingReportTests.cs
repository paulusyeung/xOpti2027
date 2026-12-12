using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockAdjustmentListingReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZA', 'Adj DEPARTMENT') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZA', 'A8', 'Adj CLASS')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZA', 'A8', 'A6', 'ZLOCAL')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZA01', 'ZBRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZA01', 'Adj SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZSA1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES
                ('ZADJ0000001', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0),
                ('ZADJ0000002', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0),
                ('ZADJ0000003', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0),
                ('ZADJ0000004', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0),
                ('ZADJ0000005', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0),
                ('ZADJ0000006', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0),
                ('ZADJ0000007', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0),
                ('ZADJ0000008', 'ZA', 'A8', 'A6', 'ZA01', 'ZA01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, particulars, customer_id)
            VALUES
                ('ZACTRL01', 'SJ', 'ZSJ0000001', '2019-12-10', NULL, 'ZTEST PARTICULARS', 0),
                ('ZACTRL02', 'SJ', 'ZSJ0000002', '2019-12-23', 'ZREF0002', NULL, 0),
                ('ZACTRL03', 'SJ', 'ZSJ0000003', '2019-12-23', NULL, NULL, 0),
                ('ZACTRL04', 'SJ', 'ZSJ0000004', '2019-12-25', NULL, NULL, 0),
                ('ZACTRL05', 'SJ', 'ZSJ0000005', '2019-12-28', NULL, NULL, 0),
                ('ZACTRL06', 'SJ', 'ZSJ0000006', '2020-01-05', NULL, NULL, 0),
                ('ZACTRL07', 'RJ', 'ZRJ0000001', '2019-12-10', NULL, NULL, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                particulars = EXCLUDED.particulars;

            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZSJ0000001', 1, 'ZSA1'), ('ZSJ0000002', 1, 'ZSA1'),
                   ('ZSJ0000003', 1, 'ZSA1'), ('ZSJ0000004', 1, 'ZSA1'),
                   ('ZSJ0000005', 1, 'ZSA1'), ('ZSJ0000006', 1, 'ZSA1'),
                   ('ZRJ0000001', 1, 'ZSA1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZACTRL01', 'SJ', 'ZSJ0000001', '2019-12-10', 1, 'ZADJ0000001', 3, 1.40, 4.20),
                ('ZACTRL01', 'SJ', 'ZSJ0000001', '2019-12-10', 2, 'ZADJ0000002', -1, 187.06, -187.06),
                ('ZACTRL02', 'SJ', 'ZSJ0000002', '2019-12-23', 1, 'ZADJ0000003', 1, 22.33, 22.33),
                ('ZACTRL02', 'SJ', 'ZSJ0000002', '2019-12-23', 2, 'ZADJ0000004', -1, 5.00, -5.00),
                ('ZACTRL03', 'SJ', 'ZSJ0000003', '2019-12-23', 1, 'ZADJ0000005', 1, 0.00, 0.00),
                ('ZACTRL04', 'SJ', 'ZSJ0000004', '2019-12-25', 1, 'ZADJ0000006', 10, 20.00, 200.00),
                ('ZACTRL05', 'SJ', 'ZSJ0000005', '2019-12-28', 1, 'ZADJ0000007', 1, 95.57, 95.57),
                ('ZACTRL06', 'SJ', 'ZSJ0000006', '2020-01-05', 1, 'ZADJ0000008', 99, 1.00, 99.00),
                ('ZACTRL07', 'RJ', 'ZRJ0000001', '2019-12-10', 1, 'ZADJ0000001', 99, 1.00, 99.00)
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
    public async Task StockAdjustmentListing_ListsAdjustmentsWithDailyAndGrandTotals()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-adjustment"
            + "?dateFrom=2019-12-01&dateTo=2019-12-31"));
        Assert.Equal("2019-12-01", body.GetProperty("dateFrom").GetString());
        Assert.Equal("2019-12-31", body.GetProperty("dateTo").GetString());
        Assert.Equal(14m, body.GetProperty("totalQuantity").GetDecimal());
        Assert.Equal(130.04m, body.GetProperty("totalAmount").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var seededDetails = rows.Where(row =>
            row.GetProperty("rowKind").GetString() == "detail"
            && row.GetProperty("adjustmentNumber").GetString()?.StartsWith("ZSJ") == true).ToArray();
        Assert.Equal(7, seededDetails.Length);

        var first = seededDetails[0];
        Assert.Equal("ZADJ0000001", first.GetProperty("sku").GetString());
        Assert.Equal("2019-12-10", first.GetProperty("date").GetString());
        Assert.Equal("ZSJ0000001", first.GetProperty("adjustmentNumber").GetString());
        Assert.Equal(string.Empty, first.GetProperty("referenceNumber").GetString());
        Assert.Equal("ZSA1", first.GetProperty("staffCode").GetString());
        Assert.Equal("ZTEST PARTICULARS", first.GetProperty("particulars").GetString());
        Assert.Equal("ZLOCAL - ZBRAND", first.GetProperty("particular").GetString());
        Assert.Equal(3m, first.GetProperty("quantity").GetDecimal());
        Assert.Equal(4.20m, first.GetProperty("amount").GetDecimal());

        var second = seededDetails[1];
        Assert.Equal(-1m, second.GetProperty("quantity").GetDecimal());
        Assert.Equal(-187.06m, second.GetProperty("amount").GetDecimal());

        var withReference = seededDetails.First(row =>
            row.GetProperty("adjustmentNumber").GetString() == "ZSJ0000002");
        Assert.Equal("ZREF0002", withReference.GetProperty("referenceNumber").GetString());

        var december10Daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2019-12-10");
        Assert.Equal(2m, december10Daily.GetProperty("quantity").GetDecimal());
        Assert.Equal(-182.86m, december10Daily.GetProperty("amount").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("adjustmentNumber").GetString());
        Assert.Equal(14m, grandTotal.GetProperty("quantity").GetDecimal());
        Assert.Equal(130.04m, grandTotal.GetProperty("amount").GetDecimal());
        Assert.DoesNotContain(seededDetails,
            row => row.GetProperty("adjustmentNumber").GetString()?.StartsWith("ZRJ") == true);
    }

    [Fact]
    public async Task StockAdjustmentListing_ExcelExportHasSkuFirstWithDateSubtitle()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-adjustment/export"
            + "?dateFrom=2019-12-01&dateTo=2019-12-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Stock Adjustment", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:I1", sheetXml);
        Assert.Contains("A2:I2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between December 01, 2019 and December 31, 2019", strings);
        Assert.Contains("SKU No.", strings);
        Assert.Contains("ZADJ0000001", strings);
        Assert.Contains("ZREF0002", strings);
        Assert.Contains("Grand Total", strings);
    }
}
