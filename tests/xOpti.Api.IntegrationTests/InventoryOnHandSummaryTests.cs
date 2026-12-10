using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InventoryOnHandSummaryTests(ApiPostgresFixture fixture)
{
    private const string Sku = "ZONHAND001";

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
            VALUES ('AC', 'Acessories'), ('GL', 'Glasses')
            ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('AC', 'ZZ', 'SUMMARY CLASS')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('AC', 'ZZ', 'Z9', 'SUMMARY CATEGORY')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZONHAND001', 'AC', 'ZZ', 'Z9', '0001', '0001', 2, 10)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                qty_total_on_hand = EXCLUDED.qty_total_on_hand,
                average_cost = EXCLUDED.average_cost;
            INSERT INTO public.retail_price (sku, least_selling_price)
            VALUES ('ZONHAND001', 60.72)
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

    private static decimal Value(JsonElement tab, string row, string measure, string column)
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
    public async Task OnHandSummary_ProvidesThreeCrossTabs()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/on-hand-summary"));
        Assert.Equal(3, body.GetProperty("tabs").GetArrayLength());
        Assert.Equal(new[] { "all", "accessories", "glasses" },
            body.GetProperty("tabs").EnumerateArray()
                .Select(tab => tab.GetProperty("key").GetString()).ToArray());

        var all = Tab(body, "all");
        Assert.Contains(all.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString()!.EndsWith("|ZZ")
                && column.GetProperty("name").GetString() == "SUMMARY CLASS");
        Assert.Equal(2m, Value(all, "Acessories", "*** Quantity", "AC|ZZ"));
        Assert.Equal(20m, Value(all, "Acessories", "$ Dollars Cost", "AC|ZZ"));
        Assert.False(body.GetProperty("includeLsp").GetBoolean());
        Assert.Equal("Grand Total", all.GetProperty("rows").EnumerateArray()
            .Last().GetProperty("rowName").GetString());

        var accessories = Tab(body, "accessories");
        Assert.Contains(accessories.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString()!.EndsWith("|Z9")
                && column.GetProperty("name").GetString() == "SUMMARY CATEGORY");
        Assert.Equal(2m, Value(accessories, "SUMMARY CLASS", "*** Quantity", "ZZ|Z9"));
        Assert.Equal("Total", accessories.GetProperty("rows").EnumerateArray()
            .Last().GetProperty("rowName").GetString());
        Assert.Equal("Total", Tab(body, "glasses").GetProperty("rows").EnumerateArray()
            .Last().GetProperty("rowName").GetString());

        var withLsp = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/on-hand-summary?includeLsp=true"));
        Assert.True(withLsp.GetProperty("includeLsp").GetBoolean());
        Assert.Equal(121.44m, Value(Tab(withLsp, "all"), "Acessories", "$ Dollars LSP", "AC|ZZ"));
    }

    [Fact]
    public async Task OnHandSummary_ExcelExportHasThreeWorksheets()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/on-hand-summary/export?includeLsp=true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        var workbook = await reader.ReadToEndAsync();
        Assert.Contains("All Sales Departments", workbook);
        Assert.Contains("Accessories", workbook);
        Assert.Contains("Glasses", workbook);

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:", sheetXml);
        Assert.Contains("A2:", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("SUMMARY CLASS", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("$ Dollars LSP", strings);
    }
}
