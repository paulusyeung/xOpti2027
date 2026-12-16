using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class OlapSalesByLspReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZP', 'OLAP LSP Dept') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('ZP', 'DF', 'OLAP LSP Class') ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('ZP', 'DF', '98', 'OLAP LSP Category')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.supplier (supplier_code, supplier_name)
            VALUES ('ZOL2', 'OLAP LSP SUPPLIER') ON CONFLICT (supplier_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZOLC', 'OLAP LSP BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost, model, color, size)
            VALUES ('ZOLSP01', 'ZP', 'DF', '98', 'ZOL2', 'ZOLC', 0, 0, 'MODEL-L', 'BLU', '55')
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                supplier_code = EXCLUDED.supplier_code,
                brand_code = EXCLUDED.brand_code,
                model = EXCLUDED.model,
                color = EXCLUDED.color,
                size = EXCLUDED.size;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_sale, tax_a, tax_b, total_amount,
                previous_paid, this_paid, customer_id)
            VALUES
                ('ZPCTRL01', 'RC', 'RC97000001', '2025-09-17', 'SA97000001', '0', 180.00, 0.00, 0.00, 180.00, 0.00, 180.00, 0),
                ('ZPCTRL02', 'RS', 'RS97000001', '2025-09-17', 'RC97000001', '0', -75.00, 0.00, 0.00, -75.00, 0.00, -75.00, 0),
                ('ZPCTRL03', 'RS', 'RS97000002', '2025-09-17', 'SA97000002', '0', 50.00, 0.00, 0.00, 50.00, 0.00, 50.00, 0),
                ('ZPCTRL04', 'RC', 'RC97000002', '2025-09-17', 'SA97000003', '0', 10.00, 0.00, 0.00, 10.00, 0.00, 10.00, 0),
                ('ZPCTRL05', 'RC', 'RC97000003', '2025-08-31', 'SA97000004', '0', 999.00, 0.00, 0.00, 999.00, 0.00, 999.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, unit_lsp, amount)
            VALUES
                ('ZPCTRL01', 'RC', 'RC97000001', '2025-09-17', 1, 'ZOLSP01', 2, 10.00, 40.00, 150.00),
                ('ZPCTRL01', 'RC', 'RC97000001', '2025-09-17', 2, 'ZOLSP01', 1, 10.00, 12.00, 30.00),
                ('ZPCTRL02', 'RS', 'RS97000001', '2025-09-17', 1, 'ZOLSP01', -1, 10.00, 40.00, -75.00),
                ('ZPCTRL03', 'RS', 'RS97000002', '2025-09-17', 1, 'ZOLSP01', 1, 10.00, 40.00, 50.00),
                ('ZPCTRL05', 'RC', 'RC97000003', '2025-08-31', 1, 'ZOLSP01', 5, 10.00, 40.00, 999.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                unit_lsp = EXCLUDED.unit_lsp,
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
    public async Task OlapSalesByLsp_ReturnsLegacySaleLinesForDateRange()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/olap-sales-by-lsp"
            + "?dateFrom=2025-09-01&dateTo=2025-09-30"));
        Assert.False(body.GetProperty("truncated").GetBoolean());
        Assert.Equal(20000, body.GetProperty("rowCap").GetInt32());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        // Two RC lines plus the RS refund against RC; the RS against an
        // SA order, the detail-less RC header, and the October line
        // are all excluded.
        Assert.Equal(3, rows.Length);
        Assert.Equal(2m, rows.Sum(row => row.GetProperty("qty").GetDecimal()));
        Assert.Equal(52.00m, rows.Sum(row => row.GetProperty("lsp").GetDecimal()));
        Assert.Equal(105.00m, rows.Sum(row => row.GetProperty("sales").GetDecimal()));
        Assert.Equal(53.00m, rows.Sum(row => row.GetProperty("margin").GetDecimal()));

        var first = rows[0];
        Assert.Equal("OLAP LSP Dept", first.GetProperty("department").GetString());
        Assert.Equal("OLAP LSP Class", first.GetProperty("class").GetString());
        Assert.Equal("OLAP LSP Category", first.GetProperty("category").GetString());
        Assert.Equal("OLAP LSP SUPPLIER", first.GetProperty("supplier").GetString());
        Assert.Equal("OLAP LSP BRAND", first.GetProperty("brand").GetString());
        Assert.Equal("MODEL-L", first.GetProperty("model").GetString());
        Assert.Equal("BLU", first.GetProperty("color").GetString());
        Assert.Equal("55", first.GetProperty("size").GetString());
        Assert.Equal(2025, first.GetProperty("year").GetInt32());
        Assert.Equal(9, first.GetProperty("month").GetInt32());
        Assert.Equal(3, first.GetProperty("quarter").GetInt32());
        Assert.Equal(2, first.GetProperty("qty").GetInt32());
        Assert.Equal(80.00m, first.GetProperty("lsp").GetDecimal());
        Assert.Equal(150.00m, first.GetProperty("sales").GetDecimal());
        Assert.Equal(70.00m, first.GetProperty("margin").GetDecimal());

        var refund = rows[^1];
        Assert.Equal(-75.00m, refund.GetProperty("sales").GetDecimal());
        Assert.Equal(-35.00m, refund.GetProperty("margin").GetDecimal());
    }
}
