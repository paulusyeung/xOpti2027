using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class DailyCashReceiptsReportTests(ApiPostgresFixture fixture)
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
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZSA1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;

            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, payment_link, previous_paid, total_sale, tax_a, tax_b,
                total_amount, customer_id)
            VALUES
                ('ZDCTRL01', 'RC', 'ZDC0000001', '2021-06-15', 'SA0001', 2, 20.00, 100.00, 10.00, 0, 110.00, 0),
                ('ZDCTRL02', 'SA', 'ZDC0000002', '2021-06-15', NULL, 1, 0, 50.00, 5.00, 0, 55.00, 0),
                ('ZDCTRL03', 'RS', 'ZDC0000003', '2021-06-16', 'RC9999', 1, 0, -30.00, -3.00, 0, -33.00, 0),
                ('ZDCTRL04', 'RC', 'ZDC0000004', '2021-07-01', NULL, 1, 0, 99.00, 0, 0, 99.00, 0),
                ('ZDCTRL05', 'SR', 'ZDC0000099', '2021-06-15', NULL, 1, 0, 99.00, 0, 0, 99.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                payment_link = EXCLUDED.payment_link,
                previous_paid = EXCLUDED.previous_paid,
                total_sale = EXCLUDED.total_sale,
                tax_a = EXCLUDED.tax_a,
                tax_b = EXCLUDED.tax_b,
                total_amount = EXCLUDED.total_amount;

            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZDC0000001', 1, 'ZSA1'), ('ZDC0000002', 1, 'ZSA1'),
                   ('ZDC0000003', 1, 'ZSA1'), ('ZDC0000004', 1, 'ZSA1'),
                   ('ZDC0000099', 1, 'ZSA1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;

            INSERT INTO public.tx_payment (tx_number, payment_line_no, type, total_this_pay)
            VALUES ('ZDC0000001', 1, 'C', 30.00),
                   ('ZDC0000001', 2, 'K', 80.00),
                   ('ZDC0000002', 1, 'C', 20.00),
                   ('ZDC0000003', 1, 'C', -33.00),
                   ('ZDC0000004', 1, 'C', 99.00),
                   ('ZDC0000099', 1, 'C', 99.00)
            ON CONFLICT (tx_number, payment_line_no, type) DO UPDATE SET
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
    public async Task DailyCashReceipts_AppliesCrystalSalesTaxAndDepositFormulas()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/daily-cash-receipts"
            + "?dateFrom=2021-06-01&dateTo=2021-06-30"));
        Assert.Equal(20.00m, body.GetProperty("totalSales").GetDecimal());
        Assert.Equal(7.00m, body.GetProperty("totalGst").GetDecimal());
        Assert.Equal(0m, body.GetProperty("totalPst").GetDecimal());
        Assert.Equal(77.00m, body.GetProperty("totalGrossSales").GetDecimal());
        Assert.Equal(20.00m, body.GetProperty("totalDepositToSales").GetDecimal());
        Assert.Equal(77.00m, body.GetProperty("totalBalanceReceived").GetDecimal());
        Assert.Equal(20.00m, body.GetProperty("totalDepositReceived").GetDecimal());
        Assert.Equal(97.00m, body.GetProperty("totalRow").GetDecimal());
        Assert.Equal(70.00m, body.GetProperty("netSales").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var invoice = rows.First(row =>
            row.GetProperty("rowKind").GetString() == "detail"
            && row.GetProperty("invoiceNumber").GetString() == "* ZDC0000001"
            && row.GetProperty("particulars").GetString() == "Split payment of 1/2");
        Assert.Equal("SA0001", invoice.GetProperty("orderNumber").GetString());
        Assert.Equal("ZSA1", invoice.GetProperty("staffCode").GetString());
        Assert.Equal("Split payment of 1/2", invoice.GetProperty("particulars").GetString());
        Assert.Equal(0m, invoice.GetProperty("sales").GetDecimal());
        Assert.Equal(10.00m, invoice.GetProperty("gst").GetDecimal());
        Assert.Equal(110.00m, invoice.GetProperty("grossSales").GetDecimal());
        Assert.Equal(20.00m, invoice.GetProperty("depositToSales").GetDecimal());
        Assert.Equal(30.00m, invoice.GetProperty("balanceReceived").GetDecimal());

        var order = rows.First(row =>
            row.GetProperty("rowKind").GetString() == "detail"
            && row.GetProperty("orderNumber").GetString() == "* ZDC0000002");
        Assert.Equal(50.00m, order.GetProperty("sales").GetDecimal());
        Assert.Equal(0m, order.GetProperty("gst").GetDecimal());
        Assert.Equal(20.00m, order.GetProperty("depositReceived").GetDecimal());

        var refund = rows.First(row =>
            row.GetProperty("rowKind").GetString() == "detail"
            && row.GetProperty("invoiceNumber").GetString() == "RC9999");
        Assert.Equal("Refund/Restock No.ZDC0000003", refund.GetProperty("particulars").GetString());
        Assert.Equal(-30.00m, refund.GetProperty("sales").GetDecimal());
        Assert.Equal(-3.00m, refund.GetProperty("gst").GetDecimal());
        Assert.Equal(-33.00m, refund.GetProperty("grossSales").GetDecimal());
        Assert.Equal(-33.00m, refund.GetProperty("balanceReceived").GetDecimal());

        var daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2021-06-15");
        Assert.Equal(50.00m, daily.GetProperty("sales").GetDecimal());
        Assert.Equal(110.00m, daily.GetProperty("grossSales").GetDecimal());
        Assert.Equal(130.00m, daily.GetProperty("rowTotal").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("particulars").GetString());
        Assert.Equal(97.00m, grandTotal.GetProperty("rowTotal").GetDecimal());
    }

    [Fact]
    public async Task DailyCashReceipts_ExcelExportHasNetSalesFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/daily-cash-receipts/export"
            + "?dateFrom=2021-06-01&dateTo=2021-06-30");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Daily Cash Receipts", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:L1", sheetXml);
        Assert.Contains("A2:L2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between 2021-06-01 and 2021-06-30", strings);
        Assert.Contains("HST", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("Sales Amounts (excluding all taxes) : 70.00", strings);
    }
}
