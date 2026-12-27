using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class PaymentCodingTests(ApiPostgresFixture fixture)
{
    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response,
        XOptiApiFactory factory, params HttpStatusCode[] expected)
    {
        if (!expected.Contains(response.StatusCode))
        {
            var exceptions = string.Join("\n", factory.Logs.Snapshot()
                .Where(entry => entry.Exception is not null)
                .Select(entry => entry.Exception!.ToString()));
            Assert.Fail($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}\n{exceptions}");
        }
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task PaymentCoding_CreatesReadsUpdatesAndRejectsDuplicates()
    {
        string code;
        await using (var context = fixture.NewContext())
        {
            var existing = await context.PaymentMethods
                .Select(row => row.PaymentCode).ToListAsync();
            code = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
                .First(letter => !existing.Contains(letter.ToString())).ToString();
        }

        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var payload = new
        {
            code,
            nameLong = "Test Payment",
            nameShort = "TST",
            exchangeRate = 1.25d,
            alertLevel = 50m,
            reason = "payment coding test",
        };

        var created = await BodyAsync(
            await manager.PostAsync("/api/v1/admin/payment-methods", payload),
            factory, HttpStatusCode.Created);
        Assert.Equal(code, created.GetProperty("code").GetString());
        Assert.Equal("Test Payment", created.GetProperty("nameLong").GetString());
        Assert.Equal("TST", created.GetProperty("nameShort").GetString());
        Assert.Equal(50m, created.GetProperty("alertLevel").GetDecimal());

        var detail = await BodyAsync(
            await manager.GetAsync($"/api/v1/admin/payment-methods/{code}"),
            factory, HttpStatusCode.OK);
        Assert.Equal(1.25d, detail.GetProperty("exchangeRate").GetDouble());

        var page = await BodyAsync(
            await manager.GetAsync($"/api/v1/admin/payment-methods?search=Test%20Payment"),
            factory, HttpStatusCode.OK);
        Assert.Contains(page.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("code").GetString() == code);

        var updated = await BodyAsync(
            await manager.PutAsync($"/api/v1/admin/payment-methods/{code}",
                payload with { nameLong = "Updated Payment", alertLevel = 75m }),
            factory, HttpStatusCode.OK);
        Assert.Equal("Updated Payment", updated.GetProperty("nameLong").GetString());
        Assert.Equal(75m, updated.GetProperty("alertLevel").GetDecimal());

        var duplicate = await manager.PostAsync("/api/v1/admin/payment-methods", payload);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }
}
