namespace Nullref.HireHub.Infrastructure;

/// <summary>
/// Bound from the "Jwt" configuration section. Shared by both the issuing side
/// (Services.Core Auth feature) and the validating side (RestApi Startup) so they
/// sign/verify with the same key. Mirrors northwindtherapy's JwtSettings (CONVENTIONS.md §5).
/// </summary>
public class JwtSettings
{
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string SigningKey { get; set; } = string.Empty;
    public int ExpirationDays { get; set; } = 30;

    /// <summary>Audience of the candidate-session JWT (a second scheme, "CandidateBearer"). Must
    /// differ from <see cref="Audience"/> so each scheme rejects the other's tokens.</summary>
    public string CandidateAudience { get; set; } = "hirehub-candidate";

    /// <summary>Separate signing key for candidate sessions, so one leaked key never covers both
    /// schemes. Empty is only tolerated in Development (AuthInstaller substitutes a dev default).</summary>
    public string CandidateSigningKey { get; set; } = string.Empty;

    public int CandidateExpirationMinutes { get; set; } = 60;
}
