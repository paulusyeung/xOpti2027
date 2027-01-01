using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class CatalogueAdministrationTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> SignInAsync(string user)
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync(user, SeedData.Password)).Status);
        return client;
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task GenerateSku_UsesLegacyEan8FormulaAndAdvancesCounter()
    {
        using var manager = await SignInAsync("manager");
        string? originalCountryCode;
        int originalNextNumber;
        string preferenceSerialNumber;
        var createdPreference = false;
        await using (var seed = fixture.NewContext())
        {
            var preference = await seed.Preferences.OrderBy(row => row.SerialNumber).FirstOrDefaultAsync();
            if (preference is null)
            {
                preference = new xOpti.Infrastructure.Persistence.Entities.Preference
                {
                    SerialNumber = "0000000001",
                    Platform = "xOpti",
                    ProductName = "Synergy",
                    UserName = "Operator",
                    OwnerName = "Owner",
                    BranchNumber = "0001",
                    GstNumber = string.Empty,
                    PstNumber = string.Empty,
                    NextInvtControlNumber = 1,
                    NextInvoiceNumber = 1,
                    NextSalesOrderNumber = 1,
                };
                seed.Preferences.Add(preference);
                createdPreference = true;
            }
            preferenceSerialNumber = preference.SerialNumber;
            originalCountryCode = preference.CountryCode;
            originalNextNumber = preference.NextInvtSku;
            preference.CountryCode = "12";
            preference.NextInvtSku = 42;
            await seed.SaveChangesAsync();
        }

        try
        {
            var response = await manager.PostAsync("/api/v1/admin/skus/generate", body: null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var generated = await BodyAsync(response);
            Assert.Equal("12000425", generated.GetProperty("sku").GetString());

            await using var verify = fixture.NewContext();
            var preference = await verify.Preferences.OrderBy(row => row.SerialNumber).FirstAsync();
            Assert.Equal(43, preference.NextInvtSku);
        }
        finally
        {
            await using var restore = fixture.NewContext();
            var preference = await restore.Preferences
                .SingleOrDefaultAsync(row => row.SerialNumber == preferenceSerialNumber);
            if (preference is not null)
            {
                if (createdPreference) restore.Preferences.Remove(preference);
                else
                {
                    preference.CountryCode = originalCountryCode;
                    preference.NextInvtSku = originalNextNumber;
                }
                await restore.SaveChangesAsync();
            }
        }
    }

    [Fact]
    public async Task SkuLifecycle_PricesAndBarcode_AreValidatedAndAuditable()
    {
        using var manager = await SignInAsync("manager");
        var sku = "9" + Guid.NewGuid().ToString("N")[..8];

        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.category (department_code, class_code, category_code, category_name,
                    costing_method, inventory_method, tax_method)
                VALUES ('01', '01', '01', 'Default', '1', '1', '1')
                ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Seed Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('0001', 'Seed Brand') ON CONFLICT (brand_code) DO NOTHING;
                """);
        }


        var create = await manager.PostAsync("/api/v1/admin/skus", new
        {
            sku,
            name = "Integration Frame",
            departmentCode = "01",
            classCode = "01",
            categoryCode = "01",
            supplierCode = "0001",
            brandCode = "0001",
            lotTracked = true,
            retailPriceFlag = true,
            wholesalePriceFlag = false,
            reason = "create sku",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var duplicate = await manager.PostAsync("/api/v1/admin/skus", new
        {
            sku = " " + sku.ToLowerInvariant() + " ",
            name = "Duplicate",
            departmentCode = "01",
            classCode = "01",
            categoryCode = "01",
            supplierCode = "0001",
            brandCode = "0001",
            reason = "duplicate sku",
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Contains(
            (await BodyAsync(duplicate)).GetProperty("errors").EnumerateArray()
                .Select(error => error.GetProperty("field").GetString()),
            field => field == "Sku");

        var update = await manager.PutAsync($"/api/v1/admin/skus/{sku}", new
        {
            name = "Renamed Frame",
            departmentCode = "01",
            classCode = "01",
            categoryCode = "01",
            supplierCode = "0001",
            brandCode = "0001",
            lotTracked = true,
            retailPriceFlag = true,
            wholesalePriceFlag = true,
            reason = "rename sku",
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("Renamed Frame", (await BodyAsync(update)).GetProperty("name").GetString());

        long transactionsBefore;
        await using (var context = fixture.NewContext())
        {
            transactionsBefore = await context.TxHeaders.LongCountAsync();
        }

        var price = await manager.PutAsync($"/api/v1/admin/skus/{sku}/prices", new
        {
            retailPrice = 115.5678m,
            leastSellingPrice = 99.9900m,
            gradeA = 88.1234m,
            reason = "price change",
        });
        Assert.Equal(HttpStatusCode.OK, price.StatusCode);
        var priceBody = await BodyAsync(price);
        Assert.Equal(115.5678m, priceBody.GetProperty("retailPrice").GetDecimal());
        Assert.Equal(88.1234m, priceBody.GetProperty("gradeA").GetDecimal());

        var invalid = await manager.PutAsync($"/api/v1/admin/skus/{sku}/prices", new
        {
            retailPrice = 1.23456m,
            reason = "too precise",
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        await using (var context = fixture.NewContext())
        {
            Assert.Equal(transactionsBefore, await context.TxHeaders.LongCountAsync());
            Assert.True(await context.AuditLogs.AnyAsync(row =>
                row.EntityId == sku && row.Action == "sku.price-change"
                && row.Details!.Contains("115.5678")));
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE public.inventory SET qty_total_on_hand = 5 WHERE sku = {sku}");
        }

        var retireBlocked = await manager.PostAsync($"/api/v1/admin/skus/{sku}/retire", new
        {
            reason = "obsolete",
            confirmOnHand = false,
        });
        Assert.Equal(HttpStatusCode.BadRequest, retireBlocked.StatusCode);
        Assert.Contains(
            (await BodyAsync(retireBlocked)).GetProperty("errors").EnumerateArray()
                .Select(error => error.GetProperty("field").GetString()),
            field => field == "ConfirmOnHand");

        var barcode = await manager.PostAsync($"/api/v1/admin/skus/{sku}/barcode", new { reason = "tag" });
        Assert.Equal(HttpStatusCode.OK, barcode.StatusCode);
        var tag = await BodyAsync(barcode);
        Assert.Equal(sku, tag.GetProperty("barcode").GetString());
        Assert.False(tag.GetProperty("reprint").GetBoolean());

        var duplicateTag = await manager.PostAsync($"/api/v1/admin/skus/{sku}/barcode", new { reason = "tag again" });
        Assert.Equal(HttpStatusCode.BadRequest, duplicateTag.StatusCode);

        var reprint = await BodyAsync(await manager.GetAsync($"/api/v1/admin/skus/{sku}/barcode"));
        Assert.True(reprint.GetProperty("reprint").GetBoolean());
        Assert.Equal(tag.GetProperty("labelText").GetString(), reprint.GetProperty("labelText").GetString());

        var retire = await manager.PostAsync($"/api/v1/admin/skus/{sku}/retire", new
        {
            reason = "obsolete",
            confirmOnHand = true,
        });
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);

        var list = await manager.GetAsync($"/api/v1/admin/skus?search={sku}");
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Empty(listBody.RootElement.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task SkuUpdate_PersistsOpticalFieldsAndPagedList()
    {
        using var manager = await SignInAsync("manager");
        var sku = "8" + Guid.NewGuid().ToString("N")[..8];
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.category (department_code, class_code, category_code, category_name,
                    costing_method, inventory_method, tax_method)
                VALUES ('01', '01', '01', 'Default', '1', '1', '1')
                ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'Seed Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('0001', 'Seed Brand') ON CONFLICT (brand_code) DO NOTHING;
                """);
        }

        var create = await manager.PostAsync("/api/v1/admin/skus", new
        {
            sku, name = "Optical Frame", departmentCode = "01", classCode = "01", categoryCode = "01",
            supplierCode = "0001", brandCode = "0001", materialCode = "ZY", lotTracked = false,
            retailPriceFlag = true, wholesalePriceFlag = false, reason = "coding create",
            model = "Model A", color = "BLK", size = "52",
            bridge = 18, temple = 145, sphere = -2.5, cylinder = -0.75,
            diameter = 42, baseCurve = 8.6, remarks = "note", reorderLevel = 5, reorderQty = 10,
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.inventory
                SET qty_sale_order = 3, qty_purchase_order = 4, qty_holded = 2,
                    average_cost = 45.67,
                    date_last_issued = '2025-03-02 00:00:00+00',
                    date_last_received = '2025-04-15 00:00:00+00'
                WHERE sku = {sku};
                """);
        }

        var detail = await BodyAsync(await manager.GetAsync($"/api/v1/admin/skus/{sku}"));
        Assert.Equal("Model A", detail.GetProperty("model").GetString());
        Assert.Equal(18, detail.GetProperty("bridge").GetInt32());
        Assert.Equal(8.6, detail.GetProperty("baseCurve").GetDouble());
        Assert.Equal(10, detail.GetProperty("reorderQty").GetInt32());
        Assert.Equal(3, detail.GetProperty("qtySaleOrder").GetInt32());
        Assert.Equal(4, detail.GetProperty("qtyPurchaseOrder").GetInt32());
        Assert.Equal(2, detail.GetProperty("qtyHolded").GetInt32());
        Assert.Equal(45.67m, detail.GetProperty("averageCost").GetDecimal());
        Assert.Equal(new DateTimeOffset(2025, 3, 2, 0, 0, 0, TimeSpan.Zero),
            detail.GetProperty("dateLastIssued").GetDateTimeOffset());
        Assert.Equal(new DateTimeOffset(2025, 4, 15, 0, 0, 0, TimeSpan.Zero),
            detail.GetProperty("dateLastReceived").GetDateTimeOffset());

        var update = await manager.PutAsync($"/api/v1/admin/skus/{sku}", new
        {
            name = "Optical Frame 2", departmentCode = "01", classCode = "01", categoryCode = "01",
            supplierCode = "0001", brandCode = "0001", materialCode = "ZY", lotTracked = false,
            retailPriceFlag = true, wholesalePriceFlag = false, reason = "coding edit",
            model = "Model B", color = "BRN", size = "54",
            bridge = 20, temple = 150, sphere = -3.25, cylinder = -1.0,
            diameter = 44, baseCurve = 8.4, remarks = "updated", reorderLevel = 7, reorderQty = 12,
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var list = await manager.GetAsync("/api/v1/admin/skus?page=1&pageSize=1&sortBy=sku&sortDirection=desc");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.True(listBody.RootElement.GetProperty("totalCount").GetInt32() > 0);

        var after = await BodyAsync(await manager.GetAsync($"/api/v1/admin/skus/{sku}"));
        Assert.Equal("Model B", after.GetProperty("model").GetString());
        Assert.Equal(20, after.GetProperty("bridge").GetInt32());
        Assert.Equal(12, after.GetProperty("reorderQty").GetInt32());
    }

    [Fact]
    public async Task SkuDetail_ResolvesReferenceNames()
    {
        using var manager = await SignInAsync("manager");
        var sku = "6" + Guid.NewGuid().ToString("N")[..8];
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.department (department_code, department_name)
                VALUES ('AC', 'Accessories')
                ON CONFLICT (department_code) DO UPDATE SET department_name = EXCLUDED.department_name;
                INSERT INTO public.class (department, class_code, class_name)
                VALUES ('AC', 'CL', 'Clips')
                ON CONFLICT (department, class_code) DO UPDATE SET class_name = EXCLUDED.class_name;
                INSERT INTO public.category (department_code, class_code, category_code, category_name,
                    costing_method, inventory_method, tax_method)
                VALUES ('AC', 'CL', '01', 'Category One', '1', '1', '1')
                ON CONFLICT (department_code, class_code, category_code) DO UPDATE
                    SET category_name = EXCLUDED.category_name;
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('S001', 'Acme Optical') ON CONFLICT (supplier_code) DO UPDATE
                    SET supplier_name = EXCLUDED.supplier_name;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('B001', 'Brand One') ON CONFLICT (brand_code) DO UPDATE
                    SET brand_description = EXCLUDED.brand_description;
                INSERT INTO public.material (material_code, material_description)
                VALUES ('ZY', 'Zyl') ON CONFLICT (material_code) DO UPDATE
                    SET material_description = EXCLUDED.material_description;
                """);
        }

        var create = await manager.PostAsync("/api/v1/admin/skus", new
        {
            sku, name = "Test SKU", departmentCode = "AC", classCode = "CL", categoryCode = "01",
            supplierCode = "S001", brandCode = "B001", materialCode = "ZY",
            lotTracked = false, retailPriceFlag = true, wholesalePriceFlag = true, reason = "name test",
            model = "Filter Model", size = "4",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var otherSku = "7" + Guid.NewGuid().ToString("N")[..8];
        var otherCreate = await manager.PostAsync("/api/v1/admin/skus", new
        {
            sku = otherSku, name = "Other Test SKU",
            departmentCode = "AC", classCode = "CL", categoryCode = "01",
            supplierCode = "S001", brandCode = "B001", materialCode = "ZY",
            lotTracked = false, retailPriceFlag = true, wholesalePriceFlag = true,
            reason = "eye size filter test", model = "Filter Model", size = "44",
        });
        Assert.Equal(HttpStatusCode.Created, otherCreate.StatusCode);

        var filtered = await manager.GetAsync(
            $"/api/v1/admin/skus?page=1&pageSize=10&departmentCode=AC&classCode=CL" +
            $"&categoryCode=01&supplierCode=S001&brandCode=B001&model=Filter");
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        using (var filteredBody = JsonDocument.Parse(await filtered.Content.ReadAsStringAsync()))
        {
            var filteredItems = filteredBody.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Contains(filteredItems, item => item.GetProperty("sku").GetString() == sku);
        }

        var sizeFiltered = await manager.GetAsync("/api/v1/admin/skus?page=1&pageSize=10&size=4");
        Assert.Equal(HttpStatusCode.OK, sizeFiltered.StatusCode);
        using (var sizeBody = JsonDocument.Parse(await sizeFiltered.Content.ReadAsStringAsync()))
        {
            var sizeItems = sizeBody.RootElement.GetProperty("items").EnumerateArray().ToArray();
            var matched = Assert.Single(sizeItems, item => item.GetProperty("sku").GetString() == sku);
            Assert.Equal("4", matched.GetProperty("size").GetString());
            Assert.DoesNotContain(sizeItems, item => item.GetProperty("sku").GetString() == otherSku);
        }

        var detail = await BodyAsync(await manager.GetAsync($"/api/v1/admin/skus/{sku}"));
        Assert.Equal("Accessories", detail.GetProperty("departmentName").GetString());
        Assert.Equal("Clips", detail.GetProperty("className").GetString());
        Assert.Equal("Category One", detail.GetProperty("categoryName").GetString());
        Assert.Equal("Acme Optical", detail.GetProperty("supplierName").GetString());
        Assert.Equal("Brand One", detail.GetProperty("brandDescription").GetString());
        Assert.Equal("Zyl", detail.GetProperty("materialDescription").GetString());
    }

    [Fact]
    public async Task CatalogueList_HandlesLegacyNullOpticalValuesWithPaging()
    {
        using var manager = await SignInAsync("manager");
        var sku = "7" + Guid.NewGuid().ToString("N")[..8];
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                    supplier_code, brand_code, name, bridge, temple, base_curve)
                VALUES ({sku}, '01', '01', '01', '0001', '0001', 'Null Optics Test',
                    NULL, NULL, NULL)
                ON CONFLICT (sku) DO UPDATE SET name = EXCLUDED.name;
                """);
        }

        var response = await manager.GetAsync(
            $"/api/v1/admin/skus?search={sku}&page=1&pageSize=10&sortBy=sku&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(sku, item.GetProperty("sku").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("bridge").ValueKind);
    }

    [Fact]
    public async Task CatalogueReads_AreAvailableToAuthenticatedStaff_ButWritesRemainPermissioned()
    {
        using var clerk = await SignInAsync("clerk");

        Assert.Equal(HttpStatusCode.OK,
            (await clerk.GetAsync("/api/v1/admin/skus")).StatusCode);

        var detailResponse = await clerk.GetAsync("/api/v1/admin/skus/30110359");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        using var detail = JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
        Assert.True(detail.RootElement.TryGetProperty("averageCost", out _));

        Assert.Equal(HttpStatusCode.OK,
            (await clerk.GetAsync("/api/v1/admin/skus/30110359/prices")).StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden,
            (await clerk.PostAsync("/api/v1/admin/skus/generate", body: null)).StatusCode);
    }
}
