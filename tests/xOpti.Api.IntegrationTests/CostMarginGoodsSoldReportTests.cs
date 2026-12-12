using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class CostMarginGoodsSoldReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZG', 'ZCM DEPARTMENT'), ('ZA', 'Adj DEPARTMENT')
            ON CONFLICT (department_code) DO UPDATE SET department_name = EXCLUDED.department_name;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZG', 'ZF', 'ZCM CLASS'), ('ZA', 'A8', 'Adj CLASS')
            ON CONFLICT (department, class_code) DO UPDATE SET class_name = EXCLUDED.class_name;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZG', 'ZF', '99', 'ZCM CATEGORY'), ('ZA', 'A8', 'A6', 'ZLOCAL')
            ON CONFLICT (department_code, class_code, category_code) DO UPDATE SET
                category_name = EXCLUDED.category_name;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZCM1', 'ZBRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.material (material_code, material_description)
            VALUES ('ZM', 'ZCM MATERIAL') ON CONFLICT (material_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZCM1', 'ZCM SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, material_code, model, color, size,
                qty_total_on_hand, average_cost, diameter, sphere, cylinder, base_curve)
            VALUES
                ('ZCM0000001', 'ZG', 'ZF', '99', 'ZCM1', 'ZCM1', 'ZM', 'ZMODEL-1', 'BLK', '52',
                    0, 30.00, 50, -1.5, -0.25, 8.2),
                ('ZCM0000002', 'ZG', 'ZF', '99', 'ZCM1', 'ZCM1', 'ZM', 'ZMODEL-2', '', '',
                    0, 0.00, 0, 0, 0, 0),
                ('ZCM0000003', 'ZA', 'A8', 'A6', 'ZCM1', 'ZCM1', 'ZM', 'OTHER-MODEL', '', '',
                    0, 1.00, 0, 0, 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                supplier_code = EXCLUDED.supplier_code,
                brand_code = EXCLUDED.brand_code,
                material_code = EXCLUDED.material_code,
                model = EXCLUDED.model;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                customer_id)
            VALUES ('ZCMCTRL1', 'RC', 'ZCM0000001', '2021-01-15', 0),
                   ('ZCMCTRL2', 'RC', 'ZCM0000002', '2021-01-16', 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_amount, unit_cost, amount)
            VALUES
                ('ZCMCTRL1', 'RC', 'ZCM0000001', '2021-01-15', 1, 'ZCM0000001', 2, 50.00, 30.00, 100.00),
                ('ZCMCTRL1', 'RC', 'ZCM0000001', '2021-01-15', 2, 'ZCM0000002', 1, 75.00, 0.00, 75.00),
                ('ZCMCTRL2', 'RC', 'ZCM0000002', '2021-01-16', 1, 'ZCM0000003', 99, 1.00, 1.00, 99.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_amount = EXCLUDED.unit_amount,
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
    public async Task CostMargin_FiltersByDepartmentClassCategoryAndComputesPercent()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/cost-margin"
            + "?department=ZG&class=ZF&category=99&pageSize=200&sortBy=sku&sortDirection=asc"));
        Assert.Equal(2, body.GetProperty("totalCount").GetInt32());
        Assert.Equal(3m, body.GetProperty("totalQuantity").GetDecimal());
        Assert.Equal(175.00m, body.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(60.00m, body.GetProperty("totalCost").GetDecimal());
        Assert.Equal(115.00m, body.GetProperty("totalGrossMargin").GetDecimal());

        var rows = body.GetProperty("items").EnumerateArray().ToArray();
        var first = rows.Single(row => row.GetProperty("sku").GetString() == "ZCM0000001");
        Assert.Equal("ZCM DEPARTMENT", first.GetProperty("departmentName").GetString());
        Assert.Equal("ZCM CLASS", first.GetProperty("className").GetString());
        Assert.Equal("ZCM CATEGORY", first.GetProperty("categoryName").GetString());
        Assert.Equal("ZCM1", first.GetProperty("brandCode").GetString());
        Assert.Equal("ZMODEL-1", first.GetProperty("model").GetString());
        Assert.Equal("ZCM SUPPLIER", first.GetProperty("supplierName").GetString());
        Assert.Equal("BLK", first.GetProperty("color").GetString());
        Assert.Equal("52", first.GetProperty("size").GetString());
        Assert.Equal("ZCM MATERIAL", first.GetProperty("materialDescription").GetString());
        Assert.Equal(50, first.GetProperty("diameter").GetDouble());
        Assert.Equal(-1.5, first.GetProperty("sphere").GetDouble());
        Assert.Equal(-0.25, first.GetProperty("cylinder").GetDouble());
        Assert.Equal(8.2, first.GetProperty("baseCurve").GetDouble());
        Assert.Equal(2m, first.GetProperty("quantity").GetDecimal());
        Assert.Equal(100.00m, first.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(60.00m, first.GetProperty("totalCost").GetDecimal());
        Assert.Equal(40.00m, first.GetProperty("grossMargin").GetDecimal());
        Assert.Equal(34.78m, first.GetProperty("percentInTotalSales").GetDecimal());

        var allDepartments = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/cost-margin"
            + "?class=ZF&category=99&pageSize=200&sortBy=sku&sortDirection=asc"));
        Assert.Equal(2, allDepartments.GetProperty("totalCount").GetInt32());

        var options = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/cost-margin/options"));
        Assert.Contains(options.GetProperty("departments").EnumerateArray(),
            option => option.GetProperty("code").GetString() == "ZG");
        Assert.Contains(options.GetProperty("classes").EnumerateArray(),
            option => option.GetProperty("code").GetString() == "ZF"
                && option.GetProperty("parent").GetString() == "ZG");
        Assert.Contains(options.GetProperty("categories").EnumerateArray(),
            option => option.GetProperty("code").GetString() == "99"
                && option.GetProperty("parent").GetString() == "ZG/ZF");
    }

    [Fact]
    public async Task CostMargin_ExcelExportHasGrandTotalRow()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/cost-margin/export"
            + "?department=ZG&class=ZF&category=99&sortBy=sku&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Cost and Margin Goods Sold", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:S1", sheetXml);
        Assert.Contains("A2:S2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Department Code like 'ZG' and Class Code like 'ZF' and Category Code like '99'", strings);
        Assert.Contains("ZCM0000001", strings);
        Assert.Contains("Grand Total", strings);
    }
}
