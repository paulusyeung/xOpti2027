using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class SlowMovementReportTests(ApiPostgresFixture fixture)
{
    private const string OldSku = "ZSLOW0000001";
    private const string BoundarySku = "ZSLOW0000002";
    private const string RecentSku = "ZSLOW0000003";
    private const string NeverIssuedSku = "ZSLOW0000004";
    private const string FutureSku = "ZSLOW0000005";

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
            VALUES ('ZW', 'Slow DEPARTMENT') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZW', 'W8', 'Slow CLASS')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZW', 'W8', 'W6', 'Slow CATEGORY')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.material (material_code, material_description)
            VALUES ('W4', 'Slow MATERIAL') ON CONFLICT (material_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZW01', 'Slow SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, material_code, model, color, size,
                qty_total_on_hand, average_cost, diameter, sphere, cylinder, base_curve,
                date_last_issued)
            VALUES
                ('ZSLOW0000001', 'ZW', 'W8', 'W6', 'ZW01', 'ZW01', 'W4', 'OLD-MODEL', 'BLK', '52',
                    2, 60.72, 50, -1.5, -0.25, 8.2, CURRENT_DATE - 31),
                ('ZSLOW0000002', 'ZW', 'W8', 'W6', 'ZW01', 'ZW01', 'W4', 'BOUNDARY-MODEL', '', '',
                    1, 10.00, 0, 0, 0, 0, CURRENT_DATE - 30),
                ('ZSLOW0000003', 'ZW', 'W8', 'W6', 'ZW01', 'ZW01', 'W4', 'RECENT-MODEL', '', '',
                    1, 10.00, 0, 0, 0, 0, CURRENT_DATE - 29),
                ('ZSLOW0000004', 'ZW', 'W8', 'W6', 'ZW01', 'ZW01', 'W4', 'NEVER-MODEL', '', '',
                    0, 10.50, 0, 0, 0, 0, NULL),
                ('ZSLOW0000005', 'ZW', 'W8', 'W6', 'ZW01', 'ZW01', 'W4', 'FUTURE-MODEL', '', '',
                    1, 10.00, 0, 0, 0, 0, CURRENT_DATE + 1)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                supplier_code = EXCLUDED.supplier_code,
                brand_code = EXCLUDED.brand_code,
                material_code = EXCLUDED.material_code,
                model = EXCLUDED.model,
                qty_total_on_hand = EXCLUDED.qty_total_on_hand,
                average_cost = EXCLUDED.average_cost,
                date_last_issued = EXCLUDED.date_last_issued;
            """;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<List<JsonElement>> SeededRowsAsync(TestClient client, long days)
    {
        var rows = new List<JsonElement>();
        for (var page = 1; page <= 100; page++)
        {
            var body = await BodyAsync(await client.GetAsync(
                $"/api/v1/admin/inventory-reports/slow-movement?days={days}"
                + $"&page={page}&pageSize=200&sortBy=sku&sortDirection=asc"));
            rows.AddRange(body.GetProperty("items").EnumerateArray()
                .Where(row => row.GetProperty("sku").GetString()?.StartsWith("ZSLOW") == true));
            var total = body.GetProperty("totalCount").GetInt32();
            if (page * 200 >= total) break;
        }
        return rows;
    }

    private static HashSet<string> Skus(IEnumerable<JsonElement> rows) =>
        rows.Select(row => row.GetProperty("sku").GetString()!).ToHashSet();

    [Fact]
    public async Task SlowMovement_UsesStrictCutoffAndAllowsAnyDaysValue()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var thirtyDays = await SeededRowsAsync(manager, 30);
        Assert.Equal(new[] { OldSku, NeverIssuedSku }, Skus(thirtyDays).OrderBy(sku => sku).ToArray());

        var old = thirtyDays.Single(row => row.GetProperty("sku").GetString() == OldSku);
        Assert.Equal("Slow DEPARTMENT", old.GetProperty("departmentName").GetString());
        Assert.Equal("Slow CLASS", old.GetProperty("className").GetString());
        Assert.Equal("Slow CATEGORY", old.GetProperty("categoryName").GetString());
        Assert.Equal("ZW01", old.GetProperty("brandCode").GetString());
        Assert.Equal("OLD-MODEL", old.GetProperty("model").GetString());
        Assert.Equal("Slow SUPPLIER", old.GetProperty("supplierName").GetString());
        Assert.Equal("BLK", old.GetProperty("color").GetString());
        Assert.Equal("52", old.GetProperty("size").GetString());
        Assert.Equal("Slow MATERIAL", old.GetProperty("materialDescription").GetString());
        Assert.Equal(50, old.GetProperty("diameter").GetDouble());
        Assert.Equal(-1.5, old.GetProperty("sphere").GetDouble());
        Assert.Equal(-0.25, old.GetProperty("cylinder").GetDouble());
        Assert.Equal(8.2, old.GetProperty("baseCurve").GetDouble());
        Assert.Equal(2, old.GetProperty("qtyOnHand").GetInt32());
        Assert.Equal(60.72m, old.GetProperty("unitCost").GetDecimal());
        Assert.Equal(121.44m, old.GetProperty("totalCost").GetDecimal());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", old.GetProperty("lastIssued").GetString());

        var neverIssued = thirtyDays.Single(row => row.GetProperty("sku").GetString() == NeverIssuedSku);
        Assert.Equal(JsonValueKind.Null, neverIssued.GetProperty("lastIssued").ValueKind);

        // Values outside the legacy 0-150 range, including zero and negative
        // values, are accepted instead of being rejected.
        Assert.Equal(
            new[] { OldSku, BoundarySku, RecentSku, NeverIssuedSku },
            Skus(await SeededRowsAsync(manager, 0)).OrderBy(sku => sku).ToArray());
        Assert.Equal(
            new[] { NeverIssuedSku },
            Skus(await SeededRowsAsync(manager, 9999)).OrderBy(sku => sku).ToArray());
        Assert.Equal(
            new[] { OldSku, BoundarySku, RecentSku, NeverIssuedSku },
            Skus(await SeededRowsAsync(manager, -1)).OrderBy(sku => sku).ToArray());
    }

    [Fact]
    public async Task SlowMovement_ExcelExportHasSkuFirstWithCutoffSubtitle()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/slow-movement/export?days=9999&sortBy=sku&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        var workbook = await reader.ReadToEndAsync();
        Assert.Contains("Slow Movement Listing", workbook);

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
        Assert.Contains("SKU No.", strings);
        Assert.Contains("LSaleDate", strings);
        Assert.Contains(NeverIssuedSku, strings);
        Assert.DoesNotContain(RecentSku, strings);
        Assert.DoesNotContain(FutureSku, strings);

        var cutoff = DateOnly.FromDateTime(DateTime.Today).AddDays(-9999);
        var subtitle = "No Sales on or after "
            + cutoff.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture)
            + " (9999 days ago "
            + DateOnly.FromDateTime(DateTime.Today).ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture)
            + ")";
        Assert.Contains(subtitle, strings);
    }
}
