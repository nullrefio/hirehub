using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One link of a mobile refresh-token chain (MOBILE-APP-PLAN.md section 3.4). A device signs in and gets a row; every refresh
/// ROTATES the token: the presented row is revoked with <see cref="MobileSessionRevokedReasons.Rotated"/> and
/// <see cref="ReplacedBySessionId"/> pointing at a NEW row that carries the new token, so a rotated token that is presented again
/// is recognisable (reuse detection) and the whole chain of that device can be revoked. Only the SHA-256 (lowercase hex) of the
/// opaque token <c>{tenantSlug}.{base64url(random32)}</c> is stored, never the token itself. The owner is a <see cref="Party"/>
/// (a recruiter's StaffUserId or a candidate's email), the same identity model messaging uses. Expiry slides: each rotation sets
/// <see cref="ExpiresAt"/> to 90 days from that refresh (Mobile:RefreshTokenDays). Write only through IMobileSessionService /
/// IMobileAuthService.
/// </summary>
public class MobileSession : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int RefreshTokenHash = 64;
        public const int DeviceId = 64;
        public const int AppVersion = 40;
        public const int DeviceName = 100;
        public const int RevokedReason = 40;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The signed-in identity. Also the "my devices" seek.</summary>
    [Required]
    [Indexed]
    public Guid PartyId { get; set; }

    [Required]
    public MobileSessionKindConstants Kind { get; set; }

    /// <summary>SHA-256 of the opaque refresh token, lowercase hex (64 chars). Unique (fluent index in MobileSessionConfiguration):
    /// it is the only way refresh looks a token up, so it must resolve in one query.</summary>
    [Required]
    [MaxLength(MaxLengthValues.RefreshTokenHash)]
    public string RefreshTokenHash { get; set; } = string.Empty;

    /// <summary>The app-generated installation id (a UUID kept in secure storage); every link of one device's chain shares it.</summary>
    [Required]
    [MaxLength(MaxLengthValues.DeviceId)]
    public string DeviceId { get; set; } = string.Empty;

    [Required]
    public MobilePlatformConstants Platform { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.AppVersion)]
    public string AppVersion { get; set; } = string.Empty;

    /// <summary>Human label of the phone, e.g. "Jane's iPhone", for the "signed-in devices" list.</summary>
    [MaxLength(MaxLengthValues.DeviceName)]
    public string? DeviceName { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    /// <summary>When this token was last used (issued, or presented to refresh).</summary>
    [Required]
    public DateTime LastUsedAt { get; set; }

    /// <summary>The sliding refresh-token expiry; the token is dead after this instant.</summary>
    [Required]
    public DateTime ExpiresAt { get; set; }

    /// <summary>Set once, when the row is revoked (logout, rotation, reuse detection, a user removing the device, deactivation).</summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>One of <see cref="MobileSessionRevokedReasons"/>; null while the row is live.</summary>
    [MaxLength(MaxLengthValues.RevokedReason)]
    public string? RevokedReason { get; set; }

    /// <summary>The next link of the chain when this row was rotated; null otherwise.</summary>
    public Guid? ReplacedBySessionId { get; set; }

    public virtual Party? Party { get; set; }
}

/// <summary>Values of <see cref="MobileSession.RevokedReason"/>.</summary>
public static class MobileSessionRevokedReasons
{
    /// <summary>Replaced by the next link of the chain by a normal refresh.</summary>
    public const string Rotated = "Rotated";

    /// <summary>The device signed out.</summary>
    public const string Logout = "Logout";

    /// <summary>A rotated token was presented again: the whole chain of the device was revoked.</summary>
    public const string ReuseDetected = "ReuseDetected";

    /// <summary>The person removed this device from their "signed-in devices" list.</summary>
    public const string UserRevoked = "UserRevoked";

    /// <summary>The account is deactivated or no longer maps to this tenant.</summary>
    public const string AccountDisabled = "AccountDisabled";

    /// <summary>The device signed in again, which replaces its earlier chain.</summary>
    public const string SignedInAgain = "SignedInAgain";

    /// <summary>The staff user chose a new password through an emailed link: every other device signs in again (M20).</summary>
    public const string PasswordChanged = "PasswordChanged";
}
