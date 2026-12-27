namespace Nullref.HireHub.MobileApi.Models;

/// <summary>Answer of the anonymous liveness check.</summary>
public class PingModel
{
    /// <summary>Always "ok" when the host is up.</summary>
    [Required]
    public string Status { get; set; } = "ok";

    /// <summary>The server's UTC time, so the app can detect a badly set device clock.</summary>
    public DateTime ServerTimeUtc { get; set; }
}
