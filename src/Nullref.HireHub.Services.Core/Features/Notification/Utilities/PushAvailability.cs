using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Notification.Utilities;

/// <summary>The one definition of "this party will be pushed to": at least one active device with a push token, and push not switched off for the type
/// (no preference row means on). The email hold-back of MOBILE-APP-PLAN.md section 7.4 keys off it.</summary>
internal static class PushAvailability
{
    public static async Task<bool> HasPushDevice(TenantDataContextType context, Guid partyId, NotificationTypeConstants type)
    {
        var pushOff = await context.NotificationPreference.AsNoTracking()
            .AnyAsync(x => x.PartyId == partyId && x.Type == type && !x.PushEnabled);
        if (pushOff)
            return false;

        return await context.DeviceRegistration.AsNoTracking()
            .AnyAsync(x => x.PartyId == partyId && x.IsActive && x.PushToken != null && x.PushToken != "");
    }
}
