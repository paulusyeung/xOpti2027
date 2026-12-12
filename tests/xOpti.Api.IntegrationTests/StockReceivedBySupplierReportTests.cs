using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockReceivedBySupplierReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZA', 'Adj DEPARTMENT') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZA', 'A8', 'Adj CLASS')
            ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZA', 'A8', 'A6', 'ZLOCAL')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZA01', 'ZBRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZBS1', 'ZBONE SUPPLIER'), ('ZBS2', 'ZBSECOND SUPPLIER')
            ON CONFLICT (supplier_code) DO UPDATE SET supplier_name = EXCLUDED.supplier_name;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZSA1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;

            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES
                ('ZSB0000001', 'ZA', 'A8', 'A6', 'ZBS1', 'ZA01', 0, 0),
                ('ZSB0000002', 'ZA', 'A8', 'A6', 'ZBS1', 'ZA01', 0, 0),
                ('ZSB0000005', 'ZA', 'A8', 'A6', 'ZBS2', 'ZA01', 0, 0),
                ('ZSB0000004', 'ZA', 'A8', 'A6', 'ZBS1', 'ZA01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                supplier_code = EXCLUDED.supplier_code,
                brand_code = EXCLUDED.brand_code;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, tracking_number, supplier_code, total_cost, tax_a,
                other_charges, total_amount, customer_id)
            VALUES
                ('ZBCTRL01', 'SR', 'ZSB0000001', '2021-03-02', 'ZINV1', NULL, 'ZBS1', 296.00, 0, 15.00, 311.00, 0),
                ('ZBCTRL02', 'SR', 'ZSB0000002', '2021-03-02', NULL, 'ZPUR2', 'ZBS1', 0, 0, 0, 0, 0),
                ('ZBCTRL03', 'SR', 'ZSB0000003', '2021-03-05', 'ZINV3', NULL, 'ZBS2', 10.00, 0, 2.00, 12.00, 0),
                ('ZBCTRL04', 'SR', 'ZSB0000004', '2021-04-05', NULL, NULL, 'ZBS1', 99.00, 0, 0, 99.00, 0),
                ('ZBCTRL05', 'RJ', 'ZRB0000001', '2021-03-02', NULL, NULL, 'ZBS1', 99.00, 0, 0, 99.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                tracking_number = EXCLUDED.tracking_number,
                supplier_code = EXCLUDED.supplier_code,
                total_cost = EXCLUDED.total_cost,
                other_charges = EXCLUDED.other_charges,
                total_amount = EXCLUDED.total_amount;

            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZSB0000001', 1, 'ZSA1'), ('ZSB0000002', 1, 'ZSA1'),
                   ('ZSB0000003', 1, 'ZSA1'), ('ZSB0000004', 1, 'ZSA1'),
                   ('ZRB0000001', 1, 'ZSA1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;

            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_lsp, unit_cost, amount)
            VALUES
                ('ZBCTRL01', 'SR', 'ZSB0000001', '2021-03-02', 1, 'ZSB0000001', 1, 296.00, 296.00, 296.00),
                ('ZBCTRL02', 'SR', 'ZSB0000002', '2021-03-02', 1, 'ZSB0000002', 1, 0.00, 148.00, 0.00),
                ('ZBCTRL03', 'SR', 'ZSB0000003', '2021-03-05', 1, 'ZSB0000005', 2, 5.00, 6.00, 10.00),
                ('ZBCTRL04', 'SR', 'ZSB0000004', '2021-04-05', 1, 'ZSB0000004', 99, 1.00, 1.00, 99.00),
                ('ZBCTRL05', 'RJ', 'ZRB0000001', '2021-03-02', 1, 'ZSB0000001', 99, 1.00, 1.00, 99.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_lsp = EXCLUDED.unit_lsp,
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
    public async Task StockReceivedBySupplier_ProvidesDetailAndSummaryTabs()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-received-by-supplier"
            + "?dateFrom=2021-03-01&dateTo=2021-03-31"));
        Assert.Equal(4m, body.GetProperty("totalQuantity").GetDecimal());
        Assert.Equal(306.00m, body.GetProperty("totalNetPurchase").GetDecimal());
        Assert.Equal(17.00m, body.GetProperty("totalFreight").GetDecimal());
        Assert.Equal(323.00m, body.GetProperty("totalGrossPurchase").GetDecimal());

        var detailRows = body.GetProperty("detailRows").EnumerateArray().ToArray();
        var seededKinds = detailRows
            .Where(row => row.GetProperty("receivedNumber").GetString()?.StartsWith("ZSB") == true
                || row.GetProperty("supplierName").GetString()?.StartsWith("ZBONE") == true
                || row.GetProperty("supplierName").GetString()?.StartsWith("ZBSECOND") == true)
            .Select(row => row.GetProperty("rowKind").GetString())
            .ToArray();
        Assert.Contains("supplier", seededKinds);
        Assert.Contains("header", seededKinds);
        Assert.Contains("detail", seededKinds);
        Assert.Contains("daily", seededKinds);
        Assert.Contains("supplierTotal", seededKinds);

        var detail = detailRows.First(row =>
            row.GetProperty("rowKind").GetString() == "detail"
            && row.GetProperty("sku").GetString() == "ZSB0000001");
        Assert.Equal("ZLOCAL - ZSB0000001/ZBRAND", detail.GetProperty("particular").GetString());
        Assert.Equal("ZBONE SUPPLIER", detail.GetProperty("supplierName").GetString());

        var supplierTotal = detailRows.First(row =>
            row.GetProperty("rowKind").GetString() == "supplierTotal"
            && row.GetProperty("supplierName").GetString() == "ZBONE SUPPLIER");
        Assert.Equal(2m, supplierTotal.GetProperty("quantity").GetDecimal());
        Assert.Equal(296.00m, supplierTotal.GetProperty("netPurchase").GetDecimal());
        Assert.Equal(15.00m, supplierTotal.GetProperty("freight").GetDecimal());
        Assert.Equal(311.00m, supplierTotal.GetProperty("grossPurchase").GetDecimal());

        var summary = body.GetProperty("summaryRows").EnumerateArray().ToArray();
        var seededSummary = summary.Where(row =>
            row.GetProperty("supplierName").GetString()?.StartsWith("ZB") == true).ToArray();
        Assert.Equal(2, seededSummary.Length);
        Assert.Equal("ZBONE SUPPLIER", seededSummary[0].GetProperty("supplierName").GetString());
        Assert.Equal(296.00m, seededSummary[0].GetProperty("netPurchase").GetDecimal());
        Assert.Equal("ZBSECOND SUPPLIER", seededSummary[1].GetProperty("supplierName").GetString());
        Assert.Equal(2m, seededSummary[1].GetProperty("quantity").GetDecimal());
        Assert.Equal(12.00m, seededSummary[1].GetProperty("grossPurchase").GetDecimal());

        var filtered = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-received-by-supplier"
            + "?dateFrom=2021-03-01&dateTo=2021-03-31&supplierCode=ZBS2"));
        Assert.Equal("ZBSECOND SUPPLIER", filtered.GetProperty("supplierName").GetString());
        Assert.Equal(2m, filtered.GetProperty("totalQuantity").GetDecimal());
        Assert.Single(filtered.GetProperty("summaryRows").EnumerateArray()
            .Where(row => row.GetProperty("supplierName").GetString()?.StartsWith("ZB") == true));
    }

    [Fact]
    public async Task StockReceivedBySupplier_ExcelExportHasDetailAndSummarySheets()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/stock-received-by-supplier/export"
            + "?dateFrom=2021-03-01&dateTo=2021-03-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        var workbook = await reader.ReadToEndAsync();
        Assert.Contains("Detail", workbook);
        Assert.Contains("Summary", workbook);

        var stringsEntry = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(stringsEntry);
        using var stringsReader = new StreamReader(stringsEntry!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Stock Received (By Supplier)", strings);
        Assert.Contains("Stock Received (By Supplier) Summary", strings);
        Assert.Contains("ZSB0000001", strings);
        Assert.Contains("ZBSECOND SUPPLIER", strings);
        Assert.Contains("Grand Total", strings);
    }
}
