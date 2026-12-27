using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One phone a party uses the mobile app on, with its push token (MOBILE-APP-PLAN.md section 7.1). Unique per (PartyId, DeviceId)
/// (fluent index in DeviceRegistrationConfiguration); the app upserts it with PUT devices/current after every sign-in and whenever
/// FCM rotates the token. <see cref="PushToken"/> is null until the user allows notifications. Tokens FCM reports as invalid are
/// deactivated (<see cref="IsActive"/> = false) rather than deleted. Write only through IDeviceService.
/// </summary>
public class DeviceRegistration : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int DeviceId = 64;
        public const int PushToken = 512;
        public const int AppVersion = 40;
        public const int Locale = 20;
        public const int TimeZone = 64;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The "every device of this party" seek used when a notification is pushed; covered by the unique (PartyId, DeviceId)
    /// index declared fluently in DeviceRegistrationConfiguration, so no separate [Indexed] here.</summary>
    [Required]
    public Guid PartyId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.DeviceId)]
    public string DeviceId { get; set; } = string.Empty;

    [Required]
    public MobilePlatformConstants Platform { get; set; }

    /// <summary>The FCM registration token; never logged, never returned by the API.</summary>
    [MaxLength(MaxLengthValues.PushToken)]
    public string? PushToken { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.AppVersion)]
    public string AppVersion { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Locale)]
    public string? Locale { get; set; }

    /// <summary>IANA time-zone id of the phone, for quiet hours.</summary>
    [MaxLength(MaxLengthValues.TimeZone)]
    public string? TimeZone { get; set; }

    [Required]
    public DateTime LastSeenAt { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    public virtual Party? Party { get; set; }
}
