using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InventorySpecialPurchaseTests(ApiPostgresFixture fixture)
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
            VALUES ('GL', 'FM', 'Frame'), ('GL', 'SS', 'SunGlasses')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('GL', 'FM', '10', 'Non-Bonus'), ('GL', 'FM', '11', 'Bonus'),
                   ('GL', 'FM', '12', 'LOCAL')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZP02', 'PURCHASE BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZPURCH001', 'GL', 'FM', '11', '0001', 'ZP02', 0, 0),
                   ('ZPURCH002', 'GL', 'FM', '12', '0001', 'ZP02', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry)
            VALUES ('ZPCTRL01', 'SR', 'ZPURCH01', '2019-06-15 00:00:00')
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, amount, unit_cost)
            VALUES ('ZPCTRL01', 'SR', 'ZPURCH01', '2019-06-15 00:00:00', 1, 'ZPURCH001', 5, 250.75, 50.15),
                   ('ZPCTRL01', 'SR', 'ZPURCH01', '2019-06-15 00:00:00', 2, 'ZPURCH002', 3, 99.30, 33.10)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                amount = EXCLUDED.amount,
                unit_cost = EXCLUDED.unit_cost;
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
    public async Task SpecialPurchase_ProvidesThreeTabsForTheSelectedDates()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/special-purchase"
            + "?dateFrom=2019-01-01&dateTo=2019-12-31&includeLocal=true"));
        Assert.Equal(new[] { "together", "separately", "brands" },
            body.GetProperty("tabs").EnumerateArray()
                .Select(tab => tab.GetProperty("key").GetString()).ToArray());
        Assert.Equal(new[] { "Frame + Sun Glasses", "Frame / Sun Glasses", "Brands" },
            body.GetProperty("tabs").EnumerateArray()
                .Select(tab => tab.GetProperty("title").GetString()).ToArray());
        Assert.False(body.GetProperty("includeLsp").GetBoolean());

        var together = Tab(body, "together");
        Assert.Contains(together.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "12");
        Assert.Equal(5m, Value(together, "Total", "11", "*** Quantity"));
        Assert.Equal(250.75m, Value(together, "Total", "11", "$ Dollars Cost"));
        Assert.Equal(3m, Value(together, "Total", "12", "*** Quantity"));
        Assert.Equal(99.30m, Value(together, "Total", "12", "$ Dollars Cost"));
        Assert.Equal(8m, Value(together, "Total", "ALL", "*** Quantity"));
        Assert.Equal(350.05m, Value(together, "Total", "ALL", "$ Dollars Cost"));
        Assert.Equal(2, together.GetProperty("rows").EnumerateArray().Count());
        Assert.DoesNotContain("$ Dollars LSP",
            together.GetProperty("rows").EnumerateArray()
                .Select(row => row.GetProperty("measure").GetString()));

        var separately = Tab(body, "separately");
        Assert.Contains(separately.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "FM|11");
        Assert.Contains(separately.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "FM|T");
        Assert.Contains(separately.GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("name").GetString() == "Grand Total");

        var brands = Tab(body, "brands");
        Assert.Equal(8m, Value(brands, "PURCHASE BRAND", "ALL", "*** Quantity"));
        Assert.Equal(350.05m, Value(brands, "PURCHASE BRAND", "ALL", "$ Dollars Cost"));
        Assert.Equal("Total", brands.GetProperty("rows").EnumerateArray()
            .Last().GetProperty("rowName").GetString());

        var withoutLocal = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/special-purchase"
            + "?dateFrom=2019-01-01&dateTo=2019-12-31&includeLocal=false"));
        Assert.DoesNotContain(Tab(withoutLocal, "together")
            .GetProperty("columns").EnumerateArray(),
            column => column.GetProperty("code").GetString() == "12");
        Assert.Equal(5m, Value(Tab(withoutLocal, "together"), "Total", "ALL", "*** Quantity"));

        var outsideRange = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/special-purchase"
            + "?dateFrom=2020-01-01&dateTo=2020-12-31"));
        Assert.Equal(0m, Value(Tab(outsideRange, "together"), "Total", "ALL", "*** Quantity"));
    }

    [Fact]
    public async Task SpecialPurchase_ExcelExportHasThreeWorksheets()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/special-purchase/export"
            + "?dateFrom=2019-01-01&dateTo=2019-12-31&includeLocal=true");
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
        Assert.Contains("Inventory Special Purchase Analysis", strings);
        Assert.Contains("$ Dollars Cost", strings);
        Assert.Contains("PURCHASE BRAND", strings);
        Assert.DoesNotContain("$ Dollars LSP", strings);
    }
}
