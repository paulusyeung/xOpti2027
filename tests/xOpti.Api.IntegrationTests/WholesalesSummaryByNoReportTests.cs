using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class WholesalesSummaryByNoReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZW01', 'WHOLESALE BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost, model, color)
            VALUES ('ZWHS01', 'GL', 'FM', '12', '0001', 'ZW01', 0, 0, 'MODEL-X', 'RED'),
                   ('ZWHS02', 'GL', 'FM', '12', '0001', 'ZW01', 0, 0, NULL, NULL)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code,
                model = EXCLUDED.model,
                color = EXCLUDED.color;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZSW9', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.payment_methods (payment_code, payment_name_short, payment_name_long)
            VALUES ('0', 'CAS', 'CASH')
            ON CONFLICT (payment_code) DO NOTHING;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_sale, tax_a, tax_b, other_charges, total_amount,
                previous_paid, this_paid, customer_id)
            VALUES
                ('ZNCTRL01', 'WC', 'WC93000101', '2020-01-17', '', '0', 380.00, 10.00, 0.00, 5.00, 395.00, 50.00, 345.00, 0),
                ('ZNCTRL02', 'WC', 'WC93000102', '2020-01-17', '', '0', 100.00, 0.00, 0.00, 0.00, 100.00, 0.00, 90.00, 0),
                ('ZNCTRL03', 'WR', 'WR94000001', '2020-01-17', '000000777', '0', -380.00, -10.00, 0.00, -5.00, -395.00, 0.00, -395.00, 0),
                ('ZNCTRL04', 'WC', 'WC93000103', '2020-01-18', '', '0', 200.00, 0.00, 0.00, 31.00, 231.00, 0.00, 231.00, 0),
                ('ZNCTRL05', 'WC', 'WC93000104', '2020-01-18', '', '0', 50.00, 0.00, 0.00, 0.00, 50.00, 0.00, 50.00, 0),
                ('ZNCTRL06', 'WC', 'WC92000001', '2020-01-18', '', '0', 70.00, 0.00, 0.00, 0.00, 70.00, 0.00, 70.00, 0),
                ('ZNCTRL07', 'WR', 'WR94000100', '2020-01-18', '', '0', -10.00, 0.00, 0.00, 0.00, -10.00, 0.00, -10.00, 0),
                ('ZNCTRL08', 'WC', 'WC99', '2020-01-19', '', '0', 11.00, 0.00, 0.00, 0.00, 11.00, 0.00, 11.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                total_sale = EXCLUDED.total_sale,
                tax_a = EXCLUDED.tax_a,
                tax_b = EXCLUDED.tax_b,
                other_charges = EXCLUDED.other_charges,
                total_amount = EXCLUDED.total_amount,
                previous_paid = EXCLUDED.previous_paid,
                this_paid = EXCLUDED.this_paid;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('WC93000101', 1, 'ZSW9'), ('WC93000102', 1, 'ZSW9'),
                   ('WR94000001', 1, 'ZSW9'), ('WC93000103', 1, 'ZSW9'),
                   ('WC93000104', 1, 'ZSW9'), ('WC92000001', 1, 'ZSW9'),
                   ('WR94000100', 1, 'ZSW9'), ('WC99', 1, 'ZSW9')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZNCTRL01', 'WC', 'WC93000101', '2020-01-17', 1, 'ZWHS02', 1, 10.00, 0.00),
                ('ZNCTRL01', 'WC', 'WC93000101', '2020-01-17', 2, 'ZWHS01', 1, 10.00, 380.00),
                ('ZNCTRL02', 'WC', 'WC93000102', '2020-01-17', 1, 'ZWHS01', 1, 10.00, 100.00),
                ('ZNCTRL03', 'WR', 'WR94000001', '2020-01-17', 1, 'ZWHS01', 1, 10.00, -380.00),
                ('ZNCTRL04', 'WC', 'WC93000103', '2020-01-18', 1, 'ZWHS02', 1, 10.00, 200.00),
                ('ZNCTRL05', 'WC', 'WC93000104', '2020-01-18', 1, 'ZWHS01', 1, 10.00, 50.00),
                ('ZNCTRL06', 'WC', 'WC92000001', '2020-01-18', 1, 'ZWHS01', 1, 10.00, 70.00),
                ('ZNCTRL07', 'WR', 'WR94000100', '2020-01-18', 1, 'ZWHS01', 1, 10.00, -10.00),
                ('ZNCTRL08', 'WC', 'WC99', '2020-01-19', 1, 'ZWHS01', 1, 10.00, 11.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
            INSERT INTO public.tx_payment (tx_number, payment_line_no, type, amount_tender)
            VALUES ('WC93000101', 1, '0', 345.00), ('WC93000102', 1, '0', 90.00),
                   ('WR94000001', 1, '0', -395.00), ('WC93000103', 1, '0', 231.00),
                   ('WC92000001', 1, '0', 70.00), ('WR94000100', 1, '0', -10.00),
                   ('WC99', 1, '0', 11.00)
            ON CONFLICT (tx_number, payment_line_no, type) DO NOTHING;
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
    public async Task WholesalesSummaryByNo_FiltersByLexicographicNumberRange()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/wholesales-summary-by-no"
            + "?txNumberFrom=WC93000100&txNumberTo=WR94000099"));
        Assert.Equal("WC93000100", body.GetProperty("txNumberFrom").GetString());
        Assert.Equal("WR94000099", body.GetProperty("txNumberTo").GetString());
        // Net totals: WC invoices minus the WR credit return, plus the
        // legacy short number WC99 (see below).
        Assert.Equal(311.00m, body.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(0.00m, body.GetProperty("totalTax").GetDecimal());
        Assert.Equal(31.00m, body.GetProperty("totalFreight").GetDecimal());
        Assert.Equal(342.00m, body.GetProperty("totalAmount").GetDecimal());
        // Crystal counts every transaction group (WC and WR) as an
        // invoice, and WR groups again as credit returns.
        Assert.Equal(5, body.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(1, body.GetProperty("refundCount").GetInt32());
        Assert.Equal(68.40m,
            Math.Round(body.GetProperty("averageGrossSalesPerInvoice").GetDecimal(), 2));

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(5, details.Length);
        // Ordered by transaction type, then number (lexicographic).
        Assert.Equal(
            new[] { "WC93000101", "?? WC93000102", "WC93000103", "WC99" },
            details.Take(4).Select(row => row.GetProperty("wholesalesNumber").GetString()));
        Assert.StartsWith("WR94000001", details[4].GetProperty("wholesalesNumber").GetString());

        var invoice = details[0];
        Assert.Equal("2020-01-17", invoice.GetProperty("date").GetString());
        Assert.Equal("ZSW9", invoice.GetProperty("staffCode").GetString());
        Assert.Equal("ZWHS01/WHOLESALE BRAND-MODEL-X-RED & ZWHS02/WHOLESALE BRAND",
            invoice.GetProperty("particulars").GetString());
        Assert.Equal(380.00m, invoice.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(10.00m, invoice.GetProperty("totalTax").GetDecimal());
        Assert.Equal(5.00m, invoice.GetProperty("freight").GetDecimal());
        Assert.Equal(395.00m, invoice.GetProperty("totalAmount").GetDecimal());

        var unmatched = details.Single(row =>
            row.GetProperty("wholesalesNumber").GetString() == "?? WC93000102");
        Assert.Equal(100.00m, unmatched.GetProperty("totalAmount").GetDecimal());

        var creditReturn = details[4];
        Assert.Contains("* Return *", creditReturn.GetProperty("wholesalesNumber").GetString());
        Assert.Equal("000000777", creditReturn.GetProperty("referenceNumber").GetString());
        Assert.Equal(-380.00m, creditReturn.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(-395.00m, creditReturn.GetProperty("totalAmount").GetDecimal());

        // The legacy lexicographic range admits the short number WC99
        // (it sorts after WC93000100), which is why the Crystal filter
        // appears to have no effect on historical short numbers.
        var legacy = details.Single(row =>
            row.GetProperty("wholesalesNumber").GetString() == "WC99");
        Assert.Equal(11.00m, legacy.GetProperty("totalAmount").GetDecimal());

        // Excluded: below the From bound (WC92000001), above the To
        // bound (WR94000100), and WC93000104 which has no payment row.
        Assert.DoesNotContain(details, row =>
            row.GetProperty("wholesalesNumber").GetString()!.Contains("WC92000001")
            || row.GetProperty("wholesalesNumber").GetString()!.Contains("WR94000100")
            || row.GetProperty("wholesalesNumber").GetString()!.Contains("WC93000104"));

        var grand = rows[^1];
        Assert.Equal("total", grand.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total:", grand.GetProperty("particulars").GetString());
        Assert.Equal(342.00m, grand.GetProperty("totalAmount").GetDecimal());

        // Reversed full bounds are swapped.
        var swapped = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/wholesales-summary-by-no"
            + "?txNumberFrom=WR94000099&txNumberTo=WC93000100"));
        Assert.Equal("WC93000100", swapped.GetProperty("txNumberFrom").GetString());
        Assert.Equal("WR94000099", swapped.GetProperty("txNumberTo").GetString());
        Assert.Equal(342.00m, swapped.GetProperty("totalAmount").GetDecimal());

        // Narrowing the To prefix to WC excludes the credit return and
        // the legacy short number WC99 (which sorts after WC93000103).
        var wcOnly = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/wholesales-summary-by-no"
            + "?txNumberFrom=WC93000100&txNumberTo=WC93000103"));
        Assert.Equal("WC93000103", wcOnly.GetProperty("txNumberTo").GetString());
        Assert.Equal(680.00m, wcOnly.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(726.00m, wcOnly.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(3, wcOnly.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(0, wcOnly.GetProperty("refundCount").GetInt32());
        Assert.Equal(242.00m,
            Math.Round(wcOnly.GetProperty("averageGrossSalesPerInvoice").GetDecimal(), 2));
        var wcRows = wcOnly.GetProperty("rows").EnumerateArray().ToArray();
        Assert.Equal(3, wcRows.Count(row =>
            row.GetProperty("rowKind").GetString() == "detail"));

        // A WR-only range returns just the credit return.
        var wrOnly = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/wholesales-summary-by-no"
            + "?txNumberFrom=WR94000001&txNumberTo=WR94000099"));
        Assert.Equal(-395.00m, wrOnly.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(1, wrOnly.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(1, wrOnly.GetProperty("refundCount").GetInt32());
    }

    [Fact]
    public async Task WholesalesSummaryByNo_ExcelExportHasCountsFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/wholesales-summary-by-no/export"
            + "?txNumberFrom=WC93000100&txNumberTo=WR94000099");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Wholesales Summary (By No.)", await reader.ReadToEndAsync());

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = await sheetReader.ReadToEndAsync();
        Assert.Contains("A1:I1", sheetXml);
        Assert.Contains("A2:I2", sheetXml);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using var stringsReader = new StreamReader(sharedStrings!.Open());
        var strings = await stringsReader.ReadToEndAsync();
        Assert.Contains("Wholesales Number between WC93000100 and WR94000099", strings);
        Assert.Contains("Total Tax", strings);
        Assert.Contains("Freight", strings);
        Assert.Contains("* Return *", strings);
        Assert.Contains("Grand Total:", strings);
        Assert.Contains("Invoice(s)  counted : 5", strings);
        Assert.Contains("Credit Return(s) counted: 1", strings);
        Assert.Contains("Average Gross Sales per Invoice : $68.40", strings);
    }
}
