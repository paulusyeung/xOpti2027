using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class OlapOrderInProgressReportTests(ApiPostgresFixture fixture)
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
            INSERT INTO public.customer (id, full_name, home_phone)
            VALUES (697001, 'ZOIP Customer', '6045550199'),
                   (697002, 'ZOIP No Phone', NULL)
            ON CONFLICT (id) DO UPDATE SET
                full_name = EXCLUDED.full_name,
                home_phone = EXCLUDED.home_phone;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_cost, total_sale, tax_a, tax_b, gross_sale,
                total_amount, previous_paid, this_paid, customer_id)
            VALUES
                ('ZOIPCTRL1', 'SA', 'ZOIP00001', '2030-05-10', 'ZOIP00001', '1', 300.00, 450.00, 25.00, 25.00, 500.00, 500.00, 0.00, 100.00, 697001),
                ('ZOIPCTRL2', 'SA', 'ZOIP00002', '2030-05-20', 'ZOIP00002', '1', 150.00, 250.50, 0.00, 0.00, 250.50, 250.50, 0.00, 0.00, 697002),
                ('ZOIPCTRL3', 'SA', 'ZOIP00003', '2030-05-15', 'ZOIP00003', '0', 100.00, 100.00, 0.00, 0.00, 100.00, 100.00, 0.00, 50.00, 697001),
                ('ZOIPCTRL4', 'SA', 'ZOIP00004', '2030-04-30', 'ZOIP00004', '1', 100.00, 100.00, 0.00, 0.00, 100.00, 100.00, 0.00, 0.00, 697001),
                ('ZOIPCTRL5', 'RC', 'ZOIP00005', '2030-05-12', 'ZOIP00005', '1', 100.00, 100.00, 0.00, 0.00, 100.00, 100.00, 0.00, 0.00, 697001)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                status = EXCLUDED.status,
                gross_sale = EXCLUDED.gross_sale,
                this_paid = EXCLUDED.this_paid,
                customer_id = EXCLUDED.customer_id;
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
    public async Task OlapOrderInProgress_ReturnsLegacyOpenOrdersForDateRange()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/olap-order-in-progress"
            + "?dateFrom=2030-05-01&dateTo=2030-05-31"));
        Assert.False(body.GetProperty("truncated").GetBoolean());
        Assert.Equal(20000, body.GetProperty("rowCap").GetInt32());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        // The two open SA orders in May; the closed SA order, the April
        // order and the RC receipt are all excluded.
        Assert.Equal(2, rows.Length);
        Assert.Equal(750.50m, rows.Sum(row => row.GetProperty("grossSale").GetDecimal()));
        Assert.Equal(100.00m, rows.Sum(row => row.GetProperty("deposit").GetDecimal()));
        Assert.Equal(650.50m, rows.Sum(row => row.GetProperty("balance").GetDecimal()));

        var first = rows[0];
        Assert.Equal("ZOIP Customer (H): 6045550199", first.GetProperty("customer").GetString());
        Assert.Equal("ZOIP00001", first.GetProperty("orderNo").GetString());
        Assert.Equal(2030, first.GetProperty("year").GetInt32());
        Assert.Equal(2, first.GetProperty("quarter").GetInt32());
        Assert.Equal(5, first.GetProperty("month").GetInt32());
        Assert.Equal("2030-05-10", first.GetProperty("day").GetString());
        Assert.Equal(500.00m, first.GetProperty("grossSale").GetDecimal());
        Assert.Equal(100.00m, first.GetProperty("deposit").GetDecimal());
        Assert.Equal(400.00m, first.GetProperty("balance").GetDecimal());

        // concat_ws skips a missing phone number, as the legacy view does.
        Assert.Equal("ZOIP No Phone", rows[1].GetProperty("customer").GetString());
    }
}
