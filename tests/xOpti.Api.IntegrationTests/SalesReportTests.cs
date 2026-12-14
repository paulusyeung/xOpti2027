using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class SalesReportTests(ApiPostgresFixture fixture)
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
            INSERT INTO public.department (department_code, department_name)
            VALUES ('GL', 'Glasses') ON CONFLICT (department_code) DO NOTHING;
            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('GL', 'FM', 'Frame') ON CONFLICT (department, class_code) DO NOTHING;
            INSERT INTO public.category (department_code, class_code, category_code, category_name)
            VALUES ('GL', 'FM', '12', 'LOCAL')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
            INSERT INTO public.brand (brand_code, brand_description)
            VALUES ('ZS01', 'SALES BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZSAL01', 'GL', 'FM', '12', '0001', 'ZS01', 0, 0),
                   ('ZSAL02', 'GL', 'FM', '12', '0001', 'ZS01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZSR9', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_sale, tax_a, tax_b, total_amount,
                previous_paid, this_paid, customer_id)
            VALUES
                ('ZSCTRL01', 'RC', 'RC95000001', '2024-09-17', 'SA95000001', '0', 380.00, 16.96, 23.75, 380.00, 50.00, 330.00, 0),
                ('ZSCTRL02', 'RC', 'RC95000002', '2024-09-17', 'SA95000002', '0', 220.00, 0.00, 0.00, 220.00, 220.00, 0.00, 0),
                ('ZSCTRL03', 'RC', 'RC95000003', '2024-09-17', 'SA95000003', '0', 100.00, 0.00, 0.00, 100.00, 0.00, 90.00, 0),
                ('ZSCTRL04', 'RS', 'RS95000001', '2024-09-17', 'RC95000001', '0', -178.57, -8.57, -12.86, -200.00, 0.00, -200.00, 0),
                ('ZSCTRL05', 'RS', 'RS95000002', '2024-09-17', 'SA95000002', '0', -10.00, 0.00, 0.00, -10.00, 0.00, -10.00, 0),
                ('ZSCTRL06', 'RS', 'RS95000003', '2024-09-18', 'RC95000003', '0', -40.00, 0.00, 0.00, -40.00, 0.00, -40.00, 0),
                ('ZSCTRL07', 'RC', 'RC95000006', '2024-09-17', 'SA95000006', '0', 100.00, 0.00, 0.00, 100.00, 0.00, 100.00, 0),
                ('ZSCTRL08', 'RC', 'RC95000007', '2009-09-17', 'SA95000007', '0', 90.00, 5.00, 2.00, 97.00, 0.00, 97.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                total_sale = EXCLUDED.total_sale,
                tax_a = EXCLUDED.tax_a,
                tax_b = EXCLUDED.tax_b,
                total_amount = EXCLUDED.total_amount,
                previous_paid = EXCLUDED.previous_paid,
                this_paid = EXCLUDED.this_paid;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('RC95000001', 1, 'ZSR9'), ('RC95000002', 1, 'ZSR9'),
                   ('RC95000003', 1, 'ZSR9'), ('RS95000001', 1, 'ZSR9'),
                   ('RS95000002', 1, 'ZSR9'), ('RS95000003', 1, 'ZSR9'),
                   ('RC95000007', 1, 'ZSR9')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZSCTRL01', 'RC', 'RC95000001', '2024-09-17', 1, 'ZSAL01', 1, 10.00, 380.00),
                ('ZSCTRL01', 'RC', 'RC95000001', '2024-09-17', 2, 'ZSAL02', 1, 10.00, 0.00),
                ('ZSCTRL02', 'RC', 'RC95000002', '2024-09-17', 1, 'ZSAL01', 1, 10.00, 220.00),
                ('ZSCTRL03', 'RC', 'RC95000003', '2024-09-17', 1, 'ZSAL02', 1, 10.00, 100.00),
                ('ZSCTRL04', 'RS', 'RS95000001', '2024-09-17', 1, 'ZSAL01', 1, 10.00, -200.00),
                ('ZSCTRL05', 'RS', 'RS95000002', '2024-09-17', 1, 'ZSAL01', 1, 10.00, -10.00),
                ('ZSCTRL06', 'RS', 'RS95000003', '2024-09-18', 1, 'ZSAL01', 1, 10.00, -40.00),
                ('ZSCTRL07', 'RC', 'RC95000006', '2024-09-17', 1, 'ZSAL01', 1, 10.00, 100.00),
                ('ZSCTRL08', 'RC', 'RC95000007', '2009-09-17', 1, 'ZSAL01', 1, 10.00, 90.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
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
    public async Task SalesReport_GroupsByDateWithPerInvoiceAndRefundBreakdown()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-report"
            + "?dateFrom=2024-09-01&dateTo=2024-09-30"));
        // Actual (net) totals: RC sales minus refunds.
        Assert.Equal(481.43m, body.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(19.28m, body.GetProperty("totalGst").GetDecimal());
        Assert.Equal(0m, body.GetProperty("totalPst").GetDecimal());
        Assert.Equal(460.00m, body.GetProperty("totalGrossSales").GetDecimal());
        Assert.Equal(270.00m, body.GetProperty("totalDepositToSales").GetDecimal());
        Assert.Equal(180.00m, body.GetProperty("totalPaymentReceived").GetDecimal());
        Assert.Equal(3, body.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(2, body.GetProperty("refundCount").GetInt32());
        Assert.Equal(233.33m,
            Math.Round(body.GetProperty("averageGrossSalesPerInvoice").GetDecimal(), 2));

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(5, details.Length);

        var invoice = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString() == "RC95000001");
        Assert.Equal("ZSR9", invoice.GetProperty("staffCode").GetString());
        Assert.Equal("SA95000001", invoice.GetProperty("orderNumber").GetString());
        Assert.Equal("ZSAL01/SALES BRAND & ZSAL02/SALES BRAND",
            invoice.GetProperty("particulars").GetString());
        Assert.Equal(380.00m, invoice.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(40.71m, invoice.GetProperty("gst").GetDecimal());
        Assert.Equal(50.00m, invoice.GetProperty("depositToSales").GetDecimal());
        Assert.Equal(330.00m, invoice.GetProperty("paymentReceived").GetDecimal());

        var unmatched = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString() == "?? RC95000003");
        Assert.Equal(90.00m, unmatched.GetProperty("paymentReceived").GetDecimal());

        var refund = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString()
                == "RC95000001,  Refund as per RS95000001");
        Assert.Equal("", refund.GetProperty("staffCode").GetString());
        Assert.Equal("", refund.GetProperty("particulars").GetString());
        Assert.Equal(-178.57m, refund.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(-21.43m, refund.GetProperty("gst").GetDecimal());
        Assert.Equal(-200.00m, refund.GetProperty("paymentReceived").GetDecimal());

        // Excluded: RS against an SA order (RS95000002) and RC with no
        // salesperson (RC95000006).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("invoiceNumber").GetString()!.Contains("RS95000002")
            || row.GetProperty("invoiceNumber").GetString()!.Contains("RC95000006"));

        var perInvoice = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "dailyPerInvoice"
            && row.GetProperty("salesAmount").GetDecimal() == 700.00m);
        Assert.Equal(700.00m, perInvoice.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(40.71m, perInvoice.GetProperty("gst").GetDecimal());
        Assert.Equal(700.00m, perInvoice.GetProperty("grossSales").GetDecimal());

        var minusRefund = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "dailyRefund"
            && row.GetProperty("salesAmount").GetDecimal() == -178.57m);
        Assert.Equal(-178.57m, minusRefund.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(-200.00m, minusRefund.GetProperty("grossSales").GetDecimal());

        var actual = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "dailyActual"
            && row.GetProperty("date").GetString() == "2024-09-17");
        Assert.Equal(521.43m, actual.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(19.28m, actual.GetProperty("gst").GetDecimal());
        Assert.Equal(500.00m, actual.GetProperty("grossSales").GetDecimal());
        Assert.Equal(220.00m, actual.GetProperty("paymentReceived").GetDecimal());

        var grandActual = rows[^1];
        Assert.Equal("total", grandActual.GetProperty("rowKind").GetString());
        Assert.Equal("Actual Amount:", grandActual.GetProperty("particulars").GetString());
        Assert.Equal(460.00m, grandActual.GetProperty("grossSales").GetDecimal());

        // Pre-cutover range: GST is TaxA and PST is TaxB.
        var old = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-report"
            + "?dateFrom=2009-09-01&dateTo=2009-09-30"));
        Assert.Equal(5.00m, old.GetProperty("totalGst").GetDecimal());
        Assert.Equal(2.00m, old.GetProperty("totalPst").GetDecimal());
    }

    [Fact]
    public async Task SalesReport_ExcelExportHasCountsFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/sales-report/export"
            + "?dateFrom=2024-09-01&dateTo=2024-09-30");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Sales Report", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:J1", sheetXml);
        Assert.Contains("A2:J2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Date between 2024-09-01 and 2024-09-30", strings);
        Assert.Contains("HST", strings);
        Assert.Contains("RC95000001,  Refund as per RS95000001", strings);
        Assert.Contains("Grand Total: Per Invoice:", strings);
        Assert.Contains("Invoice(s) counted : 3", strings);
        Assert.Contains("Refund Invoice(s) counted: 2", strings);
        Assert.Contains("Average Gross Sales per Invoice : $233.33", strings);
    }
}
