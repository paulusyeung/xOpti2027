using System.Net;
using System.Text;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class DailyClosingReportTests(ApiPostgresFixture fixture)
{
    [Fact]
    public async Task PdfEndpoints_GenerateAllFourReportsForTheRequestedDate()
    {
        using var manager = new TestClient(new XOptiApiFactory(fixture));
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var date = new DateOnly(2021, 6, 15);
        var reports = new[]
        {
            ("daily-cash-receipts", "daily-cash-receipts"),
            ("sales-return-journal", "sales-return-journal"),
            ("receipts-report", "receipts-report"),
            ("orders-by-date", "orders-report-by-date"),
        };

        foreach (var (id, filePrefix) in reports)
        {
            var response = await manager.GetAsync(
                $"/api/v1/admin/pos/daily-closing/{id}/pdf?date={date:yyyy-MM-dd}");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains($"{filePrefix}-{date:yyyy-MM-dd}.pdf",
                response.Content.Headers.ContentDisposition?.FileNameStar ?? string.Empty);
            var bytes = await response.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        }
    }
}
