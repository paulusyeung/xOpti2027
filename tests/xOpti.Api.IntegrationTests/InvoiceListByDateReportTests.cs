using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InvoiceListByDateReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZI01', 'INVOICE BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZINVL01', 'GL', 'FM', '12', '0001', 'ZI01', 0, 0),
                   ('ZINVL02', 'GL', 'FM', '12', '0001', 'ZI01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZIL1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_sale, tax_a, tax_b, total_amount,
                previous_paid, this_paid, customer_id)
            VALUES
                ('ZICTRL01', 'RC', 'ZILINV01', '2022-03-15', 'SAZIL001', '0', 380.00, 0.00, 0.00, 380.00, 0.00, 380.00, 0),
                ('ZICTRL02', 'RC', 'ZILINV02', '2022-03-15', 'SAZIL002', '0', 339.29, 16.96, 23.75, 380.00, 50.00, 330.00, 0),
                ('ZICTRL03', 'RC', 'ZILINV03', '2022-03-16', 'SAZIL003', '1', 100.00, 5.00, 0.00, 100.00, 0.00, 100.00, 0),
                ('ZICTRL04', 'RC', 'ZILINV04', '2022-03-16', 'SAZIL004', '0', 50.00, 0.00, 0.00, 50.00, 50.00, 0.00, 0),
                ('ZICTRL05', 'SA', 'ZILINV05', '2022-03-15', NULL,       '0', 100.00, 0.00, 0.00, 100.00, 0.00, 100.00, 0),
                ('ZICTRL06', 'RC', 'ZILINV06', '2022-03-15', 'SAZIL006', '0', 100.00, 0.00, 0.00, 100.00, 0.00, 100.00, 0),
                ('ZICTRL07', 'RC', 'ZILINV07', '2022-03-16', 'SAZIL007', '0', 90.00, 10.00, 0.00, 100.00, 0.00, 90.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                status = EXCLUDED.status,
                total_sale = EXCLUDED.total_sale,
                tax_a = EXCLUDED.tax_a,
                tax_b = EXCLUDED.tax_b,
                total_amount = EXCLUDED.total_amount,
                previous_paid = EXCLUDED.previous_paid,
                this_paid = EXCLUDED.this_paid;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('ZILINV01', 1, 'ZIL1'), ('ZILINV02', 1, 'ZIL1'),
                   ('ZILINV03', 1, 'ZIL1'), ('ZILINV04', 1, 'ZIL1'),
                   ('ZILINV05', 1, 'ZIL1'), ('ZILINV06', 1, 'ZIL1'),
                   ('ZILINV07', 1, 'ZIL1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZICTRL01', 'RC', 'ZILINV01', '2022-03-15', 1, 'ZINVL01', 1, 10.00, 100.00),
                ('ZICTRL01', 'RC', 'ZILINV01', '2022-03-15', 2, 'ZINVL02', 1, 10.00, 100.00),
                ('ZICTRL02', 'RC', 'ZILINV02', '2022-03-15', 1, 'ZINVL01', 1, 10.00, 339.29),
                ('ZICTRL03', 'RC', 'ZILINV03', '2022-03-16', 1, 'ZINVL01', 1, 10.00, 100.00),
                ('ZICTRL04', 'RC', 'ZILINV04', '2022-03-16', 1, 'ZINVL01', 1, 10.00, 50.00),
                ('ZICTRL05', 'SA', 'ZILINV05', '2022-03-15', 1, 'ZINVL01', 1, 10.00, 100.00),
                ('ZICTRL06', 'RC', 'ZILINV06', '2022-03-15', 1, 'ZINVL01', 1, 10.00, 100.00),
                ('ZICTRL07', 'RC', 'ZILINV07', '2022-03-16', 1, 'ZINVL02', 1, 10.00, 90.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
            INSERT INTO public.tx_payment (tx_number, payment_line_no, type, total_this_pay)
            VALUES ('ZILINV01', 1, 'C', 380.00),
                   ('ZILINV02', 1, 'C', 330.00),
                   ('ZILINV03', 1, 'C', 100.00),
                   ('ZILINV05', 1, 'C', 100.00),
                   ('ZILINV06', 1, '~', 100.00),
                   ('ZILINV07', 1, 'C', 90.00)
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
    public async Task InvoiceListByDate_GroupsByDateWithDailyAndGrandTotals()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/invoice-list-by-date"
            + "?dateFrom=2022-03-01&dateTo=2022-03-31"));
        Assert.Equal(909.29m, body.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(55.71m, body.GetProperty("totalGst").GetDecimal());
        Assert.Equal(0m, body.GetProperty("totalPst").GetDecimal());
        Assert.Equal(960.00m, body.GetProperty("totalGrossSales").GetDecimal());
        Assert.Equal(50.00m, body.GetProperty("totalDepositToSales").GetDecimal());
        Assert.Equal(900.00m, body.GetProperty("totalPaymentReceived").GetDecimal());
        Assert.Equal(3, body.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(1, body.GetProperty("refundCount").GetInt32());
        Assert.Equal(320.00m, body.GetProperty("averageGrossSalesPerInvoice").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(4, details.Length);

        var first = details[0];
        Assert.Equal("ZILINV01", first.GetProperty("invoiceNumber").GetString());
        Assert.Equal("2022-03-15", first.GetProperty("date").GetString());
        Assert.Equal("ZIL1", first.GetProperty("staffCode").GetString());
        Assert.Equal("SAZIL001", first.GetProperty("orderNumber").GetString());
        Assert.Equal("ZINVL01/INVOICE BRAND & ZINVL02/INVOICE BRAND",
            first.GetProperty("particulars").GetString());
        Assert.Equal(new[] { "ZINVL01", "ZINVL02" },
            first.GetProperty("skus").EnumerateArray()
                .Select(sku => sku.GetString()));
        Assert.Equal(380.00m, first.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(380.00m, first.GetProperty("paymentReceived").GetDecimal());

        // Post-cutover HST combines TaxA + TaxB.
        var taxed = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString() == "ZILINV02");
        Assert.Equal(40.71m, taxed.GetProperty("gst").GetDecimal());
        Assert.Equal(0m, taxed.GetProperty("pst").GetDecimal());
        Assert.Equal(50.00m, taxed.GetProperty("depositToSales").GetDecimal());

        var refund = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString()!.StartsWith("ZILINV03"));
        Assert.Equal("ZILINV03\n  * Refund *", refund.GetProperty("invoiceNumber").GetString());

        // TotalAmount does not match deposits + payments: flagged "?? ".
        var unmatched = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString()!.StartsWith("??"));
        Assert.Equal("?? ZILINV07", unmatched.GetProperty("invoiceNumber").GetString());

        // Excluded by the Crystal SQL inner joins: no payment row (ZILINV04),
        // unknown payment method (ZILINV06), and non-RC type (ZILINV05).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("invoiceNumber").GetString()!.Contains("ZILINV04")
            || row.GetProperty("invoiceNumber").GetString()!.Contains("ZILINV05")
            || row.GetProperty("invoiceNumber").GetString()!.Contains("ZILINV06"));

        var daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2022-03-16");
        Assert.Equal(190.00m, daily.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(200.00m, daily.GetProperty("grossSales").GetDecimal());
        Assert.Equal(190.00m, daily.GetProperty("paymentReceived").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("particulars").GetString());
        Assert.Equal(960.00m, grandTotal.GetProperty("grossSales").GetDecimal());
    }

    [Fact]
    public async Task InvoiceListByDate_ExcelExportHasCountsFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/invoice-list-by-date/export"
            + "?dateFrom=2022-03-01&dateTo=2022-03-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Invoice List (By Date)", await reader.ReadToEndAsync());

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
        Assert.Contains("Date between 2022-03-01 and 2022-03-31", strings);
        Assert.Contains("HST", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("Invoice(s) counted : 3", strings);
        Assert.Contains("Refund Invoice(s) counted: 1", strings);
        Assert.Contains("Average Gross Sales per Invoice : $320.00", strings);
    }
}
