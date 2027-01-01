using System.Net;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class PartyDirectoryTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> ManagerAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    private async Task<TestClient> ClerkAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("clerk", SeedData.Password)).Status);
        return client;
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task SupplierDirectory_RejectsDuplicates_AndSearchesCaseInsensitively()
    {
        using var manager = await ManagerAsync();
        var options = await manager.GetAsync("/api/v1/admin/suppliers/coding-options");
        Assert.Equal(HttpStatusCode.OK, options.StatusCode);
        using var optionsBody = JsonDocument.Parse(await options.Content.ReadAsStringAsync());
        Assert.True(optionsBody.RootElement.GetProperty("cities").GetArrayLength() > 0);
        Assert.True(optionsBody.RootElement.GetProperty("provinces").GetArrayLength() > 0);
        Assert.True(optionsBody.RootElement.GetProperty("countries").GetArrayLength() > 0);

        var code = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
        var name = $"Supplier {code}";

        var create = await manager.PostAsync("/api/v1/admin/suppliers", new
        {
            supplierCode = code,
            name,
            province = "BC",
            country = "CA",
            paymentTerms = "NET30",
            address = "100 Main St",
            phoneGenFax = "604 555 0100",
            remarks = "new supplier coding",
            dateStarted = "2026-01-15T00:00:00Z",
            reason = "integration supplier",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var detail = await manager.GetAsync($"/api/v1/admin/suppliers/{code}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using var detailBody = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
        Assert.Equal("100 Main St", detailBody.RootElement.GetProperty("address").GetString());
        Assert.Equal("604 555 0100", detailBody.RootElement.GetProperty("phoneGenFax").GetString());
        Assert.Equal("new supplier coding", detailBody.RootElement.GetProperty("remarks").GetString());

        var duplicate = await manager.PostAsync("/api/v1/admin/suppliers", new
        {
            supplierCode = code,
            name = "Duplicate",
            reason = "duplicate probe",
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        var duplicateBody = await BodyAsync(duplicate);
        Assert.Contains(
            duplicateBody.GetProperty("errors").EnumerateArray().Select(error => error.GetProperty("field").GetString()),
            field => field == "SupplierCode");

        var list = await manager.GetAsync($"/api/v1/admin/suppliers?search=SUPPLIER%20{code}");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Equal(code, Assert.Single(listBody.RootElement.GetProperty("items").EnumerateArray())
            .GetProperty("supplierCode").GetString());
    }

    [Fact]
    public async Task SupplierInfo_ReadEndpointsAreAvailableToAuthenticatedStaff()
    {
        using var clerk = await ClerkAsync();

        var listResponse = await clerk.GetAsync("/api/v1/admin/suppliers?pageSize=1");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await BodyAsync(listResponse);
        var supplier = Assert.Single(list.GetProperty("items").EnumerateArray());

        var code = supplier.GetProperty("supplierCode").GetString();
        Assert.False(string.IsNullOrWhiteSpace(code));
        Assert.Equal(HttpStatusCode.OK,
            (await clerk.GetAsync($"/api/v1/admin/suppliers/{code}")).StatusCode);
    }

    [Fact]
    public async Task SupplierDirectory_SupportsDetailUpdatePageAndRetire()
    {
        var code = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
        var cityCode = 920000 + Random.Shared.Next(100000);
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.province (province_code, province_name)
                VALUES ('ZQ', 'Quebec Test')
                ON CONFLICT (province_code) DO UPDATE SET province_name = EXCLUDED.province_name;
                INSERT INTO public.country (country_code, country_name, country_phone_code)
                VALUES ('ZPX', 'Supplier Land', '1')
                ON CONFLICT (country_code) DO UPDATE SET
                    country_name = EXCLUDED.country_name, country_phone_code = EXCLUDED.country_phone_code;
                INSERT INTO public.city (code, city_name, province_code, country_code, city_phone_code)
                VALUES ({cityCode}, { "Supplier City" }, 'ZQ', 'ZPX', '514')
                ON CONFLICT (city_name, province_code, country_code) DO UPDATE SET
                    city_phone_code = EXCLUDED.city_phone_code;
                """);
        }

        using var manager = await ManagerAsync();
        var create = await manager.PostAsync("/api/v1/admin/suppliers", new
        {
            supplierCode = code, name = $"Supplier {code}", cityCode, province = "ZQ",
            country = "ZPX", reason = "coding supplier test",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var input = new
        {
            supplierCode = code, name = $"Supplier {code}", cityCode, province = "ZQ", country = "ZPX",
            phone = "514 555 0100", phoneGenFax = "514 555 0199",
            tollFreePhone1 = "1 800 111 2222", tollFreePhone2 = "1 800 333 4444",
            tollFreeFax1 = "514 555 0299", tollFreeFax2 = "514 555 0399",
            address = "1 Main St", postCode = "H4P2C9", contactPerson = "Michael Zedd",
            dateStarted = "1901-03-06T00:00:00Z", creditLimit = 250m, paymentTerms = "NET30",
            remarks = "private note",
        };
        var update = await manager.PutAsync($"/api/v1/admin/suppliers/{code}", new
        {
            input, reason = "coding supplier edit",
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var detail = await BodyAsync(await manager.GetAsync($"/api/v1/admin/suppliers/{code}"));
        Assert.Equal("Supplier City", detail.GetProperty("cityName").GetString());
        Assert.Equal("Quebec Test", detail.GetProperty("provinceName").GetString());
        Assert.Equal("Supplier Land", detail.GetProperty("countryName").GetString());
        Assert.Equal("1", detail.GetProperty("countryPhoneCode").GetString());
        Assert.Equal("514", detail.GetProperty("cityPhoneCode").GetString());
        Assert.Contains("1 800 111 2222", detail.GetProperty("toolFreePhone").GetString());
        Assert.Equal("514 555 0100 / 514 555 0199", detail.GetProperty("mainPhoneFax").GetString());
        Assert.Contains("1 800 111 2222", detail.GetProperty("tollFreeNumbers").GetString());
        Assert.Equal("1901-03-06T00:00:00+00:00", detail.GetProperty("dateStarted").GetString());

        var page = await manager.GetAsync(
            "/api/v1/admin/suppliers?page=1&pageSize=1&sortBy=name&sortDirection=desc");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        using var pageBody = JsonDocument.Parse(await page.Content.ReadAsStringAsync());
        Assert.True(pageBody.RootElement.GetProperty("totalCount").GetInt32() > 0);

        var retire = await manager.PostAsync($"/api/v1/admin/suppliers/{code}/retire",
            new { reason = "retired in test" });
        Assert.Equal(HttpStatusCode.NoContent, retire.StatusCode);

        var search = await manager.GetAsync($"/api/v1/admin/suppliers?search=SUPPLIER%20{code}");
        using var searchBody = JsonDocument.Parse(await search.Content.ReadAsStringAsync());
        Assert.Empty(searchBody.RootElement.GetProperty("items").EnumerateArray());

        await using var verify = fixture.NewContext();
        Assert.True(await verify.EntityRetirements.AnyAsync(row =>
            row.EntityType == "Supplier" && row.EntityKey == code && row.Reason == "retired in test"));
    }

    [Fact]
    public async Task DoctorAndContactDirectories_ValidateRequiredFieldsAndUniqueness()
    {
        using var manager = await ManagerAsync();
        var code = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();

        await manager.PostAsync("/api/v1/admin/suppliers", new
        {
            supplierCode = code,
            name = $"Contact Supplier {code}",
            reason = "for contacts",
        });

        var doctor = await manager.PostAsync("/api/v1/admin/doctors", new
        {
            name = "Dr Integration",
            province = "BC",
            country = "CA",
            reason = "integration doctor",
        });
        Assert.Equal(HttpStatusCode.Created, doctor.StatusCode);
        Assert.True((await BodyAsync(doctor)).GetProperty("id").GetInt32() > 0);

        var missingName = await manager.PostAsync("/api/v1/admin/doctors", new
        {
            name = "",
            reason = "invalid doctor",
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingName.StatusCode);

        var contact = await manager.PostAsync($"/api/v1/admin/suppliers/{code}/contacts", new
        {
            firstName = "Alex",
            initial = "B",
            lastName = "Chen",
            jobTitle = "Buyer",
            reason = "integration contact",
        });
        Assert.Equal(HttpStatusCode.Created, contact.StatusCode);

        var duplicate = await manager.PostAsync($"/api/v1/admin/suppliers/{code}/contacts", new
        {
            firstName = "Alex",
            initial = "B",
            lastName = "Chen",
            reason = "duplicate contact",
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Contains(
            (await BodyAsync(duplicate)).GetProperty("errors").EnumerateArray()
                .Select(error => error.GetProperty("field").GetString()),
            field => field == "LastName");

        var contacts = await manager.GetAsync($"/api/v1/admin/suppliers/{code}/contacts");
        using var contactsBody = JsonDocument.Parse(await contacts.Content.ReadAsStringAsync());
        Assert.Contains(
            contactsBody.RootElement.EnumerateArray().Select(row => row.GetProperty("lastName").GetString()),
            lastName => lastName == "Chen");
    }

    [Fact]
    public async Task BranchDeactivation_BlocksReferences_AndAcceptsAClosureDecision()
    {
        using var manager = await ManagerAsync();

        var blocked = await manager.PostAsync("/api/v1/admin/branches/01/deactivate", new
        {
            reason = "closure probe",
        });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains(
            (await BodyAsync(blocked)).GetProperty("errors").EnumerateArray()
                .Select(error => error.GetProperty("field").GetString()),
            field => field == "TargetBranchCode");

        var invalidTarget = await manager.PostAsync("/api/v1/admin/branches/01/deactivate", new
        {
            reason = "closure probe",
            targetBranchCode = "01",
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidTarget.StatusCode);

        var closed = await manager.PostAsync("/api/v1/admin/branches/07/deactivate", new
        {
            reason = "branch consolidated",
        });
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        await using var context = fixture.NewContext();
        Assert.True(await context.EntityRetirements.AnyAsync(row =>
            row.EntityType == "Branch" && row.EntityKey == "07"));
        Assert.True(await context.AuditLogs.AnyAsync(row =>
            row.EntityId == "07" && row.Action == "branch.deactivate"));
    }
}
