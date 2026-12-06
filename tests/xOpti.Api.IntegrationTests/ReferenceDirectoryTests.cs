using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class ReferenceDirectoryTests(ApiPostgresFixture fixture)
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
            INSERT INTO public.brand (brand_code, brand_description) VALUES
                ('Z1', 'Zenith Frames'),
                ('Z2', 'zenith optics'),
                ('Z3', 'Other Brand')
            ON CONFLICT (brand_code) DO NOTHING;

            INSERT INTO public.material (material_code, material_description) VALUES
                ('Z1', 'Zyl'),
                ('Z2', 'Titanium')
            ON CONFLICT (material_code) DO NOTHING;

            INSERT INTO public.department (department_code, department_name)
            VALUES ('Z1', 'Zeta Department')
            ON CONFLICT (department_code) DO UPDATE SET department_name = EXCLUDED.department_name;

            INSERT INTO public.class (department, class_code, class_name)
            VALUES ('Z1', 'Z2', 'Zeta Class')
            ON CONFLICT (department, class_code) DO UPDATE SET class_name = EXCLUDED.class_name;

            INSERT INTO public.category (department_code, class_code, category_code,
                category_name, costing_method, inventory_method, tax_method)
            VALUES ('Z1', 'Z2', 'Z3', 'Zeta Category', '1', '1', 'B')
            ON CONFLICT (department_code, class_code, category_code) DO NOTHING;

            INSERT INTO public.costing_method (costing_code, costing_name)
            VALUES ('1', 'FIFO') ON CONFLICT (costing_code) DO NOTHING;
            INSERT INTO public.invt_method (invt_method_code, invt_method_name)
            VALUES ('1', 'Periodic') ON CONFLICT (invt_method_code) DO NOTHING;
            INSERT INTO public.tax_method (tax_code, tax_name)
            VALUES ('B', 'GST/PST') ON CONFLICT DO NOTHING;
            """;
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task BrandDirectory_IsCaseInsensitive_AndKeysetPaged()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var first = await manager.GetAsync("/api/v1/admin/reference/Brand?search=ZENITH&pageSize=1");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var firstBody = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        var firstItem = Assert.Single(firstBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Z1", firstItem.GetProperty("key").GetString());
        var cursor = firstBody.RootElement.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);

        var second = await manager.GetAsync($"/api/v1/admin/reference/Brand?search=ZENITH&pageSize=1&cursor={cursor}");
        using var secondBody = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        var secondItem = Assert.Single(secondBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Z2", secondItem.GetProperty("key").GetString());
        Assert.Equal(JsonValueKind.Null, secondBody.RootElement.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task BrandDirectory_SupportsPageSortAndTotal()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/reference/Brand?search=ZENITH&page=1&pageSize=1&sortBy=name&sortDirection=desc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(2, root.GetProperty("totalCount").GetInt32());
        var items = root.GetProperty("items").EnumerateArray().ToList();
        Assert.Single(items);
        Assert.Equal("Z2", items[0].GetProperty("key").GetString());

        var second = await manager.GetAsync(
            "/api/v1/admin/reference/Brand?search=ZENITH&page=2&pageSize=1&sortBy=name&sortDirection=desc");
        using var secondBody = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        var secondItem = Assert.Single(secondBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Z1", secondItem.GetProperty("key").GetString());
    }

    [Fact]
    public async Task BrandDirectory_SearchesCodeAsWellAsDescription()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync("/api/v1/admin/reference/Brand?search=Z2&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var keys = body.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("key").GetString())
            .ToList();
        Assert.Contains("Z2", keys);
    }

    [Fact]
    public async Task CompositeCategoryKey_IsExposedWithItsParent()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync("/api/v1/admin/reference/Category?search=zeta");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Z1/Z2/Z3", item.GetProperty("key").GetString());
        Assert.Equal("Z1/Z2", item.GetProperty("parent").GetString());
        Assert.Equal("Zeta Department", item.GetProperty("departmentName").GetString());
        Assert.Equal("Zeta Class", item.GetProperty("className").GetString());
        Assert.Equal("FIFO", item.GetProperty("costingMethod").GetString());
        Assert.Equal("Periodic", item.GetProperty("inventoryMethod").GetString());
        Assert.Equal("GST/PST", item.GetProperty("taxMethod").GetString());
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
    [InlineData("CostingMethod")]
    [InlineData("InventoryMethod")]
    [InlineData("PaymentMethod")]
    [InlineData("Add")]
    [InlineData("Doctor")]
    [InlineData("Branch")]
    [InlineData("JobTitle")]
    [InlineData("JobNature")]
    [InlineData("Salutation")]
    public async Task EveryKind_IsQueryable(string kind)
    {
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync($"/api/v1/admin/reference/{kind}?pageSize=5");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Array, body.RootElement.GetProperty("items").ValueKind);
    }

    [Fact]
    public async Task CountryDirectory_ExposesPhoneCode()
    {
        await using var context = fixture.NewContext();
        await context.Database.ExecuteSqlRawAsync("""
            INSERT INTO public.country (country_code, country_name, country_phone_code)
            VALUES ('ZPX', 'ZPhone Country', '1234')
            ON CONFLICT (country_code) DO UPDATE SET country_phone_code = EXCLUDED.country_phone_code;
            """);
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/reference/Country?search=ZPhone&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("ZPX", item.GetProperty("key").GetString());
        Assert.Equal("1234", item.GetProperty("phoneCode").GetString());
    }

    [Fact]
    public async Task ProvinceDirectory_FiltersByCountry()
    {
        await using var context = fixture.NewContext();
        await context.Database.ExecuteSqlRawAsync("""
            INSERT INTO public.province (province_code, province_name)
            VALUES ('ZQ', 'Zed Province')
            ON CONFLICT (province_code) DO NOTHING;

            INSERT INTO public.city (city_name, province_code, country_code, city_phone_code)
            VALUES ('ZFILTERCITY', 'ZQ', 'ZZZ', '5555')
            ON CONFLICT (city_name, province_code, country_code) DO NOTHING;
            """);
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/reference/Province?country=ZZZ&pageSize=200");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("ZQ", item.GetProperty("key").GetString());
    }

    [Fact]
    public async Task CityDirectory_ExposesPhoneCode()
    {
        await using var context = fixture.NewContext();
        await context.Database.ExecuteSqlRawAsync("""
            INSERT INTO public.city (city_name, province_code, country_code, city_phone_code)
            VALUES ('ZPHONECITY', 'ZZ', 'ZZZ', '5555')
            ON CONFLICT (city_name, province_code, country_code)
            DO UPDATE SET city_phone_code = EXCLUDED.city_phone_code;
            """);
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/reference/City?search=ZPHONECITY&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("ZPHONECITY", item.GetProperty("name").GetString());
        Assert.Equal("5555", item.GetProperty("phoneCode").GetString());
    }

    [Fact]
    public async Task BrandExport_ReturnsWorkbookWithHeadersAndFilteredRows()
    {
        await SeedAsync();
        using var manager = await SignInAsync("manager");

        var response = await manager.GetAsync(
            "/api/v1/admin/reference/Brand/export?search=ZENITH&sortBy=key&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var sharedStrings = archive.GetEntry("xl/sharedStrings.xml");
        Assert.NotNull(sharedStrings);
        using (var stringsReader = new StreamReader(sharedStrings!.Open()))
        {
            var strings = await stringsReader.ReadToEndAsync();
            Assert.Contains("Code", strings);
            Assert.Contains("Brand", strings);
            Assert.Contains("Zenith Frames", strings);
            Assert.Contains("zenith optics", strings);
            Assert.DoesNotContain("Other Brand", strings);
        }

        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var sheetReader = new StreamReader(sheet!.Open());
        var sheetXml = XDocument.Parse(await sheetReader.ReadToEndAsync());
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        Assert.Equal(3, sheetXml.Descendants(ns + "row").Count());
    }

    [Fact]
    public async Task ReferenceDirectory_RequiresMasterDataPermission()
    {
        using var clerk = await SignInAsync("clerk");

        var response = await clerk.GetAsync("/api/v1/admin/reference/Brand");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
