using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class ReferenceMutationTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> SignInAsync(string user)
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        var outcome = await client.SignInAsync(user, SeedData.Password);
        Assert.Equal(HttpStatusCode.OK, outcome.Status);
        return client;
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static string UniqueKey(string prefix) => prefix + Guid.NewGuid().ToString("N")[..3].ToUpperInvariant();

    [Fact]
    public async Task CreateUpdateRetire_IsAuditedAndRemovedFromLists()
    {
        using var manager = await SignInAsync("manager");
        var key = UniqueKey("W");

        var create = await manager.PostAsync("/api/v1/admin/reference/Brand", new
        {
            key,
            name = "Mutation Brand",
            reason = "seed a brand",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var duplicate = await manager.PostAsync("/api/v1/admin/reference/Brand", new
        {
            key,
            name = "Duplicate",
            reason = "duplicate probe",
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        var duplicateBody = await BodyAsync(duplicate);
        Assert.Contains(
            duplicateBody.GetProperty("errors").EnumerateArray().Select(error => error.GetProperty("field").GetString()),
            field => field == "Key");

        var update = await manager.PutAsync("/api/v1/admin/reference/Brand", new
        {
            key,
            name = "Renamed Brand",
            reason = "rename",
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("Renamed Brand", (await BodyAsync(update)).GetProperty("name").GetString());

        var retire = await manager.PostAsync("/api/v1/admin/reference/Brand/retire", new
        {
            key,
            reason = "obsolete brand",
            confirmReferenced = false,
        });
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);

        var list = await manager.GetAsync($"/api/v1/admin/reference/Brand?search=Renamed");
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Empty(listBody.RootElement.GetProperty("items").EnumerateArray());

        await using var context = fixture.NewContext();
        Assert.True(await context.AuditLogs.AnyAsync(row =>
            row.EntityId == key && row.Action == "reference.create" && row.Details!.Contains("seed a brand")));
        Assert.True(await context.AuditLogs.AnyAsync(row =>
            row.EntityId == key && row.Action == "reference.retire" && row.Details!.Contains("obsolete brand")));
    }

    [Theory]
    [InlineData("City")]
    [InlineData("Province")]
    [InlineData("Country")]
    [InlineData("Department")]
    [InlineData("Class")]
    [InlineData("Category")]
    [InlineData("Brand")]
    [InlineData("Material")]
    [InlineData("TaxMethod")]
    [InlineData("PaymentMethod")]
    [InlineData("Add")]
    [InlineData("Doctor")]
    [InlineData("Branch")]
    [InlineData("JobTitle")]
    [InlineData("JobNature")]
    [InlineData("Salutation")]
    public async Task EveryReferenceKind_CreatesUpdatesAndRetires(string kind)
    {
        using var manager = await SignInAsync("manager");
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var (key, parent) = kind switch
        {
            "City" => ((400000 + Random.Shared.Next(100000)).ToString(), (string?)"BC/CA"),
            "Province" => (suffix[..2], (string?)null),
            "Country" => (suffix[..3], (string?)null),
            "Department" => (suffix[..2], (string?)null),
            "Class" => ($"{suffix[..2]}/{suffix[2..4]}", (string?)null),
            "Category" => ($"{suffix[..2]}/{suffix[2..4]}/{suffix[4..6]}", (string?)null),
            "Brand" => (suffix[..4], (string?)null),
            "Material" => (suffix[..2], (string?)null),
            // Tax codes are one character; keep the generated key outside the
            // hex alphabet so it cannot collide with category tax methods used
            // by POS tests.
            "TaxMethod" => (((char)('G' + suffix[0] % 20)).ToString(), (string?)null),
            // Payment codes are one character; keep the generated key outside the
            // hex alphabet so it cannot collide with payment types posted by POS
            // tests ("C" cash, "D" deposit).
            "PaymentMethod" => (((char)('G' + suffix[0] % 20)).ToString(), (string?)null),
            "Add" => (suffix[..2], (string?)null),
            "Doctor" => ((900000 + Random.Shared.Next(100000)).ToString(), (string?)null),
            "Branch" => (suffix[..3], (string?)null),
            "JobTitle" => (suffix[..4], (string?)null),
            "JobNature" => (suffix[..1], (string?)null),
            "Salutation" => (suffix[..6], (string?)null),
            _ => (suffix[..1], (string?)null),
        };

        var name = $"Z{suffix[..4]}";
        var create = await manager.PostAsync($"/api/v1/admin/reference/{kind}", new
        {
            key,
            name,
            parent,
            reason = "theory create",
            costingMethod = kind == "Category" ? "1" : null,
            inventoryMethod = kind == "Category" ? "1" : null,
            taxMethod = kind == "Category" ? "1" : null,
            paymentNameShort = kind == "PaymentMethod" ? "PAY" : null,
            exchangeRate = kind == "PaymentMethod" ? 1.0 : (double?)null,
        });
        Assert.True(create.IsSuccessStatusCode, $"{kind} create: {await create.Content.ReadAsStringAsync()}");

        var update = await manager.PutAsync($"/api/v1/admin/reference/{kind}", new
        {
            key,
            name = $"Y{suffix[..4]}",
            parent,
            reason = "theory update",
            costingMethod = kind == "Category" ? "1" : null,
            inventoryMethod = kind == "Category" ? "1" : null,
            taxMethod = kind == "Category" ? "1" : null,
            paymentNameShort = kind == "PaymentMethod" ? "PAY" : null,
            exchangeRate = kind == "PaymentMethod" ? 1.0 : (double?)null,
        });
        Assert.True(update.IsSuccessStatusCode, $"{kind} update: {await update.Content.ReadAsStringAsync()}");

        var retire = await manager.PostAsync($"/api/v1/admin/reference/{kind}/retire", new
        {
            key,
            reason = "theory retire",
            confirmReferenced = false,
        });
        Assert.True(retire.IsSuccessStatusCode, $"{kind} retire: {await retire.Content.ReadAsStringAsync()}");
    }

    [Fact]
    public async Task CityUpdate_PersistsPhoneCodeAndAllowsBlankReason()
    {
        using var manager = await SignInAsync("manager");
        var key = (500000 + Random.Shared.Next(100000)).ToString();
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var name = $"Z{suffix}";

        var create = await manager.PostAsync("/api/v1/admin/reference/City", new
        {
            key,
            name,
            parent = "BC/CA",
            phoneCode = "604",
            reason = "",
        });
        Assert.True(create.IsSuccessStatusCode, await create.Content.ReadAsStringAsync());

        var update = await manager.PutAsync("/api/v1/admin/reference/City", new
        {
            key,
            name,
            parent = "ON/CA",
            phoneCode = "778",
            reason = "",
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await BodyAsync(update);
        Assert.Equal("778", updated.GetProperty("phoneCode").GetString());
        Assert.Equal("ON/CA", updated.GetProperty("parent").GetString());

        var list = await manager.GetAsync($"/api/v1/admin/reference/City?search={name}");
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var item = Assert.Single(listBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("778", item.GetProperty("phoneCode").GetString());
    }

    [Fact]
    public async Task CountryUpdate_PersistsPhoneCode()
    {
        using var manager = await SignInAsync("manager");
        var key = "Z" + Guid.NewGuid().ToString("N")[..2].ToUpperInvariant();
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var name = $"Z{suffix}";

        var create = await manager.PostAsync("/api/v1/admin/reference/Country", new
        {
            key,
            name,
            phoneCode = "123",
            reason = "",
        });
        Assert.True(create.IsSuccessStatusCode, await create.Content.ReadAsStringAsync());

        var update = await manager.PutAsync("/api/v1/admin/reference/Country", new
        {
            key,
            name,
            phoneCode = "456",
            reason = "",
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await BodyAsync(update);
        Assert.Equal("456", updated.GetProperty("phoneCode").GetString());

        var list = await manager.GetAsync($"/api/v1/admin/reference/Country?search={name}");
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var item = Assert.Single(listBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("456", item.GetProperty("phoneCode").GetString());
    }

    [Fact]
    public async Task RetiredReference_CanBeUnretired()
    {
        using var manager = await SignInAsync("manager");
        var key = UniqueKey("U");

        var create = await manager.PostAsync("/api/v1/admin/reference/Brand", new
        {
            key,
            name = "Undo Brand",
            reason = "seed",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var retire = await manager.PostAsync("/api/v1/admin/reference/Brand/retire", new
        {
            key,
            reason = "oops",
            confirmReferenced = false,
        });
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);

        var hidden = await manager.GetAsync($"/api/v1/admin/reference/Brand?search=Undo&pageSize=50");
        using (var hiddenBody = JsonDocument.Parse(await hidden.Content.ReadAsStringAsync()))
        {
            Assert.Empty(hiddenBody.RootElement.GetProperty("items").EnumerateArray());
        }

        var retiredList = await manager.GetAsync(
            $"/api/v1/admin/reference/Brand?search=Undo&pageSize=50&includeRetired=true");
        using (var retiredBody = JsonDocument.Parse(await retiredList.Content.ReadAsStringAsync()))
        {
            var item = Assert.Single(retiredBody.RootElement.GetProperty("items").EnumerateArray());
            Assert.True(item.GetProperty("retired").GetBoolean());
        }

        var restore = await manager.PostAsync("/api/v1/admin/reference/Brand/unretire", new
        {
            key,
            reason = "undo",
        });
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        var restored = await manager.GetAsync($"/api/v1/admin/reference/Brand?search=Undo&pageSize=50");
        using var restoredBody = JsonDocument.Parse(await restored.Content.ReadAsStringAsync());
        var restoredItem = Assert.Single(restoredBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.False(restoredItem.GetProperty("retired").GetBoolean());
    }

    [Fact]
    public async Task ReferencedBrand_RequiresExplicitConfirmation()
    {
        using var manager = await SignInAsync("manager");
        var key = UniqueKey("R");

        var create = await manager.PostAsync("/api/v1/admin/reference/Brand", new
        {
            key,
            name = "Referenced Brand",
            reason = "referenced probe",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        await using (var context = fixture.NewContext())
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE public.inventory SET brand_code = {key} WHERE sku = '30110359'");
        }

        var blocked = await manager.PostAsync("/api/v1/admin/reference/Brand/retire", new
        {
            key,
            reason = "try without confirm",
            confirmReferenced = false,
        });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        var blockedBody = await BodyAsync(blocked);
        Assert.Contains(
            blockedBody.GetProperty("errors").EnumerateArray().Select(error => error.GetProperty("field").GetString()),
            field => field == "ConfirmReferenced");

        var confirmed = await manager.PostAsync("/api/v1/admin/reference/Brand/retire", new
        {
            key,
            reason = "approved retirement",
            confirmReferenced = true,
        });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        await using (var context = fixture.NewContext())
        {
            Assert.True(await context.EntityRetirements.AnyAsync(row =>
                row.EntityType == "Brand" && row.EntityKey == key && row.Reason == "approved retirement"));
        }
    }
}
