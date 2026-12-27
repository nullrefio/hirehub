namespace Nullref.HireHub.Services.Core.Features.Device.Models;

/// <summary>What the app sends with PUT devices/current after every sign-in and whenever FCM hands out a new token.</summary>
public class UpsertDeviceModel : AbstractValidatableModel, IModel
{
    /// <summary>The app-generated installation id (the same one it sent at sign-in).</summary>
    [Required]
    [MaxLength(TenantDataContext.Entity.DeviceRegistration.MaxLengthValues.DeviceId)]
    public string DeviceId { get; set; } = string.Empty;

    [Required]
    public MobilePlatformConstants Platform { get; set; }

    /// <summary>The FCM registration token; null or blank while the user has not allowed notifications (any saved token is then cleared).</summary>
    [MaxLength(TenantDataContext.Entity.DeviceRegistration.MaxLengthValues.PushToken)]
    public string? PushToken { get; set; }

    [Required]
    [MaxLength(TenantDataContext.Entity.DeviceRegistration.MaxLengthValues.AppVersion)]
    public string AppVersion { get; set; } = string.Empty;

    [MaxLength(TenantDataContext.Entity.DeviceRegistration.MaxLengthValues.Locale)]
    public string? Locale { get; set; }

    /// <summary>IANA time-zone id, e.g. "America/Chicago".</summary>
    [MaxLength(TenantDataContext.Entity.DeviceRegistration.MaxLengthValues.TimeZone)]
    public string? TimeZone { get; set; }
}

/// <summary>The saved registration. The push token itself is never echoed back.</summary>
public class DeviceModel : AbstractValidatableModel, IModel
{
    [Required]
    public string DeviceId { get; set; } = string.Empty;

    [Required]
    public MobilePlatformConstants Platform { get; set; }

    [Required]
    public bool HasPushToken { get; set; }

    [Required]
    public string AppVersion { get; set; } = string.Empty;

    public string? Locale { get; set; }

    public string? TimeZone { get; set; }

    [Required]
    public DateTime LastSeenAt { get; set; }

    [Required]
    public bool IsActive { get; set; }
}
