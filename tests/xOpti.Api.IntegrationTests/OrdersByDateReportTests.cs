using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class OrdersByDateReportTests(ApiPostgresFixture fixture)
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
            VALUES ('ZO01', 'ORDER BRAND') ON CONFLICT (brand_code) DO NOTHING;
            INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                supplier_code, brand_code, qty_total_on_hand, average_cost)
            VALUES ('ZORD01', 'GL', 'FM', '12', '0001', 'ZO01', 0, 0),
                   ('ZORD02', 'GL', 'FM', '12', '0001', 'ZO01', 0, 0)
            ON CONFLICT (sku) DO UPDATE SET
                department_code = EXCLUDED.department_code,
                class_code = EXCLUDED.class_code,
                category_code = EXCLUDED.category_code,
                brand_code = EXCLUDED.brand_code;
            INSERT INTO public.staff (staff_code, security_level, date_hired, sin)
            VALUES ('ZOA1', 0, '2019-01-01', '000000000')
            ON CONFLICT (staff_code) DO NOTHING;
            INSERT INTO public.tx_header (control_number, tx_type, tx_number, date_of_entry,
                ref_number, status, total_amount, previous_paid, this_paid, customer_id)
            VALUES
                ('ZOCTRL01', 'SA', 'SA90000001', '2023-05-17', NULL,       '1', 300.00, 50.00, 100.00, 0),
                ('ZOCTRL02', 'SA', 'SA90000002', '2023-05-18', 'RC90000002', '3', 380.00, 50.00, 330.00, 0),
                ('ZOCTRL03', 'SA', 'SA90000003', '2023-05-18', NULL,       '2', 999.00, 0.00, 0.00, 0),
                ('ZOCTRL04', 'SA', 'SA90000004', '2023-05-18', NULL,       '0', 100.00, 10.00, 0.00, 0),
                ('ZOCTRL05', 'SA', 'SA90000005', '2023-05-17', NULL,       '1', 100.00, 0.00, 0.00, 0),
                ('ZOCTRL06', 'RC', 'SA90000006', '2023-05-17', NULL,       '1', 100.00, 0.00, 100.00, 0),
                ('ZOCTRL07', 'SA', 'SA90000007', '2023-05-18', 'RC90000007', '3', 0.00, 0.00, 0.00, 0)
            ON CONFLICT (tx_number) DO UPDATE SET
                tx_type = EXCLUDED.tx_type,
                date_of_entry = EXCLUDED.date_of_entry,
                ref_number = EXCLUDED.ref_number,
                status = EXCLUDED.status,
                total_amount = EXCLUDED.total_amount,
                previous_paid = EXCLUDED.previous_paid,
                this_paid = EXCLUDED.this_paid;
            INSERT INTO public.tx_sale_person (tx_number, sales_row_no, staff_code)
            VALUES ('SA90000001', 1, 'ZOA1'), ('SA90000002', 1, 'ZOA1'),
                   ('SA90000003', 1, 'ZOA1'), ('SA90000004', 1, 'ZOA1'),
                   ('SA90000006', 1, 'ZOA1'), ('SA90000007', 1, 'ZOA1')
            ON CONFLICT (tx_number, sales_row_no, staff_code) DO NOTHING;
            INSERT INTO public.tx_details (control_number, tx_type, tx_number, date_of_entry,
                row_no, sku, qty, unit_cost, amount)
            VALUES
                ('ZOCTRL01', 'SA', 'SA90000001', '2023-05-17', 1, 'ZORD01', 1, 10.00, 100.00),
                ('ZOCTRL01', 'SA', 'SA90000001', '2023-05-17', 2, 'ZORD02', 1, 10.00, 100.00),
                ('ZOCTRL02', 'SA', 'SA90000002', '2023-05-18', 1, 'ZORD01', 1, 10.00, 380.00),
                ('ZOCTRL03', 'SA', 'SA90000003', '2023-05-18', 1, 'ZORD01', 1, 10.00, 999.00),
                ('ZOCTRL04', 'SA', 'SA90000004', '2023-05-18', 1, 'ZORD02', 1, 10.00, 100.00),
                ('ZOCTRL05', 'SA', 'SA90000005', '2023-05-17', 1, 'ZORD01', 1, 10.00, 100.00),
                ('ZOCTRL06', 'RC', 'SA90000006', '2023-05-17', 1, 'ZORD01', 1, 10.00, 100.00),
                ('ZOCTRL07', 'SA', 'SA90000007', '2023-05-18', 1, 'ZORD02', 1, 10.00, 0.00)
            ON CONFLICT (tx_type, tx_number, date_of_entry, row_no) DO UPDATE SET
                sku = EXCLUDED.sku,
                qty = EXCLUDED.qty,
                unit_cost = EXCLUDED.unit_cost,
                amount = EXCLUDED.amount;
            INSERT INTO public.payment_methods (payment_code, payment_name_short, payment_name_long)
            VALUES ('0', 'CAS', 'CASH'), ('1', 'VIS', 'VISA')
            ON CONFLICT (payment_code) DO NOTHING;
            INSERT INTO public.tx_payment (tx_number, payment_line_no, type, total_this_pay)
            VALUES ('SA90000001', 1, '0', 100.00),
                   ('SA90000001', 2, '1', 50.00),
                   ('SA90000006', 1, 'C', 100.00)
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
    public async Task OrdersByDate_GroupsByDetailDateWithStatusAmountColumns()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var body = await BodyAsync(await manager.GetAsync(
            "/api/v1/admin/inventory-reports/orders-by-date"
            + "?dateFrom=2023-05-01&dateTo=2023-05-31"));
        Assert.Equal(300.00m, body.GetProperty("totalOrderAmount").GetDecimal());
        Assert.Equal(150.00m, body.GetProperty("totalDepositReceived").GetDecimal());
        Assert.Equal(150.00m, body.GetProperty("totalBalanceDue").GetDecimal());
        Assert.Equal(380.00m, body.GetProperty("totalSalesAmount").GetDecimal());
        Assert.Equal(380.00m, body.GetProperty("totalSalesDeposit").GetDecimal());
        Assert.Equal(3, body.GetProperty("orderCount").GetInt32());
        Assert.Equal(2, body.GetProperty("voidCount").GetInt32());
        Assert.Equal(680.00m, body.GetProperty("grossSalesTotal").GetDecimal());
        Assert.Equal(226.67m, Math.Round(body.GetProperty("averageGrossSalesPerOrder").GetDecimal(), 2));

        var rows = body.GetProperty("rows").EnumerateArray().ToArray();
        var details = rows.Where(row => row.GetProperty("rowKind").GetString() == "detail").ToArray();
        Assert.Equal(5, details.Length);

        var inProgress = details.Single(row =>
            row.GetProperty("orderNumber").GetString() == "SA90000001");
        Assert.Equal("2023-05-17", inProgress.GetProperty("date").GetString());
        Assert.Equal("ZOA1", inProgress.GetProperty("staffCode").GetString());
        Assert.Equal("ZORD01/ORDER BRAND & ZORD02/ORDER BRAND",
            inProgress.GetProperty("particulars").GetString());
        Assert.Equal(new[] { "ZORD01", "ZORD02" },
            inProgress.GetProperty("skus").EnumerateArray().Select(sku => sku.GetString()));
        Assert.Equal("CASH & VISA", inProgress.GetProperty("depositMethod").GetString());
        Assert.Equal(300.00m, inProgress.GetProperty("orderAmount").GetDecimal());
        Assert.Equal(150.00m, inProgress.GetProperty("depositReceived").GetDecimal());
        Assert.Equal(150.00m, inProgress.GetProperty("balanceDue").GetDecimal());
        Assert.Equal(0m, inProgress.GetProperty("salesAmount").GetDecimal());

        var transferred = details.Single(row =>
            row.GetProperty("orderNumber").GetString() == "SA90000002");
        Assert.Equal("RC90000002", transferred.GetProperty("invoiceNumber").GetString());
        Assert.Equal("", transferred.GetProperty("depositMethod").GetString());
        Assert.Equal(0m, transferred.GetProperty("orderAmount").GetDecimal());
        Assert.Equal(380.00m, transferred.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(380.00m, transferred.GetProperty("salesDeposit").GetDecimal());

        var voidOrder = details.Single(row =>
            row.GetProperty("orderNumber").GetString()!.StartsWith("SA90000003"));
        Assert.Equal("SA90000003\n  * Void *", voidOrder.GetProperty("orderNumber").GetString());
        Assert.Equal("N/A", voidOrder.GetProperty("particulars").GetString());
        Assert.Equal("N/A", voidOrder.GetProperty("depositMethod").GetString());
        Assert.Equal(0m, voidOrder.GetProperty("orderAmount").GetDecimal());
        Assert.Equal(0m, voidOrder.GetProperty("salesAmount").GetDecimal());

        var draft = details.Single(row =>
            row.GetProperty("orderNumber").GetString() == "SA90000004");
        Assert.Equal(0m, draft.GetProperty("orderAmount").GetDecimal());
        Assert.Equal(0m, draft.GetProperty("salesDeposit").GetDecimal());

        // Excluded: no salesperson/staff row (SA90000005) and non-SA type
        // (SA90000006, stored under an SA-looking number).
        Assert.DoesNotContain(details, row =>
            row.GetProperty("orderNumber").GetString()!.Contains("SA90000005")
            || row.GetProperty("orderNumber").GetString()!.Contains("SA90000006"));

        var daily = rows.Single(row =>
            row.GetProperty("rowKind").GetString() == "daily"
            && row.GetProperty("date").GetString() == "2023-05-18");
        Assert.Equal(0m, daily.GetProperty("orderAmount").GetDecimal());
        Assert.Equal(380.00m, daily.GetProperty("salesAmount").GetDecimal());
        Assert.Equal(380.00m, daily.GetProperty("salesDeposit").GetDecimal());

        var grandTotal = rows[^1];
        Assert.Equal("total", grandTotal.GetProperty("rowKind").GetString());
        Assert.Equal("Grand Total", grandTotal.GetProperty("particulars").GetString());
        Assert.Equal(300.00m, grandTotal.GetProperty("orderAmount").GetDecimal());
        Assert.Equal(380.00m, grandTotal.GetProperty("salesAmount").GetDecimal());
    }

    [Fact]
    public async Task OrdersByDate_ExcelExportHasCountsFooter()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/inventory-reports/orders-by-date/export"
            + "?dateFrom=2023-05-01&dateTo=2023-05-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        Assert.NotNull(workbookEntry);
        using var reader = new StreamReader(workbookEntry!.Open());
        Assert.Contains("Orders Report (By Date)", await reader.ReadToEndAsync());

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
        Assert.Contains("Date between 2023-05-01 and 2023-05-31", strings);
        Assert.Contains("Deposit + Sales", strings);
        Assert.Contains("Deposit Only", strings);
        Assert.Contains("Grand Total", strings);
        Assert.Contains("Order(s) counted : 3", strings);
        Assert.Contains("Void Order(s) counted: 2", strings);
        Assert.Contains("Average Gross Sales per Order : $226.67", strings);
        Assert.Contains("Gross Sales Total (Order In Progress + Sales) : $680.00", strings);
    }
}
