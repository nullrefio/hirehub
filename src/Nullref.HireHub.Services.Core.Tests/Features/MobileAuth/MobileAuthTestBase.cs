using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.MobileAuth;

/// <summary>Shared arrangement for the mobile sign-in tests: one tenant (slug "acme") with an active recruiter who signs in with a password, and
/// the real MobileAuthService wired over the in-memory databases. "Another tenant" is a second tenant row that has no data in the tenant database.</summary>
public abstract class MobileAuthTestBase : TestBase
{
    protected const string Slug = "acme";
    protected const string Email = "jane@acme.test";
    protected const string Password = "correct-horse-9";

    protected readonly StaffLoginThrottle Throttle = new();
    protected Guid UserId { get; }

    protected static JwtSettings Settings() => new()
    {
        Issuer = "hirehub",
        Audience = "hirehub-clients",
        SigningKey = "staff-signing-key-for-tests-0123456789-abcdef",
        CandidateAudience = "hirehub-candidate",
        CandidateSigningKey = "candidate-signing-key-for-tests-0123456789-abcdef",
        CandidateExpirationMinutes = 60,
    };

    protected MobileAuthTestBase()
    {
        using var admin = OpenAdminContext();
        using var tenant = OpenTenantContext();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme Staffing", Slug = Slug, IsCreated = true });
        var user = TenantUserProvisioning.CreateUser(tenant, admin, TenantId, Email, "Jane", "Doe", Password, [RecruiterRoleId]);
        tenant.SaveChanges();
        admin.SaveChanges();
        UserId = user.UserId;
    }

    protected IConfiguration Config(int? refreshDays = null, int? accessMinutes = null)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mobile:RefreshTokenDays"] = refreshDays?.ToString(),
            ["Mobile:AccessTokenMinutes"] = accessMinutes?.ToString(),
        }).Build();

    protected MobileAuthService BuildAuth(IConfiguration? config = null)
    {
        var tokenService = new TokenService(Settings());
        Func<Guid, DbContextOptions<TenantDataContextType>> factory = _ => TenantOptions;
        var authService = GetAdminService<AuthService>(tokenService, factory);
        return GetAdminService<MobileAuthService>(authService, tokenService, new CandidateTokenService(Settings()), Throttle, config ?? Config(), factory);
    }

    protected static MobileDeviceInfoModel Device(string deviceId = "device-1", string name = "Jane's iPhone")
        => new() { DeviceId = deviceId, Platform = MobilePlatformConstants.Ios, AppVersion = "1.0.0", DeviceName = name };

    protected static StaffLoginRequestModel Login(string email = Email, string password = Password, MobileDeviceInfoModel? device = null)
        => new() { Email = email, Password = password, Device = device ?? Device() };

    protected static JwtSecurityToken Read(string token) => new JwtSecurityTokenHandler().ReadJwtToken(token);

    protected async Task<StaffLoginResponseModel> SignIn(string deviceId = "device-1")
        => await BuildAuth().StaffLogin(Login(device: Device(deviceId)));

    protected List<TenantEntity.MobileSession> Sessions()
    {
        using var context = OpenTenantContext();
        return context.MobileSession.AsNoTracking().OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToList();
    }

    protected TenantEntity.MobileSession SessionOf(string refreshToken)
    {
        var hash = Nullref.HireHub.Services.Core.Features.MobileSession.Utilities.MobileRefreshToken.Hash(refreshToken);
        using var context = OpenTenantContext();
        return context.MobileSession.AsNoTracking().Single(x => x.RefreshTokenHash == hash);
    }
}
