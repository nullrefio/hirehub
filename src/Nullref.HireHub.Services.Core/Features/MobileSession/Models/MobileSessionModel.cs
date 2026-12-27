namespace Nullref.HireHub.Services.Core.Features.MobileSession.Models;

/// <summary>One signed-in device of the caller, as the "signed-in devices" list shows it. The refresh token is never part of it.</summary>
public class MobileSessionModel : AbstractValidatableModel, IModel
{
    /// <summary>Identifies the device's current link of the refresh chain; pass it to DELETE sessions/{id}. It changes whenever the device refreshes.</summary>
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string DeviceId { get; set; } = string.Empty;

    [Required]
    public MobilePlatformConstants Platform { get; set; }

    [Required]
    public string AppVersion { get; set; } = string.Empty;

    public string? DeviceName { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    [Required]
    public DateTime LastUsedAt { get; set; }

    [Required]
    public DateTime ExpiresAt { get; set; }

    /// <summary>True for the device making this request.</summary>
    [Required]
    public bool IsCurrent { get; set; }
}
