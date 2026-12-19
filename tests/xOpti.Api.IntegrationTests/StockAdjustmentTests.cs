using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockAdjustmentTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> ManagerAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    [Fact]
    public async Task Adjustments_PostBothDirections_AndBlockUnexpectedDeficits()
    {
        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 300, 1, 1, 1)
                ON CONFLICT (serial_number) DO NOTHING;
                """);
        }

        var sku = "30110359";
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.branch_inventory (branch_code, sku, qty_on_hand)
                VALUES ('01', {sku}, 10)
                ON CONFLICT (branch_code, sku) DO UPDATE SET qty_on_hand = 10;
                """);
        }

        const int before = 10; // seeded branch_inventory quantity above

        using var manager = await ManagerAsync();
        var positive = await manager.PostAsync("/api/v1/inventory/adjustments", new
        {
            sku, branchCode = "01", quantityDelta = 3,
            reasonCode = "FOUND", reason = "found stock", allowNegative = false,
        }, idempotencyKey: "adj-pos-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, positive.StatusCode);
        using var positiveBody = JsonDocument.Parse(await positive.Content.ReadAsStringAsync());
        Assert.Equal(before + 3, positiveBody.RootElement.GetProperty("newOnHand").GetInt32());
        Assert.StartsWith("SJ", positiveBody.RootElement.GetProperty("txNumber").GetString());

        var blocked = await manager.PostAsync("/api/v1/inventory/adjustments", new
        {
            sku, branchCode = "01", quantityDelta = -(before + 10),
            reasonCode = "DAMAGE", reason = "too far", allowNegative = false,
        }, idempotencyKey: "adj-block-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains("shortfall", await blocked.Content.ReadAsStringAsync());

        var negative = await manager.PostAsync("/api/v1/inventory/adjustments", new
        {
            sku, branchCode = "01", quantityDelta = -2,
            reasonCode = "DAMAGE", reason = "damaged stock", allowNegative = false,
        }, idempotencyKey: "adj-neg-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, negative.StatusCode);

        await using (var context = fixture.NewContext())
        {
            Assert.Equal(before + 1,
                (await context.BranchInventory.SingleAsync(row =>
                    row.BranchCode == "01" && row.Sku == sku)).QtyOnHand);
            Assert.True(await context.AuditLogs.AnyAsync(row =>
                row.Action == "stock.adjust" && row.Details!.Contains("damaged stock")));
        }
    }

    [Fact]
    public async Task AdjustmentDraft_SplitsIncreaseAndDecrease_AndPostsOnce()
    {
        const string sku = "ZSJ001";
        var lotNo = "ZL" + Guid.NewGuid().ToString("N")[..8];
        await using (var context = fixture.NewContext())
        {
            // Static seed rows (no parameters) execute as one batch.
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.department (department_code, department_name)
                VALUES ('ZA', 'Adjust Dept') ON CONFLICT (department_code) DO NOTHING;
                INSERT INTO public.class (department, class_code, class_name)
                VALUES ('ZA', 'DF', 'Adjust Class') ON CONFLICT (department, class_code) DO NOTHING;
                INSERT INTO public.category (department_code, class_code, category_code, category_name)
                VALUES ('ZA', 'DF', '95', 'Adjust Category')
                ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Adjust Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('ZAB1', 'Adjust Brand') ON CONFLICT (brand_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 400, 1, 1, 1)
                ON CONFLICT (serial_number) DO NOTHING;
                INSERT INTO public.staff (staff_code, staff_full_name, security_level, date_hired, sin)
                VALUES ('SR05', 'Adjust Staff', 5, CURRENT_TIMESTAMP, '000000005')
                ON CONFLICT (staff_code) DO UPDATE SET staff_full_name = EXCLUDED.staff_full_name;
                """);
            // SKU-specific rows are inserted one statement at a time so
            // Npgsql parameters apply correctly.
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                    supplier_code, brand_code, qty_total_on_hand, average_cost, model, color, size)
                VALUES ({sku}, 'ZA', 'DF', '95', '0001', 'ZAB1', 5, 10, 'ADJ-MODEL', 'BLK', '55')
                ON CONFLICT (sku) DO UPDATE SET qty_total_on_hand = 5, average_cost = 10;
                """);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.invt_lot_record (sku, lot_no, date_received, supplier_code,
                    qty_purchased, qty_used, qty_on_hand, unit_amount_purchased, total_amount_purchased)
                VALUES ({sku}, {lotNo}, CURRENT_TIMESTAMP, '0001', 5, 0, 5, 10, 50)
                ON CONFLICT (sku, lot_no) DO UPDATE SET
                    qty_purchased = 5, qty_used = 0, qty_on_hand = 5;
                """);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.branch_inventory (branch_code, sku, qty_on_hand)
                VALUES ('01', {sku}, 5)
                ON CONFLICT (branch_code, sku) DO UPDATE SET qty_on_hand = 5;
                """);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.retail_price (sku, least_selling_price, retail_price,
                    retail_markdown_amt, retail_markdown_pct)
                VALUES ({sku}, 10, 20, 0, 0)
                ON CONFLICT (sku) DO UPDATE SET least_selling_price = 10;
                """);
        }

        using var manager = await ManagerAsync();
        var key = "sj-draft-" + Guid.NewGuid().ToString("N");
        object DraftBody(int inc, int dec) => new
        {
            staffCode = "SR05",
            referenceNumber = "REF9001",
            particulars = "Adjust draft",
            adjustedOn = "2031-04-12",
            lines = new[]
            {
                new { sku, qtyIncr = inc, qtyDecr = dec, remarks = "counted" },
            },
        };

        var created = await manager.PostAsync(
            "/api/v1/inventory/adjustments/drafts", DraftBody(3, 0), idempotencyKey: key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var sjNumber = createdBody.RootElement.GetProperty("txNumber").GetString()!;
        Assert.StartsWith("SJ", sjNumber);
        Assert.Equal("Draft", createdBody.RootElement.GetProperty("statusText").GetString());
        Assert.Equal(3, createdBody.RootElement.GetProperty("totalQtyIncr").GetInt32());

        // A draft does not move stock.
        await using (var context = fixture.NewContext())
        {
            Assert.Equal(5, (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand);
        }

        var updated = await manager.PutAsync(
            $"/api/v1/inventory/adjustments/drafts/{sjNumber}", DraftBody(0, 2),
            idempotencyKey: key + "-u");
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var updatedBody = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
        Assert.Equal(2, updatedBody.RootElement.GetProperty("totalQtyDecr").GetInt32());

        var posted = await manager.PostAsync(
            $"/api/v1/inventory/adjustments/{sjNumber}/post", new { branchCode = "01" });
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
        using var postedBody = JsonDocument.Parse(await posted.Content.ReadAsStringAsync());
        Assert.Equal("1", postedBody.RootElement.GetProperty("status").GetString());
        Assert.Equal("Posted", postedBody.RootElement.GetProperty("statusText").GetString());

        await using (var context = fixture.NewContext())
        {
            Assert.Equal(3, (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand);
            Assert.Equal(3, (await context.LotRecords.SingleAsync(
                row => row.Sku == sku && row.LotNo == lotNo)).QtyOnHand);
            var detail = await context.TxDetails.SingleAsync(row => row.TxNumber == sjNumber);
            Assert.Equal(-2, detail.Qty);
            Assert.Equal("10.0000", detail.UnitCost.Amount.ToString("0.0000"));
            Assert.Equal("10.0000", detail.UnitLsp.Amount.ToString("0.0000"));
            Assert.Equal("counted", detail.Remarks);

            var invSummary = await context.InvtSummaries.SingleAsync(row =>
                row.Sku == sku && row.Year == 2031 && row.Month == 4);
            Assert.Equal(-2, invSummary.QtyAdjustedDecr);
            Assert.Equal(-20m, invSummary.AmountAdjustedDecr);
            var catSummary = await context.CategorySummaries.SingleAsync(row =>
                row.DepartmentCode == "ZA" && row.ClassCode == "DF" && row.CategoryCode == "95"
                && row.Year == 2031 && row.Month == 4);
            Assert.Equal(-2, catSummary.QtyAdjustedDecr);
        }

        var recent = await manager.GetAsync("/api/v1/inventory/adjustments/recent?limit=5");
        Assert.Equal(HttpStatusCode.OK, recent.StatusCode);
        using var recentBody = JsonDocument.Parse(await recent.Content.ReadAsStringAsync());
        Assert.Equal(sjNumber, recentBody.RootElement[0].GetProperty("txNumber").GetString());
    }
}
