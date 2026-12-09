using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InventoryShortReportTests(ApiPostgresFixture fixture)
{
    private const string SkuOne = "ZSHORT0000001";
    private const string SkuZero = "ZSHORT0000002";
    private const string SkuRecent = "ZSHORT0000003";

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
            VALUES ('ZT', 'Short DEPARTMENT') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZT', 'T8', 'Short CLASS'), ('ZT', 'T7', 'OLD Short CLASS')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZT', 'T8', 'T6', 'Short CATEGORY'), ('ZT', 'T7', 'T5', 'OLD Short CATEGORY')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZT01', 'Short BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.material (material_code, material_description)
            VALUES ('Z4', 'Short MATERIAL') ON CONFLICT (material_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZT01', 'Short SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, material_code, model, color, size,
                qty_total_on_hand, average_cost, diameter, sphere, cylinder, base_curve,
                date_last_received)
            VALUES
                ('ZSHORT0000001', 'ZT', 'T8', 'T6', 'ZT01', 'ZT01', 'Z4', 'Short-MODEL', 'BLK', '52',
                    2, 60.72, 50, -1.5, -0.25, 8.2, '2020-01-15'),
                ('ZSHORT0000002', 'ZT', 'T8', 'T6', 'ZT01', 'ZT01', 'Z4', 'ZERO-MODEL', '', '',
                    0, 10.5, 0, 0, 0, 0, NULL),
                ('ZSHORT0000003', 'ZT', 'T7', 'T5', 'ZT01', 'ZT01', 'Z4', 'OLD-MODEL', '', '',
                    3, 3.33, 48, 0, -1, 8, '2023-05-10')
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
                qty_total_on_hand = EXCLUDED.qty_total_on_hand,
                average_cost = EXCLUDED.average_cost,
                diameter = EXCLUDED.diameter,
                sphere = EXCLUDED.sphere,
                cylinder = EXCLUDED.cylinder,
                base_curve = EXCLUDED.base_curve,
                date_last_received = EXCLUDED.date_last_received;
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
        $"/api/v1/admin/inventory-reports/short?department=ZT&pageSize=200&sortBy=sku&sortDirection=asc{extra}";

    [Fact]
    public async Task InventoryShort_AppliesFiltersAndProjectsAverageCost()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(Base()));
        Assert.Equal(3, Skus(body).Count);
        var row = body.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("sku").GetString() == SkuOne);
        Assert.Equal("Short DEPARTMENT", row.GetProperty("departmentName").GetString());
        Assert.Equal("Short CLASS", row.GetProperty("className").GetString());
        Assert.Equal("Short CATEGORY", row.GetProperty("categoryName").GetString());
        Assert.Equal("ZT01", row.GetProperty("brandCode").GetString());
        Assert.Equal("Short SUPPLIER", row.GetProperty("supplierName").GetString());
        Assert.Equal("Short-MODEL", row.GetProperty("model").GetString());
        Assert.Equal("BLK", row.GetProperty("color").GetString());
        Assert.Equal("52", row.GetProperty("size").GetString());
        Assert.Equal("Short MATERIAL", row.GetProperty("materialDescription").GetString());
        Assert.Equal(50, row.GetProperty("diameter").GetDouble());
        Assert.Equal(-1.5, row.GetProperty("sphere").GetDouble());
        Assert.Equal(-0.25, row.GetProperty("cylinder").GetDouble());
        Assert.Equal(8.2, row.GetProperty("baseCurve").GetDouble());
        Assert.Equal("2020-01-15", row.GetProperty("lastReceived").GetString());
        Assert.Equal(2, row.GetProperty("qtyOnHand").GetInt32());
        Assert.Equal(60.72m, row.GetProperty("unitCost").GetDecimal());
        Assert.Equal(121.44m, row.GetProperty("totalCost").GetDecimal());

        var nonZero = await BodyAsync(await manager.GetAsync(Base("&excludeZero=true")));
        Assert.Equal(new[] { SkuOne, SkuRecent }, Skus(nonZero).OrderBy(sku => sku).ToArray());

        var byDate = await BodyAsync(await manager.GetAsync(Base("&lastReceivedBefore=2021-01-01")));
        Assert.Equal(new[] { SkuOne }, Skus(byDate).ToArray());

        var byClass = await BodyAsync(await manager.GetAsync(Base("&class=T7")));
        Assert.Equal(new[] { SkuRecent }, Skus(byClass).ToArray());

        var paged = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/short?department=ZT&page=2&pageSize=1&sortBy=sku&sortDirection=asc"));
        Assert.Equal(3, paged.GetProperty("totalCount").GetInt32());
        Assert.Single(paged.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task InventoryShort_ExcelExportHasSingleWorksheetWithMergedTitle()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/short/export?department=ZT&excludeZero=true&sortBy=sku&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Inventory Listing Short", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:R1", sheetXml);
        Assert.Contains("A2:R2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Unit Cost", strings);
        Assert.Contains("Total Cost", strings);
        Assert.Contains("SKU No.", strings);
        Assert.Contains(SkuOne, strings);
    }
}
