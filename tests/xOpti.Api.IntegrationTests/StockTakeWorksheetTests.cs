using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StockTakeWorksheetTests(ApiPostgresFixture fixture)
{
    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response,
        XOptiApiFactory factory, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            var exceptions = string.Join("\n", factory.Logs.Snapshot()
                .Where(entry => entry.Exception is not null)
                .Select(entry => entry.Exception!.ToString()));
            Assert.Fail($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}\n{exceptions}");
        }
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private async Task<(string Sku, string DepartmentCode)> SeedAsync()
    {
        var sku = "ST" + Random.Shared.Next(100000, 999999);
        var tag = Random.Shared.Next(10, 99).ToString();
        var dept = tag;
        var cls = tag;
        var cat = tag;
        var brand = "B" + tag;
        var supplier = "P" + tag;
        await using var seed = fixture.NewContext();
        seed.Departments.Add(new Department { DepartmentCode = dept, DepartmentName = "Glasses" });
        seed.Classes.Add(new Class { Department = dept, ClassCode = cls, ClassName = "Frame" });
        seed.Categories.Add(new Category
        {
            DepartmentCode = dept, ClassCode = cls, CategoryCode = cat, CategoryName = "LOCAL",
        });
        seed.Brands.Add(new Brand { BrandCode = brand, BrandDescription = "POLICE" });
        seed.Suppliers.Add(new Supplier { SupplierCode = supplier, SupplierName = "Optical Expressions" });
        seed.InventoryItems.Add(new Inventory
        {
            Sku = sku, DepartmentCode = dept, ClassCode = cls, CategoryCode = cat,
            SupplierCode = supplier, BrandCode = brand, Model = "MODEL-X", Color = "001",
            Name = "Stock take frame", QtyTotalOnHand = 10, AverageCost = Money.From(40m),
        });
        seed.RetailPrices.Add(new RetailPrice
        {
            Sku = sku, LeastSellingPrice = 100m, RetailPriceValue = 150m,
        });
        seed.BranchInventory.Add(new BranchInventory
        {
            BranchCode = "01", Sku = sku, QtyOnHand = 10,
        });
        seed.LotRecords.Add(new InvtLotRecord
        {
            Sku = sku, LotNo = "LOT" + tag, DateReceived = DateTime.UtcNow,
            SupplierCode = supplier, QtyPurchased = 10, QtyUsed = 0, QtyOnHand = 10,
            UnitAmountPurchased = Money.From(40m), TotalAmountPurchased = Money.From(400m),
        });
        await seed.SaveChangesAsync();
        return (sku, dept);
    }

    [Fact]
    public async Task WorksheetLifecycle_AddEditImportPrintUpdateAndDelete()
    {
        var (sku, dept) = await SeedAsync();
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await manager.SignInAsync("manager", SeedData.Password)).Status);

        // Add: name-only worksheet with Empty status.
        var name = "ST-" + Guid.NewGuid().ToString("N")[..10];
        var created = await BodyAsync(await manager.PostAsync(
            "/api/v1/inventory/stock-takes/worksheets", new { name, reason = "stock take lifecycle" }),
            factory, HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal("Empty", created.GetProperty("statusText").GetString());

        // Cascade SKUs into the worksheet.
        var added = await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/skus",
            new { filter = new { departmentCode = dept }, reason = "cascade department" }),
            factory, HttpStatusCode.OK);
        Assert.Equal(1, added.GetProperty("added").GetInt32());
        var page = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}"), factory, HttpStatusCode.OK);
        var row = page.GetProperty("rows").EnumerateArray().Single();
        Assert.Equal(sku, row.GetProperty("sku").GetString());
        Assert.Equal("Glasses", row.GetProperty("department").GetString());
        Assert.Equal("Optical Expressions", row.GetProperty("supplier").GetString());
        Assert.Equal(10, row.GetProperty("computerQty").GetDouble());
        Assert.Equal(-10, row.GetProperty("diffQty").GetDouble());

        // Edit: status 1 + manual count entry.
        var edited = await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/status",
            new { status = 1, reason = "start edit" }), factory, HttpStatusCode.OK);
        Assert.Equal("Edit", edited.GetProperty("statusText").GetString());
        var counted = await BodyAsync(await manager.PatchAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/counts",
            new { sku, physicalQty = 2, reason = "manual count" }), factory, HttpStatusCode.OK);
        Assert.Equal(2, counted.GetProperty("physicalQty").GetDouble());
        Assert.Equal(-8, counted.GetProperty("diffQty").GetDouble());

        // Import: a scanner file with a repeated valid SKU and an unknown SKU.
        var import = await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/import/select",
            new
            {
                fileName = "scan.txt",
                content = $"{sku},desc\n{sku},desc\n99999999,unknown\n",
                reason = "scanner data",
            }), factory, HttpStatusCode.OK);
        Assert.Equal(1, import.GetProperty("accepted").GetInt32());
        Assert.Equal(1, import.GetProperty("rejected").GetInt32());
        var errors = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/import/errors"), factory, HttpStatusCode.OK);
        Assert.Equal("99999999", errors.EnumerateArray().Single().GetProperty("sku").GetString());

        var written = await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/import/write",
            new { reason = "write scanner data" }), factory, HttpStatusCode.OK);
        Assert.Equal(1, written.GetProperty("appliedRows").GetInt32());
        Assert.Equal(2, written.GetProperty("totalCounted").GetInt32());

        page = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}"), factory, HttpStatusCode.OK);
        row = page.GetProperty("rows").EnumerateArray().Single();
        Assert.Equal(4, row.GetProperty("physicalQty").GetDouble());
        Assert.Equal(-6, row.GetProperty("diffQty").GetDouble());

        // Print: all three reports produce PDFs and mark status Printed.
        foreach (var report in new[] { "workbook", "journal", "exceptional" })
        {
            var print = await manager.PostAsync(
                $"/api/v1/inventory/stock-takes/worksheets/{id}/prints",
                new { report, reprint = false, terminalCode = "01", reason = "print " + report });
            if (print.StatusCode != HttpStatusCode.OK)
            {
                var exceptions = string.Join("\n", factory.Logs.Snapshot()
                    .Where(entry => entry.Exception is not null)
                    .Select(entry => entry.Exception!.ToString()));
                Assert.Fail($"Print {report} failed: {print.StatusCode}: "
                    + $"{await print.Content.ReadAsStringAsync()}\n{exceptions}");
            }
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(
                (await print.Content.ReadAsByteArrayAsync())[..4]));
        }
        var printed = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}"), factory, HttpStatusCode.OK);
        Assert.Equal("Printed", printed.GetProperty("statusText").GetString());

        // Update: generate and post the SJ adjustment, stock changes, status Updated.
        var updated = await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/update",
            new { reason = "update worksheet" }), factory, HttpStatusCode.OK);
        var txNumber = updated.GetProperty("txNumber").GetString()!;
        Assert.StartsWith("SJ", txNumber);
        Assert.Equal(-6, updated.GetProperty("totalDifference").GetInt32());

        await using (var verify = fixture.NewContext())
        {
            Assert.Equal(4, (await verify.InventoryItems.SingleAsync(item => item.Sku == sku))
                .QtyTotalOnHand);
            var header = await verify.TxHeaders.SingleAsync(item => item.TxNumber == txNumber);
            Assert.Equal(TransactionType.StockAdjustment, header.TxType);
            Assert.Equal(id.ToString(), header.RefNumber);
            Assert.Equal(name, header.Particulars);
            var detail = await verify.TxDetails.SingleAsync(item => item.TxNumber == txNumber);
            Assert.Equal(-6, detail.Qty);
            Assert.Equal((short)3,
                (await verify.StockTakeHeaders.SingleAsync(item => item.Id == id)).Status ?? 0);
        }

        // Updated is terminal: cannot edit or print-change status.
        var terminal = await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/status",
            new { status = 1, reason = "should fail" });
        Assert.Equal(HttpStatusCode.BadRequest, terminal.StatusCode);
    }

    [Fact]
    public async Task WorksheetList_SupportsSearchPagingSortingAndRowCounts()
    {
        var (_, dept) = await SeedAsync();
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var name = "ST-LIST-" + Guid.NewGuid().ToString("N")[..8];
        var created = await BodyAsync(await manager.PostAsync(
            "/api/v1/inventory/stock-takes/worksheets",
            new { name, reason = "list test" }), factory, HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/skus",
            new { filter = new { departmentCode = dept }, reason = "add sku" }),
            factory, HttpStatusCode.OK);

        var list = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets?search={name}&page=1&pageSize=10"
            + "&sortBy=rows&sortDirection=desc"), factory, HttpStatusCode.OK);
        Assert.True(list.GetProperty("total").GetInt32() >= 1);
        var item = list.GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("id").GetInt32() == id);
        Assert.Equal(name, item.GetProperty("name").GetString());
        Assert.Equal(1, item.GetProperty("rowCount").GetInt32());
        Assert.Equal("Empty", item.GetProperty("statusText").GetString());
    }

    [Fact]
    public async Task WorksheetRows_SupportDiffOnlyFilter()
    {
        var (_, dept) = await SeedAsync();
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var created = await BodyAsync(await manager.PostAsync(
            "/api/v1/inventory/stock-takes/worksheets",
            new { name = "ST-DIFF-" + Guid.NewGuid().ToString("N")[..8], reason = "diff filter" }),
            factory, HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/skus",
            new { filter = new { departmentCode = dept }, reason = "add sku" }),
            factory, HttpStatusCode.OK);
        await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/status",
            new { status = 1, reason = "edit" }), factory, HttpStatusCode.OK);

        var withDiff = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}?diffOnly=true"), factory, HttpStatusCode.OK);
        Assert.Equal(1, withDiff.GetProperty("totalRows").GetInt32());

        // Set the seeded SKU's physical qty equal to computer qty.
        var row = withDiff.GetProperty("rows").EnumerateArray().Single();
        var sku = row.GetProperty("sku").GetString()!;
        var book = row.GetProperty("computerQty").GetDouble();
        await BodyAsync(await manager.PatchAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/counts",
            new { sku, physicalQty = book, reason = "match book" }), factory, HttpStatusCode.OK);

        var none = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}?diffOnly=true"), factory, HttpStatusCode.OK);
        Assert.Equal(0, none.GetProperty("totalRows").GetInt32());
        var all = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}?diffOnly=false"), factory, HttpStatusCode.OK);
        Assert.Equal(1, all.GetProperty("totalRows").GetInt32());
    }

    [Fact]
    public async Task FilterOptions_CascadeFromParentSelections()
    {
        var (_, dept) = await SeedAsync();
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var allClasses = await BodyAsync(await manager.GetAsync(
            "/api/v1/inventory/stock-takes/worksheets/filters/class"), factory, HttpStatusCode.OK);
        var byDepartment = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/filters/class?department={dept}"),
            factory, HttpStatusCode.OK);
        Assert.True(allClasses.GetArrayLength() > byDepartment.GetArrayLength());
        Assert.Contains(byDepartment.EnumerateArray(),
            row => row.GetProperty("code").GetString() == dept);

        var byClass = await BodyAsync(await manager.GetAsync(
            $"/api/v1/inventory/stock-takes/worksheets/filters/category?department={dept}&class={dept}"),
            factory, HttpStatusCode.OK);
        Assert.Contains(byClass.EnumerateArray(),
            row => row.GetProperty("code").GetString() == dept);
    }

    [Fact]
    public async Task DeleteWorksheet_SetsDeletedStatusAndPurgeDate()
    {
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var created = await BodyAsync(await manager.PostAsync(
            "/api/v1/inventory/stock-takes/worksheets",
            new { name = "ST-DEL-" + Guid.NewGuid().ToString("N")[..8], reason = "delete test" }),
            factory, HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();

        var deleted = await BodyAsync(await manager.PostAsync(
            $"/api/v1/inventory/stock-takes/worksheets/{id}/status",
            new { status = 4, reason = "delete worksheet" }), factory, HttpStatusCode.OK);
        Assert.Equal("Deleted", deleted.GetProperty("statusText").GetString());
        Assert.False(string.IsNullOrWhiteSpace(deleted.GetProperty("dateOfPurge").GetString()));

        await using var verify = fixture.NewContext();
        Assert.Equal((short)4,
            (await verify.StockTakeHeaders.SingleAsync(row => row.Id == id)).Status ?? 0);
    }
}
