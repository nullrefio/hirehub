namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// Effective-dated history of Candidate.Source (FEATURES.md §3.5/§2 — the source dimension
/// already exists as free text; only the time-series was missing). ValidTo == null means "the
/// current row." Written by CandidateService.SetSource, which also updates Candidate.Source in
/// the same SaveChanges — same cache-plus-log shape as JobRecruiterHistory. See
/// TIER0-CHUNK4-SPEC.md §0/§5.
/// </summary>
public class CandidateSourceHistory : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "CandidateSourceHistoryCandidateIdValidFrom", columnIndex: 0)]
    public Guid CandidateId { get; set; }

    [MaxLength(Candidate.MaxLengthValues.Source)]
    public string? Source { get; set; }

    [Required]
    [Indexed(name: "CandidateSourceHistoryCandidateIdValidFrom", columnIndex: 1)]
    public DateTime ValidFrom { get; set; }

    public DateTime? ValidTo { get; set; }

    public virtual Candidate? Candidate { get; set; }
}
