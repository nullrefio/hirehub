using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.MobileSession.Services;

public interface IMobileSessionService
{
    /// <summary>The caller's signed-in devices (live, unexpired sessions), most recently used first.</summary>
    /// <param name="currentSessionId">The session id the request's access token carries, so the list can mark the calling device.</param>
    [QueryMethod]
    Task<ListItemsModel<MobileSessionModel>> List(Guid? currentSessionId);

    /// <summary>Removes one of the caller's devices: its whole refresh chain is revoked and its push registration switched off. The id may be
    /// any link of that chain (a stale list entry still works). Throws not-found for an id that is not the caller's.</summary>
    [CommandMethod]
    Task Revoke(Guid id);

    /// <summary>Signs the calling device out (same effect as <see cref="Revoke"/> but recorded as a logout). Idempotent: an unknown or already
    /// revoked session is not an error.</summary>
    [CommandMethod]
    Task Logout(Guid id);
}

/// <summary>Session management for the signed-in caller, a recruiter or a candidate (the candidate context is filled for candidate tokens only); the
/// ambient tenant is the caller's (staff or candidate middleware). Issuing and rotating live in
/// <see cref="MobileAuth.Services.MobileAuthService"/>.</summary>
[ScopedLifetime]
public class MobileSessionService(IServiceConfiguration serviceConfiguration, ICandidateContextService candidateContext)
    : ServiceBase(serviceConfiguration), IMobileSessionService
{
    public async Task<ListItemsModel<MobileSessionModel>> List(Guid? currentSessionId)
    {
        var partyId = await MobileSessionEngine.FindCallerPartyId(TenantContext, UserContextService, candidateContext);
        if (partyId == null)
            return new ListItemsModel<MobileSessionModel> { Items = [] };

        var now = DateTime.UtcNow;
        var rows = await TenantContext.MobileSession.AsNoTracking()
            .Where(x => x.PartyId == partyId && x.RevokedAt == null && x.ExpiresAt > now)
            .OrderByDescending(x => x.LastUsedAt)
            .ToListAsync();

        return new ListItemsModel<MobileSessionModel>
        {
            Items = rows.Select(x => new MobileSessionModel
            {
                Id = x.Id,
                DeviceId = x.DeviceId,
                Platform = x.Platform,
                AppVersion = x.AppVersion,
                DeviceName = x.DeviceName,
                CreatedAt = x.CreatedAt,
                LastUsedAt = x.LastUsedAt,
                ExpiresAt = x.ExpiresAt,
                IsCurrent = x.Id == currentSessionId,
            }).ToList(),
        };
    }

    public async Task Revoke(Guid id)
    {
        var (partyId, deviceId) = await FindOwnDevice(id) ?? throw new EntityNotFoundException(nameof(Revoke));
        await MobileSessionEngine.RevokeDevice(TenantContext, partyId, deviceId, TenantEntity.MobileSessionRevokedReasons.UserRevoked, DateTime.UtcNow);
    }

    public async Task Logout(Guid id)
    {
        if (await FindOwnDevice(id) is not { } device)
            return;

        await MobileSessionEngine.RevokeDevice(TenantContext, device.PartyId, device.DeviceId, TenantEntity.MobileSessionRevokedReasons.Logout, DateTime.UtcNow);
    }

    private async Task<(Guid PartyId, string DeviceId)?> FindOwnDevice(Guid sessionId)
    {
        var partyId = await MobileSessionEngine.FindCallerPartyId(TenantContext, UserContextService, candidateContext);
        if (partyId == null)
            return null;

        var deviceId = await TenantContext.MobileSession.AsNoTracking()
            .Where(x => x.Id == sessionId && x.PartyId == partyId)
            .Select(x => x.DeviceId)
            .FirstOrDefaultAsync();

        return deviceId == null ? null : (partyId.Value, deviceId);
    }
}
