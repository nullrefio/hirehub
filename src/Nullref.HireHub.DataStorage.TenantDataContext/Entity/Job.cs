using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>A job requisition/opening. A Ticket represents one Candidate moving through the
/// pipeline for one Job. Lifecycle changes (approved, opened, closed, filled) are recorded as
/// append-only JobEvent rows — time-to-fill is measured from the Approved event.</summary>
public class Job : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Title = 300;
        public const int Location = 200;
        public const int CompensationCurrency = 3;
        public const int ExternalId = 100;
        public const int Specialty = 200;
        public const int Color = 20;
        public const int Facility = 250;
        public const int Summary = 400;
        public const int EmploymentType = 100;
        public const int Shift = 200;
        public const int ExternalUrl = 2000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Title)]
    [IncludeFullTextSearch]
    public string Title { get; set; } = string.Empty;

    [Required]
    [Indexed(name: "JobIsOpen", columnIndex: 0)]
    public bool IsOpen { get; set; } = true;

    /// <summary>Which pipeline this job's candidates move through. Defaults to the tenant's
    /// IsDefault pipeline when not specified at creation.</summary>
    [Required]
    public Guid PipelineId { get; set; }

    /// <summary>Default-deny row-level confidentiality (FEATURES.md §3.6, TIER0-CHUNK2-SPEC.md).
    /// True hides this job (and its tickets) from anyone without ViewConfidentialJobs tenant-wide
    /// or a JobRoleActor grant on this specific job — a caller with no grant gets a 404, not a
    /// 403, so the existence of a confidential req is itself hidden. Does NOT cover hiding an
    /// internal applicant from their current manager; no employee/manager data model exists yet
    /// to build that on (TIER0-CHUNK2-SPEC.md §1, flagged as an open question for a human).</summary>
    [Required]
    public bool IsConfidential { get; set; }

    /// <summary>Current recruiter, a bare Guid (no UserAccount navigation - mirrors
    /// TicketStageTransition.ActorUserId / JobRoleActor.UserId). Denormalised cache of the
    /// newest JobRecruiterHistory row; JobRecruiterHistory is the source of truth. Null means
    /// never set. See TIER0-CHUNK4-SPEC.md §3.5.</summary>
    public Guid? RecruiterUserId { get; set; }

    /// <summary>Plain text, rendered client-side with white-space: pre-wrap — deliberately no
    /// rich text/HTML, since this renders on an anonymous public career-site page and a
    /// sanitization pipeline is real scope of its own (TIER0-CHUNK6-SPEC.md §0 Decision 5).</summary>
    [MaxLengthUnbounded]
    public string? Description { get; set; }

    /// <summary>Free text (e.g. "Austin, TX", "Remote — US") — no normalized Location entity,
    /// same "concrete over generic" reasoning TIER0-CHUNK4-SPEC.md used to defer Job.Department.
    /// See TIER0-CHUNK6-SPEC.md §0 Decision 5.</summary>
    [MaxLength(MaxLengthValues.Location)]
    public string? Location { get; set; }

    /// <summary>Denormalised cache, mirroring IsOpen: whether this Job is currently visible on
    /// the public career site and job-board feed. Set by JobService.RecordEvent on the Posted
    /// event and cleared on Closed/Cancelled/Filled/OnHold, independently of IsOpen — being taken
    /// open for candidates and being published publicly are different editorial decisions. Reopened
    /// restores this only if the job's most recent posting-affecting event was Posted (2026-09-27,
    /// Chunk 38) — Reopened never unconditionally implies Posted, same principle as Opened. A Job is
    /// publicly visible iff IsPosted &amp;&amp; IsOpen &amp;&amp; !IsConfidential, no exceptions
    /// (TIER0-CHUNK6-SPEC.md §0 Decision 4).</summary>
    [Required]
    [Indexed(name: "JobIsPosted", columnIndex: 0)]
    public bool IsPosted { get; set; }

    public DateTime? PostedAt { get; set; }

    /// <summary>Structured, always-optional compensation range advertised on this posting
    /// (TIER0-CHUNK23-SPEC.md, FEATURES.md §8.5's "pay transparency"). All four of
    /// CompensationMin/CompensationMax/CompensationCurrency/CompensationPeriod are set together or
    /// left null together — enforced at the model layer (CreateJobModel/UpdateJobModel.Validate,
    /// TIER0-CHUNK23-SPEC.md §0 Decision 6), never partially persisted. Shown internally with no
    /// permission gate (unlike Offer.CompensationAmount's ViewCompensation gate,
    /// TIER0-CHUNK11B-SPEC.md — see this chunk's own Decision 9) and, once posted, to every anonymous
    /// visitor of the public career site (PublicJobModel/PublicJobDetailModel,
    /// TIER0-CHUNK23-SPEC.md §0 Decision 10). Editable only through JobService.Update, the same plain
    /// edit path Title/Description/Location already use — no purpose-built write method of its own.
    /// No automated jurisdiction-based mandatoriness check exists (TIER0-CHUNK23-SPEC.md §0 Decisions
    /// 1-3) — Company.RequireCompensationRangeForPosting is the one, tenant-operated enforcement
    /// mechanism this chunk provides.</summary>
    public decimal? CompensationMin { get; set; }

    /// <summary>CompensationMin &lt;= CompensationMax when both are set; equal values are a valid,
    /// common posting shape (a fixed, non-negotiable rate).</summary>
    public decimal? CompensationMax { get; set; }

    /// <summary>Free-text 3-character code (e.g. "USD") — validated only by length, the same
    /// permissive bar Offer.CompensationCurrency already sets (no ISO 4217 list exists anywhere in
    /// this solution — Known Gap, TIER0-CHUNK23-SPEC.md §0 Decision 14).</summary>
    [MaxLength(MaxLengthValues.CompensationCurrency)]
    public string? CompensationCurrency { get; set; }

    public CompensationPeriodConstants? CompensationPeriod { get; set; }

    // Copied-over job-board data (2026-09-29). The child job boards (northwindtherapy, harborsidenursing,
    // locumbridge, summit-physicians) stay the source of truth for their own jobs; HireHub keeps just
    // enough of each one to display it. This is a one-way copy, not a two-way sync, so none of
    // these fields has an edit path (UpdateJobModel deliberately omits them) and all are optional:
    // a job created inside HireHub leaves them null.

    /// <summary>The primary key of this job in the foreign system it was copied from (the board's
    /// job Id, or its own reference number). Null on a job created in HireHub. Free text rather
    /// than a Guid because a foreign key is not ours to constrain. Unique per
    /// (<see cref="IntegrationClientId"/>, ExternalId) when set (a filtered NULLS NOT DISTINCT unique
    /// index, see JobConfiguration), so a re-run of the copy or a re-push by the same client finds the
    /// row it made before instead of duplicating it, two clients may use the same id, and a HireHub-native
    /// job (client null) keeps ExternalId unique per tenant as before. Compared CASE-SENSITIVELY (the
    /// column overrides the tenant-wide case-insensitive collation, INTEGRATION-API-SPEC.md 6). Written at
    /// creation only; no update path changes it.</summary>
    [MaxLength(MaxLengthValues.ExternalId)]
    public string? ExternalId { get; set; }

    /// <summary>The clinical specialty as free text, e.g. "Family Medicine", "ICU", "Orthopedics".
    /// A plain string on purpose (the boards' specialty lists do not line up - see
    /// BOARD-INTEGRATION-PLAN.md), so no lookup table and no foreign key.</summary>
    [MaxLength(MaxLengthValues.Specialty)]
    public string? Specialty { get; set; }

    /// <summary>Chunk 52d: the job's colour on the board, a palette KEY ("violet", "cyan", ...), never a free hex. The keys are a fixed list
    /// validated in the service (BoardColorPalette); the light and dark colours behind each key live in the Angular app. Null means none:
    /// in Specialty colour mode the board then derives a colour from <see cref="Specialty"/>.</summary>
    [MaxLength(MaxLengthValues.Color)]
    public string? Color { get; set; }

    /// <summary>The facility or employer the job is at, as text, e.g. "St. Luke's Regional
    /// Medical Center". Since Chunk 57a this is the display copy of <see cref="FacilityId"/>'s name (written together by JobService),
    /// and the only value for a job with no facility record (older jobs, a bare string pushed by a job board that matched none).
    /// Kept for one release for the mobile and Integration API contracts.</summary>
    [MaxLength(MaxLengthValues.Facility)]
    public string? Facility { get; set; }

    /// <summary>The facility record the job is at (Chunk 57a), or null when it has none. Restrict FK; a facility is deactivated, not deleted.</summary>
    public Guid? FacilityId { get; set; }

    public virtual Facility? ClientFacility { get; set; }

    /// <summary>Short plain-text teaser for a job card, distinct from the full Description.</summary>
    [MaxLength(MaxLengthValues.Summary)]
    public string? Summary { get; set; }

    /// <summary>Free text arrangement label as the board shows it, e.g. "Locum Tenens", "Travel
    /// Contract", "Permanent".</summary>
    [MaxLength(MaxLengthValues.EmploymentType)]
    public string? EmploymentType { get; set; }

    public DateTime? StartDate { get; set; }

    /// <summary>Assignment length in weeks. 0 means permanent / open-ended; null means unspecified.</summary>
    public int? DurationWeeks { get; set; }

    /// <summary>Free text, e.g. "Days, 12-hour shifts", "Nights", "7 on / 7 off".</summary>
    [MaxLength(MaxLengthValues.Shift)]
    public string? Shift { get; set; }

    // Integration API ownership (Chunk 46c, INTEGRATION-API-SPEC.md section 5.3, 2026-09-30).

    /// <summary>The integration client that owns this job's content (the board pushed it through the
    /// IntegrationApi). Null means HireHub created the job. A client-owned job's board fields, status and
    /// posting flag are read-only for staff (JobService.Update/RecordEvent refuse them, the job form shows a
    /// "Managed by" badge) because the client's next push would overwrite them; the pipeline, hiring team,
    /// questions, openings and the ticket workflow stay with HireHub. Restrict: clients are never deleted.</summary>
    public Guid? IntegrationClientId { get; set; }

    public virtual IntegrationClient? IntegrationClient { get; set; }

    /// <summary>The client's own "last modified" time from its last accepted push. A later push carrying an
    /// older <c>sourceUpdatedAt</c> is ignored (200, <c>applied: false</c>) so a late retry cannot roll newer
    /// data back. Kept when a push omits it.</summary>
    public DateTime? SourceUpdatedAt { get; set; }

    /// <summary>Where a client-owned job is applied for on the client's own site. Required for a client-owned
    /// job that is posted to the career site (owner decision 2026-09-29): the career site then shows "Apply on
    /// {source}" linking here, the public apply endpoints refuse the job with 409 <c>apply_on_source_site</c>
    /// and the Indeed feed uses this URL. Absolute http(s) URL, never set on a HireHub-native job.</summary>
    [MaxLength(MaxLengthValues.ExternalUrl)]
    public string? ExternalUrl { get; set; }

    public virtual Pipeline? Pipeline { get; set; }
}
