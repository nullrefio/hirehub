using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Auth.Models;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.DemoSite.Models;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.DemoSite.Services;

public interface IDemoSignInService
{
    /// <summary>DEMO SITE ONLY. Whether <c>DemoSite:StaffLoginsEnabled</c> is true. A config read only,
    /// no database access, so the sign-in page can use it to decide whether to show the demo link.</summary>
    [QueryMethod]
    Task<DemoStatusModel> IsEnabled();

    /// <summary>DEMO SITE ONLY. The configured personas whose user still exists and is active. Never
    /// returns an email. Throws <see cref="DemoSignInDisabledException"/> unless
    /// <c>DemoSite:StaffLoginsEnabled</c> is true.</summary>
    [QueryMethod]
    Task<List<DemoStaffAccountModel>> ListStaffAccounts();

    /// <summary>DEMO SITE ONLY. Signs in as the persona with the given key, no password. Same token
    /// and response as <see cref="IAuthService.Login"/>. Throws <see cref="DemoSignInDisabledException"/>
    /// when the feature is off, the key is unknown, or the user is missing or inactive.</summary>
    [QueryMethod]
    Task<LoginResponseModel> SignIn(DemoStaffLoginRequestModel request);
}

/// <summary>Demo staff sign-in is off (the default), or the key does not name a usable persona.
/// PublicDemoController maps it to a bare 404 so production exposes nothing.</summary>
public sealed class DemoSignInDisabledException() : Exception("Demo staff sign-in is not enabled.");

/// <summary>
/// Pick-and-click demo sign-in (NEW-FEATURES-PLAN.md Chunk 47). Anonymous and pre-tenant like
/// <see cref="AuthService"/>, so it is an <see cref="AdminServiceBase"/>. The personas live in
/// config (<c>DemoSite:StaffAccounts</c>, only in the gitignored appsettings.development.json), so the
/// e-mail addresses never leave the server: the list shows names, the sign-in takes a key.
/// Like AuthService.Login, a sign-in is not audited (the audit log records tenant actions taken
/// after sign-in, not authentication).
/// </summary>
[ScopedLifetime]
public class DemoSignInService : AdminServiceBase, IDemoSignInService
{
    public const string EnabledConfigKey = "DemoSite:StaffLoginsEnabled";
    public const string AccountsConfigSection = "DemoSite:StaffAccounts";

    /// <summary>Tenant slug reserved for the anonymous api/v1/public/demo routes: they share the
    /// /public prefix with the per-tenant routes, so no real tenant may use it.</summary>
    public const string ReservedSlug = "demo";

    private readonly ITokenService _tokenService;
    private readonly IConfiguration _configuration;
    private readonly Func<Guid, DbContextOptions<TenantDataContextType>> _tenantOptionsFactory;

    public DemoSignInService(ILoggerFactory loggerFactory, AdminDataContextType adminContext, ITokenService tokenService,
        IConfiguration configuration, Func<Guid, DbContextOptions<TenantDataContextType>> tenantOptionsFactory)
        : base(loggerFactory, adminContext)
    {
        _tokenService = tokenService;
        _configuration = configuration;
        _tenantOptionsFactory = tenantOptionsFactory;
    }

    public Task<DemoStatusModel> IsEnabled() => Task.FromResult(new DemoStatusModel
    {
        Enabled = bool.TryParse(_configuration[EnabledConfigKey], out var enabled) && enabled,
    });

    public async Task<List<DemoStaffAccountModel>> ListStaffAccounts()
    {
        EnsureEnabled();

        var result = new List<DemoStaffAccountModel>();
        foreach (var account in ReadAccounts())
        {
            var resolved = await Resolve(account);
            if (resolved == null)
                continue;

            var (tenant, user) = resolved.Value;
            result.Add(new DemoStaffAccountModel
            {
                Key = account.Key,
                TenantSlug = tenant.Slug,
                TenantName = tenant.Name,
                DisplayName = user.FullName,
                Title = account.Title,
                Persona = account.Persona,
                Blurb = account.Blurb,
            });
        }

        return result;
    }

    public async Task<LoginResponseModel> SignIn(DemoStaffLoginRequestModel request)
    {
        EnsureEnabled();

        var key = request.Key?.Trim() ?? string.Empty;
        var account = ReadAccounts().FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        var resolved = account == null ? null : await Resolve(account);
        if (resolved == null)
            throw new DemoSignInDisabledException();

        var (tenant, user) = resolved.Value;
        var (accessToken, expiresAtUtc) = _tokenService.CreateToken(user.UserId, user.Email);
        return new LoginResponseModel
        {
            AccessToken = accessToken,
            ExpiresAtUtc = expiresAtUtc,
            UserId = user.UserId,
            TenantId = tenant.Id,
        };
    }

    private void EnsureEnabled()
    {
        if (!bool.TryParse(_configuration[EnabledConfigKey], out var enabled) || !enabled)
            throw new DemoSignInDisabledException();
    }

    private sealed record ConfiguredAccount(string Key, string TenantSlug, string Email, string Persona, string? Title, string? Blurb);

    private List<ConfiguredAccount> ReadAccounts()
    {
        var accounts = new List<ConfiguredAccount>();
        foreach (var section in _configuration.GetSection(AccountsConfigSection).GetChildren())
        {
            var key = section["key"];
            var slug = section["tenantSlug"];
            var email = section["email"];
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(email))
                continue;

            accounts.Add(new ConfiguredAccount(key.Trim(), slug.Trim(), email.Trim().ToLowerInvariant(),
                string.IsNullOrWhiteSpace(section["persona"]) ? "Staff" : section["persona"]!, section["title"], section["blurb"]));
        }

        return accounts;
    }

    /// <summary>The configured account's tenant and active user, or null when either is missing
    /// (an unseeded or renamed demo tenant, a deactivated user) so the card simply is not offered.</summary>
    private async Task<(DataStorage.AdminDataContext.Entity.Tenant Tenant, DataStorage.TenantDataContext.Entity.UserAccount User)?> Resolve(ConfiguredAccount account)
    {
        var mapping = await AdminContext.UserMapping.AsNoTracking().FirstOrDefaultAsync(x => x.Email == account.Email);
        if (mapping == null)
            return null;

        var tenant = await AdminContext.Tenant.AsNoTracking().FirstOrDefaultAsync(x => x.Id == mapping.TenantId && x.IsCreated);
        if (tenant == null || !string.Equals(tenant.Slug, account.TenantSlug, StringComparison.OrdinalIgnoreCase))
            return null;

        await using var tenantContext = TenantDataContextType.Create(_tenantOptionsFactory(mapping.TenantId), mapping.TenantId);
        var user = await tenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == mapping.UserId && x.IsActive);
        return user == null ? null : (tenant, user);
    }
}
