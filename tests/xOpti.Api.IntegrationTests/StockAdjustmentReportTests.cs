using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockAdjustmentReportTests(ApiPostgresFixture fixture)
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
        var tx = "SJ" + suffix;
        await using var seed = fixture.NewContext();
        await seed.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                status, ref_number, particulars, total_sale, total_amount, total_qty)
            VALUES ('00009995', 'SJ', {tx}, '2022-05-27', '0', 'REF123', 'damaged in transit', 0, 0, 1);
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_amount, unit_cost, amount)
            VALUES ('00009995', 'SJ', {tx}, '2022-05-27', 1, 'SAJTEST001',
                2, 50.0000, 25.0000, 100.0000);
            """);
        return tx;
    }

    [Fact]
    public async Task Print_ReturnsStockAdjustmentPdf()
    {
        var tx = await SeedAsync();
        using var manager = await SignInAsync();

        var response = await manager.PostAsync(
            "/api/v1/special-reports/stock-adjustment/print", new
            {
                transactionNumber = tx[2..],
                reason = "report test",
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"{tx}-stock-adjustment.pdf",
            response.Content.Headers.ContentDisposition?.FileNameStar ?? string.Empty);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));

        await using var context = fixture.NewContext();
        var report = await new xOpti.Infrastructure.Repositories.EfStockAdjustmentStore(context)
            .GetAsync(tx, CancellationToken.None);
        Assert.NotNull(report);
        Assert.Equal("damaged in transit", report.Particulars);
        Assert.Equal("REF123", report.RefNumber);
        Assert.Equal("Draft", report.StatusText);
    }

    [Fact]
    public async Task Preview_ReturnsPdfInlineWithDescriptiveFileName()
    {
        var tx = await SeedAsync();
        using var manager = await SignInAsync();

        var response = await manager.GetAsync(
            $"/api/v1/special-reports/stock-adjustment/preview?txNumber={tx}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.NotNull(disposition);
        Assert.Equal("inline", disposition.DispositionType);
        Assert.Contains($"{tx}-stock-adjustment.pdf", disposition.ToString());
    }

    [Fact]
    public async Task Print_UnknownAdjustment_ReturnsDomainError()
    {
        using var manager = await SignInAsync();

        var response = await manager.PostAsync(
            "/api/v1/special-reports/stock-adjustment/print", new
            {
                transactionNumber = "99999999",
                reason = "report test",
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("No stock adjustment found", await response.Content.ReadAsStringAsync());
    }
}
