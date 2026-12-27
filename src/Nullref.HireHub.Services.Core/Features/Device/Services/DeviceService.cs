using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Device.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Device.Services;

public interface IDeviceService
{
    /// <summary>Creates or updates the caller's registration for <see cref="UpsertDeviceModel.DeviceId"/> (unique per party and device). The registration
    /// is active again after this call. A push token already held by another registration of the tenant is taken away from it, so a phone that several
    /// people sign in on only ever pushes to the last of them.</summary>
    [CommandMethod]
    Task<DeviceModel> UpsertCurrent(UpsertDeviceModel model);
}

/// <summary>Push registration of the signed-in recruiter's or candidate's device (MOBILE-APP-PLAN.md section 7.1). The push sender itself is a later chunk; this only keeps the rows.</summary>
[ScopedLifetime]
public class DeviceService(IServiceConfiguration serviceConfiguration, ICandidateContextService candidateContext)
    : ServiceBase(serviceConfiguration), IDeviceService
{
    public async Task<DeviceModel> UpsertCurrent(UpsertDeviceModel model)
    {
        model.Validate();

        var partyId = await MobileSessionEngine.GetOrCreateCallerPartyId(TenantContext, UserContextService, candidateContext);
        var deviceId = model.DeviceId.Trim();
        var pushToken = string.IsNullOrWhiteSpace(model.PushToken) ? null : model.PushToken.Trim();
        var now = DateTime.UtcNow;

        var entity = await TenantContext.DeviceRegistration.FirstOrDefaultAsync(x => x.PartyId == partyId && x.DeviceId == deviceId);
        if (entity == null)
        {
            entity = new TenantDataContext.Entity.DeviceRegistration { PartyId = partyId, DeviceId = deviceId };
            TenantContext.DeviceRegistration.Add(entity);
        }

        if (pushToken != null)
        {
            foreach (var other in await TenantContext.DeviceRegistration
                         .Where(x => x.PushToken == pushToken && (x.PartyId != partyId || x.DeviceId != deviceId))
                         .ToListAsync())
            {
                other.PushToken = null;
                other.IsActive = false;
            }
        }

        entity.Platform = model.Platform;
        entity.PushToken = pushToken;
        entity.AppVersion = model.AppVersion.Trim();
        entity.Locale = string.IsNullOrWhiteSpace(model.Locale) ? null : model.Locale.Trim();
        entity.TimeZone = string.IsNullOrWhiteSpace(model.TimeZone) ? null : model.TimeZone.Trim();
        entity.LastSeenAt = now;
        entity.IsActive = true;
        await TenantContext.SaveChangesAsync();

        return new DeviceModel
        {
            DeviceId = entity.DeviceId,
            Platform = entity.Platform,
            HasPushToken = entity.PushToken != null,
            AppVersion = entity.AppVersion,
            Locale = entity.Locale,
            TimeZone = entity.TimeZone,
            LastSeenAt = entity.LastSeenAt,
            IsActive = entity.IsActive,
        };
    }
}
