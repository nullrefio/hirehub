using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Auth.Models;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Auth.Services;

public interface IAuthService
{
    /// <summary>Throws <see cref="InvalidCredentialsException"/> for an unknown e-mail, a wrong
    /// password or a deactivated account (deliberately indistinguishable to the caller).</summary>
    [QueryMethod]
    Task<LoginResponseModel> Login(LoginRequestModel request);

    /// <summary>The password check on its own (UserMapping -> tenant -> active UserAccount -> <see cref="PasswordHasher"/>), without
    /// minting a token, so a caller with its own token policy (the mobile staff login) reuses exactly the same rules. Throws
    /// <see cref="InvalidCredentialsException"/> for an unknown e-mail, a wrong password or a deactivated account.</summary>
    Task<VerifiedStaff> VerifyCredentials(string email, string password);
}

/// <summary>Who a successful <see cref="IAuthService.VerifyCredentials"/> proved the caller to be.</summary>
public sealed record VerifiedStaff(Guid TenantId, Guid UserId, string Email);

/// <summary>Bad login. AuthController maps it to 401. Replaces the previous "return null" contract:
/// the generated MediatR query handler treats a null service result as a bug and throws
/// NullReferenceException, so every failed login used to surface as a 500 (found 2026-09-26 while
/// running the API against the MockData-seeded database).</summary>
public sealed class InvalidCredentialsException() : Exception("Invalid e-mail or password.");

/// <summary>
/// Login is the one operation that runs BEFORE a caller has been federated into a tenant (no
/// bearer token exists yet), so unlike every other feature service it has no IServiceConfiguration
/// / TenantContext at all (AdminServiceBase no longer carries one — there is no caller tenant to
/// scope to yet). Instead it: (1) looks up UserMapping by email in the Admin DB to discover which
/// tenant the email belongs to, (2) opens THAT tenant's TenantDataContext directly via the
/// injected DbContextOptions, verifies the password, and (3) mints a token that carries only
/// UserId/Email (see TokenService) — TenantId is re-resolved on every subsequent request by
/// UserFederationMiddleware, not embedded in the token.
/// </summary>
[ScopedLifetime]
public class AuthService : AdminServiceBase, IAuthService
{
    private readonly ITokenService _tokenService;
    private readonly Func<Guid, DbContextOptions<TenantDataContextType>> _tenantOptionsFactory;

    /// <param name="tenantOptionsFactory">Per-tenant-id options (DataContextInstaller's factory). Login
    /// is anonymous, so the request has no ambient tenant; the tenant is only known once the
    /// UserMapping is found. A single pre-resolved DbContextOptions (the previous shape) can't be
    /// right here, and wasn't even registered - login returned 500 on a real backend until
    /// 2026-09-26.</param>
    public AuthService(ILoggerFactory loggerFactory, AdminDataContextType adminContext, ITokenService tokenService, Func<Guid, DbContextOptions<TenantDataContextType>> tenantOptionsFactory)
        : base(loggerFactory, adminContext)
    {
        _tokenService = tokenService;
        _tenantOptionsFactory = tenantOptionsFactory;
    }

    public async Task<LoginResponseModel> Login(LoginRequestModel request)
    {
        var verified = await VerifyCredentials(request.Email, request.Password);

        var (accessToken, expiresAtUtc) = _tokenService.CreateToken(verified.UserId, verified.Email);

        return new LoginResponseModel
        {
            AccessToken = accessToken,
            ExpiresAtUtc = expiresAtUtc,
            UserId = verified.UserId,
            TenantId = verified.TenantId,
        };
    }

    public async Task<VerifiedStaff> VerifyCredentials(string email, string password)
    {
        email = email.Trim().ToLowerInvariant();

        var mapping = await AdminContext.UserMapping.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email);
        if (mapping == null)
            throw new InvalidCredentialsException();

        await using var tenantContext = TenantDataContextType.Create(_tenantOptionsFactory(mapping.TenantId), mapping.TenantId);
        var user = await tenantContext.UserAccount.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == mapping.UserId && x.IsActive);

        if (user == null || user.PasswordHash == null || !PasswordHasher.Verify(password, user.PasswordHash))
            throw new InvalidCredentialsException();

        return new VerifiedStaff(mapping.TenantId, user.UserId, user.Email);
    }
}
