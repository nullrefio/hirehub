using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One emailed magic-link sign-in token for the candidate hub (CANDIDATE-HUB-PLAN.md §2.2).
/// Only the SHA-256 (lowercase hex) of the opaque token is stored, never the token itself, so a
/// database read cannot be replayed as a sign-in. Identified by (tenant, EmailNormalized) rather
/// than a Candidate id because Candidate.Email is not unique (§2.3); the tenant is implicit in
/// the schema. Single use: ConsumedAt is stamped by CandidateAuthService.Verify in the same
/// SaveChanges that mints the session. Expired and consumed rows are deleted lazily by the next
/// request-link for the same email; the same rows double as the per-email throttle counter.
/// </summary>
public class CandidateLoginToken : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int EmailNormalized = 300;
        public const int TokenHash = 64;
        public const int RequestIp = 64;
        public const int CodeHash = 64;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Trimmed, lowercase email the link was requested for.</summary>
    [Required]
    [MaxLength(MaxLengthValues.EmailNormalized)]
    [Indexed(name: "CandidateLoginTokenEmailNormalized", columnIndex: 0)]
    public string EmailNormalized { get; set; } = string.Empty;

    /// <summary>SHA-256 of the opaque token, lowercase hex (64 chars). Unique (fluent index in
    /// CandidateLoginTokenConfiguration): it is the only way Verify looks a token up, so it must
    /// resolve in one query.</summary>
    [Required]
    [MaxLength(MaxLengthValues.TokenHash)]
    public string TokenHash { get; set; } = string.Empty;

    [Required]
    public DateTime CreatedAt { get; set; }

    [Required]
    public DateTime ExpiresAt { get; set; }

    /// <summary>Set once, when the token is exchanged for a session; a non-null value means the
    /// token can never be used again.</summary>
    public DateTime? ConsumedAt { get; set; }

    /// <summary>Client address of the request-link call, for abuse investigation only.</summary>
    [MaxLength(MaxLengthValues.RequestIp)]
    public string? RequestIp { get; set; }

    /// <summary>Where the link was requested from. A <see cref="CandidateLoginChannelConstants.Mobile"/> row also has a <see cref="CodeHash"/>.</summary>
    [Required]
    public CandidateLoginChannelConstants Channel { get; set; } = CandidateLoginChannelConstants.Web;

    /// <summary>SHA-256 (lowercase hex) of the 6-digit code emailed next to the link (mobile channel only; null on web rows), salted with
    /// the row id so the 10^6 code space cannot be precomputed. The code is valid as long as the row is, single use (shares
    /// <see cref="ConsumedAt"/> with the link), and the row is burned after <see cref="MaxFailedAttempts"/> wrong guesses.</summary>
    [MaxLength(MaxLengthValues.CodeHash)]
    public string? CodeHash { get; set; }

    /// <summary>Wrong code guesses made against this row.</summary>
    [Required]
    public int FailedAttempts { get; set; }

    /// <summary>Wrong code guesses after which the row is burned (ConsumedAt is stamped).</summary>
    public const int MaxFailedAttempts = 5;
}
