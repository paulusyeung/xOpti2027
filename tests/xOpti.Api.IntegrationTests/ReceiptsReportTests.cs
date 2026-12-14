using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class ReceiptsReportTests(ApiPostgresFixture fixture)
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
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, payment_link, previous_paid, total_sale, tax_a, tax_b,
                total_amount, customer_id)
            VALUES
                ('ZRCTRL01', 'RC', 'RC93000001', '2024-07-17', 'SA93000001', 1, 50.00, 0, 0, 0, 380.00, 0),
                ('ZRCTRL02', 'SA', 'SA93000002', '2024-07-17', 'RC93000002', 1, 0, 0, 0, 0, 140.00, 0),
                ('ZRCTRL03', 'RS', 'RS93000003', '2024-07-18', 'RC93000003', 1, 0, 0, 0, 0, -200.00, 0),
                ('ZRCTRL04', 'SA', 'SA93000004', '2024-07-17', NULL, 2, 0, 0, 0, 0, 150.00, 0),
                ('ZRCTRL05', 'RC', 'RC93000005', '2024-07-17', NULL, 1, 0, 0, 0, 0, 100.00, 0),
                ('ZRCTRL06', 'WC', 'WC93000006', '2024-07-17', NULL, 1, 0, 0, 0, 0, 100.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                payment_link = EXCLUDED.payment_link,
                previous_paid = EXCLUDED.previous_paid,
                total_amount = EXCLUDED.total_amount;
            INSERT INTO public.payment_methods (payment_code, payment_name_short, payment_name_long)
            VALUES ('0', 'CAS', 'CASH'), ('1', 'VIS', 'VISA'), ('2', 'MC', 'MC'), ('3', 'AMX', 'Amex')
            ON CONFLICT (payment_code) DO NOTHING;
            INSERT INTO public.tx_payment (tx_number, payment_line_no, type,
                amount_tender, eq_amount, total_this_pay)
            VALUES ('RC93000001', 1, '2', 330.00, 330.00, 330.00),
                   ('SA93000002', 1, '3', 140.00, 140.00, 140.00),
                   ('RS93000003', 1, '2', -200.00, -200.00, -200.00),
                   ('SA93000004', 1, '0', 100.00, 100.00, 100.00),
                   ('SA93000004', 2, '1', 50.00, 50.00, 50.00),
                   ('WC93000006', 1, '2', 100.00, 100.00, 100.00)
            ON CONFLICT (tx_number, payment_line_no, type) DO UPDATE SET
                amount_tender = EXCLUDED.amount_tender,
                eq_amount = EXCLUDED.eq_amount,
                total_this_pay = EXCLUDED.total_this_pay;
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
    public async Task Receipts_AppliesCrystalDepositAndBalanceFormulas()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/receipts"
            + "?dateFrom=2024-07-01&dateTo=2024-07-31"));
        Assert.Equal(50.00m, body.GetProperty("totalDepositToSales").GetDecimal());
        Assert.Equal(130.00m, body.GetProperty("totalBalanceReceived").GetDecimal());
        Assert.Equal(290.00m, body.GetProperty("totalDepositReceived").GetDecimal());
        Assert.Equal(420.00m, body.GetProperty("totalRow").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(5, details.Length);

        var invoice = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString() == "* RC93000001");
        Assert.Equal("   SA93000001", invoice.GetProperty("orderNumber").GetString());
        Assert.Equal(50.00m, invoice.GetProperty("depositToSales").GetDecimal());
        Assert.Equal(330.00m, invoice.GetProperty("balanceReceived").GetDecimal());
        Assert.Equal(0m, invoice.GetProperty("depositReceived").GetDecimal());
        Assert.Equal(330.00m, invoice.GetProperty("rowTotal").GetDecimal());

        var order = details.Single(row =>
            row.GetProperty("orderNumber").GetString() == "* SA93000002");
        Assert.Equal("   RC93000002", order.GetProperty("invoiceNumber").GetString());
        Assert.Equal(140.00m, order.GetProperty("depositReceived").GetDecimal());
        Assert.Equal(140.00m, order.GetProperty("rowTotal").GetDecimal());

        var refund = details.Single(row =>
            row.GetProperty("particulars").GetString() == "Refund Invoice as per RS93000003");
        Assert.Equal(-200.00m, refund.GetProperty("balanceReceived").GetDecimal());
        Assert.Equal(-200.00m, refund.GetProperty("rowTotal").GetDecimal());

        var splitSecond = details.Single(row =>
            row.GetProperty("particulars").GetString() == "Spilt payment of 2/2");
        Assert.Equal(50.00m, splitSecond.GetProperty("depositReceived").GetDecimal());

        var methodTotal = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "paymentMethodTotal"
            && row.GetProperty("particulars").GetString() == "MC"
            && row.GetProperty("rowTotal").GetDecimal() == 330.00m);
        Assert.Equal(330.00m, methodTotal.GetProperty("balanceReceived").GetDecimal());

        var daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2024-07-17");
        Assert.Equal(50.00m, daily.GetProperty("depositToSales").GetDecimal());
        Assert.Equal(330.00m, daily.GetProperty("balanceReceived").GetDecimal());
        Assert.Equal(290.00m, daily.GetProperty("depositReceived").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("particulars").GetString());
        Assert.Equal(420.00m, grandTotal.GetProperty("rowTotal").GetDecimal());

        // Excluded: no payment row (RC93000005) and non-RC/RS/SA type
        // (WC93000006, stored under a WC number).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("invoiceNumber").GetString()!.Contains("RC93000005")
            || row.GetProperty("invoiceNumber").GetString()!.Contains("WC93000006"));

        var summary = body.GetProperty("summaryRows").EnumerateArray().ToArray();
        var amex = summary.Single(row =>
            row.GetProperty("rowKind").GetString() == "detail"
            && row.GetProperty("depositMethod").GetString() == "Amex");
        Assert.Equal("2024-07-17", amex.GetProperty("date").GetString());
        Assert.Equal(140.00m, amex.GetProperty("originalTender").GetDecimal());
        Assert.Equal(140.00m, amex.GetProperty("equivalentAmounts").GetDecimal());
        Assert.Equal(0m, amex.GetProperty("changeAmounts").GetDecimal());
        Assert.Equal(140.00m, amex.GetProperty("netEquivalentTender").GetDecimal());

        var summaryTotal = summary[^1];
        Assert.Equal("total", summaryTotal.GetProperty("rowKind").GetString());
        Assert.Equal(420.00m, summaryTotal.GetProperty("originalTender").GetDecimal());
        Assert.Equal(420.00m, summaryTotal.GetProperty("netEquivalentTender").GetDecimal());
    }

    [Fact]
    public async Task Receipts_ExcelExportHasDetailAndSummarySheets()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/receipts/export"
            + "?dateFrom=2024-07-01&dateTo=2024-07-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        var workbook = await reader.ReadToEndAsync();
        Assert.Contains("Receipts Report", workbook);
        Assert.Contains("Tender Summary", workbook);

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:H1", sheetXml);
        Assert.Contains("A2:H2", sheetXml);

        // Tender Summary mirrors the Crystal cross-tab: Date rows,
        // one column per payment method (4 methods + Total here).
        var summarySheet = archive.GetEntry("xl/worksheets/sheet2.xml");
        Assert.NotNull(summarySheet);
        using var summaryReader = new StreamReader(summarySheet!.Open());
        var summaryXml = await summaryReader.ReadToEndAsync();
        Assert.Contains("A1:F1", summaryXml);
        Assert.Contains("A2:F2", summaryXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between 2024-07-01 and 2024-07-31", strings);
        Assert.Contains("Spilt payment of 2/2", strings);
        Assert.Contains("Refund Invoice as per RS93000003", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("Net Equivalent Tender", strings);
        // Stacked cross-tab cell for MC on 2024-07-17 (Original /
        // Equivalent / Change / Net on separate lines in one cell).
        Assert.Contains("330.00\n330.00\n0.00\n330.00", strings);
    }
}
