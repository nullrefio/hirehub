namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// Represents one Candidate moving through the hiring pipeline for one Job — the kanban "card".
/// One Candidate can have multiple Tickets (one per Job they're being considered for), which is
/// what lets a person's evaluation history follow them across requisitions.
///
/// The board column is <see cref="CurrentStageId"/>, a row in PipelineStage — not an enum. Both
/// CurrentStageId and <see cref="CurrentStageEnteredAt"/> are a denormalised cache of the newest
/// TicketStageTransition row and MUST be written in the same transaction as that row.
/// TicketStageTransition remains the source of truth for history.
/// </summary>
public class Ticket : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Title = 300;
        public const int Source = 100;
        public const int BlockedReason = 280;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Title)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public Guid JobId { get; set; }

    /// <summary>The board column. Cache of the latest TicketStageTransition.ToStageId.</summary>
    [Required]
    [Indexed(name: "TicketCurrentStageId", columnIndex: 0)]
    [Indexed(name: "TicketCurrentStageIdCurrentStageEnteredAt", columnIndex: 0)]
    public Guid CurrentStageId { get; set; }

    /// <summary>When the ticket entered its current stage. Cache of the latest
    /// TicketStageTransition.OccurredAt — lets the board colour cards by age without a join.</summary>
    [Required]
    [Indexed(name: "TicketCurrentStageIdCurrentStageEnteredAt", columnIndex: 1)]
    public DateTime CurrentStageEnteredAt { get; set; } = DateTime.UtcNow;

    /// <summary>The UserAccount (recruiter/manager) this ticket is currently assigned to, if any.</summary>
    public Guid? AssignedToUserId { get; set; }

    /// <summary>Opaque, anonymous public-portal token (TIER0-CHUNK13-SPEC.md §0 Decision 2/4) -
    /// same no-candidate-auth pattern as InterviewSlotOffer.Token/Offer.Token, generated once at
    /// TicketService.Create via OpaqueTokenGenerator, never rotated. Unique index (see
    /// TicketConfiguration). Known gap: not backfilled for tickets that predate this migration -
    /// this project has no production tenants yet (TIER0-CHUNK13-SPEC.md §0 Decision 4).</summary>
    [Required]
    [MaxLength(64)]
    [Indexed(name: "TicketPortalToken", columnIndex: 0, isUnique: true)]
    public string PortalToken { get; set; } = string.Empty;

    /// <summary>
    /// Tenant-defined custom field values, keyed by CustomField.Id, stored as a single jsonb
    /// column (CONVENTIONS.md A2 — jsonb for object payloads, arrays for lists of scalars).
    /// This replaces the old CustomFieldValue EAV table, which cost a join per field.
    /// A null value means "explicitly cleared"; an absent key means "never set".
    /// </summary>
    [Required]
    public Dictionary<Guid, string?> CustomFieldValues { get; set; } = [];

    public virtual Candidate? Candidate { get; set; }

    public virtual Job? Job { get; set; }

    public virtual PipelineStage? CurrentStage { get; set; }

    /// <summary>Set exactly once, only by AnonymousApplicationService.Submit, never touched again
    /// afterward — the same one-time-set-at-creation discipline PortalToken already established
    /// (TIER0-CHUNK22-SPEC.md §0 Decision 15). True when Submit's own duplicate/velocity heuristics
    /// (Decision 4 Tier 2 / Decision 5) crossed a configured threshold for this submission. Never
    /// set by TicketService.Create/Update (the internal, staff-facing path) — see Decision 10.
    /// Purely informational: nothing in this codebase reads it except a recruiter looking at the
    /// board/list (TicketListQueryModel.IntegrityFlagged).</summary>
    [Required]
    public bool IntegrityFlagged { get; set; }

    /// <summary>Human-readable reason, e.g. "5 applications from this IP address in the last 60
    /// minutes." Null when IntegrityFlagged is false.</summary>
    [MaxLength(500)]
    public string? IntegrityFlagReason { get; set; }

    /// <summary>Soft-delete tombstone (TIER0-CHUNK21-SPEC.md §0 Decisions 4/5, FEATURES.md §8.2).
    /// Set only by TicketService.Delete; nothing else in this codebase ever sets it. A tombstoned
    /// ticket is hidden from every ordinary query via this entity's HasQueryFilter — the two
    /// exceptions (RetentionPurgeService and RecordKeepingService.GetComparablePositions) call
    /// .IgnoreQueryFilters() explicitly at their own single call site. Never physically removed
    /// until RetentionPurgeService.PurgeEligibleTickets does so, and only once this ticket's own
    /// retention window has elapsed with no open LegalHold — see that service's own doc comment.</summary>
    [Required]
    [Indexed(name: "TicketIsDeleted", columnIndex: 0)]
    public bool IsDeleted { get; set; }

    public DateTime? DeletedAt { get; set; }

    public Guid? DeletedByUserId { get; set; }

    /// <summary>The integration client (job board or third-party site) that submitted this application through the
    /// IntegrationApi (Chunk 46e, INTEGRATION-API-SPEC.md 5.5); null for every ticket a recruiter or the career site created.
    /// Set once at creation, never changed. This is the ownership key of the application feed: a client reads only tickets
    /// where this is its own id. Restrict: clients are never deleted.</summary>
    public Guid? IntegrationClientId { get; set; }

    public virtual IntegrationClient? IntegrationClient { get; set; }

    /// <summary>Where the application came from ("Career Site" for the public apply; the client's SourceLabel, optionally
    /// followed by " / {sub-source}", for an integration application). Null for a ticket a recruiter created and for tickets
    /// that predate this column. Set once at creation.</summary>
    [MaxLength(MaxLengthValues.Source)]
    public string? Source { get; set; }

    /// <summary>What the client's own application form collected (cover letter, supplemental answers, when the candidate
    /// submitted). Read-only in the staff UI as "Submitted via {client}". Null for every ticket not created through the
    /// IntegrationApi. Nullable jsonb.</summary>
    public TicketExternalSubmission? ExternalSubmission { get; set; }

    /// <summary>Why the card is stuck, set by "Mark as blocked" on the board (Chunk 52c, BOARD-SIGNALS-PLAN.md). Null means not blocked, and a
    /// non-null value IS the blocked flag: there is no separate boolean to drift from it. 3 to 280 characters, enforced by the model. Blocking
    /// never stops a stage move and the flag stays through one; only "Clear blocked" (or a delete) removes it.</summary>
    [MaxLength(MaxLengthValues.BlockedReason)]
    public string? BlockedReason { get; set; }

    /// <summary>When the ticket was marked blocked; null exactly when <see cref="BlockedReason"/> is null.</summary>
    public DateTime? BlockedAt { get; set; }

    /// <summary>The UserAccount that marked it blocked; null exactly when <see cref="BlockedReason"/> is null.</summary>
    public Guid? BlockedByUserId { get; set; }
}

/// <summary>The persisted shape of <see cref="Ticket.ExternalSubmission"/>: a plain POCO declared here (CONVENTIONS.md A11).
/// Camel-case on the wire because the staff API returns it as-is through <c>TicketModel</c>.</summary>
[ModelIgnore]
public class TicketExternalSubmission
{
    public string? CoverLetter { get; set; }

    public List<TicketExternalAnswer> SupplementalAnswers { get; set; } = [];

    /// <summary>When the candidate submitted it on the client's site (the payload's <c>appliedAt</c>, else the time HireHub
    /// received it).</summary>
    public DateTime SubmittedAt { get; set; }
}

/// <summary>One question and answer from the client's own form.</summary>
[ModelIgnore]
public class TicketExternalAnswer
{
    public string Question { get; set; } = string.Empty;

    public string Answer { get; set; } = string.Empty;
}
