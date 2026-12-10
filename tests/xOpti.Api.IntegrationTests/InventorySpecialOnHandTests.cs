using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InventorySpecialOnHandTests(ApiPostgresFixture fixture)
{
    private const string Sku = "ZSPECIAL001";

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
            VALUES ('GL', 'FM', 'Frame'), ('GL', 'SS', 'SunGlasses')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('GL', 'FM', '10', 'Non-Bonus'), ('GL', 'FM', '11', 'Bonus'),
                   ('GL', 'FM', '12', 'LOCAL')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZS02', 'SPECIAL BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZSPECIAL001', 'GL', 'FM', '11', '0001', 'ZS02', 2, 10),
                   ('ZSPECIAL002', 'GL', 'FM', '12', '0001', 'ZS02', 3, 20)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code,
                qty_total_on_hand = EXCLUDED.qty_total_on_hand,
                average_cost = EXCLUDED.average_cost;
            INSERT INTO public.retail_price (sku, least_selling_price)
            VALUES ('ZSPECIAL001', 60.72)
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

    private static JsonElement Tab(JsonElement body, string key) =>
        body.GetProperty("tabs").EnumerateArray()
            .Single(tab => tab.GetProperty("key").GetString() == key);

    private static decimal Value(JsonElement tab, string row, string column, string measure)
    {
        foreach (var line in tab.GetProperty("rows").EnumerateArray())
        {
            if (line.GetProperty("rowName").GetString() != row
                || line.GetProperty("measure").GetString() != measure) continue;
            return line.GetProperty("values").GetProperty(column).GetDecimal();
        }
        return decimal.MinValue;
    }

    [Fact]
    public async Task SpecialOnHand_ProvidesThreeTabsWithLegacyColumns()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/special-on-hand?includeLocal=true&includeLsp=true"));
        Assert.Equal(new[] { "together", "separately", "brands" },
            body.GetProperty("tabs").EnumerateArray()
                .Select(tab => tab.GetProperty("key").GetString()).ToArray());
        Assert.Equal(new[] { "Frame + Sun Glasses", "Frame / Sun Glasses", "Brands" },
            body.GetProperty("tabs").EnumerateArray()
                .Select(tab => tab.GetProperty("title").GetString()).ToArray());

        var together = Tab(body, "together");
        Assert.Contains(together.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "11");
        Assert.Contains(together.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "12");
        Assert.Equal(2m, Value(together, "Total", "11", "*** Quantity"));
        Assert.Equal(20m, Value(together, "Total", "11", "$ Dollars Cost"));
        Assert.Equal(121.44m, Value(together, "Total", "11", "$ Dollars LSP"));

        var separately = Tab(body, "separately");
        Assert.Contains(separately.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "FM|11");
        Assert.Contains(separately.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "FM|T");
        Assert.Contains(separately.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("name").GetString() == "Grand Total");

        var brands = Tab(body, "brands");
        Assert.Equal(2m, Value(brands, "SPECIAL BRAND", "FM|11", "*** Quantity"));
        Assert.Equal("Total", brands.GetProperty("rows").EnumerateArray()
            .Last().GetProperty("rowName").GetString());

        var withoutLocal = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/special-on-hand?includeLocal=false"));
        Assert.DoesNotContain(Tab(withoutLocal, "together")
            .GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "12");
    }

    [Fact]
    public async Task SpecialOnHand_ExcelExportHasThreeWorksheets()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/special-on-hand/export?includeLocal=true&includeLsp=true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        var workbook = await reader.ReadToEndAsync();
        Assert.Contains("Frame + Sun Glasses", workbook);
        Assert.Contains("Frame  Sun Glasses", workbook); // '/' invalid in Excel sheet names
        Assert.Contains("Brands", workbook);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Grand Total", strings);
        Assert.Contains("$ Dollars LSP", strings);
        Assert.Contains("SPECIAL BRAND", strings);
    }
}
