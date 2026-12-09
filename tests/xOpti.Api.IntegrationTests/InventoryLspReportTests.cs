using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InventoryLspReportTests(ApiPostgresFixture fixture)
{
    private const string SkuOne = "ZLSP0000001";
    private const string SkuZero = "ZLSP0000002";
    private const string SkuRecent = "ZLSP0000003";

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
            VALUES ('ZS', 'LSP DEPARTMENT') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZS', 'S8', 'LSP CLASS'), ('ZS', 'S7', 'OLD LSP CLASS')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZS', 'S8', 'S6', 'LSP CATEGORY'), ('ZS', 'S7', 'S5', 'OLD LSP CATEGORY')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZS01', 'LSP BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.material (material_code, material_description)
            VALUES ('Z3', 'LSP MATERIAL') ON CONFLICT (material_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZS01', 'LSP SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, material_code, model, color, size,
                qty_total_on_hand, date_last_received)
            VALUES
                ('ZLSP0000001', 'ZS', 'S8', 'S6', 'ZS01', 'ZS01', 'Z3', 'LSP-MODEL', 'BLK', '52', 2, '2020-01-15'),
                ('ZLSP0000002', 'ZS', 'S8', 'S6', 'ZS01', 'ZS01', 'Z3', 'ZERO-MODEL', '', '', 0, NULL),
                ('ZLSP0000003', 'ZS', 'S7', 'S5', 'ZS01', 'ZS01', 'Z3', 'OLD-MODEL', '', '', 3, '2023-05-10')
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
                date_last_received = EXCLUDED.date_last_received;

            INSERT INTO public.retail_price (sku, least_selling_price, retail_price)
            VALUES
                ('ZLSP0000001', 60.72, 120),
                ('ZLSP0000002', 10.5, 20),
                ('ZLSP0000003', 3.33, 10)
            ON CONFLICT (sku) DO UPDATE SET least_selling_price = EXCLUDED.least_selling_price;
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
        $"/api/v1/admin/inventory-reports/lsp?department=ZS&pageSize=200&sortBy=sku&sortDirection=asc{extra}";

    [Fact]
    public async Task InventoryLsp_AppliesFiltersAndProjectsLeastSellingPrice()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(Base()));
        Assert.Equal(3, Skus(body).Count);
        var row = body.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("sku").GetString() == SkuOne);
        Assert.Equal("LSP DEPARTMENT", row.GetProperty("departmentName").GetString());
        Assert.Equal("LSP CLASS", row.GetProperty("className").GetString());
        Assert.Equal("LSP CATEGORY", row.GetProperty("categoryName").GetString());
        Assert.Equal("ZS01", row.GetProperty("brandCode").GetString());
        Assert.Equal("LSP SUPPLIER", row.GetProperty("supplierName").GetString());
        Assert.Equal("LSP-MODEL", row.GetProperty("model").GetString());
        Assert.Equal("BLK", row.GetProperty("color").GetString());
        Assert.Equal("52", row.GetProperty("size").GetString());
        Assert.Equal("LSP MATERIAL", row.GetProperty("materialDescription").GetString());
        Assert.Equal("2020-01-15", row.GetProperty("lastReceived").GetString());
        Assert.Equal(2, row.GetProperty("qtyOnHand").GetInt32());
        Assert.Equal(60.72m, row.GetProperty("unitLsp").GetDecimal());
        Assert.Equal(121.44m, row.GetProperty("totalLsp").GetDecimal());

        var nonZero = await BodyAsync(await manager.GetAsync(Base("&excludeZero=true")));
        Assert.Equal(new[] { SkuOne, SkuRecent }, Skus(nonZero).OrderBy(sku => sku).ToArray());

        var byDate = await BodyAsync(await manager.GetAsync(Base("&lastReceivedBefore=2021-01-01")));
        Assert.Equal(new[] { SkuOne }, Skus(byDate).ToArray());

        var byClass = await BodyAsync(await manager.GetAsync(Base("&class=S7")));
        Assert.Equal(new[] { SkuRecent }, Skus(byClass).ToArray());

        var paged = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/lsp?department=ZS&page=2&pageSize=1&sortBy=sku&sortDirection=asc"));
        Assert.Equal(3, paged.GetProperty("totalCount").GetInt32());
        Assert.Single(paged.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task InventoryLsp_ExcelExportHasSingleWorksheetWithMergedTitle()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/lsp/export?department=ZS&excludeZero=true&sortBy=sku&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Inventory Listing By LSP", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:K1", sheetXml);
        Assert.Contains("A2:K2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Unit LSP", strings);
        Assert.Contains("Total LSP", strings);
        Assert.Contains("SKU No.", strings);
        Assert.Contains(SkuOne, strings);
    }
}
