using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class InvoiceListByInvoiceNoReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZN01', 'INVOICE BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZINVN01', 'GL', 'FM', '12', '0001', 'ZN01', 0, 0),
                   ('ZINVN02', 'GL', 'FM', '12', '0001', 'ZN01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZIN1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_sale, tax_a, tax_b, gross_sale, total_amount,
                previous_paid, this_paid, customer_id)
            VALUES
                ('ZNCTRL01', 'RC', 'RC90000001', '2023-05-17', 'SAZN0001', '0', 380.00, 0.00, 0.00, 380.00, 380.00, 0.00, 380.00, 0),
                ('ZNCTRL02', 'RC', 'RC90000002', '2023-05-18', 'SAZN0002', '0', 339.29, 16.96, 23.75, 380.00, 380.00, 50.00, 330.00, 0),
                ('ZNCTRL03', 'RC', 'RC90000003', '2023-05-18', 'SAZN0003', '1', 100.00, 5.00, 0.00, 100.00, 100.00, 0.00, 100.00, 0),
                ('ZNCTRL04', 'RC', 'RC90000004', '2023-05-18', 'SAZN0004', '0', 50.00, 0.00, 0.00, 50.00, 50.00, 50.00, 0.00, 0),
                ('ZNCTRL05', 'SA', 'RC90000005', '2023-05-17', NULL,       '0', 100.00, 0.00, 0.00, 100.00, 100.00, 0.00, 100.00, 0),
                ('ZNCTRL06', 'RC', 'RC90000006', '2023-05-17', 'SAZN0006', '0', 100.00, 0.00, 0.00, 100.00, 100.00, 0.00, 100.00, 0),
                ('ZNCTRL07', 'RC', 'RC90000007', '2009-05-17', 'SAZN0007', '0', 90.00, 6.00, 4.00, 100.00, 100.00, 0.00, 90.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                status = EXCLUDED.status,
                total_sale = EXCLUDED.total_sale,
                tax_a = EXCLUDED.tax_a,
                tax_b = EXCLUDED.tax_b,
                gross_sale = EXCLUDED.gross_sale,
                total_amount = EXCLUDED.total_amount,
                previous_paid = EXCLUDED.previous_paid,
                this_paid = EXCLUDED.this_paid;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('RC90000001', 1, 'ZIN1'), ('RC90000002', 1, 'ZIN1'),
                   ('RC90000003', 1, 'ZIN1'), ('RC90000004', 1, 'ZIN1'),
                   ('RC90000005', 1, 'ZIN1'), ('RC90000006', 1, 'ZIN1'),
                   ('RC90000007', 1, 'ZIN1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZNCTRL01', 'RC', 'RC90000001', '2023-05-17', 1, 'ZINVN01', 1, 10.00, 100.00),
                ('ZNCTRL01', 'RC', 'RC90000001', '2023-05-17', 2, 'ZINVN02', 1, 10.00, 100.00),
                ('ZNCTRL02', 'RC', 'RC90000002', '2023-05-18', 1, 'ZINVN01', 1, 10.00, 339.29),
                ('ZNCTRL03', 'RC', 'RC90000003', '2023-05-18', 1, 'ZINVN01', 1, 10.00, 100.00),
                ('ZNCTRL04', 'RC', 'RC90000004', '2023-05-18', 1, 'ZINVN01', 1, 10.00, 50.00),
                ('ZNCTRL05', 'SA', 'RC90000005', '2023-05-17', 1, 'ZINVN01', 1, 10.00, 100.00),
                ('ZNCTRL06', 'RC', 'RC90000006', '2023-05-17', 1, 'ZINVN01', 1, 10.00, 100.00),
                ('ZNCTRL07', 'RC', 'RC90000007', '2009-05-17', 1, 'ZINVN02', 1, 10.00, 90.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
            INSERT INTO public.tx_payment (tx_number, payment_line_no, type, total_this_pay)
            VALUES ('RC90000001', 1, 'C', 380.00),
                   ('RC90000002', 1, 'C', 330.00),
                   ('RC90000003', 1, 'C', 100.00),
                   ('RC90000005', 1, 'C', 100.00),
                   ('RC90000006', 1, '~', 100.00),
                   ('RC90000007', 1, 'C', 90.00)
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
    public async Task InvoiceListByInvoiceNo_ListsInvoicesInNumberRangeWithGrandTotal()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/invoice-list-by-invoice-no"
            + "?txNumberFrom=RC90000001&txNumberTo=RC90000009"));
        Assert.Equal("RC90000001", body.GetProperty("txNumberFrom").GetString());
        Assert.Equal("RC90000009", body.GetProperty("txNumberTo").GetString());
        Assert.True(body.GetProperty("includePst").GetBoolean());
        Assert.Equal(909.29m, body.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(51.71m, body.GetProperty("totalGst").GetDecimal());
        Assert.Equal(4.00m, body.GetProperty("totalPst").GetDecimal());
        Assert.Equal(960.00m, body.GetProperty("totalGrossSales").GetDecimal());
        Assert.Equal(50.00m, body.GetProperty("totalDepositToSales").GetDecimal());
        Assert.Equal(900.00m, body.GetProperty("totalPaymentReceived").GetDecimal());
        Assert.Equal(3, body.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(1, body.GetProperty("refundCount").GetInt32());
        Assert.Equal(320.00m, body.GetProperty("averageGrossSalesPerInvoice").GetDecimal());

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        // No daily subtotal rows in this report: details plus the grand total.
        Assert.Equal(new[] { "detail", "detail", "detail", "detail", "total" },
            rows.Select(row => row.GetProperty("rowKind").GetString()));
        var details = rows.Take(4).ToArray();

        var first = details[0];
        Assert.Equal("RC90000001", first.GetProperty("invoiceNumber").GetString());
        Assert.Equal("2023-05-17", first.GetProperty("date").GetString());
        Assert.Equal("ZIN1", first.GetProperty("staffCode").GetString());
        Assert.Equal("SAZN0001", first.GetProperty("orderNumber").GetString());
        Assert.Equal("ZINVN01/INVOICE BRAND & ZINVN02/INVOICE BRAND",
            first.GetProperty("particulars").GetString());
        Assert.Equal(new[] { "ZINVN01", "ZINVN02" },
            first.GetProperty("skus").EnumerateArray().Select(sku => sku.GetString()));

        // Post-cutover HST combines TaxA + TaxB for this invoice's own date.
        var taxed = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString() == "RC90000002");
        Assert.Equal(40.71m, taxed.GetProperty("gst").GetDecimal());
        Assert.Equal(0m, taxed.GetProperty("pst").GetDecimal());

        var refund = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString()!.StartsWith("RC90000003"));
        Assert.Equal("RC90000003\n  * Refund *", refund.GetProperty("invoiceNumber").GetString());

        // Pre-cutover invoice: GST is TaxA only and PST is TaxB; its total
        // does not match deposits + payments, so it is flagged "?? ".
        var preCutover = details.Single(row =>
            row.GetProperty("invoiceNumber").GetString()!.StartsWith("??"));
        Assert.Equal("?? RC90000007", preCutover.GetProperty("invoiceNumber").GetString());
        Assert.Equal(6.00m, preCutover.GetProperty("gst").GetDecimal());
        Assert.Equal(4.00m, preCutover.GetProperty("pst").GetDecimal());
        Assert.Equal(100.00m, preCutover.GetProperty("grossSales").GetDecimal());

        // Excluded by the Crystal SQL inner joins / type filter: no payment
        // row (RC90000004), unknown payment method (RC90000006), non-RC
        // type (RC90000005).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("invoiceNumber").GetString()!.Contains("RC90000004")
            || row.GetProperty("invoiceNumber").GetString()!.Contains("RC90000005")
            || row.GetProperty("invoiceNumber").GetString()!.Contains("RC90000006"));

        var grandTotal = rows[^1];
        Assert.Equal("Grand Total", grandTotal.GetProperty("particulars").GetString());
        Assert.Equal(960.00m, grandTotal.GetProperty("grossSales").GetDecimal());

        // A post-cutover-only range omits PST, and bare numbers / reversed
        // bounds are normalized as in frmAskTxNumber.
        var postOnly = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/invoice-list-by-invoice-no"
            + "?txNumberFrom=90000003&txNumberTo=90000001"));
        Assert.Equal("RC90000001", postOnly.GetProperty("txNumberFrom").GetString());
        Assert.Equal("RC90000003", postOnly.GetProperty("txNumberTo").GetString());
        Assert.False(postOnly.GetProperty("includePst").GetBoolean());
    }

    [Fact]
    public async Task InvoiceListByInvoiceNo_ExcelExportHasCountsFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/invoice-list-by-invoice-no/export"
            + "?txNumberFrom=RC90000001&txNumberTo=RC90000009");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Invoice List (By Invoice No.)", await reader.ReadToEndAsync());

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
        Assert.Contains("Invoice Number between RC90000001 and RC90000009", strings);
        Assert.Contains("GST", strings);
        Assert.Contains("PST", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("Invoice(s) counted : 3", strings);
        Assert.Contains("Refund Invoice(s) counted: 1", strings);
        Assert.Contains("Average Gross Sales per Invoice : $320.00", strings);
    }
}
