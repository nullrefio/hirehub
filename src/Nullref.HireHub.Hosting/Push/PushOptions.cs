namespace Nullref.HireHub.Hosting.Push;

/// <summary>Push configuration (section <c>Firebase</c>). With no <see cref="ServiceAccountJson"/> the host uses <see cref="LoggingPushSender"/> and sends nothing.</summary>
public sealed class PushOptions
{
    public const string SectionName = "Firebase";

    /// <summary>The contents of the Firebase service-account key file (the JSON itself, not a path). Supplied through configuration or an environment variable; never logged.</summary>
    public string? ServiceAccountJson { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServiceAccountJson);
}
