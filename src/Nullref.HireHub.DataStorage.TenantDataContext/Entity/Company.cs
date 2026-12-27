using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>Single row per tenant schema — the tenant's own display/configuration info
/// (as opposed to Tenant in the Admin DB, which is just the cross-tenant registry entry).</summary>
public class Company : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
        public const int Website = 300;
        public const int LogoUrl = 500;
        public const int PrimaryColorHex = 7;
        public const int Headline = 200;
        public const int WallboardKioskTokenHash = 64;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Website)]
    public string? Website { get; set; }

    /// <summary>Freeform mailing/office address, same white-space: pre-wrap / no-length-cap
    /// reasoning as CareerSiteDescription — the Angular form uses a multi-line textarea, not a
    /// short single-line input. Backend gap found and flagged (not fixed) in Chunk 24/25's own
    /// PROGRESS.md entries; this chunk closes it.</summary>
    [MaxLengthUnbounded]
    public string? Address { get; set; }

    /// <summary>When true, JobService.RecordEvent rejects an Opened event on a Job with no
    /// Approved Opening. Default false — additive, zero behaviour change until a tenant opts
    /// in. See TIER0-CHUNK4-SPEC.md §0.</summary>
    [Required]
    public bool RequireOpeningsForJobs { get; set; }

    /// <summary>When true, TicketService.MoveStage rejects a Hired-kind stage transition unless
    /// the caller names an eligible Opening. Default false — additive, zero behaviour change
    /// until a tenant opts in. See TIER0-CHUNK4-SPEC.md §0.</summary>
    [Required]
    public bool RequireOpeningsForHires { get; set; }

    /// <summary>When true, JobService.RecordEvent rejects a Posted event on a Job whose
    /// CompensationMin/Max/Currency/Period aren't all set (TIER0-CHUNK23-SPEC.md §0 Decision 4,
    /// FEATURES.md §8.5). Default false — additive, zero behaviour change until a tenant opts in.
    /// This is the one enforcement mechanism this codebase provides for pay-transparency
    /// mandatoriness — there is no automated jurisdiction determination behind it (Decisions 1-3);
    /// the tenant is the one deciding their own postings need a disclosed range, the same way
    /// RequireOpeningsForJobs/RequireOpeningsForHires already let a tenant opt into their own process
    /// requirements.</summary>
    [Required]
    public bool RequireCompensationRangeForPosting { get; set; }

    /// <summary>When true, GET /api/v1/tickets/ghosted (TIER0-CHUNK13-SPEC.md §0 Decision 5/6)
    /// surfaces tickets that reached a Rejected/Withdrawn-kind stage more than GhostedThresholdDays
    /// ago with no TicketEmail sent since. Default false - additive, zero behaviour change until a
    /// tenant opts in. Does NOT block MoveStage; a worklist, not a write-time gate (Decision 5).</summary>
    [Required]
    public bool GuaranteedOutcomeNotificationEnabled { get; set; }

    /// <summary>When true, the public status portal (TIER0-CHUNK13-SPEC.md §0 Decision 1/7) includes
    /// OutcomeReason.Name for a Rejected/Withdrawn ticket. Default false - a legal-safety judgment
    /// call left to the tenant, never assumed by this codebase.</summary>
    [Required]
    public bool ShowOutcomeReasonToCandidates { get; set; }

    /// <summary>Tenant-wide kill switch for the automation engine (TIER0-CHUNK17-SPEC.md §0
    /// Decision 15b). Default false — opt-in, not opt-out, so no existing/newly-provisioned
    /// tenant gets automation behaviour it never asked for. IAutomationTriggerService.Fire and
    /// AutomationPollingBackgroundService both check this before doing anything else, reusing
    /// the exact Company opt-in-boolean pattern TIER0-CHUNK13-SPEC.md already used twice.</summary>
    [Required]
    public bool AutomationsEnabled { get; set; }

    /// <summary>Tenant-wide opt-in for the nightly stalled-candidate SLA digest (FEATURES.md §5.5,
    /// TIER0-CHUNK18-SPEC.md §0 Decision 15). Default false — additive, zero behaviour change until
    /// a tenant opts in. Deliberately independent of AutomationsEnabled (Decision 15) — this feature
    /// can only ever email internal staff about a status; it can never take an action on a candidate,
    /// so it does not share the higher-risk engine's kill switch.</summary>
    [Required]
    public bool SlaAlertingEnabled { get; set; }

    /// <summary>Tenant-wide kill switch for RetentionPurgeService's scheduled hard-delete of
    /// tombstoned Tickets past their retention window (TIER0-CHUNK21-SPEC.md §0 Decision 14).
    /// Default false — soft-delete/tombstoning (TicketService.Delete) is always on regardless of
    /// this flag; nothing is ever physically removed until a tenant separately opts in here.
    /// Independent of AutomationsEnabled/SlaAlertingEnabled — automated, permanent data
    /// destruction is a categorically higher-risk action than either.</summary>
    [Required]
    public bool RetentionPurgeEnabled { get; set; }

    /// <summary>Tenant-wide opt-in for calling IIdentityVerificationService on a newly-created
    /// public applicant (TIER0-CHUNK22-SPEC.md §0 Decision 16, FEATURES.md §5.10's "optional
    /// third-party ID verification"). Default false. Independent of every other Company boolean —
    /// this is the one mechanism in this chunk actually shaped like a real, consequential external
    /// call once a real vendor is wired in; the blocklist/heuristics need no equivalent switch (see
    /// this chunk's own Decision 7). NoopIdentityVerificationService is the only implementation as
    /// of this chunk — turning this on has no real effect beyond setting
    /// Candidate.IdentityVerificationStatus to NotSupported (Known Gap, flagged in this project's
    /// Website/AGENTS.md design note, §8).</summary>
    [Required]
    public bool IdentityVerificationEnabled { get; set; }

    /// <summary>Tenant-wide switch for the overdue-interview-feedback reminder emails (Chunk 50a). On by default, unlike the
    /// other opt-in switches: the emails go to the company's own interviewers, never to candidates.</summary>
    [Required]
    public bool FeedbackRemindersEnabled { get; set; } = true;

    /// <summary>N in "remind at ScheduledEnd + N hours, and again at ScheduledEnd + 3N hours" (Chunk 50a). 1 to 168, default 24.</summary>
    [Required]
    public int FeedbackReminderAfterHours { get; set; } = 24;

    /// <summary>Chunk 52c: the board hides a ticket in a Hired, Rejected or Withdrawn stage once it has been there longer than this many days
    /// (1 to 365, default 14). Null means never hide. A ticket in an OnHold stage is never hidden. Only the board and its card signals apply it;
    /// lists, search and reports still show every ticket. The default lives in the C# initialiser and the migration back-fill, not in a database
    /// default: a database default would turn an explicit null ("never") into 14 on insert.</summary>
    public int? BoardHideClosedAfterDays { get; set; } = 14;

    /// <summary>Chunk 52d: what the colour bar on a board card means by default (time in stage, source, specialty, recruiter, saved-view rules
    /// or none). A viewer can override it for themselves in the browser. Default StageTime, which is what the board did before this setting.</summary>
    [Required]
    public BoardCardColorModeConstants BoardCardColorMode { get; set; } = BoardCardColorModeConstants.StageTime;

    /// <summary>Chunk 52d: which pills a board card shows and in what order (at most 3, no repeats), a jsonb array. Null means the default
    /// priority (the declaration order of <see cref="BoardCardPillConstants"/>). Mapped with PropertyJson (CONVENTIONS.md A11), nullable.</summary>
    public List<BoardCardPillConstants>? BoardCardPills { get; set; }

    /// <summary>Chunk 53a: when on, a ticket cannot move into an Offer-milestone stage while the job's required credentials are not all ready for the candidate
    /// (the same readiness the board card shows); the move is refused through the workflow's transition-rule check with a message naming what is missing. When off
    /// (the default) the board only warns and lets the recruiter confirm. Default false.</summary>
    [Required]
    public bool BlockSubmitWhenCredentialsMissing { get; set; }

    /// <summary>Chunk 58b: hours a submittal may wait for the client's answer before it is marked "No reply" (the Submittals list, the client Summary, the My Desk "Awaiting client" group and the SubmittalAwaitingFeedback
    /// automation trigger). 1 to 720. Default 48.</summary>
    [Required]
    public int SubmittalFeedbackHours { get; set; } = 48;

    /// <summary>Chunk 58c: days a client "belongs" to the agency that first sent a candidate there. A candidate (the same record, or another record with the same email) already submitted to the same client within this many days
    /// shows an "Already submitted to ..." warning before another submittal, and is refused when <see cref="BlockDuplicateSubmittals"/> is on. A withdrawn submittal does not count. 1 to 365. Default 90.</summary>
    [Required]
    public int SubmittalOwnershipDays { get; set; } = 90;

    /// <summary>Chunk 58c: when on, sending a candidate to a client they were already sent to within <see cref="SubmittalOwnershipDays"/> is refused (a move into a Submitted-to-client stage through the workflow's transition-rule check, 422
    /// <c>transition_rule_failed</c>; recording a submittal by hand the same 422). When off (the default) the dialog and the drawer only warn. Default false.</summary>
    [Required]
    public bool BlockDuplicateSubmittals { get; set; }

    /// <summary>Chunk 63e: when on, the TV wallboard (<c>/wallboard</c>) names the candidate on its "Starts this week" and "Submittals today" lists (and only for a signed-in user who may read candidates). Off by default: a screen on a
    /// wall is seen by visitors, so out of the box it shows counts, recruiter names and job titles only.</summary>
    [Required]
    public bool WallboardShowsNames { get; set; }

    /// <summary>Chunk 70: show the Joint Commission measure IDs (HCSS-6, HCSS-7) on the personnel-file completeness report. Off by default so agencies that are not certified see no jargon.</summary>
    [Required]
    public bool ShowHcssMeasureIds { get; set; }

    /// <summary>Chunk 68c: a ticket or offer whose candidate lives within this many miles (ZIP centre to ZIP centre) of the job's facility shows a "Local" flag that points the recruiter at the agency's own stipend policy. Null = off. 1 to 500. New companies 50; existing ones null until an admin sets it (no backfill).</summary>
    public int? LocalRadiusMiles { get; set; }

    /// <summary>Chunk 63e follow-up: SHA-256 (lowercase hex, 64 chars) of the company's wallboard kiosk token, the credential a TV uses to show <c>/wallboard</c> without a login. Null means no kiosk link exists (never made, or revoked). The plaintext is shown once when
    /// it is made and is never stored; this hash is never returned by any API. Write only through IWallboardKioskService.</summary>
    [MaxLength(MaxLengthValues.WallboardKioskTokenHash)]
    public string? WallboardKioskTokenHash { get; set; }

    /// <summary>When the current kiosk token was made (or last regenerated); null while there is none.</summary>
    public DateTime? WallboardKioskTokenCreatedAt { get; set; }

    /// <summary>Career-site branding (TIER0-CHUNK6-SPEC.md §0 Decision 6) — all four optional,
    /// so a tenant with none of them set still gets a working, unstyled career site.</summary>

    /// <summary>A URL the tenant hosts themselves — no asset-storage subsystem exists anywhere
    /// in this codebase yet; building one is its own chunk, not a career-site side effect.</summary>
    [MaxLength(MaxLengthValues.LogoUrl)]
    public string? LogoUrl { get; set; }

    /// <summary>"#" + 6 hex digits, validated at the model layer
    /// (UpdateCompanyModel.Validate) — applied client-side as a single CSS custom property, not
    /// a full theme/typography system.</summary>
    [MaxLength(MaxLengthValues.PrimaryColorHex)]
    public string? PrimaryColorHex { get; set; }

    [MaxLength(MaxLengthValues.Headline)]
    public string? Headline { get; set; }

    /// <summary>Plain text, same white-space: pre-wrap / no-HTML-sanitizer reasoning as
    /// Job.Description.</summary>
    [MaxLengthUnbounded]
    public string? CareerSiteDescription { get; set; }
}
