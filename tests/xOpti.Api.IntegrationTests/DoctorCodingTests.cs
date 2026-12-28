using System.Net;
using System.Text.Json;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class DoctorCodingTests(ApiPostgresFixture fixture)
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
    public async Task DoctorCoding_CreatesReadsAndUpdatesLegacyFields()
    {
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var payload = new
        {
            name = "Coding Doctor",
            address = "1220-2929 BARNET HWY",
            cityCode = 1,
            province = "BC",
            country = "CA",
            phone = "9423273",
            postalCode = "V3B5R5",
            fax = "9423274",
            emergency = "9423275",
            reason = "doctor coding test",
        };

        var created = await BodyAsync(
            await manager.PostAsync("/api/v1/admin/doctors", payload),
            factory, HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal("Coding Doctor", created.GetProperty("name").GetString());
        Assert.Equal("9423274", created.GetProperty("fax").GetString());
        Assert.Equal("9423275", created.GetProperty("emergency").GetString());

        var detail = await BodyAsync(
            await manager.GetAsync($"/api/v1/admin/doctors/{id}"), factory, HttpStatusCode.OK);
        Assert.Equal("V3B5R5", detail.GetProperty("postalCode").GetString());
        Assert.Equal(1, detail.GetProperty("cityCode").GetInt32());

        var updated = await BodyAsync(
            await manager.PutAsync($"/api/v1/admin/doctors/{id}",
                payload with { name = "Updated Coding Doctor", emergency = "9999999" }),
            factory, HttpStatusCode.OK);
        Assert.Equal("Updated Coding Doctor", updated.GetProperty("name").GetString());
        Assert.Equal("9999999", updated.GetProperty("emergency").GetString());
    }
}
