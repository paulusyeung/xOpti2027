using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class SalesByCategoryReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZG', 'ZTEST DEPT')
            ON CONFLICT (department_code) DO UPDATE SET
                department_name = EXCLUDED.department_name;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZG', 'ZF', 'ZTEST CLASS')
            ON CONFLICT (department, class_code) DO UPDATE SET
                class_name = EXCLUDED.class_name;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZG', 'ZF', '99', 'ZSALESCAT')
            ON CONFLICT (department_code, class_code, category_code) DO UPDATE SET
                category_name = EXCLUDED.category_name;
            INSERT INTO public.category_summary (department_code, class_code, category_code,
                year, month, first_date_of_month, qty_sold, amt_sold,
                amt_cost_of_goods_sold, qty_restocked, amt_restocked)
            VALUES ('ZG', 'ZF', '99', 2020, 1, '2020-01-01', 3, 300.00, 100.00, 1, 50.00),
                   ('ZG', 'ZF', '99', 2020, 2, '2020-02-01', 1, 100.00, 25.00, 0, 0.00)
            ON CONFLICT (department_code, class_code, category_code, year, month, first_date_of_month)
            DO UPDATE SET
                qty_sold = EXCLUDED.qty_sold,
                amt_sold = EXCLUDED.amt_sold,
                amt_cost_of_goods_sold = EXCLUDED.amt_cost_of_goods_sold,
                qty_restocked = EXCLUDED.qty_restocked,
                amt_restocked = EXCLUDED.amt_restocked;
            """;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static int FindRow(
        IReadOnlyList<JsonElement> rows, string kind, string label) =>
        rows.ToList().FindIndex(row =>
            row.GetProperty("rowKind").GetString() == kind
            && row.GetProperty("goodsAndServices").GetString() == label);

    [Fact]
    public async Task SalesByCategory_ListsMonthlyBreakoutsAndGrandTotal()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-by-category"));
        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var totalMargin = body.GetProperty("totalMargin").GetDecimal();
        Assert.True(totalMargin > 0);

        var januaryHeader = FindRow(rows, "monthHeader", "January, 2020");
        Assert.True(januaryHeader >= 0);
        var januaryDetail = rows[januaryHeader + 1];
        Assert.Equal("detail", januaryDetail.GetProperty("rowKind").GetString());
        Assert.Equal("ZSALESCAT - ZTEST CLASS",
            januaryDetail.GetProperty("goodsAndServices").GetString());
        Assert.Equal(4m, januaryDetail.GetProperty("quantity").GetDecimal());
        Assert.Equal(350.00m, januaryDetail.GetProperty("sales").GetDecimal());
        Assert.Equal(100.00m, januaryDetail.GetProperty("cost").GetDecimal());
        Assert.Equal(250.00m, januaryDetail.GetProperty("margin").GetDecimal());
        Assert.Equal(Math.Round(250m / totalMargin * 100m, 2),
            januaryDetail.GetProperty("grossMarginPercent").GetDecimal());

        var januaryMonthly = rows[januaryHeader + 2];
        Assert.Equal("monthly", januaryMonthly.GetProperty("rowKind").GetString());
        Assert.Equal("January, 2020", januaryMonthly.GetProperty("goodsAndServices").GetString());
        Assert.Equal(4m, januaryMonthly.GetProperty("quantity").GetDecimal());
        Assert.Equal(350.00m, januaryMonthly.GetProperty("sales").GetDecimal());
        Assert.Equal(250.00m, januaryMonthly.GetProperty("margin").GetDecimal());

        var februaryHeader = FindRow(rows, "monthHeader", "February, 2020");
        Assert.True(februaryHeader > januaryHeader);
        var februaryDetail = rows[februaryHeader + 1];
        Assert.Equal("detail", februaryDetail.GetProperty("rowKind").GetString());
        Assert.Equal(1m, februaryDetail.GetProperty("quantity").GetDecimal());
        Assert.Equal(75.00m, februaryDetail.GetProperty("margin").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("goodsAndServices").GetString());
        Assert.Equal(body.GetProperty("totalQuantity").GetDecimal(),
            grandTotal.GetProperty("quantity").GetDecimal());
        Assert.Equal(body.GetProperty("totalSales").GetDecimal(),
            grandTotal.GetProperty("sales").GetDecimal());
        Assert.Equal(body.GetProperty("totalCost").GetDecimal(),
            grandTotal.GetProperty("cost").GetDecimal());
        Assert.Equal(totalMargin, grandTotal.GetProperty("margin").GetDecimal());
        Assert.Equal(100m, grandTotal.GetProperty("grossMarginPercent").GetDecimal());
    }

    [Fact]
    public async Task SalesByCategory_ExcelExportHasMonthlyColumnsAndTotals()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-by-category/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        var workbook = await reader.ReadToEndAsync();
        Assert.Contains("Sales by Category", workbook);
        Assert.Single(archive.Entries, entry => entry.FullName.StartsWith("xl/worksheets/"));

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Goods and Services", strings);
        Assert.Contains("% in Gross Margin", strings);
        Assert.Contains("ZSALESCAT - ZTEST CLASS", strings);
        Assert.Contains("January, 2020", strings);
        Assert.Contains("Grand Total", strings);
    }
}
