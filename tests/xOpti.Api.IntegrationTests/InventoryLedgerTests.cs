using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;
using xOpti.Application.Reporting;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InventoryLedgerTests(ApiPostgresFixture fixture)
{
    private const string SkuInStock = "ZLEDGER000001";
    private const string SkuZero = "ZLEDGER000002";
    private const string SkuRecent = "ZLEDGER000003";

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
            VALUES ('ZL', 'LEDGER DEPARTMENT') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZL', 'L8', 'LEDGER CLASS'), ('ZL', 'L7', 'OLD LEDGER CLASS')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZL', 'L8', 'L6', 'LEDGER CATEGORY'),
                   ('ZL', 'L7', 'L5', 'OLD LEDGER CATEGORY')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZL01', 'LEDGER BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.material (material_code, material_description)
            VALUES ('Z2', 'LEDGER MATERIAL') ON CONFLICT (material_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZL01', 'LEDGER SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;

            INSERT INTO public.inventory (department_code, class_code, category_code,
                supplier_code, brand_code, material_code, model, color, size, description,
                average_cost, re_order_level, re_order_qty, qty_total_on_hand, qty_holded,
                date_last_issued, date_last_received, sku)
            VALUES
                ('ZL', 'L8', 'L6', 'ZL01', 'ZL01', 'Z2', 'LEDGER-MODEL', 'BLK', '52',
                    'Ledger frame', 10, 2, 5, 2, 1, '2020-02-01', '2020-01-15', 'ZLEDGER000001'),
                ('ZL', 'L8', 'L6', 'ZL01', 'ZL01', 'Z2', 'ZERO-MODEL', '', '',
                    '', 4, 0, 0, 0, 0, NULL, NULL, 'ZLEDGER000002'),
                ('ZL', 'L7', 'L5', 'ZL01', 'ZL01', 'Z2', 'OLD-MODEL', '', '',
                    '', 7, 0, 0, 3, 0, NULL, '2023-05-10', 'ZLEDGER000003')
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                supplier_code = EXCLUDED.supplier_code,
                brand_code = EXCLUDED.brand_code,
                material_code = EXCLUDED.material_code,
                model = EXCLUDED.model,
                color = EXCLUDED.color,
                size = EXCLUDED.size,
                description = EXCLUDED.description,
                average_cost = EXCLUDED.average_cost,
                re_order_level = EXCLUDED.re_order_level,
                re_order_qty = EXCLUDED.re_order_qty,
                qty_total_on_hand = EXCLUDED.qty_total_on_hand,
                qty_holded = EXCLUDED.qty_holded,
                date_last_issued = EXCLUDED.date_last_issued,
                date_last_received = EXCLUDED.date_last_received;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number,
                date_of_entry, customer_id, status, total_amount, total_sale)
            VALUES
                ('ZL900001', 'SR', 'SRZ9000001', '2020-01-15', 0, '0', 30, 0),
                ('ZL900002', 'RC', 'RCZ9000002', '2020-02-01', 0, '0', 25, 25),
                ('ZL900003', 'SA', 'SAZ9000003', '2026-01-02', 0, '0', 25, 25),
                ('ZL900004', 'SA', 'SAZ9000004', '2026-01-02', 0, '3', 90, 90)
            ON CONFLICT (tx_number) DO UPDATE SET status = EXCLUDED.status;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number,
                date_of_entry, row_no, sku, qty, unit_amount, unit_cost, mark_down_amount, amount)
            VALUES
                ('ZL900001', 'SR', 'SRZ9000001', '2020-01-15', 1, 'ZLEDGER000001', 3, 0, 10, 0, 30),
                ('ZL900002', 'RC', 'RCZ9000002', '2020-02-01', 1, 'ZLEDGER000001', 1, 25, 10, 5, 20),
                ('ZL900003', 'SA', 'SAZ9000003', '2026-01-02', 1, 'ZLEDGER000001', 5, 25, 10, 0, 125),
                ('ZL900004', 'SA', 'SAZ9000004', '2026-01-02', 1, 'ZLEDGER000001', 9, 25, 10, 0, 225)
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

    private static HashSet<string> Skus(JsonElement body) =>
        body.GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("sku").GetString()!)
            .ToHashSet();

    private static string Base(string extra = "") =>
        $"/api/v1/admin/inventory-reports/ledger?department=ZL&pageSize=200&sortBy=sku&sortDirection=asc{extra}";

    [Fact]
    public void LedgerSubtitle_UsesDescriptiveSelectionNames()
    {
        var subtitle = LedgerSelection.Describe(
            "LEDGER DEPARTMENT", "LEDGER CLASS", "LEDGER CATEGORY",
            excludeZero: true, lastReceivedBefore: "2021-01-01");

        Assert.Equal(
            "Department like 'LEDGER DEPARTMENT', Class like 'LEDGER CLASS', "
            + "Category like 'LEDGER CATEGORY', Excluding items with zero balance, "
            + "and Last Received Date <= 2021-01-01",
            subtitle);
    }

    [Fact]
    public async Task InventoryLedger_AppliesSelectionFiltersAndProjectsParentFields()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(Base()));
        var rows = Skus(body);
        Assert.Equal(3, rows.Count);
        Assert.Contains(SkuInStock, rows);
        Assert.Contains(SkuZero, rows);
        Assert.Contains(SkuRecent, rows);

        var parent = body.GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("sku").GetString() == SkuInStock);
        Assert.Equal("LEDGER DEPARTMENT", parent.GetProperty("departmentName").GetString());
        Assert.Equal("LEDGER CLASS", parent.GetProperty("className").GetString());
        Assert.Equal("LEDGER CATEGORY", parent.GetProperty("categoryName").GetString());
        Assert.Equal("LEDGER SUPPLIER", parent.GetProperty("supplierName").GetString());
        Assert.Equal("LEDGER BRAND", parent.GetProperty("brandDescription").GetString());
        Assert.Equal("LEDGER-MODEL", parent.GetProperty("model").GetString());
        Assert.Equal("BLK", parent.GetProperty("color").GetString());
        Assert.Equal("52", parent.GetProperty("size").GetString());
        Assert.Equal("LEDGER MATERIAL", parent.GetProperty("materialDescription").GetString());
        Assert.Equal("Ledger frame", parent.GetProperty("description").GetString());
        Assert.Equal(2, parent.GetProperty("qtyOnHand").GetInt32());
        Assert.Equal(10m, parent.GetProperty("averageCost").GetDecimal());
        Assert.Equal(20m, parent.GetProperty("currentValue").GetDecimal());
        Assert.Equal(2, parent.GetProperty("reorderLevel").GetInt32());
        Assert.Equal(5, parent.GetProperty("reorderQty").GetInt32());
        Assert.Equal(5, parent.GetProperty("saleOrderQty").GetInt32());
        Assert.Equal(1, parent.GetProperty("holdQty").GetInt32());
        Assert.Equal("2020-02-01", parent.GetProperty("lastIssued").GetString());
        Assert.Equal("2020-01-15", parent.GetProperty("lastReceived").GetString());

        var nonZero = await BodyAsync(await manager.GetAsync(Base("&excludeZero=true")));
        Assert.Equal(new[] { SkuInStock, SkuRecent }, Skus(nonZero).OrderBy(sku => sku).ToArray());

        var byDate = await BodyAsync(await manager.GetAsync(Base("&lastReceivedBefore=2021-01-01")));
        Assert.Equal(new[] { SkuInStock }, Skus(byDate).ToArray());

        var byClass = await BodyAsync(await manager.GetAsync(Base("&class=L7")));
        Assert.Equal(new[] { SkuRecent }, Skus(byClass).ToArray());

        var paged = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/ledger?department=ZL&page=2&pageSize=1&sortBy=sku&sortDirection=asc"));
        Assert.Equal(3, paged.GetProperty("totalCount").GetInt32());
        Assert.Single(paged.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task InventoryLedger_LinesIncludeOpeningBalanceAndSignedMovements()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            $"/api/v1/admin/inventory-reports/ledger/{SkuInStock}/lines"));
        Assert.Equal(SkuInStock, body.GetProperty("sku").GetString());
        var lines = body.GetProperty("lines").EnumerateArray().ToList();

        Assert.Equal(3, lines.Count);
        Assert.Equal("B/F Balance", lines[0].GetProperty("type").GetString());
        Assert.Equal(0, lines[0].GetProperty("quantity").GetInt32());
        Assert.Equal("2020-01-15", lines[1].GetProperty("date").GetString());
        Assert.Equal("SR", lines[1].GetProperty("type").GetString());
        Assert.Equal(3, lines[1].GetProperty("quantity").GetInt32());
        Assert.Equal(3, lines[1].GetProperty("onHandQuantity").GetInt32());
        Assert.Equal("2020-02-01", lines[2].GetProperty("date").GetString());
        Assert.Equal("RC", lines[2].GetProperty("type").GetString());
        Assert.Equal(-1, lines[2].GetProperty("quantity").GetInt32());
        Assert.Equal(-20m, lines[2].GetProperty("amount").GetDecimal());
        Assert.Equal(2, lines[2].GetProperty("onHandQuantity").GetInt32());
    }

    [Fact]
    public async Task InventoryLedger_ExcelExportUsesOneWorksheetPerSku()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/ledger/export-excel?department=ZL&sortBy=sku&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        var workbook = XDocument.Parse(await reader.ReadToEndAsync());
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheets = workbook.Descendants(ns + "sheet")
            .Attributes("name").Select(attribute => attribute.Value).ToList();
        Assert.Equal(3, sheets.Count);
        Assert.Contains(SkuInStock, sheets);
        Assert.Contains(SkuZero, sheets);
        Assert.Contains(SkuRecent, sheets);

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
        Assert.Contains("SKU No.", strings);
        Assert.Contains("B/F Balance", strings);
        Assert.Contains("Last Received Date", strings);
    }

    [Fact]
    public async Task InventoryLedger_ExportReturnsPdf()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/ledger/export?department=ZL&excludeZero=true&lastReceivedBefore=2021-01-01&sortBy=sku&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Inventory Ledger.pdf",
            response.Content.Headers.ContentDisposition?.FileNameStar ?? string.Empty);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1000);
        Assert.Equal(0x25, bytes[0]); // '%'
        Assert.Equal(0x50, bytes[1]); // 'P'
        Assert.Equal(0x44, bytes[2]); // 'D'
        Assert.Equal(0x46, bytes[3]); // 'F'
    }
}
