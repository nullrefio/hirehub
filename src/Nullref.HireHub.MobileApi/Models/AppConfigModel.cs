namespace Nullref.HireHub.MobileApi.Models;

/// <summary>Public, pre-sign-in configuration the app reads at start-up.</summary>
public class AppConfigModel
{
    /// <summary>Oldest app version that may still use this API (semantic version).</summary>
    [Required]
    public string MinSupportedVersion { get; set; } = string.Empty;

    /// <summary>Feature flags by name.</summary>
    [Required]
    public Dictionary<string, bool> Features { get; set; } = new();

    /// <summary>Support email address shown in the app.</summary>
    [Required]
    public string SupportEmail { get; set; } = string.Empty;
}
