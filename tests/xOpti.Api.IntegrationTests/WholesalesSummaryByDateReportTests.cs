using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class WholesalesSummaryByDateReportTests(ApiPostgresFixture fixture)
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
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_sale, tax_a, tax_b, other_charges, total_amount,
                previous_paid, this_paid, customer_id)
            VALUES
                ('ZWCTRL01', 'WC', 'WC95000001', '2024-10-17', '', '0', 380.00, 10.00, 0.00, 5.00, 395.00, 50.00, 345.00, 0),
                ('ZWCTRL02', 'WC', 'WC95000002', '2024-10-17', '', '0', 100.00, 0.00, 0.00, 0.00, 100.00, 0.00, 90.00, 0),
                ('ZWCTRL03', 'WR', 'WR95000001', '2024-10-17', '000000777', '0', -380.00, -10.00, 0.00, -5.00, -395.00, 0.00, -395.00, 0),
                ('ZWCTRL04', 'WC', 'WC95000003', '2024-10-18', '', '0', 200.00, 0.00, 0.00, 31.00, 231.00, 0.00, 231.00, 0),
                ('ZWCTRL05', 'WC', 'WC95000004', '2024-10-18', '', '0', 50.00, 0.00, 0.00, 0.00, 50.00, 0.00, 50.00, 0),
                ('ZWCTRL06', 'WC', 'WC95000005', '2024-10-17', '', '0', 70.00, 0.00, 0.00, 0.00, 70.00, 0.00, 70.00, 0)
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
            VALUES ('WC95000001', 1, 'ZSW9'), ('WC95000002', 1, 'ZSW9'),
                   ('WR95000001', 1, 'ZSW9'), ('WC95000003', 1, 'ZSW9'),
                   ('WC95000004', 1, 'ZSW9'), ('WC95000005', 1, 'ZSW9')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZWCTRL01', 'WC', 'WC95000001', '2024-10-17', 1, 'ZWHS02', 1, 10.00, 0.00),
                ('ZWCTRL01', 'WC', 'WC95000001', '2024-10-17', 2, 'ZWHS01', 1, 10.00, 380.00),
                ('ZWCTRL02', 'WC', 'WC95000002', '2024-10-17', 1, 'ZWHS01', 1, 10.00, 100.00),
                ('ZWCTRL03', 'WR', 'WR95000001', '2024-10-17', 1, 'ZWHS01', 1, 10.00, -380.00),
                ('ZWCTRL04', 'WC', 'WC95000003', '2024-10-18', 1, 'ZWHS02', 1, 10.00, 200.00),
                ('ZWCTRL05', 'WC', 'WC95000004', '2024-10-18', 1, 'ZWHS01', 1, 10.00, 50.00),
                ('ZWCTRL06', 'WC', 'WC95000005', '2024-11-05', 1, 'ZWHS01', 1, 10.00, 70.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
            INSERT INTO public.payment_methods (payment_code, payment_name_short, payment_name_long)
            VALUES ('0', 'CAS', 'CASH')
            ON CONFLICT (payment_code) DO NOTHING;
            INSERT INTO public.tx_payment (tx_number, payment_line_no, type, amount_tender)
            VALUES ('WC95000001', 1, '0', 345.00), ('WC95000002', 1, '0', 90.00),
                   ('WR95000001', 1, '0', -395.00), ('WC95000003', 1, '0', 231.00),
                   ('WC95000005', 1, '0', 70.00)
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
    public async Task WholesalesSummaryByDate_GroupsByDateWithNetDailyTotals()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/wholesales-summary-by-date"
            + "?dateFrom=2024-10-01&dateTo=2024-10-31"));
        // Net totals: WC invoices minus the WR credit return.
        Assert.Equal(300.00m, body.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(0.00m, body.GetProperty("totalTax").GetDecimal());
        Assert.Equal(31.00m, body.GetProperty("totalFreight").GetDecimal());
        Assert.Equal(331.00m, body.GetProperty("totalAmount").GetDecimal());
        // Crystal counts every transaction group (WC and WR) as an
        // invoice, and WR groups again as credit returns.
        Assert.Equal(4, body.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(1, body.GetProperty("refundCount").GetInt32());
        Assert.Equal(82.75m,
            Math.Round(body.GetProperty("averageGrossSalesPerInvoice").GetDecimal(), 2));

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(4, details.Length);

        var invoice = details.Single(row =>
            row.GetProperty("wholesalesNumber").GetString() == "WC95000001");
        Assert.Equal("ZSW9", invoice.GetProperty("staffCode").GetString());
        Assert.Equal("", invoice.GetProperty("referenceNumber").GetString());
        Assert.Equal("ZWHS01/WHOLESALE BRAND-MODEL-X-RED & ZWHS02/WHOLESALE BRAND",
            invoice.GetProperty("particulars").GetString());
        Assert.Equal(380.00m, invoice.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(10.00m, invoice.GetProperty("totalTax").GetDecimal());
        Assert.Equal(5.00m, invoice.GetProperty("freight").GetDecimal());
        Assert.Equal(395.00m, invoice.GetProperty("totalAmount").GetDecimal());

        var unmatched = details.Single(row =>
            row.GetProperty("wholesalesNumber").GetString() == "?? WC95000002");
        Assert.Equal(100.00m, unmatched.GetProperty("totalAmount").GetDecimal());

        var creditReturn = details.Single(row =>
            row.GetProperty("wholesalesNumber").GetString()!
                .StartsWith("WR95000001", StringComparison.Ordinal));
        Assert.Contains("* Return *", creditReturn.GetProperty("wholesalesNumber").GetString());
        Assert.Equal("ZSW9", creditReturn.GetProperty("staffCode").GetString());
        Assert.Equal("000000777", creditReturn.GetProperty("referenceNumber").GetString());
        Assert.Equal("ZWHS01/WHOLESALE BRAND-MODEL-X-RED",
            creditReturn.GetProperty("particulars").GetString());
        Assert.Equal(-380.00m, creditReturn.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(-395.00m, creditReturn.GetProperty("totalAmount").GetDecimal());

        // Excluded: WC95000004 has no payment row (Crystal inner join);
        // WC95000005's only detail falls outside the range (@XQualify).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("wholesalesNumber").GetString()!.Contains("WC95000004")
            || row.GetProperty("wholesalesNumber").GetString()!.Contains("WC95000005"));

        var daily17 = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2024-10-17");
        Assert.Equal(100.00m, daily17.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(0.00m, daily17.GetProperty("totalTax").GetDecimal());
        Assert.Equal(0.00m, daily17.GetProperty("freight").GetDecimal());
        Assert.Equal(100.00m, daily17.GetProperty("totalAmount").GetDecimal());

        var daily18 = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2024-10-18");
        Assert.Equal(200.00m, daily18.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(31.00m, daily18.GetProperty("freight").GetDecimal());
        Assert.Equal(231.00m, daily18.GetProperty("totalAmount").GetDecimal());

        var grand = rows[^1];
        Assert.Equal("total", grand.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total:", grand.GetProperty("particulars").GetString());
        Assert.Equal(331.00m, grand.GetProperty("totalAmount").GetDecimal());
    }

    [Fact]
    public async Task WholesalesSummaryByDate_ExcelExportHasCountsFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/wholesales-summary-by-date/export"
            + "?dateFrom=2024-10-01&dateTo=2024-10-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Wholesales Summary (By Date)", await reader.ReadToEndAsync());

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
        Assert.Contains("Date between 2024-10-01 and 2024-10-31", strings);
        Assert.Contains("Total Tax", strings);
        Assert.Contains("Freight", strings);
        Assert.Contains("* Return *", strings);
        Assert.Contains("Grand Total:", strings);
        Assert.Contains("Invoice(s)  counted : 4", strings);
        Assert.Contains("Credit Return(s) counted: 1", strings);
        Assert.Contains("Average Gross Sales per Invoice : $82.75", strings);
    }
}
