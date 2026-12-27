using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.Services.Core.Features.MobileAuth.Models;

/// <summary>The device a sign-in or refresh comes from. <see cref="DeviceId"/> is the app-generated installation UUID kept in secure storage.</summary>
public class MobileDeviceInfoModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.MobileSession.MaxLengthValues.DeviceId)]
    public string DeviceId { get; set; } = string.Empty;

    [Required]
    public MobilePlatformConstants Platform { get; set; }

    [Required]
    [MaxLength(TenantDataContext.Entity.MobileSession.MaxLengthValues.AppVersion)]
    public string AppVersion { get; set; } = string.Empty;

    [MaxLength(TenantDataContext.Entity.MobileSession.MaxLengthValues.DeviceName)]
    public string? DeviceName { get; set; }
}

public class StaffLoginRequestModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    [Required]
    public MobileDeviceInfoModel Device { get; set; } = new();
}

public class RefreshRequestModel : AbstractValidatableModel, IModel
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}

/// <summary>An access token (the staff JWT, 60 minutes by default) plus the rotated opaque refresh token. The old refresh token is dead the moment this is returned.</summary>
public class MobileTokensModel : AbstractValidatableModel, IModel
{
    [Required]
    public string AccessToken { get; set; } = string.Empty;

    [Required]
    public DateTime AccessTokenExpiresAtUtc { get; set; }

    [Required]
    public string RefreshToken { get; set; } = string.Empty;

    [Required]
    public DateTime RefreshTokenExpiresAtUtc { get; set; }
}

public class StaffLoginResponseModel : MobileTokensModel
{
    [Required]
    public MobileStaffProfileModel Profile { get; set; } = new();
}
