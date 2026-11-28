using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class PrescriptionByTxReportTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> SignInAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    private async Task<string> SeedAsync()
    {
        var suffix = Random.Shared.Next(100000, 999999).ToString();
        var tx = "SA" + suffix;
        var customerId = Random.Shared.Next(200000, 299999);
        await using var seed = fixture.NewContext();
        await seed.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.customer (id, full_name, last_name, first_name, home_phone)
            VALUES ({customerId}, 'Rx Tx Customer', 'CUSTOMER', 'RX', '5554321')
            ON CONFLICT (id) DO NOTHING;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                customer_id, status, total_sale, total_amount, total_qty)
            VALUES ('00009996', 'SA', {tx}, '2022-09-03', {customerId}, '0',
                100.0000, 100.0000, 1);
            """);
        return tx;
    }

    [Fact]
    public async Task Print_ReturnsPrescriptionPdfForReference()
    {
        var tx = await SeedAsync();
        using var manager = await SignInAsync();

        var response = await manager.PostAsync(
            "/api/v1/special-reports/prescription-by-tx/print", new
            {
                referenceNumber = tx,
                reason = "report test",
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("prescription.pdf",
            response.Content.Headers.ContentDisposition?.FileNameStar ?? string.Empty);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task Preview_ReturnsPdfInlineWithDescriptiveFileName()
    {
        var tx = await SeedAsync();
        using var manager = await SignInAsync();

        var response = await manager.GetAsync(
            $"/api/v1/special-reports/prescription-by-tx/preview?referenceNumber={tx}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.NotNull(disposition);
        Assert.Equal("inline", disposition.DispositionType);
        Assert.Contains("prescription.pdf", disposition.ToString());
    }

    [Fact]
    public async Task Print_UnknownReference_ReturnsDomainError()
    {
        using var manager = await SignInAsync();

        var response = await manager.PostAsync(
            "/api/v1/special-reports/prescription-by-tx/print", new
            {
                referenceNumber = "SA99999999",
                reason = "report test",
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("No prescription found", await response.Content.ReadAsStringAsync());
    }
}
