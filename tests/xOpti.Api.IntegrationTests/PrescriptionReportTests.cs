using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class PrescriptionReportTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> SignInAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    private async Task<int> SeedCustomerAsync()
    {
        var id = Random.Shared.Next(300000, 399999);
        await using var seed = fixture.NewContext();
        await seed.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.customer (id, full_name, last_name, first_name, home_phone, biz_phone)
            VALUES ({id}, 'Rx Test Customer', 'CUSTOMER', 'RX', NULL, '5551234')
            ON CONFLICT (id) DO NOTHING;
            """);
        return id;
    }

    [Fact]
    public async Task CustomerSearch_FindsByPhoneOrName()
    {
        var id = await SeedCustomerAsync();
        using var manager = await SignInAsync();

        var byPhone = await manager.GetAsync(
            "/api/v1/special-reports/prescription/customers?phone=5551234");
        Assert.Equal(HttpStatusCode.OK, byPhone.StatusCode);
        using var phoneBody = JsonDocument.Parse(await byPhone.Content.ReadAsStringAsync());
        Assert.Contains(phoneBody.RootElement.EnumerateArray(),
            row => row.GetProperty("id").GetInt32() == id);

        var byName = await manager.GetAsync(
            "/api/v1/special-reports/prescription/customers?fullName=Rx%20Test");
        Assert.Equal(HttpStatusCode.OK, byName.StatusCode);
        using var nameBody = JsonDocument.Parse(await byName.Content.ReadAsStringAsync());
        Assert.Contains(nameBody.RootElement.EnumerateArray(),
            row => row.GetProperty("id").GetInt32() == id);

        var lowerCase = await manager.GetAsync(
            "/api/v1/special-reports/prescription/customers?fullName=rx%20test%20customer");
        Assert.Equal(HttpStatusCode.OK, lowerCase.StatusCode);
        using var lowerBody = JsonDocument.Parse(await lowerCase.Content.ReadAsStringAsync());
        Assert.Contains(lowerBody.RootElement.EnumerateArray(),
            row => row.GetProperty("id").GetInt32() == id);
    }

    [Fact]
    public async Task Print_ReturnsPrescriptionPdf()
    {
        var id = await SeedCustomerAsync();
        using var manager = await SignInAsync();

        var response = await manager.PostAsync("/api/v1/special-reports/prescription/print", new
        {
            customerId = id,
            reason = "report test",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"customer-{id}-prescription.pdf",
            response.Content.Headers.ContentDisposition?.FileNameStar ?? string.Empty);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task Preview_ReturnsPdfInlineWithDescriptiveFileName()
    {
        var id = await SeedCustomerAsync();
        using var manager = await SignInAsync();

        var response = await manager.GetAsync(
            $"/api/v1/special-reports/prescription/preview?customerId={id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.NotNull(disposition);
        Assert.Equal("inline", disposition.DispositionType);
        Assert.Contains($"customer-{id}-prescription.pdf", disposition.ToString());
    }
}
