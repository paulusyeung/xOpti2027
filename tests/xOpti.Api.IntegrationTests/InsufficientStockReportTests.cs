using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InsufficientStockReportTests(ApiPostgresFixture fixture)
{
    private const string SkuShort = "ZSTOCK0000001";   // 1 on hand, 3 on order
    private const string SkuEnough = "ZSTOCK0000002";  // 5 on hand, converted order only
    private const string SkuHeld = "ZSTOCK0000003";    // 0 on hand, 2 on hold
    private const string SkuCovered = "ZSTOCK0000004"; // 4 on hand, 1 on order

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
            VALUES ('Z9', 'REPORT DEPARTMENT') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('Z9', 'Z8', 'REPORT CLASS') ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('Z9', 'Z7', 'HELD CLASS') ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('Z9', 'Z8', 'Z6', 'REPORT CATEGORY')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('Z9', 'Z7', 'Z5', 'HELD CATEGORY')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('Z001', 'REPORT BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.material (material_code, material_description)
            VALUES ('Z1', 'REPORT MATERIAL') ON CONFLICT (material_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('Z001', 'REPORT SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;

            INSERT INTO public.inventory (department_code, class_code, category_code,
                supplier_code, brand_code, material_code, model, color, size, diameter,
                sphere, cylinder, base_curve, sku, name, qty_total_on_hand)
            VALUES
                ('Z9', 'Z8', 'Z6', 'Z001', 'Z001', 'Z1', 'INS-MODEL-A', 'BLK', '52', 50,
                    -1.5, -0.25, 8.2, 'ZSTOCK0000001', 'Insufficient frame', 1),
                ('Z9', 'Z8', 'Z6', 'Z001', 'Z001', 'Z1', 'INS-MODEL-B', 'BRN', '54', 52,
                    -2.0, 0, 8.4, 'ZSTOCK0000002', 'Enough frame', 5),
                ('Z9', 'Z7', 'Z5', 'Z001', 'Z001', 'Z1', 'INS-MODEL-C', 'GRY', '50', 48,
                    0, -1.0, 8.0, 'ZSTOCK0000003', 'Held frame', 0),
                ('Z9', 'Z8', 'Z6', 'Z001', 'Z001', 'Z1', 'INS-MODEL-D', 'GLD', '56', 54,
                    -0.5, -0.5, 8.6, 'ZSTOCK0000004', 'Covered frame', 4)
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
                diameter = EXCLUDED.diameter,
                sphere = EXCLUDED.sphere,
                cylinder = EXCLUDED.cylinder,
                base_curve = EXCLUDED.base_curve,
                qty_total_on_hand = EXCLUDED.qty_total_on_hand;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number,
                date_of_entry, customer_id, status, total_amount, total_sale)
            VALUES
                ('Z9000001', 'SA', 'SAZ9000001', '2026-01-02', 0, '0', 300, 300),
                ('Z9000002', 'SA', 'SAZ9000002', '2026-01-02', 0, '1', 200, 200),
                ('Z9000003', 'SA', 'SAZ9000003', '2026-01-02', 0, '3', 100, 100),
                ('Z9000004', 'SA', 'SAZ9000004', '2026-01-02', 0, '0', 100, 100)
            ON CONFLICT (tx_number) DO UPDATE SET status = EXCLUDED.status;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number,
                date_of_entry, row_no, sku, qty, unit_amount, amount)
            VALUES
                ('Z9000001', 'SA', 'SAZ9000001', '2026-01-02', 1, 'ZSTOCK0000001', 3, 100, 300),
                ('Z9000002', 'SA', 'SAZ9000002', '2026-01-02', 1, 'ZSTOCK0000003', 2, 100, 200),
                ('Z9000003', 'SA', 'SAZ9000003', '2026-01-02', 1, 'ZSTOCK0000002', 10, 10, 100),
                ('Z9000004', 'SA', 'SAZ9000004', '2026-01-02', 1, 'ZSTOCK0000004', 1, 100, 100)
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

    private static Dictionary<string, JsonElement> Rows(JsonElement body) =>
        body.GetProperty("items").EnumerateArray()
            .ToDictionary(row => row.GetProperty("sku").GetString()!);

    [Fact]
    public async Task InsufficientStockListing_ShowsOnlyOpenOrdersBelowOnHand()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/insufficient-stock?department=Z9&pageSize=200&sortBy=sku&sortDirection=asc"));
        var rows = Rows(body);

        // 1 on hand vs 3 on order, and 0 on hand vs 2 on a held order.
        Assert.Contains(SkuShort, rows.Keys);
        Assert.Contains(SkuHeld, rows.Keys);
        // A converted order no longer counts, and 4 on hand covers 1 on order.
        Assert.DoesNotContain(SkuEnough, rows.Keys);
        Assert.DoesNotContain(SkuCovered, rows.Keys);

        var shortRow = rows[SkuShort];
        Assert.Equal("REPORT DEPARTMENT", shortRow.GetProperty("departmentName").GetString());
        Assert.Equal("REPORT CLASS", shortRow.GetProperty("className").GetString());
        Assert.Equal("REPORT CATEGORY", shortRow.GetProperty("categoryName").GetString());
        Assert.Equal("Z001", shortRow.GetProperty("brandCode").GetString());
        Assert.Equal("REPORT SUPPLIER", shortRow.GetProperty("supplierName").GetString());
        Assert.Equal("REPORT MATERIAL", shortRow.GetProperty("materialDescription").GetString());
        Assert.Equal("INS-MODEL-A", shortRow.GetProperty("model").GetString());
        Assert.Equal("BLK", shortRow.GetProperty("color").GetString());
        Assert.Equal("52", shortRow.GetProperty("size").GetString());
        Assert.Equal(50, shortRow.GetProperty("diameter").GetDouble());
        Assert.Equal(-1.5, shortRow.GetProperty("sphere").GetDouble());
        Assert.Equal(-0.25, shortRow.GetProperty("cylinder").GetDouble());
        Assert.Equal(8.2, shortRow.GetProperty("baseCurve").GetDouble());
        Assert.Equal(1, shortRow.GetProperty("qtyOnHand").GetInt32());
        Assert.Equal(3, shortRow.GetProperty("qtySaleOrder").GetInt32());
        Assert.Equal(-2, shortRow.GetProperty("insufficient").GetInt32());

        var paged = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/insufficient-stock?department=Z9&page=1&pageSize=1&sortBy=sku&sortDirection=asc"));
        Assert.Equal(2, paged.GetProperty("totalCount").GetInt32());
        Assert.Single(paged.GetProperty("items").EnumerateArray());

        var filtered = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/insufficient-stock?department=Z9&class=Z7&pageSize=200"));
        Assert.Equal(new[] { SkuHeld }, Rows(filtered).Keys.ToArray());
    }

    [Fact]
    public async Task InsufficientStockOptions_ListLegacyCodesWithNamesAndParents()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var options = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/insufficient-stock/options"));
        Assert.Contains(options.GetProperty("departments").EnumerateArray(),
            row => row.GetProperty("code").GetString() == "Z9"
                && row.GetProperty("name").GetString() == "REPORT DEPARTMENT");
        Assert.Contains(options.GetProperty("classes").EnumerateArray(),
            row => row.GetProperty("code").GetString() == "Z8"
                && row.GetProperty("name").GetString() == "REPORT CLASS"
                && row.GetProperty("parent").GetString() == "Z9");
        Assert.Contains(options.GetProperty("categories").EnumerateArray(),
            row => row.GetProperty("code").GetString() == "Z6"
                && row.GetProperty("name").GetString() == "REPORT CATEGORY"
                && row.GetProperty("parent").GetString() == "Z9/Z8");
    }

    [Fact]
    public async Task InsufficientStockExport_ReturnsWorkbookWithSkuFirst()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/insufficient-stock/export?department=Z9&sortBy=sku&sortDirection=asc");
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
            Assert.Contains("SKU No.", strings);
            Assert.Contains("Department", strings);
            Assert.Contains("On Hand", strings);
            Assert.Contains("Insufficient", strings);
            Assert.Contains(SkuShort, strings);
        }

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = XDocument.Parse(await sheetReader.ReadToEndAsync());
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        // Header plus the two qualifying rows.
        Assert.Equal(3, sheetXml.Descendants(ns + "row").Count());
    }
}
