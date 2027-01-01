using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using xOpti.Api.IntegrationTests.Support;
using xOpti.Application.Identity.Staff;
using xOpti.Infrastructure;
using xOpti.Infrastructure.Identity;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class StaffAndCostProjectionTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> SignInAsync(string user)
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        var outcome = await client.SignInAsync(user, SeedData.Password);
        Assert.Equal(HttpStatusCode.OK, outcome.Status);
        return client;
    }

    [Fact]
    public async Task StaffDirectory_DoesNotUseRoleClaimsToGatePii()
    {
        using var manager = await SignInAsync("manager");
        var managerResponse = await manager.GetAsync("/api/v1/admin/staff?pageSize=50");
        Assert.Equal(HttpStatusCode.OK, managerResponse.StatusCode);

        using var managerBody = JsonDocument.Parse(await managerResponse.Content.ReadAsStringAsync());
        var managerRow = Find(managerBody.RootElement, "manager");
        Assert.Equal("manager@example.test", managerRow.GetProperty("email").GetString());
        Assert.Equal("604-555-0100", managerRow.GetProperty("phoneNumber").GetString());
        Assert.Equal("01", managerRow.GetProperty("branchCode").GetString());

        using var clerk = await SignInAsync("clerk");
        var clerkResponse = await clerk.GetAsync("/api/v1/admin/staff?pageSize=50");
        Assert.Equal(HttpStatusCode.OK, clerkResponse.StatusCode);
        using var clerkBody = JsonDocument.Parse(await clerkResponse.Content.ReadAsStringAsync());
        var clerkRow = Find(clerkBody.RootElement, "manager");
        Assert.Equal("manager@example.test", clerkRow.GetProperty("email").GetString());
        Assert.Equal("604-555-0100", clerkRow.GetProperty("phoneNumber").GetString());
    }

    [Fact]
    public async Task StaffDirectory_IsAvailableToAuthenticatedStaff()
    {
        using var clerk = await SignInAsync("clerk");

        var response = await clerk.GetAsync("/api/v1/admin/staff");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task InventoryCost_IsAvailableRegardlessOfRolePermissionClaims()
    {
        using var purchasing = await SignInAsync("purchasing");
        var hidden = await purchasing.GetAsync("/api/v1/inventory/30110359");
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);

        using var hiddenBody = JsonDocument.Parse(await hidden.Content.ReadAsStringAsync());
        Assert.True(hiddenBody.RootElement.TryGetProperty("averageCost", out _));
        Assert.Equal("30110359", hiddenBody.RootElement.GetProperty("sku").GetString());

        using var manager = await SignInAsync("manager");
        var visible = await manager.GetAsync("/api/v1/inventory/30110359");
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);

        using var visibleBody = JsonDocument.Parse(await visible.Content.ReadAsStringAsync());
        Assert.True(visibleBody.RootElement.TryGetProperty("averageCost", out _));
    }

    [Fact]
    public async Task InventoryEndpoint_IsAvailableWithoutRoleClaims()
    {
        using var clerk = await SignInAsync("clerk");

        var response = await clerk.GetAsync("/api/v1/inventory/30110359");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task DisabledAccount_ExistingSession_IsRejectedOnTheNextRequest()
    {
        using var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("clerk", SeedData.Password)).Status);

        var me = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var meBody = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        Assert.Equal("01", meBody.RootElement.GetProperty("branch").GetString());

        var services = new ServiceCollection();
        services.AddXOptiInfrastructure(new InfrastructureOptions { ConnectionString = fixture.ConnectionString });
        services.AddXOptiIdentity();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<XoptiUser>>();
        var store = scope.ServiceProvider.GetRequiredService<IStaffAccountStore>();
        var user = await users.FindByNameAsync("clerk");
        Assert.NotNull(user);

        try
        {
            var account = await store.FindByIdAsync(user!.Id, CancellationToken.None);
            await store.SetDisabledAsync(account!, true, CancellationToken.None);

            var rejected = await client.GetAsync("/api/v1/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }
        finally
        {
            var current = await store.FindByIdAsync(user!.Id, CancellationToken.None);
            await store.SetDisabledAsync(current!, false, CancellationToken.None);
        }
    }

    private static JsonElement Find(JsonElement page, string userName)
    {
        foreach (var row in page.GetProperty("items").EnumerateArray())
        {
            if (row.GetProperty("userName").GetString() == userName)
            {
                return row;
            }
        }

        throw new Xunit.Sdk.XunitException($"staff row '{userName}' was not returned");
    }
}
