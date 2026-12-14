using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class SalesReturnJournalReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZSR1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, particulars, status, total_sale, tax_a, tax_b, gross_sale,
                previous_paid, this_paid, customer_id)
            VALUES
                ('ZSCTRL01', 'RS', 'RS94000001', '2024-08-17', 'RC94000001', 'OVERDUE CREDIT', '0', -178.57, -8.57, -12.86, -200.00, 0.00, -200.00, 0),
                ('ZSCTRL02', 'RS', 'RS94000002', '2024-08-17', 'SA94000002', 'USE OVERDUE CREDIT', '0', -339.29, -40.71, 0.00, -380.00, -50.00, -330.00, 0),
                ('ZSCTRL03', 'RS', 'RS94000003', '2024-08-18', 'SA94000003', 'VOID ORDER', '0', -40.00, 0.00, 0.00, -40.00, 0.00, -40.00, 0),
                ('ZSCTRL04', 'RS', 'RS94000004', '2009-08-17', 'RC94000004', 'OLD REFUND', '0', -90.00, -5.00, -2.00, -97.00, 0.00, -97.00, 0),
                ('ZSCTRL05', 'RC', 'RS94000005', '2024-08-17', 'RC94000005', 'NOT A RETURN', '0', -10.00, 0.00, 0.00, -10.00, 0.00, -10.00, 0),
                ('ZSCTRL06', 'RS', 'RS94000006', '2024-08-17', 'RC94000006', 'NO STAFF', '0', -10.00, 0.00, 0.00, -10.00, 0.00, -10.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                particulars = EXCLUDED.particulars,
                total_sale = EXCLUDED.total_sale,
                tax_a = EXCLUDED.tax_a,
                tax_b = EXCLUDED.tax_b,
                gross_sale = EXCLUDED.gross_sale,
                previous_paid = EXCLUDED.previous_paid,
                this_paid = EXCLUDED.this_paid;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('RS94000001', 1, 'ZSR1'), ('RS94000002', 1, 'ZSR1'),
                   ('RS94000003', 1, 'ZSR1'), ('RS94000004', 1, 'ZSR1'),
                   ('RS94000005', 1, 'ZSR1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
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
    public async Task SalesReturnJournal_GroupsByDateWithRefundAndAdvanceSplit()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-return-journal"
            + "?dateFrom=2024-08-01&dateTo=2024-08-31"));
        Assert.Equal(-557.86m, body.GetProperty("totalSales").GetDecimal());
        Assert.Equal(-21.43m, body.GetProperty("totalGst").GetDecimal());
        Assert.Equal(0m, body.GetProperty("totalPst").GetDecimal());
        Assert.Equal(-620.00m, body.GetProperty("totalGrossSales").GetDecimal());
        Assert.Equal(-50.00m, body.GetProperty("totalDepositToSales").GetDecimal());
        Assert.Equal(-200.00m, body.GetProperty("totalRefundSales").GetDecimal());
        Assert.Equal(-370.00m, body.GetProperty("totalAdvancedDeposit").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(3, details.Length);

        var refund = details.Single(row =>
            row.GetProperty("returnNumber").GetString() == "RS94000001");
        Assert.Equal("2024-08-17", refund.GetProperty("date").GetString());
        Assert.Equal("ZSR1", refund.GetProperty("staffCode").GetString());
        Assert.Equal("RC94000001", refund.GetProperty("referenceNumber").GetString());
        Assert.Equal("OVERDUE CREDIT", refund.GetProperty("particulars").GetString());
        Assert.Equal(-178.57m, refund.GetProperty("sales").GetDecimal());
        Assert.Equal(-21.43m, refund.GetProperty("gst").GetDecimal());
        Assert.Equal(0m, refund.GetProperty("pst").GetDecimal());
        Assert.Equal(-200.00m, refund.GetProperty("grossSales").GetDecimal());
        Assert.Equal(-200.00m, refund.GetProperty("refundSales").GetDecimal());
        Assert.Equal(0m, refund.GetProperty("advancedDeposit").GetDecimal());

        var advance = details.Single(row =>
            row.GetProperty("returnNumber").GetString() == "RS94000002");
        Assert.Equal(0m, advance.GetProperty("gst").GetDecimal());
        Assert.Equal(-50.00m, advance.GetProperty("depositToSales").GetDecimal());
        Assert.Equal(0m, advance.GetProperty("refundSales").GetDecimal());
        Assert.Equal(-330.00m, advance.GetProperty("advancedDeposit").GetDecimal());

        // Excluded: non-RS type (RS94000005 stored as RC) and no
        // salesperson/staff row (RS94000006).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("returnNumber").GetString()!.Contains("RS94000005")
            || row.GetProperty("returnNumber").GetString()!.Contains("RS94000006"));

        var daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2024-08-17");
        Assert.Equal(-517.86m, daily.GetProperty("sales").GetDecimal());
        Assert.Equal(-21.43m, daily.GetProperty("gst").GetDecimal());
        Assert.Equal(-330.00m, daily.GetProperty("advancedDeposit").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("particulars").GetString());
        Assert.Equal(-620.00m, grandTotal.GetProperty("grossSales").GetDecimal());

        // Pre-cutover range: GST is TaxA only and PST is TaxB (RC refs).
        var old = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-return-journal"
            + "?dateFrom=2009-08-01&dateTo=2009-08-31"));
        Assert.Equal(-5.00m, old.GetProperty("totalGst").GetDecimal());
        Assert.Equal(-2.00m, old.GetProperty("totalPst").GetDecimal());
    }

    [Fact]
    public async Task SalesReturnJournal_ExcelExportHasHstAndGrandTotal()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-return-journal/export"
            + "?dateFrom=2024-08-01&dateTo=2024-08-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Sales Return Journal", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:K1", sheetXml);
        Assert.Contains("A2:K2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between 2024-08-01 and 2024-08-31", strings);
        Assert.Contains("HST", strings);
        Assert.Contains("Advanced Deposit", strings);
        Assert.Contains("RS94000001", strings);
        Assert.Contains("Grand Total", strings);
    }
}
