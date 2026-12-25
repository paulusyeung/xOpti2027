using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class MenuAccessRbacTests(ApiPostgresFixture fixture)
{
    [Fact]
    public async Task EffectiveMenuAccess_PrefersStaffThenJobTitleThenDefault()
    {
        await SeedStaffAsync();

        using var manager = new TestClient(new XOptiApiFactory(fixture));
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await manager.SignInAsync("manager", SeedData.Password)).Status);

        using var staff = new TestClient(new XOptiApiFactory(fixture));
        await staff.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await staff.SignInAsync("T211", "OWN1")).Status);

        var rolePath = "/api/v1/admin/security/menu-access/job-title/101";
        var staffPath = "/api/v1/admin/security/menu-access/staff/T211";
        var initial = await ReadEffectiveAsync(staff);
        Assert.Equal("default", initial.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, initial.GetProperty("values").ValueKind);

        var roleSave = await manager.PutAsync(rolePath, new
        {
            values = new Dictionary<string, bool> { ["/admin/pos/cash"] = false },
        });
        Assert.Equal(HttpStatusCode.OK, roleSave.StatusCode);

        var inherited = await ReadEffectiveAsync(staff);
        Assert.Equal("job-title", inherited.GetProperty("source").GetString());
        Assert.False(inherited.GetProperty("values").GetProperty("/admin/pos/cash").GetBoolean());

        var staffSave = await manager.PutAsync(staffPath, new
        {
            values = new Dictionary<string, bool> { ["/admin/pos/cash"] = true },
        });
        Assert.Equal(HttpStatusCode.OK, staffSave.StatusCode);

        var overridden = await ReadEffectiveAsync(staff);
        Assert.Equal("staff", overridden.GetProperty("source").GetString());
        Assert.True(overridden.GetProperty("values").GetProperty("/admin/pos/cash").GetBoolean());

        var emptyStaffPolicy = await manager.PutAsync(staffPath, new
        {
            values = new Dictionary<string, bool>(),
        });
        Assert.Equal(HttpStatusCode.OK, emptyStaffPolicy.StatusCode);
        var emptyOverride = await ReadEffectiveAsync(staff);
        Assert.Equal("staff", emptyOverride.GetProperty("source").GetString());
        Assert.Empty(emptyOverride.GetProperty("values").EnumerateObject());

        using var deleteStaff = new HttpRequestMessage(HttpMethod.Delete, staffPath);
        manager.ApplyCookies(deleteStaff);
        deleteStaff.Headers.Add("X-CSRF-TOKEN", manager.CsrfToken!);
        Assert.Equal(HttpStatusCode.NoContent,
            (await manager.Http.SendAsync(deleteStaff)).StatusCode);

        var roleFallback = await ReadEffectiveAsync(staff);
        Assert.Equal("job-title", roleFallback.GetProperty("source").GetString());

        using var deleteRole = new HttpRequestMessage(HttpMethod.Delete, rolePath);
        manager.ApplyCookies(deleteRole);
        deleteRole.Headers.Add("X-CSRF-TOKEN", manager.CsrfToken!);
        Assert.Equal(HttpStatusCode.NoContent,
            (await manager.Http.SendAsync(deleteRole)).StatusCode);

        var defaultAccess = await ReadEffectiveAsync(staff);
        Assert.Equal("default", defaultAccess.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, defaultAccess.GetProperty("values").ValueKind);
    }

    private async Task SeedStaffAsync()
    {
        await using var context = fixture.NewContext();
        await context.Database.ExecuteSqlRawAsync("""
            INSERT INTO public.job_title (job_title_code, job_title)
            VALUES ('101', 'RBAC Test Role')
            ON CONFLICT (job_title_code) DO UPDATE SET job_title = EXCLUDED.job_title;

            INSERT INTO public.staff
                (staff_code, staff_full_name, job_title, security_level, password, date_hired, sin)
            VALUES ('T211', 'RBAC Test Staff', '101', 1, 'OWN1', now(), '000000211')
            ON CONFLICT (staff_code) DO UPDATE
            SET staff_full_name = EXCLUDED.staff_full_name,
                job_title = EXCLUDED.job_title,
                security_level = EXCLUDED.security_level,
                password = EXCLUDED.password;
            """);
    }

    private static async Task<JsonElement> ReadEffectiveAsync(TestClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/menu-access");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.Clone();
    }
}
