namespace Nullref.HireHub.Communication;

/// <summary>
/// Bound from the "Email" configuration section (see <see cref="CommunicationInstaller"/>).
/// </summary>
public class EmailSettings
{
    public const string SectionName = "Email";

    /// <summary>The SES-verified sender address every email is sent from. Required to send.</summary>
    public string FromAddress { get; set; } = string.Empty;

    /// <summary>Optional display name shown next to <see cref="FromAddress"/>.</summary>
    public string? FromDisplayName { get; set; }

    /// <summary>AWS region system name (e.g. "us-east-1"). Blank = the AWS SDK's default
    /// resolution (AWS_REGION env var, shared config profile, instance/task role).</summary>
    public string? AwsRegion { get; set; }

    /// <summary>LOCAL DEVELOPMENT ONLY: explicit AWS access key id. When both this and
    /// <see cref="AwsSecretAccessKey"/> are set they are used instead of the AWS SDK's default
    /// credential chain. Leave blank in production (use an IAM role / env vars / profile).</summary>
    public string? AwsAccessKeyId { get; set; }

    /// <summary>LOCAL DEVELOPMENT ONLY: the secret paired with <see cref="AwsAccessKeyId"/>.
    /// Only ever put this in the gitignored appsettings.development.json.</summary>
    public string? AwsSecretAccessKey { get; set; }

    /// <summary>Optional SES configuration set (delivery/bounce/complaint event tracking).</summary>
    public string? ConfigurationSetName { get; set; }

    /// <summary>
    /// LOCAL / NON-PRODUCTION SAFETY NET. When non-empty, EVERY outgoing email is delivered to
    /// this single address instead of its real recipients (To/Cc/Bcc are all replaced), so a
    /// developer running against real data can never email a real candidate or user. The
    /// original recipients are listed in the subject prefix and a banner at the top of the body.
    /// Leave blank/unset in production so mail goes to the actual recipients.
    /// </summary>
    public string? DebugRedirectEmail { get; set; }
}
