using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A point-in-time capture of a Job's public-facing content, taken at the moment a posting
/// actually went live (TIER0-CHUNK21-SPEC.md §0 Decision 17, FEATURES.md §8.2 — "the job
/// posting as it appeared [to candidates]"). Written once by JobService.RecordEvent's Posted
/// branch, per Posted JobEvent (including a re-post after edits) — never on a plain content edit
/// with no Posted event. Append-only — never updated, never deleted, same discipline as JobEvent.
///
/// Deliberately not a general content-versioning mechanism for Job — Job.Title/Description/
/// Location remain plain mutable columns with no history of their own outside this snapshot;
/// TIER0-CHUNK4-SPEC.md §0 already deliberately narrowed FEATURES.md §3.5's effective-dating to
/// Candidate.Source/Job.RecruiterUserId only, and this doesn't reopen that decision.
/// </summary>
public class JobPostingSnapshot : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Title = Job.MaxLengthValues.Title;
        public const int Location = Job.MaxLengthValues.Location;
        public const int CompensationCurrency = Job.MaxLengthValues.CompensationCurrency;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "JobPostingSnapshotJobIdCapturedAt", columnIndex: 0)]
    public Guid JobId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Title)]
    public string Title { get; set; } = string.Empty;

    [MaxLengthUnbounded]
    public string? Description { get; set; }

    [MaxLength(MaxLengthValues.Location)]
    public string? Location { get; set; }

    /// <summary>Written by JobService.RecordEvent, exactly once per Posted JobEvent — never
    /// on a plain content edit with no Posted event. "The job posting as it appeared [to
    /// candidates]" is what went live, not every draft edit in between
    /// (TIER0-CHUNK21-SPEC.md §0 Decision 17).</summary>
    [Required]
    [Indexed(name: "JobPostingSnapshotJobIdCapturedAt", columnIndex: 1)]
    public DateTime CapturedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Mirrors Job.CompensationMin/Max/Currency/Period at the exact moment this snapshot
    /// was captured (TIER0-CHUNK23-SPEC.md §0 Decision 12) — "the job posting as it appeared"
    /// (FEATURES.md §8.2) is incomplete evidence of a compliance-relevant fact once a posted salary
    /// range exists.</summary>
    public decimal? CompensationMin { get; set; }

    public decimal? CompensationMax { get; set; }

    [MaxLength(MaxLengthValues.CompensationCurrency)]
    public string? CompensationCurrency { get; set; }

    public CompensationPeriodConstants? CompensationPeriod { get; set; }

    public virtual Job? Job { get; set; }
}
