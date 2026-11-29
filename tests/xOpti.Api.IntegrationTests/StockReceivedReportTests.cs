using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockReceivedReportTests(ApiPostgresFixture fixture)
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
        var suffix = Random.Shared.Next(10000000, 99999999).ToString();
        var tx = "SR" + suffix;
        await using var seed = fixture.NewContext();
        await seed.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                status, ref_number, total_cost, tax_a, other_charges, total_amount, total_qty)
            VALUES ('00009996', 'SR', {tx}, '2022-05-28', '0', '289143',
                67.0000, 0.0000, 1.4900, 68.4900, 1);
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_amount, unit_cost, unit_lsp, amount)
            VALUES ('00009996', 'SR', {tx}, '2022-05-28', 1, 'SRTTEST001',
                1, 0.0000, 28.0000, 28.0000, 28.0000);
            """);
        return tx;
    }

    [Fact]
    public async Task Print_ReturnsStockReceivedPdf()
    {
        var tx = await SeedAsync();
        using var manager = await SignInAsync();

        var response = await manager.PostAsync(
            "/api/v1/special-reports/stock-received/print", new
            {
                transactionNumber = tx[2..],
                reason = "report test",
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"{tx}-stock-received.pdf",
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
            $"/api/v1/special-reports/stock-received/preview?txNumber={tx}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.NotNull(disposition);
        Assert.Equal("inline", disposition.DispositionType);
        Assert.Contains($"{tx}-stock-received.pdf", disposition.ToString());
    }

    [Fact]
    public async Task Print_UnknownJournal_ReturnsDomainError()
    {
        using var manager = await SignInAsync();

        var response = await manager.PostAsync(
            "/api/v1/special-reports/stock-received/print", new
            {
                transactionNumber = "99999999",
                reason = "report test",
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("No stock received journal found", await response.Content.ReadAsStringAsync());
    }
}
