using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockReceivedListingReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZRS1', 'ZRECEIVED SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZSA1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES
                ('ZREC0000001', 'ZA', 'A8', 'A6', 'ZRS1', 'ZA01', 0, 0),
                ('ZREC0000002', 'ZA', 'A8', 'A6', 'ZRS1', 'ZA01', 0, 0),
                ('ZREC0000003', 'ZA', 'A8', 'A6', 'ZRS1', 'ZA01', 0, 0),
                ('ZREC0000004', 'ZA', 'A8', 'A6', 'ZRS1', 'ZA01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                supplier_code = EXCLUDED.supplier_code,
                brand_code = EXCLUDED.brand_code;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, tracking_number, supplier_code, total_cost, tax_a,
                other_charges, total_amount, customer_id)
            VALUES
                ('ZRCTRL01', 'SR', 'ZSR0000001', '2019-12-02', 'ZINV1', NULL, 'ZRS1', 296.00, 0, 15.00, 311.00, 0),
                ('ZRCTRL02', 'SR', 'ZSR0000002', '2019-12-02', NULL, 'ZPUR2', 'ZRS1', 0, 0, 0, 0, 0),
                ('ZRCTRL03', 'SR', 'ZSR0000003', '2019-12-02', 'ZINV3', NULL, 'ZRS1', 131.95, 0, 0, 131.95, 0),
                ('ZRCTRL04', 'SR', 'ZSR0000004', '2020-01-05', NULL, NULL, 'ZRS1', 99.00, 0, 0, 99.00, 0),
                ('ZRCTRL05', 'RJ', 'ZRJ0000001', '2019-12-02', NULL, NULL, 'ZRS1', 99.00, 0, 0, 99.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                tracking_number = EXCLUDED.tracking_number,
                supplier_code = EXCLUDED.supplier_code,
                total_cost = EXCLUDED.total_cost,
                other_charges = EXCLUDED.other_charges,
                total_amount = EXCLUDED.total_amount;

            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZSR0000001', 1, 'ZSA1'), ('ZSR0000002', 1, 'ZSA1'),
                   ('ZSR0000003', 1, 'ZSA1'), ('ZSR0000004', 1, 'ZSA1'),
                   ('ZRJ0000001', 1, 'ZSA1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_lsp, unit_cost, amount)
            VALUES
                ('ZRCTRL01', 'SR', 'ZSR0000001', '2019-12-02', 1, 'ZREC0000001', 1, 296.00, 296.00, 296.00),
                ('ZRCTRL02', 'SR', 'ZSR0000002', '2019-12-02', 1, 'ZREC0000002', 1, 0.00, 148.00, 0.00),
                ('ZRCTRL03', 'SR', 'ZSR0000003', '2019-12-02', 1, 'ZREC0000003', 1, 131.95, 145.00, 131.95),
                ('ZRCTRL04', 'SR', 'ZSR0000004', '2020-01-05', 1, 'ZREC0000004', 99, 1.00, 1.00, 99.00),
                ('ZRCTRL05', 'RJ', 'ZRJ0000001', '2019-12-02', 1, 'ZREC0000001', 99, 1.00, 1.00, 99.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_lsp = EXCLUDED.unit_lsp,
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
    public async Task StockReceivedListing_ListsTransactionsWithDailyAndGrandTotals()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-received"
            + "?dateFrom=2019-12-01&dateTo=2019-12-31"));
        Assert.Equal("2019-12-01", body.GetProperty("dateFrom").GetString());
        Assert.Equal("2019-12-31", body.GetProperty("dateTo").GetString());
        Assert.Equal(3m, body.GetProperty("totalQuantity").GetDecimal());
        Assert.Equal(427.95m, body.GetProperty("totalNetPurchase").GetDecimal());
        Assert.Equal(0m, body.GetProperty("totalAllTax").GetDecimal());
        Assert.Equal(15.00m, body.GetProperty("totalFreight").GetDecimal());
        Assert.Equal(442.95m, body.GetProperty("totalGrossPurchase").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var header = rows.First(row =>
            row.GetProperty("rowKind").GetString() == "header"
            && row.GetProperty("receivedNumber").GetString() == "ZSR0000001");
        Assert.Equal("ZSA1", header.GetProperty("staffCode").GetString());
        Assert.Equal("ZINV1", header.GetProperty("invoiceNumber").GetString());
        Assert.Equal(string.Empty, header.GetProperty("purchaseNumber").GetString());
        Assert.Equal("ZRECEIVED SUPPLIER", header.GetProperty("supplierName").GetString());
        Assert.Equal(296.00m, header.GetProperty("netPurchase").GetDecimal());
        Assert.Equal(15.00m, header.GetProperty("freight").GetDecimal());
        Assert.Equal(311.00m, header.GetProperty("grossPurchase").GetDecimal());

        var detail = rows.First(row =>
            row.GetProperty("rowKind").GetString() == "detail"
            && row.GetProperty("sku").GetString() == "ZREC0000001"
            && row.GetProperty("receivedNumber").GetString() == "ZSR0000001");
        Assert.Equal("2019-12-02", detail.GetProperty("date").GetString());
        Assert.Equal("ZLOCAL - ZREC0000001/ZBRAND", detail.GetProperty("particular").GetString());
        Assert.Equal(1m, detail.GetProperty("quantity").GetDecimal());
        Assert.Equal(296.00m, detail.GetProperty("unitLsp").GetDecimal());
        Assert.Equal(296.00m, detail.GetProperty("unitCost").GetDecimal());
        Assert.Equal(296.00m, detail.GetProperty("netPurchase").GetDecimal());

        var daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2019-12-02");
        Assert.Equal(3m, daily.GetProperty("quantity").GetDecimal());
        Assert.Equal(427.95m, daily.GetProperty("netPurchase").GetDecimal());
        Assert.Equal(15.00m, daily.GetProperty("freight").GetDecimal());
        Assert.Equal(442.95m, daily.GetProperty("grossPurchase").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("receivedNumber").GetString());
        Assert.Equal(442.95m, grandTotal.GetProperty("grossPurchase").GetDecimal());
        Assert.DoesNotContain(rows, row =>
            row.GetProperty("receivedNumber").GetString()?.StartsWith("ZRJ") == true);
    }

    [Fact]
    public async Task StockReceivedListing_ExcelExportHasParticularWithDateSubtitle()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-received/export"
            + "?dateFrom=2019-12-01&dateTo=2019-12-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Stock Received", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:N1", sheetXml);
        Assert.Contains("A2:N2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between December 01, 2019 and December 31, 2019", strings);
        Assert.Contains("Particular (Description)", strings);
        Assert.Contains("ZINV1", strings);
        Assert.Contains("Grand Total", strings);
    }
}
