namespace Nullref.HireHub.Services.Core.Features.Wallboard.Models;

/// <summary>Whether the company has a wallboard kiosk link (Chunk 63e follow-up). Response-only. It never carries the token or its hash: the token cannot be read back, only regenerated or revoked.</summary>
public class WallboardKioskStatusModel : IModel
{
    /// <summary>True while a kiosk link exists (made and not revoked).</summary>
    [Required]
    public bool IsActive { get; set; }

    /// <summary>When the current link was made or last regenerated; null when there is none.</summary>
    public DateTime? CreatedAt { get; set; }
}

/// <summary>A freshly made kiosk token. Response-only, and the only time the plaintext exists anywhere outside the screen it is put on: it is not stored (only its SHA-256 is), so it cannot be shown again.</summary>
public class WallboardKioskTokenModel : IModel
{
    /// <summary>The secret to put in the kiosk link (the URL fragment) and send in the <c>X-Kiosk-Token</c> header.</summary>
    [Required]
    public string Token { get; set; } = string.Empty;

    [Required]
    public DateTime CreatedAt { get; set; }
}
