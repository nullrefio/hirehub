using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nullref.HireHub.Infrastructure;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Auth.Models;
using Nullref.HireHub.Services.Core.Features.DemoSite.Models;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Real mediator and services (like the candidate magic-link ITs) with DemoSite:StaffLoginsEnabled
/// forced to the given value (a local appsettings.development.json may enable it). The route lives under
/// "/api/v1/public" but has no tenant slug: PublicTenantResolutionMiddleware must skip "demo".</summary>
public class DemoStaffFactory(string enabled) : CandidateAuthRealServicesFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DemoSite:StaffLoginsEnabled"] = enabled,
            ["DemoSite:StaffAccounts:0:key"] = "admin",
            ["DemoSite:StaffAccounts:0:tenantSlug"] = "acme-demo-staff",
            ["DemoSite:StaffAccounts:0:email"] = "casey.admin@acme.example",
            ["DemoSite:StaffAccounts:0:persona"] = "Admin",
        }));
        // The test host has no staff signing key configured (appsettings.json leaves it blank), and JwtSettings is
        // bound at startup, so replace it: the sign-in mints a real token.
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<JwtSettings>();
            services.AddSingleton(new JwtSettings { Issuer = "hirehub", Audience = "hirehub-clients", SigningKey = "staff-signing-key-for-tests-0123456789-abcdef", ExpirationDays = 30 });
        });
    }
}

public class DemoStaffDisabledFactory() : DemoStaffFactory("false");

public class DemoStaffEnabledFactory() : DemoStaffFactory("true");

public class PublicDemoControllerDisabledIT(DemoStaffDisabledFactory factory) : IClassFixture<DemoStaffDisabledFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task StaffAccounts_WhenDisabled_Returns404()
        => Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("api/v1/public/demo/staff-accounts")).StatusCode);

    [Fact]
    public async Task StaffLogin_WhenDisabled_Returns404()
        => Assert.Equal(HttpStatusCode.NotFound,
            (await _client.PostAsJsonAsync("api/v1/public/demo/staff-login", new DemoStaffLoginRequestModel { Key = "admin" })).StatusCode);
}

public class PublicDemoControllerEnabledIT : IClassFixture<DemoStaffEnabledFactory>
{
    private readonly HttpClient _client;
    private static readonly Guid UserId = Guid.Parse("7c1f6a3e-51d2-4b0e-9a55-0d6f2a9e4b10");

    public PublicDemoControllerEnabledIT(DemoStaffEnabledFactory factory)
    {
        _client = factory.CreateClient();
        var tenantId = CandidateAuthIT.EnsureTenant(factory, "acme-demo-staff");

        using var admin = AdminDataContextType.Create(factory.AdminOptions);
        if (!admin.UserMapping.Any(x => x.UserId == UserId))
        {
            admin.UserMapping.Add(new AdminEntity.UserMapping(UserId) { TenantId = tenantId, Email = "casey.admin@acme.example" });
            admin.SaveChanges();
        }

        using var tenant = TenantDataContextType.Create(factory.TenantOptions, tenantId);
        if (!tenant.UserAccount.Any(x => x.UserId == UserId))
        {
            tenant.UserAccount.Add(new TenantEntity.UserAccount(UserId) { Email = "casey.admin@acme.example", FirstName = "Casey", LastName = "Admin" });
            tenant.SaveChanges();
        }
    }

    [Fact]
    public async Task StaffAccounts_WhenEnabled_ListsPersonasWithoutEmail()
    {
        var response = await _client.GetAsync("api/v1/public/demo/staff-accounts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("@", body);
        var accounts = System.Text.Json.JsonSerializer.Deserialize<List<DemoStaffAccountModel>>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var account = Assert.Single(accounts!);
        Assert.Equal("admin", account.Key);
        Assert.Equal("Casey Admin", account.DisplayName);
    }

    [Fact]
    public async Task StaffLogin_WhenEnabled_ReturnsALoginResponse_AndUnknownKeyIs404()
    {
        var response = await _client.PostAsJsonAsync("api/v1/public/demo/staff-login", new DemoStaffLoginRequestModel { Key = "admin" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponseModel>();
        Assert.False(string.IsNullOrEmpty(login!.AccessToken));
        Assert.Equal(UserId, login.UserId);

        var unknown = await _client.PostAsJsonAsync("api/v1/public/demo/staff-login", new DemoStaffLoginRequestModel { Key = "nope" });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }
}
