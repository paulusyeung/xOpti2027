using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class OrderPlannerTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> SignInAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    private async Task<string> SeedAsync(string status)
    {
        var suffix = Random.Shared.Next(100000, 999999).ToString();
        var tx = "SA" + suffix;
        var customerId = Random.Shared.Next(600000, 699999);
        await using var seed = fixture.NewContext();
        await seed.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.customer (id, full_name, home_phone)
            VALUES ({customerId}, 'Planner Customer', '6045550100')
            ON CONFLICT (id) DO UPDATE SET full_name = EXCLUDED.full_name,
                home_phone = EXCLUDED.home_phone;
            INSERT INTO public.staff (staff_code, staff_full_name, security_level, date_hired, sin)
            VALUES ('PLN1', 'Virginia Cheung', 5, CURRENT_TIMESTAMP, '000000001')
            ON CONFLICT (staff_code) DO UPDATE SET staff_full_name = EXCLUDED.staff_full_name;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                customer_id, second_date, particulars, status, total_amount)
            VALUES ('00009998', 'SA', {tx}, '2026-12-05', {customerId}, '2026-12-20',
                '1 PAIR TRIAL LENS', {status}, 125.5000);
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ({tx}, 1, 'PLN1');
            """);
        return tx;
    }

    [Fact]
    public async Task Planner_ReturnsOrdersInRangeWithStatusAndStaff()
    {
        var tx = await SeedAsync("1");
        using var manager = await SignInAsync();

        var response = await manager.GetAsync(
            "/api/v1/sales/orders/planner?from=2026-12-01&to=2026-12-31&statuses=0,1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var order = body.RootElement.EnumerateArray().Single(row =>
            row.GetProperty("orderNumber").GetString() == tx);
        Assert.Equal("Confirmed", order.GetProperty("statusText").GetString());
        Assert.Equal("Virginia Cheung", order.GetProperty("staff").GetString());
        Assert.Equal("Planner Customer", order.GetProperty("customerName").GetString());
        Assert.Equal("6045550100", order.GetProperty("homePhone").GetString());
        Assert.Equal("1 PAIR TRIAL LENS", order.GetProperty("particular").GetString());

        var voided = await manager.GetAsync(
            "/api/v1/sales/orders/planner?from=2026-12-01&to=2026-12-31&statuses=2");
        using var voidedBody = JsonDocument.Parse(await voided.Content.ReadAsStringAsync());
        Assert.DoesNotContain(voidedBody.RootElement.EnumerateArray(), row =>
            row.GetProperty("orderNumber").GetString() == tx);
    }
}
