using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class RejectStockTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> ManagerAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    [Fact]
    public async Task Rejection_GuardsAvailableQuantity_AndReferencesTheReceipt()
    {
        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Reject Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 200, 1, 1, 1)
                ON CONFLICT (serial_number) DO NOTHING;
                """);
        }

        using var manager = await ManagerAsync();
        var sku = "30110359";
        var lotNo = "RJT" + Guid.NewGuid().ToString("N")[..6];

        var receipt = await manager.PostAsync("/api/v1/purchasing/receipts", new
        {
            supplierCode = "0001", branchCode = "01", reason = "receipt for rejection",
            lines = new[] { new { sku, lotNo, quantity = 5, unitCost = 4.3650m,
                gstAmount = 0m, pstAmount = 0m, taxCode = "N" } },
        }, idempotencyKey: "sr-rj-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, receipt.StatusCode);
        using var receiptBody = JsonDocument.Parse(await receipt.Content.ReadAsStringAsync());
        var original = receiptBody.RootElement.GetProperty("txNumber").GetString()!;

        int before;
        await using (var context = fixture.NewContext())
        {
            before = (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand;
        }

        var over = await manager.PostAsync("/api/v1/purchasing/rejections", new
        {
            supplierCode = "0001", branchCode = "01", originalTxNumber = original,
            reason = "over return",
            lines = new[] { new { sku, lotNo, quantity = 6, unitCost = 4.3650m,
                gstAmount = 0m, pstAmount = 0m, taxCode = "N" } },
        }, idempotencyKey: "rj-over-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, over.StatusCode);
        Assert.Contains("5 unit(s) available", await over.Content.ReadAsStringAsync());

        var rejection = await manager.PostAsync("/api/v1/purchasing/rejections", new
        {
            supplierCode = "0001", branchCode = "01", originalTxNumber = original,
            reason = "damaged stock",
            lines = new[] { new { sku, lotNo, quantity = 2, unitCost = 4.3650m,
                gstAmount = 0m, pstAmount = 0m, taxCode = "N" } },
        }, idempotencyKey: "rj-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, rejection.StatusCode);
        using var rejectionBody = JsonDocument.Parse(await rejection.Content.ReadAsStringAsync());
        var rjNumber = rejectionBody.RootElement.GetProperty("txNumber").GetString()!;
        Assert.StartsWith("RJ", rjNumber);
        Assert.Equal(original, rejectionBody.RootElement.GetProperty("originalTxNumber").GetString());

        await using (var context = fixture.NewContext())
        {
            var inventory = await context.InventoryItems.SingleAsync(row => row.Sku == sku);
            Assert.Equal(before - 2, inventory.QtyTotalOnHand);
            var header = await context.TxHeaders.SingleAsync(row => row.TxNumber == rjNumber);
            Assert.Equal(original, header.RefNumber);
            Assert.Equal(-2, header.TotalQty);
            Assert.Equal(3, (await context.LotRecords.SingleAsync(row => row.Sku == sku && row.LotNo == lotNo)).QtyOnHand);
        }

        // The entry screen always shows the rejection as positive values,
        // even though RJ rows are stored with the legacy negative signs.
        var pulled = await manager.GetAsync($"/api/v1/purchasing/rejections/{rjNumber}");
        Assert.Equal(HttpStatusCode.OK, pulled.StatusCode);
        using var pulledBody = JsonDocument.Parse(await pulled.Content.ReadAsStringAsync());
        var pulledLine = pulledBody.RootElement.GetProperty("lines")[0];
        Assert.Equal(2, pulledLine.GetProperty("qty").GetInt32());
        Assert.Equal(4.365m, pulledLine.GetProperty("unitAmount").GetDecimal());
        Assert.Equal(8.73m, pulledLine.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task RejectDraft_ConsumesLotsOnlyWhenPosted()
    {
        const string sku = "ZSRJ001";
        var lotNo = "ZL" + Guid.NewGuid().ToString("N")[..8];
        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync($"""
                INSERT INTO public.department (department_code, department_name)
                VALUES ('ZR', 'Reject Dept') ON CONFLICT (department_code) DO NOTHING;
                INSERT INTO public.class (department, class_code, class_name)
                VALUES ('ZR', 'DF', 'Reject Class') ON CONFLICT (department, class_code) DO NOTHING;
                INSERT INTO public.category (department_code, class_code, category_code, category_name)
                VALUES ('ZR', 'DF', '96', 'Reject Category')
                ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Reject Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('ZRB1', 'Reject Brand') ON CONFLICT (brand_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 300, 1, 1, 1)
                ON CONFLICT (serial_number) DO NOTHING;
                INSERT INTO public.staff (staff_code, staff_full_name, security_level, date_hired, sin)
                VALUES ('SR04', 'Reject Staff', 5, CURRENT_TIMESTAMP, '000000004')
                ON CONFLICT (staff_code) DO UPDATE SET staff_full_name = EXCLUDED.staff_full_name;
                INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                    supplier_code, brand_code, qty_total_on_hand, average_cost, model, color, size)
                VALUES ('{sku}', 'ZR', 'DF', '96', '0001', 'ZRB1', 5, 10, 'REJ-MODEL', 'GRN', '52')
                ON CONFLICT (sku) DO UPDATE SET qty_total_on_hand = 5, average_cost = 10;
                INSERT INTO public.invt_lot_record (sku, lot_no, date_received, supplier_code,
                    qty_purchased, qty_used, qty_on_hand, unit_amount_purchased, total_amount_purchased)
                VALUES ('{sku}', '{lotNo}', CURRENT_TIMESTAMP, '0001', 5, 0, 5, 10, 50)
                ON CONFLICT (sku, lot_no) DO UPDATE SET
                    qty_purchased = 5, qty_used = 0, qty_on_hand = 5,
                    unit_amount_purchased = 10, total_amount_purchased = 50;
                INSERT INTO public.branch_inventory (branch_code, sku, qty_on_hand)
                VALUES ('01', '{sku}', 5)
                ON CONFLICT (branch_code, sku) DO UPDATE SET qty_on_hand = 5;
                INSERT INTO public.retail_price (sku, least_selling_price, retail_price,
                    retail_markdown_amt, retail_markdown_pct)
                VALUES ('{sku}', 12.5, 20, 0, 0)
                ON CONFLICT (sku) DO UPDATE SET least_selling_price = 12.5;
                """);
        }

        using var manager = await ManagerAsync();
        var key = "rj-draft-" + Guid.NewGuid().ToString("N");
        object DraftBody(int qty) => new
        {
            supplierCode = "0001",
            staffCode = "SR04",
            originalInvoiceNumber = "INV777",
            particulars = "Reject draft",
            rejectedOn = "2031-03-12",
            lines = new[] { new { sku, qty, unitAmount = 10m } },
        };

        var created = await manager.PostAsync(
            "/api/v1/purchasing/rejections/drafts", DraftBody(3), idempotencyKey: key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var rjNumber = createdBody.RootElement.GetProperty("txNumber").GetString()!;
        Assert.StartsWith("RJ", rjNumber);
        Assert.Equal("0", createdBody.RootElement.GetProperty("status").GetString());
        Assert.Equal("Draft", createdBody.RootElement.GetProperty("statusText").GetString());
        Assert.Equal(3, createdBody.RootElement.GetProperty("totalQty").GetInt32());
        Assert.Equal(30m, createdBody.RootElement.GetProperty("totalAmount").GetDecimal());

        // A draft does not consume a lot.
        await using (var context = fixture.NewContext())
        {
            Assert.Equal(5, (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand);
            Assert.Equal(5, (await context.LotRecords.SingleAsync(
                row => row.Sku == sku && row.LotNo == lotNo)).QtyOnHand);
        }

        var found = await manager.GetAsync($"/api/v1/purchasing/rejections/{rjNumber}");
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        using var foundBody = JsonDocument.Parse(await found.Content.ReadAsStringAsync());
        Assert.Equal("INV777", foundBody.RootElement.GetProperty("originalInvoiceNumber").GetString());
        Assert.Equal(3, foundBody.RootElement.GetProperty("lines")[0].GetProperty("qty").GetInt32());
        Assert.Equal(10m, foundBody.RootElement.GetProperty("lines")[0].GetProperty("unitAmount").GetDecimal());

        var posted = await manager.PostAsync(
            $"/api/v1/purchasing/rejections/{rjNumber}/post", new { branchCode = "01" });
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
        using var postedBody = JsonDocument.Parse(await posted.Content.ReadAsStringAsync());
        Assert.Equal("1", postedBody.RootElement.GetProperty("status").GetString());
        Assert.Equal("Posted", postedBody.RootElement.GetProperty("statusText").GetString());

        await using (var context = fixture.NewContext())
        {
            Assert.Equal(2, (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand);
            var lot = await context.LotRecords.SingleAsync(row => row.Sku == sku && row.LotNo == lotNo);
            Assert.Equal(2, lot.QtyOnHand);
            Assert.Equal(3, lot.QtyUsed);
            var detail = await context.TxDetails.SingleAsync(row => row.TxNumber == rjNumber);
            Assert.Equal("12.5000", detail.UnitLsp.Amount.ToString("0.0000"));

            var summaryDate = new DateTime(2031, 3, 1);
            var supplierSummary = await context.SupplierSummaries.SingleAsync(row =>
                row.SupplierCode == "0001" && row.Year == 2031 && row.Month == 3
                && row.FirstDateOfMonth == summaryDate);
            Assert.Equal(-3, supplierSummary.QtyRejected);
            Assert.Equal(-30m, supplierSummary.AmountRejected);
            var invSummary = await context.InvtSummaries.SingleAsync(row =>
                row.Sku == sku && row.Year == 2031 && row.Month == 3
                && row.FirstDateOfMonth == summaryDate);
            Assert.Equal(-3, invSummary.QtyRejected);
            Assert.Equal(-30m, invSummary.AmountRejected);
            var catSummary = await context.CategorySummaries.SingleAsync(row =>
                row.DepartmentCode == "ZR" && row.ClassCode == "DF"
                && row.CategoryCode == "96" && row.Year == 2031 && row.Month == 3
                && row.FirstDateOfMonth == summaryDate);
            Assert.Equal(-3, catSummary.QtyRejected);
        }

        // Posting again is a no-op.
        var again = await manager.PostAsync(
            $"/api/v1/purchasing/rejections/{rjNumber}/post", new { branchCode = "01" });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        await using (var context = fixture.NewContext())
        {
            Assert.Equal(2, (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand);
        }

        var recent = await manager.GetAsync("/api/v1/purchasing/rejections/recent?limit=5");
        Assert.Equal(HttpStatusCode.OK, recent.StatusCode);
        using var recentBody = JsonDocument.Parse(await recent.Content.ReadAsStringAsync());
        Assert.Equal(rjNumber, recentBody.RootElement[0].GetProperty("txNumber").GetString());
    }
}
