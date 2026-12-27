namespace Nullref.HireHub.MobileApi.Options;

/// <summary>The "Mobile" configuration section behind <c>GET api/v1/meta/app-config</c>.</summary>
public class MobileAppOptions
{
    public const string SectionName = "Mobile";

    /// <summary>Oldest app version (semantic, e.g. 1.2.0) that may still talk to this API; older builds show a forced-update screen.</summary>
    public string MinSupportedVersion { get; set; } = "1.0.0";

    /// <summary>Address shown on the app's help and error screens.</summary>
    public string SupportEmail { get; set; } = string.Empty;

    /// <summary>Server-side feature flags (name to on/off), so a store build can be switched without a release.</summary>
    public Dictionary<string, bool> Features { get; set; } = new();
}
