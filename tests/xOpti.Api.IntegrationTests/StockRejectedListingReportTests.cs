using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockRejectedListingReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZRJ1', 'ZREJECTED SUPPLIER')
            ON CONFLICT (supplier_code) DO UPDATE SET supplier_name = EXCLUDED.supplier_name;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZSA1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES
                ('ZRB0000001', 'ZA', 'A8', 'A6', 'ZRJ1', 'ZA01', 0, 0),
                ('ZRB0000002', 'ZA', 'A8', 'A6', 'ZRJ1', 'ZA01', 0, 0),
                ('ZRB0000003', 'ZA', 'A8', 'A6', 'ZRJ1', 'ZA01', 0, 0),
                ('ZRB0000004', 'ZA', 'A8', 'A6', 'ZRJ1', 'ZA01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                supplier_code = EXCLUDED.supplier_code,
                brand_code = EXCLUDED.brand_code;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, supplier_code, customer_id)
            VALUES
                ('ZRJCTRL1', 'RJ', 'ZRB0000001', '2021-06-15', 'ZPUR1', 'ZRJ1', 0),
                ('ZRJCTRL2', 'RJ', 'ZRB0000002', '2021-06-15', NULL, 'ZRJ1', 0),
                ('ZRJCTRL3', 'RJ', 'ZRB0000003', '2021-07-01', NULL, 'ZRJ1', 0),
                ('ZRJCTRL4', 'SR', 'ZSB0000099', '2021-06-15', NULL, 'ZRJ1', 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                supplier_code = EXCLUDED.supplier_code;

            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZRB0000001', 1, 'ZSA1'), ('ZRB0000002', 1, 'ZSA1'),
                   ('ZRB0000003', 1, 'ZSA1'), ('ZSB0000099', 1, 'ZSA1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount, tax_code)
            VALUES
                ('ZRJCTRL1', 'RJ', 'ZRB0000001', '2021-06-15', 1, 'ZRB0000001', -1, -79.60, -79.60, ''),
                ('ZRJCTRL2', 'RJ', 'ZRB0000002', '2021-06-15', 1, 'ZRB0000002', -2, -10.00, -20.00, 'G'),
                ('ZRJCTRL2', 'RJ', 'ZRB0000002', '2021-06-15', 2, 'ZRB0000003', -1, -100.00, -100.00, 'B'),
                ('ZRJCTRL3', 'RJ', 'ZRB0000003', '2021-07-01', 1, 'ZRB0000004', 99, 1.00, 99.00, ''),
                ('ZRJCTRL4', 'SR', 'ZSB0000099', '2021-06-15', 1, 'ZRB0000001', 99, 1.00, 99.00, '')
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount,
                tax_code = EXCLUDED.tax_code;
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
    public async Task StockRejectedListing_ListsRejectsWithDailyAndGrandTotals()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-rejected"
            + "?dateFrom=2021-06-01&dateTo=2021-06-30"));
        Assert.Equal("2021-06-01", body.GetProperty("dateFrom").GetString());
        Assert.Equal("2021-06-30", body.GetProperty("dateTo").GetString());
        Assert.Equal(-4m, body.GetProperty("totalQuantity").GetDecimal());
        Assert.Equal(-199.60m, body.GetProperty("totalNetAmount").GetDecimal());
        Assert.Equal(-8.40m, body.GetProperty("totalGst").GetDecimal());
        Assert.Equal(-7.00m, body.GetProperty("totalPst").GetDecimal());
        Assert.Equal(-215.00m, body.GetProperty("totalGrossAmount").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var seeded = rows.Where(row =>
            row.GetProperty("rejectNumber").GetString()?.StartsWith("ZRB") == true).ToArray();
        Assert.Equal(3, seeded.Count(row => row.GetProperty("rowKind").GetString() == "detail"));

        var first = seeded.First(row => row.GetProperty("sku").GetString() == "ZRB0000001");
        Assert.Equal("2021-06-15", first.GetProperty("date").GetString());
        Assert.Equal("ZRB0000001", first.GetProperty("rejectNumber").GetString());
        Assert.Equal("ZSA1", first.GetProperty("staffCode").GetString());
        Assert.Equal("ZPUR1", first.GetProperty("purchaseNumber").GetString());
        Assert.Equal("ZREJECTED SUPPLIER", first.GetProperty("supplierName").GetString());
        Assert.Equal("ZLOCAL - ZRB0000001/ZBRAND", first.GetProperty("particular").GetString());
        Assert.Equal(-1m, first.GetProperty("quantity").GetDecimal());
        Assert.Equal(-79.60m, first.GetProperty("unitCost").GetDecimal());
        Assert.Equal(-79.60m, first.GetProperty("netAmount").GetDecimal());
        Assert.Equal(0m, first.GetProperty("gst").GetDecimal());
        Assert.Equal(-79.60m, first.GetProperty("grossAmount").GetDecimal());

        var taxed = seeded.First(row => row.GetProperty("sku").GetString() == "ZRB0000003");
        Assert.Equal(-7.00m, taxed.GetProperty("gst").GetDecimal());
        Assert.Equal(-7.00m, taxed.GetProperty("pst").GetDecimal());
        Assert.Equal(-114.00m, taxed.GetProperty("grossAmount").GetDecimal());

        var daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2021-06-15");
        Assert.Equal(-4m, daily.GetProperty("quantity").GetDecimal());
        Assert.Equal(-199.60m, daily.GetProperty("netAmount").GetDecimal());
        Assert.Equal(-215.00m, daily.GetProperty("grossAmount").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("rejectNumber").GetString());
        Assert.Equal(-215.00m, grandTotal.GetProperty("grossAmount").GetDecimal());
    }

    [Fact]
    public async Task StockRejectedListing_ExcelExportHasIsoDateSubtitle()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-rejected/export"
            + "?dateFrom=2021-06-01&dateTo=2021-06-30");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Stock Rejected", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:L1", sheetXml);
        Assert.Contains("A2:L2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between 2021-06-01 and 2021-06-30", strings);
        Assert.Contains("SKU Brief Note", strings);
        Assert.Contains("ZRB0000001", strings);
        Assert.Contains("Grand Total", strings);
    }
}
