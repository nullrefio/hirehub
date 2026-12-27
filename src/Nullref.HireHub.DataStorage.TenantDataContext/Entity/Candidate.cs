using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>A person
/// several Tickets (one per job they're being considered for).</summary>
public class Candidate : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int FirstName = 100;
        public const int LastName = 100;
        public const int Email = 300;
        public const int Phone = 40;
        public const int Source = 100;
        public const int ResumeUrl = 1000;
        public const int ResumeFileName = 300;
        public const int HomeCity = 100;
        public const int HomeState = 2;
        public const int HomePostalCode = 10;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.FirstName)]
    [IncludeFullTextSearch]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.LastName)]
    [IncludeFullTextSearch]
    public string LastName { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Email)]
    [IncludeFullTextSearch]
    public string? Email { get; set; }

    [MaxLength(MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    /// <summary>Where the candidate came from, e.g. "LinkedIn", "Referral", "Job Board".</summary>
    [MaxLength(MaxLengthValues.Source)]
    public string? Source { get; set; }

    [MaxLength(MaxLengthValues.ResumeUrl)]
    public string? ResumeUrl { get; set; }

    /// <summary>Original uploaded filename, for display (TIER0-CHUNK7-SPEC.md §0 Decision
    /// 7) — ResumeUrl alone can't show a human "resume.pdf" once it's an opaque storage
    /// key.</summary>
    [MaxLength(MaxLengthValues.ResumeFileName)]
    public string? ResumeFileName { get; set; }

    /// <summary>Free-text, tenant-defined labels (TIER0-CHUNK8-SPEC.md §0 Decision 9) — a native
    /// Postgres array column (CONVENTIONS.md Amendment A2), not a HasConversion/jsonb column, so
    /// the "converted properties need [Required]" gotcha (TenantDataContext/AGENTS.md) does not
    /// apply here; [Required] is present only because the CLR type (List&lt;string&gt;, defaulted
    /// to []) is non-nullable, same style as Role.Permissions/UserAccount.RoleList. Capped at 20
    /// tags and 50 chars each, enforced by CandidateService.AddTag, not the schema.</summary>
    [Required]
    public List<string> Tags { get; set; } = [];

    /// <summary>Set only by POST /candidates/refer (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9) — the
    /// UserAccount who referred this person. Bare Guid, no FK, same style as
    /// TicketStageTransition.ActorUserId/Job.RecruiterUserId/CandidateNote.AuthorUserId. Null for
    /// every candidate not created via referral.</summary>
    public Guid? ReferredByUserId { get; set; }

    /// <summary>Null == never requested (every existing Candidate, and every new one created while
    /// Company.IdentityVerificationEnabled is false). Set only by AnonymousApplicationService.Submit,
    /// only for a newly-created Candidate, only when the tenant has opted in
    /// (TIER0-CHUNK22-SPEC.md §0 Decisions 16/17). Not re-evaluated on a returning candidate's later
    /// application — identity doesn't change per application.</summary>
    public IdentityVerificationStatusConstants? IdentityVerificationStatus { get; set; }

    /// <summary>Chunk 68a: home city. Personal data: ZIP + city + state only, never a street address. Written only through <c>CandidateHomeLocation.Apply</c>; see DATA-INSIGHTS-CHUNK68-SPEC.md.</summary>
    [MaxLength(MaxLengthValues.HomeCity)]
    public string? HomeCity { get; set; }

    /// <summary>Chunk 68a: home state, two-letter code (50 states + DC), upper-case. Personal data; written only through <c>CandidateHomeLocation.Apply</c>. Not cross-checked against the ZIP.</summary>
    [MaxLength(MaxLengthValues.HomeState)]
    public string? HomeState { get; set; }

    /// <summary>Chunk 68a: home ZIP, normalised "12345" or "12345-6789". Personal data; written only through <c>CandidateHomeLocation.Apply</c>. A well-formed ZIP that is not a ZCTA is kept with null coordinates ("Unknown location").</summary>
    [MaxLength(MaxLengthValues.HomePostalCode)]
    public string? HomePostalCode { get; set; }

    /// <summary>Chunk 68a: ZIP centroid latitude, derived from <see cref="HomePostalCode"/> on every write of the ZIP (also when unchanged) and cleared with it. Null = no ZIP, or not a ZCTA. Written only through <c>CandidateHomeLocation.Apply</c>.</summary>
    [Indexed(name: "CandidateHomePoint", columnIndex: 0)]
    public double? HomeLatitude { get; set; }

    /// <summary>Chunk 68a: ZIP centroid longitude; see <see cref="HomeLatitude"/>.</summary>
    [Indexed(name: "CandidateHomePoint", columnIndex: 1)]
    public double? HomeLongitude { get; set; }

    /// <summary>Every candidacy this person has, one per Job. Declared so a candidate's history
    /// across requisitions is reachable from the candidate side, not only from Ticket.</summary>
    public virtual List<Ticket> Tickets { get; set; } = [];
}
