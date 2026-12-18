using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class ReceiveStockTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> ManagerAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    [Fact]
    public async Task Receipt_PostsOnce_PersistsLotAndInventory_AndIsIdempotent()
    {
        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Seed Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 100, 1, 1, 1)
                ON CONFLICT (serial_number) DO NOTHING;
                """);
        }

        var sku = "30110359";
        int before;
        await using (var context = fixture.NewContext())
        {
            before = (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand;
        }

        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await manager.SignInAsync("manager", SeedData.Password)).Status);
        var key = "sr-" + Guid.NewGuid().ToString("N");
        var body = new
        {
            supplierCode = "0001",
            branchCode = "01",
            reason = "receive stock",
            lines = new[]
            {
                new { sku, lotNo = "", quantity = 5, unitCost = 4.3650m,
                    gstAmount = 0.22m, pstAmount = 0.31m, taxCode = "B" },
            },
        };

        var first = await manager.PostAsync("/api/v1/purchasing/receipts", body, idempotencyKey: key);
        if (first.StatusCode != HttpStatusCode.Created)
        {
            var exceptions = string.Join("\n", factory.Logs.Snapshot()
                .Where(entry => entry.Exception is not null)
                .Select(entry => entry.Exception!.ToString()));
            Assert.Fail($"{first.StatusCode}: {await first.Content.ReadAsStringAsync()}\n{exceptions}");
        }
        using var firstBody = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        var txNumber = firstBody.RootElement.GetProperty("txNumber").GetString()!;
        Assert.StartsWith("SR", txNumber);
        Assert.Equal(21.825m, firstBody.RootElement.GetProperty("totalCost").GetDecimal());
        Assert.Equal(0.53m, firstBody.RootElement.GetProperty("totalTax").GetDecimal());

        var controlNumber = firstBody.RootElement.GetProperty("controlNumber").GetString()!;
        Assert.Equal(8, controlNumber.Length);

        var replay = await manager.PostAsync("/api/v1/purchasing/receipts", body, idempotencyKey: key);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        using var replayBody = JsonDocument.Parse(await replay.Content.ReadAsStringAsync());
        Assert.Equal(txNumber, replayBody.RootElement.GetProperty("txNumber").GetString());

        await using (var context = fixture.NewContext())
        {
            var inventory = await context.InventoryItems.SingleAsync(row => row.Sku == sku);
            Assert.Equal(before + 5, inventory.QtyTotalOnHand); // replayed once, not twice
            Assert.True(await context.LotRecords.AnyAsync(row =>
                row.Sku == sku && row.LotNo == controlNumber));
            var header = await context.TxHeaders.SingleAsync(row => row.TxNumber == txNumber);
            Assert.Equal("21.8250", header.TotalCost.Amount.ToString("0.0000"));
            Assert.True(await context.AuditLogs.AnyAsync(row =>
                row.EntityId == txNumber && row.Action == "stock.receive"));
        }

        var invalid = await manager.PostAsync("/api/v1/purchasing/receipts", new
        {
            supplierCode = "0001", branchCode = "01", reason = "bad line",
            lines = new[] { new { sku, lotNo = "BAD", quantity = 0, unitCost = 1m,
                gstAmount = 0m, pstAmount = 0m, taxCode = "N" } },
        }, idempotencyKey: "sr-bad-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Receipt_PersistsLegacyHeaderAndLineFields()
    {
        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Seed Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 100, 1, 1, 1)
                ON CONFLICT (serial_number) DO NOTHING;
                INSERT INTO public.staff (staff_code, staff_full_name, security_level, date_hired, sin)
                VALUES ('SR01', 'Receiving Staff', 5, CURRENT_TIMESTAMP, '000000001')
                ON CONFLICT (staff_code) DO UPDATE SET staff_full_name = EXCLUDED.staff_full_name;
                """);
        }

        using var manager = await ManagerAsync();
        var key = "sr-legacy-" + Guid.NewGuid().ToString("N");
        var response = await manager.PostAsync("/api/v1/purchasing/receipts", new
        {
            supplierCode = "0001",
            branchCode = "01",
            reason = "legacy header",
            staffCode = "SR01",
            purchaseOrderNumber = "PO0001",
            invoiceNumber = "INV001",
            particulars = "Legacy header",
            freight = 5m,
            receivedOn = "2024-11-17",
            lines = new[]
            {
                new { sku = "30110359", lotNo = "LT" + key[..8], quantity = 2, unitCost = 40m,
                    gstAmount = 0.50m, pstAmount = 0.25m, taxCode = "B",
                    markDownAmount = 4m, markDownPercent = 10d, unitLsp = 100m },
            },
        }, idempotencyKey: key);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var txNumber = body.RootElement.GetProperty("txNumber").GetString()!;
        Assert.Equal(72m, body.RootElement.GetProperty("totalCost").GetDecimal());
        Assert.Equal(0.75m, body.RootElement.GetProperty("totalTax").GetDecimal());

        await using var verify = fixture.NewContext();
        var header = await verify.TxHeaders.SingleAsync(row => row.TxNumber == txNumber);
        Assert.Equal(new DateTime(2024, 11, 17), header.DateOfEntry.UtcDateTime.Date);
        Assert.Equal("INV001", header.RefNumber);
        Assert.Equal("PO0001", header.TrackingNumber);
        Assert.Equal("Legacy header", header.Particulars);
        Assert.Equal("72.0000", header.TotalCost.Amount.ToString("0.0000"));
        Assert.Equal("5.0000", header.OtherCharges.Amount.ToString("0.0000"));
        Assert.Equal("77.7500", header.GrossSale.Amount.ToString("0.0000"));
        var detail = await verify.TxDetails.SingleAsync(row => row.TxNumber == txNumber);
        Assert.Equal("4.0000", detail.MarkDownAmount.Amount.ToString("0.0000"));
        Assert.Equal(10d, detail.MarkDownPercent);
        Assert.Equal("100.0000", detail.UnitLsp.Amount.ToString("0.0000"));
        Assert.True(await verify.TxSalePersons.AnyAsync(row =>
            row.TxNumber == txNumber && row.StaffCode == "SR01"));
    }

    [Fact]
    public async Task ReceivingDirectory_ListsStaffAndSuppliers()
    {
        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.staff (staff_code, staff_full_name, security_level, date_hired, sin)
                VALUES ('ZS02', 'Directory Staff', 5, CURRENT_TIMESTAMP, '000000002')
                ON CONFLICT (staff_code) DO UPDATE SET staff_full_name = EXCLUDED.staff_full_name;
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('ZSR2', 'Directory Supplier')
                ON CONFLICT (supplier_code) DO UPDATE SET supplier_name = EXCLUDED.supplier_name;
                """);
        }

        using var manager = await ManagerAsync();
        using var staff = JsonDocument.Parse(
            await (await manager.GetAsync("/api/v1/purchasing/staff")).Content.ReadAsStringAsync());
        Assert.Contains(staff.RootElement.EnumerateArray(), row =>
            row.GetProperty("code").GetString() == "ZS02"
            && row.GetProperty("fullName").GetString() == "Directory Staff");
        using var suppliers = JsonDocument.Parse(
            await (await manager.GetAsync("/api/v1/purchasing/suppliers")).Content.ReadAsStringAsync());
        Assert.Contains(suppliers.RootElement.EnumerateArray(), row =>
            row.GetProperty("code").GetString() == "ZSR2"
            && row.GetProperty("name").GetString() == "Directory Supplier");

        using var branches = JsonDocument.Parse(
            await (await manager.GetAsync("/api/v1/purchasing/branches")).Content.ReadAsStringAsync());
        var branchRows = branches.RootElement.GetProperty("branches").EnumerateArray().ToArray();
        Assert.Contains(branchRows, row => row.GetProperty("code").GetString() == "01");
        var defaultBranch = branches.RootElement.GetProperty("defaultBranchCode").GetString();
        Assert.False(string.IsNullOrEmpty(defaultBranch));
        Assert.Contains(branchRows, row => row.GetProperty("code").GetString() == defaultBranch);
    }

    [Fact]
    public async Task ReceiptDraft_IsNotPostedUntilPost_ThenAppliesInventory()
    {
        const string sku = "ZSDR001";
        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.department (department_code, department_name)
                VALUES ('ZQ', 'Draft Dept') ON CONFLICT (department_code) DO NOTHING;
                INSERT INTO public.class (department, class_code, class_name)
                VALUES ('ZQ', 'DF', 'Draft Class') ON CONFLICT (department, class_code) DO NOTHING;
                INSERT INTO public.category (department_code, class_code, category_code, category_name)
                VALUES ('ZQ', 'DF', '97', 'Draft Category')
                ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Seed Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('ZOLB', 'Draft Brand') ON CONFLICT (brand_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 100, 1, 1, 1)
                ON CONFLICT (serial_number) DO NOTHING;
                INSERT INTO public.staff (staff_code, staff_full_name, security_level, date_hired, sin)
                VALUES ('SR03', 'Draft Staff', 5, CURRENT_TIMESTAMP, '000000003')
                ON CONFLICT (staff_code) DO UPDATE SET staff_full_name = EXCLUDED.staff_full_name;
                INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                    supplier_code, brand_code, qty_total_on_hand, average_cost, model, color, size)
                VALUES ('ZSDR001', 'ZQ', 'DF', '97', '0001', 'ZOLB', 0, 0, 'DRAFT-MODEL', 'BLK', '50')
                ON CONFLICT (sku) DO UPDATE SET qty_total_on_hand = 0, average_cost = 0;
                """);
        }

        int before;
        await using (var context = fixture.NewContext())
        {
            before = (await context.InventoryItems.SingleAsync(row => row.Sku == sku)).QtyTotalOnHand;
        }

        using var manager = await ManagerAsync();
        var key = "sr-draft-" + Guid.NewGuid().ToString("N");
        object DraftBody(int qty) => new
        {
            supplierCode = "0001",
            staffCode = "SR03",
            purchaseOrderNumber = "PO9001",
            invoiceNumber = "INV9001",
            particulars = "Draft document",
            freight = 3m,
            receivedOn = "2031-02-15",
            taxAmount = 0.3m,
            lines = new[]
            {
                new { sku, lotNo = "", qty, unitCost = 10m, markDownAmount = 1m,
                    markDownPercent = 10d, unitLsp = 15m, taxCode = "N",
                    gstAmount = 0m, pstAmount = 0m },
            },
        };

        var created = await manager.PostAsync(
            "/api/v1/purchasing/receipts/drafts", DraftBody(3), idempotencyKey: key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var txNumber = createdBody.RootElement.GetProperty("txNumber").GetString()!;
        var controlNumber = createdBody.RootElement.GetProperty("controlNumber").GetString()!;
        Assert.StartsWith("SR", txNumber);
        Assert.Equal("0", createdBody.RootElement.GetProperty("status").GetString());
        Assert.Equal("Draft", createdBody.RootElement.GetProperty("statusText").GetString());
        Assert.Equal(27m, createdBody.RootElement.GetProperty("netPurchase").GetDecimal());

        // A draft does not move stock.
        await using (var context = fixture.NewContext())
        {
            Assert.Equal(before, (await context.InventoryItems
                .SingleAsync(row => row.Sku == sku)).QtyTotalOnHand);
        }

        var found = await manager.GetAsync($"/api/v1/purchasing/receipts/{txNumber}");
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        using var foundBody = JsonDocument.Parse(await found.Content.ReadAsStringAsync());
        Assert.Equal("PO9001", foundBody.RootElement.GetProperty("purchaseOrderNumber").GetString());
        Assert.Equal("INV9001", foundBody.RootElement.GetProperty("invoiceNumber").GetString());
        Assert.Equal("2031-02-15", foundBody.RootElement.GetProperty("receivedOn").GetString());
        var foundLine = foundBody.RootElement.GetProperty("lines")[0];
        Assert.Equal(controlNumber, foundLine.GetProperty("lotNo").GetString());
        Assert.Equal(0.3m, foundBody.RootElement.GetProperty("totalTax").GetDecimal());

        var updated = await manager.PutAsync(
            $"/api/v1/purchasing/receipts/drafts/{txNumber}", DraftBody(4),
            idempotencyKey: key + "-u");
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var updatedBody = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
        Assert.Equal(36m, updatedBody.RootElement.GetProperty("netPurchase").GetDecimal());
        Assert.Equal(4, updatedBody.RootElement.GetProperty("lines")[0]
            .GetProperty("qty").GetInt32());

        var posted = await manager.PostAsync(
            $"/api/v1/purchasing/receipts/{txNumber}/post", new { branchCode = "01" });
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
        using var postedBody = JsonDocument.Parse(await posted.Content.ReadAsStringAsync());
        Assert.Equal("1", postedBody.RootElement.GetProperty("status").GetString());
        Assert.Equal("Posted", postedBody.RootElement.GetProperty("statusText").GetString());

        var recent = await manager.GetAsync("/api/v1/purchasing/receipts/recent?limit=5");
        Assert.Equal(HttpStatusCode.OK, recent.StatusCode);
        using var recentBody = JsonDocument.Parse(await recent.Content.ReadAsStringAsync());
        var newest = recentBody.RootElement[0];
        Assert.Equal(txNumber, newest.GetProperty("txNumber").GetString());
        Assert.Equal("Posted", newest.GetProperty("statusText").GetString());

        await using (var context = fixture.NewContext())
        {
            Assert.Equal(before + 4, (await context.InventoryItems
                .SingleAsync(row => row.Sku == sku)).QtyTotalOnHand);
            Assert.True(await context.LotRecords.AnyAsync(row =>
                row.Sku == sku && row.LotNo == controlNumber && row.QtyPurchased == 4));
            Assert.Equal("1", (await context.TxHeaders
                .SingleAsync(row => row.TxNumber == txNumber)).Status);
        }

        // A posted document can no longer be edited as a draft.
        var again = await manager.PutAsync(
            $"/api/v1/purchasing/receipts/drafts/{txNumber}", DraftBody(5),
            idempotencyKey: key + "-v");
        Assert.False(again.IsSuccessStatusCode);
    }
}
