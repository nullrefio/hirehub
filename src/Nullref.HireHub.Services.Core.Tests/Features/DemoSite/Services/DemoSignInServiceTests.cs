using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.DemoSite.Models;
using Nullref.HireHub.Services.Core.Features.DemoSite.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.DemoSite.Services;

/// <summary>DEMO SITE ONLY: pick-and-click staff sign-in, gated by DemoSite:StaffLoginsEnabled
/// (default off). The list never carries an e-mail; the sign-in takes a config key.</summary>
public class DemoSignInServiceTests : TestBase
{
    private const string Slug = "acme";
    private const string ActiveEmail = "riley.chen@acme.example";
    private const string InactiveEmail = "jamie.ortiz@acme.example";

    private readonly Guid _activeUserId = Guid.NewGuid();

    public DemoSignInServiceTests()
    {
        using var admin = OpenAdminContext();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme Test Co", Slug = Slug, IsCreated = true });
        admin.UserMapping.Add(new AdminEntity.UserMapping(_activeUserId) { TenantId = TenantId, Email = ActiveEmail });
        var inactiveId = Guid.NewGuid();
        admin.UserMapping.Add(new AdminEntity.UserMapping(inactiveId) { TenantId = TenantId, Email = InactiveEmail });
        admin.SaveChanges();

        using var tenant = OpenTenantContext();
        tenant.UserAccount.Add(new TenantEntity.UserAccount(_activeUserId) { Email = ActiveEmail, FirstName = "Riley", LastName = "Chen", IsActive = true });
        tenant.UserAccount.Add(new TenantEntity.UserAccount(inactiveId) { Email = InactiveEmail, FirstName = "Jamie", LastName = "Ortiz", IsActive = false });
        tenant.SaveChanges();
    }

    private static IConfiguration Config(string? enabled) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["DemoSite:StaffLoginsEnabled"] = enabled,
        ["DemoSite:StaffAccounts:0:key"] = "recruiter",
        ["DemoSite:StaffAccounts:0:tenantSlug"] = Slug,
        ["DemoSite:StaffAccounts:0:email"] = ActiveEmail,
        ["DemoSite:StaffAccounts:0:persona"] = "Recruiter",
        ["DemoSite:StaffAccounts:0:title"] = "Senior Recruiter",
        ["DemoSite:StaffAccounts:0:blurb"] = "Runs hiring.",
        ["DemoSite:StaffAccounts:1:key"] = "former",
        ["DemoSite:StaffAccounts:1:tenantSlug"] = Slug,
        ["DemoSite:StaffAccounts:1:email"] = InactiveEmail,
        ["DemoSite:StaffAccounts:1:persona"] = "Recruiter",
        ["DemoSite:StaffAccounts:2:key"] = "ghost",
        ["DemoSite:StaffAccounts:2:tenantSlug"] = Slug,
        ["DemoSite:StaffAccounts:2:email"] = "nobody@acme.example",
        ["DemoSite:StaffAccounts:2:persona"] = "Admin",
        ["DemoSite:StaffAccounts:3:key"] = "wrong-slug",
        ["DemoSite:StaffAccounts:3:tenantSlug"] = "other-company",
        ["DemoSite:StaffAccounts:3:email"] = ActiveEmail,
        ["DemoSite:StaffAccounts:3:persona"] = "Admin",
    }).Build();

    private DemoSignInService Build(string? enabled = "true") => new(
        NullLoggerFactory.Instance,
        OpenAdminContext(),
        new TokenService(new JwtSettings { Issuer = "hirehub", Audience = "hirehub-clients", SigningKey = "staff-signing-key-for-tests-0123456789-abcdef", ExpirationDays = 30 }),
        Config(enabled),
        _ => TenantOptions);

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("nonsense")]
    public async Task ListStaffAccounts_WhenNotEnabled_Throws(string? enabled)
        => await Assert.ThrowsAsync<DemoSignInDisabledException>(() => Build(enabled).ListStaffAccounts());

    [Fact]
    public async Task SignIn_WhenDisabled_Throws()
        => await Assert.ThrowsAsync<DemoSignInDisabledException>(() => Build("false").SignIn(new DemoStaffLoginRequestModel { Key = "recruiter" }));

    [Fact]
    public async Task ListStaffAccounts_ReturnsOnlyActiveResolvableUsers_WithNameTenantAndNoEmail()
    {
        var accounts = await Build().ListStaffAccounts();

        var account = Assert.Single(accounts);
        Assert.Equal("recruiter", account.Key);
        Assert.Equal(Slug, account.TenantSlug);
        Assert.Equal("Acme Test Co", account.TenantName);
        Assert.Equal("Riley Chen", account.DisplayName);
        Assert.Equal("Senior Recruiter", account.Title);
        Assert.Equal("Recruiter", account.Persona);
        Assert.Equal("Runs hiring.", account.Blurb);
        Assert.DoesNotContain(ActiveEmail, System.Text.Json.JsonSerializer.Serialize(accounts));
        Assert.DoesNotContain("@", System.Text.Json.JsonSerializer.Serialize(accounts));
    }

    [Fact]
    public async Task SignIn_HappyPath_ReturnsTheSameShapeAsLogin_WithATokenForTheUser()
    {
        var response = await Build().SignIn(new DemoStaffLoginRequestModel { Key = "Recruiter" });

        Assert.Equal(_activeUserId, response.UserId);
        Assert.Equal(TenantId, response.TenantId);
        Assert.True(response.ExpiresAtUtc > DateTime.UtcNow.AddDays(29));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);
        Assert.Equal(_activeUserId.ToString(), jwt.Subject);
        Assert.Contains(jwt.Claims, x => x.Type == JwtRegisteredClaimNames.Email && x.Value == ActiveEmail);
    }

    [Theory]
    [InlineData("no-such-key")]
    [InlineData("former")]
    [InlineData("ghost")]
    [InlineData("wrong-slug")]
    [InlineData("")]
    public async Task SignIn_UnknownKeyInactiveMissingOrWrongTenantUser_Throws(string key)
        => await Assert.ThrowsAsync<DemoSignInDisabledException>(() => Build().SignIn(new DemoStaffLoginRequestModel { Key = key }));
}
