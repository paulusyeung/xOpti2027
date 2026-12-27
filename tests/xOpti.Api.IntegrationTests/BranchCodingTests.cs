using System.Net;
using System.Text.Json;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class BranchCodingTests(ApiPostgresFixture fixture)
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
    public async Task BranchCoding_CreatesReadsUpdatesAndRejectsDuplicates()
    {
        var code = Guid.NewGuid().ToString("N")[..3].ToUpperInvariant();
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var payload = new
        {
            branchCode = code,
            branchName = "Test Optical",
            contactPerson = "Sunny Lai",
            jobTitle = "General Manager",
            address1 = "105 - 4231 Hazelbridge Way",
            address2 = "Suite 200",
            city = "Richmond",
            province = "BC",
            postalCode = "V6X3L7",
            country = "Canada",
            phone = "604.271-6016",
            fax = "604.270-9016",
            reason = "branch coding test",
        };

        var created = await BodyAsync(
            await manager.PostAsync("/api/v1/admin/branches", payload),
            factory, HttpStatusCode.Created);
        Assert.Equal(code, created.GetProperty("branchCode").GetString());
        Assert.Equal("Test Optical", created.GetProperty("branchName").GetString());
        Assert.Equal("Sunny Lai", created.GetProperty("contactPerson").GetString());
        Assert.Equal("105 - 4231 Hazelbridge Way", created.GetProperty("address1").GetString());

        var detail = await BodyAsync(
            await manager.GetAsync($"/api/v1/admin/branches/{code}"), factory, HttpStatusCode.OK);
        Assert.Equal("V6X3L7", detail.GetProperty("postalCode").GetString());
        Assert.Equal("604.270-9016", detail.GetProperty("fax").GetString());

        var page = await BodyAsync(
            await manager.GetAsync($"/api/v1/admin/branches?search={code}"), factory, HttpStatusCode.OK);
        Assert.Equal(code, Assert.Single(page.GetProperty("items").EnumerateArray())
            .GetProperty("branchCode").GetString());

        var updated = await BodyAsync(
            await manager.PutAsync($"/api/v1/admin/branches/{code}", payload with { branchName = "Updated Optical" }),
            factory, HttpStatusCode.OK);
        Assert.Equal("Updated Optical", updated.GetProperty("branchName").GetString());

        var duplicate = await manager.PostAsync("/api/v1/admin/branches", payload);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }
}
