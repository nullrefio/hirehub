using System.Security.Claims;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.UserAccount.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.MobileAuth.Services;

public interface IMobileAuthService
{
    /// <summary>Checks the password with <see cref="IAuthService.VerifyCredentials"/> and starts a mobile session. Throws
    /// <see cref="InvalidCredentialsException"/> (bad e-mail, password or a deactivated account, indistinguishable) or
    /// <see cref="StaffLoginLockedException"/> (too many failures for this e-mail).</summary>
    [CommandMethod]
    Task<StaffLoginResponseModel> StaffLogin(StaffLoginRequestModel request);

    /// <summary>Rotates the refresh token of either side (the session's Kind decides: a recruiter gets the staff JWT, a candidate the CandidateBearer JWT): returns a new access token and a new refresh token and kills the presented one. Throws
    /// <see cref="InvalidRefreshTokenException"/> for every failure (malformed, unknown tenant, unknown, expired, revoked, rotated already,
    /// the account was deactivated or removed), deliberately indistinguishable to the caller. Presenting an already-rotated token revokes
    /// the whole chain of that device.</summary>
    [CommandMethod]
    Task<MobileTokensModel> Refresh(RefreshRequestModel request);
}

/// <summary>The e-mail is locked out of the mobile staff login for a while. The controller maps it to 429.</summary>
public sealed class StaffLoginLockedException() : Exception("Too many failed sign-in attempts. Try again later.");

/// <summary>A refresh token that cannot be exchanged, for any reason. The controller maps it to a bare 401, and the app returns to the welcome screen.</summary>
public sealed class InvalidRefreshTokenException() : Exception("The refresh token is invalid or has expired.");

/// <summary>
/// The anonymous half of mobile sign-in (MOBILE-APP-PLAN.md sections 3.2 and 3.4). Like <see cref="AuthService"/> it runs before any tenant is known
/// (the tenant comes from the e-mail's UserMapping at login and from the slug inside the refresh token), so it is an <see cref="AdminServiceBase"/>
/// that opens the tenant's context itself instead of using the ambient one. The access token is the existing staff JWT (same claims, key, issuer
/// and audience) with a short lifetime and one extra claim, <see cref="MobileClaimTypes.SessionId"/>, naming the session row it was issued for.
/// </summary>
[ScopedLifetime]
public class MobileAuthService : AdminServiceBase, IMobileAuthService
{
    private readonly IAuthService _authService;
    private readonly ITokenService _tokenService;
    private readonly ICandidateTokenService _candidateTokenService;
    private readonly IStaffLoginThrottle _throttle;
    private readonly IConfiguration _configuration;
    private readonly Func<Guid, DbContextOptions<TenantDataContextType>> _tenantOptionsFactory;

    public MobileAuthService(
        ILoggerFactory loggerFactory,
        AdminDataContextType adminContext,
        IAuthService authService,
        ITokenService tokenService,
        ICandidateTokenService candidateTokenService,
        IStaffLoginThrottle throttle,
        IConfiguration configuration,
        Func<Guid, DbContextOptions<TenantDataContextType>> tenantOptionsFactory)
        : base(loggerFactory, adminContext)
    {
        _authService = authService;
        _tokenService = tokenService;
        _candidateTokenService = candidateTokenService;
        _throttle = throttle;
        _configuration = configuration;
        _tenantOptionsFactory = tenantOptionsFactory;
    }

    public async Task<StaffLoginResponseModel> StaffLogin(StaffLoginRequestModel request)
    {
        request.Validate();

        var email = request.Email.Trim().ToLowerInvariant();
        if (_throttle.IsLockedOut(email))
            throw new StaffLoginLockedException();

        VerifiedStaff verified;
        try
        {
            verified = await _authService.VerifyCredentials(email, request.Password);
        }
        catch (InvalidCredentialsException)
        {
            _throttle.RecordFailure(email);
            throw;
        }

        _throttle.Reset(email);

        var tenant = await AdminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == verified.TenantId && x.IsCreated)
            .Select(x => new { x.Name, x.Slug })
            .FirstOrDefaultAsync()
            ?? throw new InvalidCredentialsException();

        await using var context = TenantDataContextType.Create(_tenantOptionsFactory(verified.TenantId), verified.TenantId);
        var user = await context.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == verified.UserId && x.IsActive)
            ?? throw new InvalidCredentialsException();

        var now = DateTime.UtcNow;
        var partyId = await MobileSessionEngine.GetOrCreateStaffPartyId(context, user.UserId);
        var issued = await MobileSessionEngine.Issue(context, partyId, MobileSessionKindConstants.Staff, tenant.Slug, request.Device, MobileSessionSettings.RefreshTokenLifetime(_configuration), now);

        var tokens = CreateTokens(user.UserId, user.Email, issued);
        var permissions = await UserPermissionResolver.Resolve(context, user.UserId);

        return new StaffLoginResponseModel
        {
            AccessToken = tokens.AccessToken,
            AccessTokenExpiresAtUtc = tokens.AccessTokenExpiresAtUtc,
            RefreshToken = tokens.RefreshToken,
            RefreshTokenExpiresAtUtc = tokens.RefreshTokenExpiresAtUtc,
            Profile = new MobileStaffProfileModel
            {
                UserId = user.UserId,
                Email = user.Email,
                FirstName = user.FirstName,
                LastName = user.LastName,
                TenantId = verified.TenantId,
                TenantName = tenant.Name,
                TenantSlug = tenant.Slug,
                Permissions = permissions.Order().ToList(),
            },
        };
    }

    public async Task<MobileTokensModel> Refresh(RefreshRequestModel request)
    {
        request.Validate();

        var presented = request.RefreshToken.Trim();
        if (!MobileRefreshToken.TryGetSlug(presented, out var slug))
            throw new InvalidRefreshTokenException();

        var tenantId = await AdminContext.Tenant.AsNoTracking()
            .Where(x => x.Slug == slug && x.IsCreated)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();
        if (tenantId is not { } resolvedTenantId)
            throw new InvalidRefreshTokenException();

        await using var context = TenantDataContextType.Create(_tenantOptionsFactory(resolvedTenantId), resolvedTenantId);
        var hash = MobileRefreshToken.Hash(presented);
        var session = await context.MobileSession.FirstOrDefaultAsync(x => x.RefreshTokenHash == hash);
        if (session == null)
            throw new InvalidRefreshTokenException();

        var now = DateTime.UtcNow;

        if (session.RevokedAt != null)
        {
            // A rotated token is dead and its successor is live: someone presented the old one again, so either the app or a thief holds a stale copy.
            // Close the whole chain of the device; the legitimate owner signs in again. Any other revoked token (logout, removed device) is just invalid.
            if (session.RevokedReason == TenantEntity.MobileSessionRevokedReasons.Rotated)
            {
                _logger.LogWarning("Refresh token reuse detected for a mobile session of tenant {TenantId}; revoking the device chain.", resolvedTenantId);
                await MobileSessionEngine.RevokeDevice(context, session.PartyId, session.DeviceId, TenantEntity.MobileSessionRevokedReasons.ReuseDetected, now);
            }

            throw new InvalidRefreshTokenException();
        }

        if (session.ExpiresAt <= now)
            throw new InvalidRefreshTokenException();

        if (session.Kind == MobileSessionKindConstants.Candidate)
            return await RefreshCandidate(context, session, resolvedTenantId, slug, now);

        var staffUserId = await context.Party.AsNoTracking()
            .Where(x => x.Id == session.PartyId)
            .Select(x => x.StaffUserId)
            .FirstOrDefaultAsync();
        var user = staffUserId == null
            ? null
            : await context.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == staffUserId && x.IsActive);
        var stillMapped = user != null
            && await AdminContext.UserMapping.AsNoTracking().AnyAsync(x => x.UserId == user.UserId && x.TenantId == resolvedTenantId);
        if (user == null || !stillMapped)
        {
            // Deactivated or removed: this device must not come back without a fresh sign-in (which will fail as well).
            await MobileSessionEngine.RevokeDevice(context, session.PartyId, session.DeviceId, TenantEntity.MobileSessionRevokedReasons.AccountDisabled, now);
            throw new InvalidRefreshTokenException();
        }

        var issued = await MobileSessionEngine.Rotate(context, session, slug, MobileSessionSettings.RefreshTokenLifetime(_configuration), now);
        return CreateTokens(user.UserId, user.Email, issued);
    }

    /// <summary>The candidate branch of refresh: the session's party is a candidate email, and the candidate must still exist in the tenant (a candidate whose
    /// records were deleted must not keep a session alive). The new access token is the candidate hub's JWT, with the session claim.</summary>
    private async Task<MobileTokensModel> RefreshCandidate(TenantDataContextType context, TenantEntity.MobileSession session, Guid tenantId, string slug, DateTime now)
    {
        var email = await context.Party.AsNoTracking()
            .Where(x => x.Id == session.PartyId)
            .Select(x => x.CandidateEmail)
            .FirstOrDefaultAsync();
        var stillACandidate = !string.IsNullOrEmpty(email)
            && await context.Candidate.AsNoTracking().AnyAsync(x => x.Email != null && x.Email.ToLower() == email);
        if (!stillACandidate)
        {
            await MobileSessionEngine.RevokeDevice(context, session.PartyId, session.DeviceId, TenantEntity.MobileSessionRevokedReasons.AccountDisabled, now);
            throw new InvalidRefreshTokenException();
        }

        var issued = await MobileSessionEngine.Rotate(context, session, slug, MobileSessionSettings.RefreshTokenLifetime(_configuration), now);
        var (accessToken, accessExpiresAtUtc) = _candidateTokenService.CreateToken(
            tenantId, slug, email!, [new Claim(MobileClaimTypes.SessionId, issued.Session.Id.ToString())]);

        return new MobileTokensModel
        {
            AccessToken = accessToken,
            AccessTokenExpiresAtUtc = accessExpiresAtUtc,
            RefreshToken = issued.RefreshToken,
            RefreshTokenExpiresAtUtc = issued.Session.ExpiresAt,
        };
    }

    private MobileTokensModel CreateTokens(Guid userId, string email, IssuedSession issued)
    {
        var (accessToken, accessExpiresAtUtc) = _tokenService.CreateToken(
            userId, email, MobileSessionSettings.AccessTokenLifetime(_configuration),
            [new Claim(MobileClaimTypes.SessionId, issued.Session.Id.ToString())]);

        return new MobileTokensModel
        {
            AccessToken = accessToken,
            AccessTokenExpiresAtUtc = accessExpiresAtUtc,
            RefreshToken = issued.RefreshToken,
            RefreshTokenExpiresAtUtc = issued.Session.ExpiresAt,
        };
    }
}

/// <summary>Claim types of the mobile access token that the staff JWT does not have.</summary>
public static class MobileClaimTypes
{
    /// <summary>Id of the MobileSession row the access token was issued for (the logout and "current device" key).</summary>
    public const string SessionId = "hirehub_session_id";
}
