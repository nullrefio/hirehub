using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Nullref.HireHub.DataStorage.Domain.Types;

/// <summary>
/// What kind of data an AuditEntry's action touched (TIER0-CHUNK3-SPEC.md §3). A grouping enum
/// (CONVENTIONS.md A3) — no seeded catalog table, no end-user-facing picker, unlike
/// PermissionConstants.
/// </summary>
public enum DataClassConstants
{
    Recruiting = 0,
    CandidateContact = 1,
    DemographicSelfId = 2,
    Authentication = 3,
    Administrative = 4,
}

/// <summary>
/// HireHub's permission catalog. Despite the "*Constants" naming convention this is a real C#
/// enum (CONVENTIONS.md §9) — each member is
/// decorated with [Display]/[Description] and an explicit, never-reused integer value. The
/// Tenant DB's Permission table holds one metadata row per member (seeded at tenant-creation
/// time, see TenantSeedDataService); Role.Permissions is a JSON list of these enum values.
/// </summary>
public enum PermissionConstants
{
    [Display(Name = "View Candidates")]
    [Description("Can view candidate profiles and their pipeline tickets")]
    ViewCandidates = 0,

    [Display(Name = "Edit Candidates")]
    [Description("Can create and edit candidate profiles")]
    EditCandidates = 1,

    [Display(Name = "View Kanban Board")]
    [Description("Can view the hiring pipeline kanban board")]
    ViewKanbanBoard = 2,

    [Display(Name = "Move Ticket Stage")]
    [Description("Can move a candidate's ticket between pipeline stages")]
    MoveTicketStage = 3,

    [Display(Name = "Assign Tickets")]
    [Description("Can assign a pipeline ticket to a user")]
    AssignTickets = 4,

    [Display(Name = "Manage Jobs")]
    [Description("Can create and edit job requisitions")]
    ManageJobs = 5,

    [Display(Name = "Manage Users")]
    [Description("Can invite, edit and deactivate user accounts")]
    ManageUsers = 10,

    [Display(Name = "Manage Roles")]
    [Description("Can edit role names and permission associations")]
    ManageRoles = 11,

    [Display(Name = "Manage Custom Fields")]
    [Description("Can create and edit custom fields on candidates/tickets")]
    ManageCustomFields = 20,

    [Display(Name = "Manage Company Settings")]
    [Description("Can edit the tenant's company profile/settings")]
    ManageCompanySettings = 30,

    [Display(Name = "Manage Pipelines")]
    [Description("Can create and edit hiring pipelines and their stages")]
    ManagePipelines = 31,

    [Display(Name = "View Confidential Jobs")]
    [Description("Can view jobs marked confidential and their tickets, tenant-wide (TIER0-CHUNK2-SPEC.md)")]
    ViewConfidentialJobs = 32,

    [Display(Name = "View Confidential Fields")]
    [Description("Can view custom field values marked confidential, tenant-wide (TIER0-CHUNK2-SPEC.md)")]
    ViewConfidentialFields = 33,

    [Display(Name = "View Demographic Aggregates")]
    [Description("Can view aggregate-only, cell-suppressed self-identification statistics (TIER0-CHUNK3-SPEC.md) - never raw per-candidate demographic data")]
    ViewDemographicAggregates = 34,

    [Display(Name = "View Audit Log")]
    [Description("Can search the tenant's audit log (TIER0-CHUNK3-SPEC.md) - read-only, nothing in this chunk can edit or delete an AuditEntry")]
    ViewAuditLog = 35,

    [Display(Name = "Approve Openings")]
    [Description("Can approve or reject an Opening's authorised headcount (TIER0-CHUNK4-SPEC.md) - kept separate from ManageJobs, which continues to gate every other Job/Opening operation")]
    ApproveOpenings = 36,

    [Display(Name = "Manage Outcome Reasons")]
    [Description("Can create and edit OutcomeReason/EmailTemplate catalogs (TIER0-CHUNK9-SPEC.md) - two halves of one tenant-configuration surface, gated by one permission")]
    ManageOutcomeReasons = 37,

    [Display(Name = "View Scorecards")]
    [Description("Can view any interviewer's scorecard submission tenant-wide, bypassing the own-submission-must-be-submitted-first gate (TIER0-CHUNK11-SPEC.md)")]
    ViewScorecards = 38,

    [Display(Name = "Submit Scorecard")]
    [Description("Can create, update and submit the caller's own scorecard submission on an InterviewKit they are a panel participant on (TIER0-CHUNK11-SPEC.md)")]
    SubmitScorecard = 39,

    [Display(Name = "View Compensation")]
    [Description("Can view Offer.CompensationAmount/CompensationCurrency; stripped to null on OfferModel for a caller without it (TIER0-CHUNK11B-SPEC.md)")]
    ViewCompensation = 40,

    [Display(Name = "Extend Offer")]
    [Description("Gates the entire staff-side offer lifecycle before candidate response (Create/Update/SubmitForApproval/Extend/Rescind) and the OfferLetterTemplate/OfferDeclineReason catalog CRUD (TIER0-CHUNK11B-SPEC.md)")]
    ExtendOffer = 41,

    [Display(Name = "Approve Offer")]
    [Description("Gates Offer.Approve/Reject only, deliberately separate from ExtendOffer (TIER0-CHUNK11B-SPEC.md Decision 5/11 separation of duties)")]
    ApproveOffer = 42,

    [Display(Name = "View Analytics")]
    [Description("Can view the tenant's aggregate hiring analytics dashboard — all eight fixed reports (TIER0-CHUNK12-SPEC.md); read-only, gates the whole surface as one capability rather than one permission per report")]
    ViewAnalytics = 43,

    [Display(Name = "Manage Automations")]
    [Description("Can create, edit and delete AutomationRule/AutomationAction configuration and read AutomationRun history (TIER0-CHUNK17-SPEC.md) — kept separate from ManagePipelines deliberately: FEATURES.md calls automation \"the highest-risk feature in the product\", since a misconfigured rule can email or reject candidates at scale, a materially larger blast radius than a single StageTransition")]
    ManageAutomations = 44,

    [Display(Name = "Manage Record Retention")]
    [Description("Can open/close legal holds and configure retention policy for candidate application records (TIER0-CHUNK21-SPEC.md, FEATURES.md §8.2)")]
    ManageRecordRetention = 45,

    [Display(Name = "Manage Application Integrity")]
    [Description("Can create and edit the admin spam blocklist (email/email-domain/IP entries) that hard-blocks the anonymous public application path (TIER0-CHUNK22-SPEC.md, FEATURES.md §5.10)")]
    ManageApplicationIntegrity = 46,

    [Display(Name = "View Rates")]
    [Description("Can see and edit the optional pay rate, bill rate and margin on an assignment (Chunk 54a); stripped on the server for a caller without it. Seeded on Admin, not on Recruiter")]
    ViewRates = 47,

    [Display(Name = "Manage Clients")]
    [Description("Can create and edit clients, their facilities and contacts, and choose a facility on a job or assignment (Chunk 57a). Reading clients needs only a signed-in staff user. Seeded on Admin and Recruiter")]
    ManageClients = 48,

    [Display(Name = "Manage Do Not Return")]
    [Description("Can mark or clear a clinician as Do Not Return at a facility or client (Chunk 67b); every change is audited. Never shown to candidates. Seeded on Admin only")]
    ManageDoNotReturn = 49,

    [Display(Name = "Manage Source Spend")]
    [Description("Can enter and edit monthly advertising spend per application source (Chunk 69). Seeing the amounts also needs View Rates. Seeded on Admin only")]
    ManageSourceSpend = 50,
}

/// <summary>UI grouping for <see cref="PermissionConstants"/> — see CONVENTIONS.md §9.</summary>
public enum PermissionCategoryConstants
{
    CandidatePipeline = 0,
    Administration = 1,
    CustomFields = 2,
    CompanySettings = 3,
}

/// <summary>
/// Why an audited action happened — the question FEATURES.md §3.8 says an auditor actually asks
/// ("why did someone look"). A grouping enum (CONVENTIONS.md A3), see DataClassConstants.
/// </summary>
public enum PurposeCodeConstants
{
    RoutineRecruiting = 0,
    ComplianceReview = 1,
    AdverseImpactAnalysis = 2,
    DataSubjectRequest = 3,
    SystemAutomation = 4,
    Investigation = 5,
    Support = 6,

    /// <summary>Chunk 51: the action was carried out by a staff member through a one-click link in an email (the audit
    /// entry's actor is the person the link was issued to, who never signed in for that request).</summary>
    EmailLinkAction = 7,
}

/// <summary>
/// The exact set of Ticket fields a structured filter (TIER0-CHUNK5-SPEC.md, FEATURES.md §3.7)
/// may compare against. Deliberately a fixed enum, not reflection over Ticket's properties: an
/// attacker- or typo-supplied property path is a real risk once this is API-reachable (a
/// FilterNodeModel arrives over the wire), and this list doubles as exactly what a future visual
/// filter builder would render as its field picker. Same reasoning as StageKindConstants over
/// string-matching stage names.
///
/// Value enum — shown to users eventually via that builder, so it carries [Display]/
/// [Description] like PermissionConstants/JobRoleConstants, per CONVENTIONS.md A3.
/// </summary>
public enum FilterFieldConstants
{
    [Display(Name = "Assigned To")]
    [Description("Ticket.AssignedToUserId — the recruiter/manager the ticket is currently assigned to. Nullable: supports IsNull/IsNotNull.")]
    AssignedToUserId = 0,

    [Display(Name = "Current Stage")]
    [Description("Ticket.CurrentStageId — a specific PipelineStage row")]
    CurrentStageId = 1,

    [Display(Name = "Current Stage Kind")]
    [Description("Ticket.CurrentStage.Kind (StageKindConstants) — survives a tenant renaming or reordering stages, unlike CurrentStageId")]
    CurrentStageKind = 2,

    [Display(Name = "Job")]
    [Description("Ticket.JobId")]
    JobId = 3,

    [Display(Name = "Candidate")]
    [Description("Ticket.CandidateId")]
    CandidateId = 4,

    [Display(Name = "Created")]
    [Description("Ticket.CreatedTimestamp")]
    CreatedTimestamp = 5,

    [Display(Name = "Modified")]
    [Description("Ticket.ModifiedTimestamp")]
    ModifiedTimestamp = 6,

    [Display(Name = "Entered Current Stage")]
    [Description("Ticket.CurrentStageEnteredAt — cache of the newest TicketStageTransition.OccurredAt")]
    CurrentStageEnteredAt = 7,

    [Display(Name = "Licensed In")]
    [Description("Chunk 53c: the candidate holds a Verified, unexpired licence for a US state (a compact/NLC licence counts for every compact member state). Value: one two-letter state code, or a comma-separated list with In (any of them). Equals and In keep tickets whose candidate is licensed there; NotEquals keeps the others. Expired licences never count.")]
    LicensedIn = 8,

    [Display(Name = "Client")]
    [Description("Chunk 57b: the client (health system, hospital, clinic or MSP) of the ticket's job, through the job's facility. Compared by client id with Equals, NotEquals and In; IsNull keeps tickets whose job has no facility yet.")]
    ClientId = 9,

    [Display(Name = "Facility")]
    [Description("Chunk 57b: the facility of the ticket's job (Job.FacilityId). Compared by facility id with Equals, NotEquals and In; IsNull keeps tickets whose job has no facility yet.")]
    FacilityId = 10,

    [Display(Name = "Lives Within (miles)")]
    [Description("Chunk 68c: straight-line miles between the ticket's candidate's home ZIP centre and the ticket's job facility's ZIP centre. Value: whole miles (\"50\"), or miles from a ZIP (\"50@97201\"). LessThanOrEqual keeps candidates living that close; GreaterThan keeps those farther away. A candidate or facility with no recognised ZIP matches neither.")]
    WithinMilesOf = 11,
}

/// <summary>
/// Per-question drop-off telemetry event kinds for the anonymous public application flow
/// (TIER0-CHUNK7-SPEC.md §0 Decision 9, §3). A grouping enum (CONVENTIONS.md A3) — an
/// append-only log's own internal shape discriminator, not a seeded/user-facing catalog like
/// PermissionConstants. There is deliberately no Abandoned member: "abandoned" means "has a
/// Started event with no matching Submitted event," computed later from what IS recorded here,
/// not something a client explicitly reports (a client that has abandoned, by definition, isn't
/// calling anything).
/// </summary>
public enum ApplicationFunnelEventTypeConstants
{
    Started = 0,
    QuestionViewed = 1,
    QuestionAnswered = 2,
    Submitted = 3,
}

/// <summary>
/// What happened to an audited subject (TIER0-CHUNK3-SPEC.md §3). View is a single-resource read
/// (GET /candidates/{id}); ListView is a collection read (GET /candidates) — kept distinct
/// because "who looked at this one candidate" and "who ran a search that included this
/// candidate" are different questions to an auditor.
/// </summary>
public enum AuditActionConstants
{
    Create = 0,
    Update = 1,
    Delete = 2,
    View = 3,
    ListView = 4,
    Export = 5,
}

/// <summary>
/// Outcome of an audited action (TIER0-CHUNK3-SPEC.md §3). Denied/Error are reserved for future
/// use — every audited action in this chunk only ever reaches IAuditService.Log after the
/// existing [HasPermission] filters have already let the request through, so this chunk only
/// ever produces Success.
/// </summary>
public enum AuditResultConstants
{
    Success = 0,
    Denied = 1,
    Error = 2,
}

/// <summary>
/// Which entity type an AuditEntry.SubjectId points at (TIER0-CHUNK3-SPEC.md §3). Extend this
/// whenever a new entity gains an audited action — this chunk only ever writes Candidate and
/// CandidateDemographic; the other members exist so a later extension of audit coverage doesn't
/// need a breaking rename.
/// </summary>
public enum AuditSubjectTypeConstants
{
    Candidate = 0,
    CandidateDemographic = 1,
    Ticket = 2,
    Job = 3,
    UserAccount = 4,
    LegalHold = 5,        // new — TIER0-CHUNK21-SPEC.md
    RetentionPolicy = 6,  // new — TIER0-CHUNK21-SPEC.md
    ApplicationIntegrityBlock = 7,  // new — TIER0-CHUNK22-SPEC.md
    ExternalReference = 8,  // new — Chunk 46d: a client's link to a candidate (SubjectId is the ExternalReference id)
    CandidateCredential = 9,  // new — M13: a credential in a candidate's wallet (SubjectId is the CandidateCredential id); staff view and verify/reject are audited
    Assignment = 10,  // new — Chunk 54a: a placement after Hired (SubjectId is the Assignment id); create, update, extend, end early and cancel are audited
    Client = 11,  // new — Chunk 57a: a staffing client account (SubjectId is the Client id); create, update and deactivate are audited
    Facility = 12,  // new — Chunk 57a: a client's facility (SubjectId is the Facility id)
    ClientContact = 13,  // new — Chunk 57a: a business contact at a client (SubjectId is the ClientContact id)
    Submittal = 14,  // new — Chunk 58a: a candidate sent to a client (SubjectId is the Submittal id); create and status changes are audited
    Report = 15,  // new — Chunk 59c: an analytics report downloaded as CSV (SubjectId is a fixed id per report, see AnalyticsReportTables.AuditId); the Export action
    Hotlist = 16,  // new — Chunk 59b: a hotlist (SubjectId is the Hotlist id); create, update, add / remove / reorder items, delete and CSV export are audited
    RecruiterTarget = 17,  // new — Chunk 62b: a weekly target row (SubjectId is the RecruiterTarget id); create, update and delete are audited
    ScheduledDigest = 18,  // new — Chunk 63d: a weekly digest schedule (SubjectId is the ScheduledDigest id); create, update, delete and every send (scheduled or "send now") are audited
    WallboardKioskToken = 19,  // new — Chunk 63e follow-up: the company's TV wallboard kiosk link (SubjectId is the Company id); create (Create), regenerate (Update) and revoke (Delete) are audited, a use of the link never is
    AssignmentCancellationReason = 20,  // new — Chunk 67a: a tenant's reason for calling a placement off (SubjectId is the AssignmentCancellationReason id); create and update (including retiring) are audited
    AssignmentEvaluation = 21,  // new — Chunk 67b: a facility evaluation of a placement (SubjectId is the AssignmentEvaluation id); create and update are audited, and so is every Do Not Return set and clear (one more Update entry)
}

/// <summary>
/// Discriminates the kind of event in a Candidate's assembled timeline (CandidateService.GetTimeline,
/// TIER0-CHUNK8-SPEC.md §0 Decision 8) — an internal marker so the frontend can pick an icon per
/// event, never seeded or shown to a user as its own catalog. The human-readable text lives in
/// each event's own Description, built server-side. Grouping enum: no [Display]/[Description],
/// per CONVENTIONS.md A3. Explicit, never-reused integer values, same as every other enum here.
/// </summary>
public enum CandidateTimelineEventTypeConstants
{
    /// <summary>Candidate.CreatedTimestamp — one per candidate, always first chronologically.</summary>
    Created = 0,

    /// <summary>A CandidateSourceHistory row's ValidFrom — the candidate's Source dimension
    /// changed (or was set for the first time).</summary>
    SourceChanged = 1,

    /// <summary>A Ticket's initial TicketStageTransition (FromStageId == null) — the candidate
    /// applied to / entered the pipeline for a specific Job.</summary>
    Applied = 2,

    /// <summary>Any later, non-WasSkipped TicketStageTransition on a Ticket — the candidate moved
    /// stages on a specific Job.</summary>
    StageChanged = 3,

    /// <summary>A Ticket that is blocked right now (Chunk 52c): its BlockedAt, with the reason in the description. Only the current block
    /// is shown; clearing it removes the event (the unblock itself is in the audit log, which the timeline deliberately does not read).</summary>
    TicketBlocked = 4,

    /// <summary>An assignment cancelled before it started or ended early (Chunk 67a), at <c>Assignment.CancelledAt</c>. The description names who and the reason, never a rate.</summary>
    AssignmentFellOff = 5,
}

/// <summary>The data type of a tenant-defined CustomField, and how CustomFieldValue.Value is
/// parsed/formatted for it.</summary>
public enum CustomFieldTypeConstants
{
    [Display(Name = "Text")]
    [Description("Single-line free text")]
    Text = 0,

    [Display(Name = "Multiline")]
    [Description("Multi-line free text")]
    Multiline = 1,

    [Display(Name = "Date")]
    [Description("Date only, no time component")]
    Date = 2,

    [Display(Name = "Date/Time")]
    [Description("Date with a time component")]
    DateTime = 3,

    [Display(Name = "Numeric")]
    [Description("Numeric value")]
    Numeric = 4,
}

/// <summary>
/// Row-level state of a candidate's self-identification response (TIER0-CHUNK3-SPEC.md §5). A
/// stand-in for the full per-question response-state model FEATURES.md §8.4 describes
/// (answered/declined/not presented/not yet presented per question) — this chunk tracks one
/// state per candidate, not per question; see the spec's deferred-scope decision.
/// </summary>
public enum DemographicResponseStateConstants
{
    NotPresented = 0,
    Presented = 1,
    Answered = 2,
    Declined = 3,
}

/// <summary>
/// Discriminates a FilterNodeModel (TIER0-CHUNK5-SPEC.md §4) — one flat class rather than a
/// polymorphic hierarchy, so this is the switch FilterNodeModel.Validate and TicketFilterEvaluator
/// both key off. Grouping enum: not user-facing, just an internal shape tag, per
/// CONVENTIONS.md A3.
/// </summary>
public enum FilterNodeTypeConstants
{
    And = 0,
    Or = 1,
    Not = 2,
    Compare = 3,
    StageHistory = 4,
}

/// <summary>
/// The comparison a FilterNodeModel.Compare node applies between a FilterFieldConstants field and its
/// Value (TIER0-CHUNK5-SPEC.md §3). Value enum — surfaced to the eventual visual builder the same
/// way FilterFieldConstants is, per CONVENTIONS.md A3.
///
/// In takes a comma-separated Value, parsed per the field's CLR type. IsNull/IsNotNull ignore
/// Value entirely and are only valid against a nullable field (currently just
/// FilterFieldConstants.AssignedToUserId) — FilterNodeModel.Validate rejects them on anything else.
/// </summary>
public enum FilterOperatorConstants
{
    [Display(Name = "Equals")]
    [Description("Field equals Value")]
    Equals = 0,

    [Display(Name = "Not Equals")]
    [Description("Field does not equal Value")]
    NotEquals = 1,

    [Display(Name = "Greater Than")]
    [Description("Field is greater than Value")]
    GreaterThan = 2,

    [Display(Name = "Less Than")]
    [Description("Field is less than Value")]
    LessThan = 3,

    [Display(Name = "Greater Than Or Equal")]
    [Description("Field is greater than or equal to Value")]
    GreaterThanOrEqual = 4,

    [Display(Name = "Less Than Or Equal")]
    [Description("Field is less than or equal to Value")]
    LessThanOrEqual = 5,

    [Display(Name = "In")]
    [Description("Field is one of a comma-separated list of values")]
    In = 6,

    [Display(Name = "Is Empty")]
    [Description("Field is null. Only valid against a nullable field.")]
    IsNull = 7,

    [Display(Name = "Is Not Empty")]
    [Description("Field is not null. Only valid against a nullable field.")]
    IsNotNull = 8,
}

/// <summary>
/// A point in a Job's lifecycle, recorded as an append-only JobEvent row. Time-to-fill is
/// measured from <see cref="Approved"/> — NOT from Posted and not from row creation — so that
/// timestamp has to be captured when it happens; it cannot be reconstructed afterwards.
/// Value enum: [Display]/[Description] on every member, per CONVENTIONS.md A3.
/// </summary>
public enum JobEventTypeConstants
{
    [Display(Name = "Created")]
    [Description("The job requisition record was created")]
    Created = 0,

    [Display(Name = "Approved")]
    [Description("The requisition was approved to open — the start of time-to-fill")]
    Approved = 1,

    [Display(Name = "Opened")]
    [Description("The job was opened for candidates")]
    Opened = 2,

    [Display(Name = "Posted")]
    [Description("The job was published to a career site or job board")]
    Posted = 3,

    [Display(Name = "On Hold")]
    [Description("Hiring for this job was paused")]
    OnHold = 4,

    [Display(Name = "Reopened")]
    [Description("The job was reopened after being closed or put on hold")]
    Reopened = 5,

    [Display(Name = "Closed")]
    [Description("The job was closed without being filled")]
    Closed = 6,

    [Display(Name = "Cancelled")]
    [Description("The requisition was cancelled")]
    Cancelled = 7,

    [Display(Name = "Filled")]
    [Description("The job was filled — a candidate was hired")]
    Filled = 8,
}

/// <summary>
/// A per-job role — membership is populated per requisition (JobRoleActor), not tenant-wide like
/// <see cref="PermissionConstants"/>/Role. This is JIRA's project-role idea: "Hiring Manager" is
/// one role name whose membership differs on every job, which is what lets "hiring managers see
/// only their own reqs" be expressed at all (FEATURES.md §3.6, TIER0-CHUNK2-SPEC.md).
///
/// Value enum — shown to users directly (the "assign this person a role on this job" picker),
/// so it carries [Display]/[Description] like PermissionConstants, unlike a grouping enum such
/// as StageKindConstants. TIER0-CHUNK2-SPEC.md §5 maps each member to the PermissionConstants it
/// implies on that one job — a hardcoded, tenant-invariant map, not tenant-editable like
/// Role.Permissions.
/// </summary>
public enum JobRoleConstants
{
    [Display(Name = "Hiring Manager")]
    [Description("Owns the hiring decision for this requisition")]
    HiringManager = 0,

    [Display(Name = "Recruiter")]
    [Description("Runs the requisition day to day; auto-granted to whoever creates the job")]
    Recruiter = 1,

    [Display(Name = "Coordinator")]
    [Description("Schedules and administers the requisition without owning candidate decisions")]
    Coordinator = 2,

    [Display(Name = "Interviewer")]
    [Description("Conducts interviews for this requisition")]
    Interviewer = 3,

    [Display(Name = "Approver")]
    [Description("Approves interview requests and offers")]
    Approver = 4,

    [Display(Name = "Observer")]
    [Description("Observes the hiring process without making decisions")]
    Observer = 5,
}

/// <summary>
/// Grouping enum (CONVENTIONS.md A3) — a state discriminator, not an end-user catalog picker.
/// Exactly two states (TIER0-CHUNK10-SPEC.md §0 Decision 2): a panel only exists once a time is
/// actually confirmed, so there is no "Proposed" state — that period lives entirely in
/// InterviewSlotOffer instead — and no "Completed" state, since "did the interview happen" is a
/// scorecard-chain question (FEATURES.md §5.1, Chunk 11), not one this chunk tracks.
/// </summary>
public enum InterviewPanelStatusConstants
{
    Scheduled = 0,
    Cancelled = 1,
}

/// <summary>
/// Grouping enum (CONVENTIONS.md A3). "Expired" is never stored — computed from ExpiresAt at
/// read/select time (TIER0-CHUNK10-SPEC.md §0 Decision 8): no background job exists anywhere in
/// this codebase to flip a status on a timer, so GetByToken/SelectSlot both compute expiry
/// themselves rather than this enum growing a fourth persisted value for it.
/// </summary>
public enum InterviewSlotOfferStatusConstants
{
    Open = 0,
    Fulfilled = 1,
    Cancelled = 2,
}

/// <summary>
/// Offer.Status — a value enum (CONVENTIONS.md A3), unlike Chunk 10's
/// InterviewPanelStatusConstants (a bare grouping enum): an offer's status is exactly what both a
/// staff approvals queue AND the candidate-facing accept/decline page show directly as a
/// human-facing badge, the same reasoning OpeningApprovalStatusConstants already used for itself
/// (TIER0-CHUNK11B-SPEC.md §0 Decision 3).
///
/// Graph: Draft -> PendingApproval -> Approved -> Extended -> {Accepted | Declined};
/// Extended -> Rescinded; PendingApproval -> Rejected (terminal — no edit-and-resubmit loop; a
/// staff member who wants to try again creates a new Offer row instead).
/// </summary>
public enum OfferStatusConstants
{
    [Display(Name = "Draft")]
    [Description("Being prepared — not yet submitted for approval")]
    Draft = 0,

    [Display(Name = "Pending Approval")]
    [Description("Submitted, awaiting an approver's decision")]
    PendingApproval = 1,

    [Display(Name = "Approved")]
    [Description("Approved — ready to extend to the candidate")]
    Approved = 2,

    [Display(Name = "Extended")]
    [Description("Sent to the candidate, awaiting their response")]
    Extended = 3,

    [Display(Name = "Accepted")]
    [Description("The candidate accepted")]
    Accepted = 4,

    [Display(Name = "Declined")]
    [Description("The candidate declined")]
    Declined = 5,

    [Display(Name = "Rescinded")]
    [Description("Withdrawn by the company before the candidate responded")]
    Rescinded = 6,

    [Display(Name = "Rejected")]
    [Description("Approval was denied")]
    Rejected = 7,
}

/// <summary>
/// The approval state of an Opening — a single authorised headcount slot on a Job
/// (FEATURES.md §3.4, TIER0-CHUNK4-SPEC.md). Value enum: [Display]/[Description] on every
/// member, per CONVENTIONS.md A3, because this is a status shown directly to a human (an
/// approvals queue, a job's opening list) rather than an internal categorisation.
/// </summary>
public enum OpeningApprovalStatusConstants
{
    [Display(Name = "Pending")]
    [Description("Awaiting approval — not yet authorised to open for candidates")]
    Pending = 0,

    [Display(Name = "Approved")]
    [Description("Authorised — can be opened for candidates and eventually filled")]
    Approved = 1,

    [Display(Name = "Rejected")]
    [Description("Approval was denied — this headcount slot will not be opened")]
    Rejected = 2,
}

/// <summary>
/// Value enum (CONVENTIONS.md A3) — shown directly to a human on every rating control, same
/// reasoning OpeningApprovalStatusConstants already used. Greenhouse's own four-point scale
/// (FEATURES.md §5.1/§4 — "build Greenhouse's model, it's the best in the category"),
/// TIER0-CHUNK11-SPEC.md §3. Also used for ScorecardSubmission.OverallRecommendation — one
/// consistent vocabulary across the whole form (Decision 7).
/// </summary>
public enum ScorecardRatingConstants
{
    [Display(Name = "Strong No")]
    [Description("Definitely would not hire based on this attribute")]
    StrongNo = 0,

    [Display(Name = "No")]
    [Description("Would not hire based on this attribute")]
    No = 1,

    [Display(Name = "Yes")]
    [Description("Would hire based on this attribute")]
    Yes = 2,

    [Display(Name = "Strong Yes")]
    [Description("Would strongly advocate to hire based on this attribute")]
    StrongYes = 3,
}

/// <summary>
/// Grouping enum (CONVENTIONS.md A3) — a two-state discriminator, same shape
/// InterviewPanelStatusConstants (TIER0-CHUNK10-SPEC.md) already established. No
/// [Display]/[Description]: this is an internal state switch, not text a user reads directly
/// (TIER0-CHUNK11-SPEC.md §3).
/// </summary>
public enum ScorecardSubmissionStatusConstants
{
    Draft = 0,
    Submitted = 1,
}

/// <summary>
/// The machine-readable lifecycle category of a PipelineStage. This is the single most
/// load-bearing column in the pipeline model: reports, board grouping, "open pipeline" counts,
/// SLA rules and automations all key off Kind, NEVER off PipelineStage.Name — a tenant may
/// rename "Screening" to "Coffee chat" and every one of those must keep working.
/// Modelled on JIRA's status category (To Do / In Progress / Done), widened for hiring.
/// Grouping enum: no [Display]/[Description], per CONVENTIONS.md A3.
/// </summary>
public enum StageKindConstants
{
    /// <summary>Candidate is live in the pipeline and still under consideration.</summary>
    Active = 0,

    /// <summary>Terminal, successful. Reaching a Hired-kind stage is what "a hire" means.</summary>
    Hired = 1,

    /// <summary>Terminal, rejected by the company.</summary>
    Rejected = 2,

    /// <summary>Terminal, candidate withdrew. Kept distinct from Rejected because the
    /// difference matters for funnel analysis — a withdrawal is not a company decision.</summary>
    Withdrawn = 3,

    /// <summary>Paused, not terminal. Excluded from active-pipeline counts and from
    /// time-in-stage SLA breaches, but the ticket is not closed.</summary>
    OnHold = 4,
}

/// <summary>
/// The canonical hiring milestone a tenant-defined PipelineStage maps onto. Tenants rename and
/// reorder their stages freely; this enum is what lets funnel normalisation, cross-tenant
/// benchmarking and "post-onsite to offer" style reporting keep working regardless.
/// Without it, analytics ends up string-matching stage names.
/// Grouping enum: no [Display]/[Description], per CONVENTIONS.md A3.
/// </summary>
public enum StageMilestoneConstants
{
    /// <summary>Sourced by a recruiter; has not applied.</summary>
    Sourced = 0,

    /// <summary>Application received, not yet looked at.</summary>
    Applied = 1,

    /// <summary>A human is reviewing the application/resume.</summary>
    ApplicationReview = 2,

    /// <summary>Recruiter or phone screen.</summary>
    Screen = 3,

    /// <summary>Take-home, test or other assessment.</summary>
    Assessment = 4,

    /// <summary>A single interview that is not the final loop.</summary>
    Interview = 5,

    /// <summary>The final interview loop / onsite.</summary>
    Onsite = 6,

    /// <summary>An offer is being prepared, approved or has been extended.</summary>
    Offer = 7,

    /// <summary>Offer accepted.</summary>
    Hired = 8,

    /// <summary>Out of the pipeline — rejected, withdrawn or closed.</summary>
    Archived = 9,

    /// <summary>Chunk 58a: the candidate has been sent to the client for this job ("Submitted to client"). New integer, never reused; it is NOT the largest in the funnel.
    /// Its place is between Screen/Assessment and Interview: compare milestones with <c>StageMilestoneOrder</c> (Services.Core), never with the integer.</summary>
    ClientSubmitted = 10,
}

/// <summary>
/// How a FilterNodeModel.StageHistory node matches against TicketStageTransition
/// (TIER0-CHUNK5-SPEC.md §3, FEATURES.md §3.7's "stage CHANGED TO x AFTER y" / "stage WAS x").
/// Both compile to the same correlated Any() subquery; Was is ChangedTo with no timestamp bound,
/// kept as its own named value — rather than an implicit "no bounds set" — because "was ever in
/// this stage" is the common case and deserves a self-documenting name in a saved view's stored
/// JSON. Value enum, per CONVENTIONS.md A3: this name is what the eventual visual builder shows.
/// </summary>
public enum StageHistoryModeConstants
{
    [Display(Name = "Changed To")]
    [Description("A transition into this stage (or stage kind) exists, optionally bounded by OccurredAfter/OccurredBefore")]
    ChangedTo = 0,

    [Display(Name = "Was")]
    [Description("A transition into this stage (or stage kind) exists at any time — ChangedTo with no timestamp bound")]
    Was = 1,
}

/// <summary>
/// Who can see a SavedView besides its owner (TIER0-CHUNK5-SPEC.md §0 Decision 6). Deliberately
/// just Private/Tenant — there is no tenant-wide "team" concept in this codebase yet
/// (JobRoleActor is per-Job, not a group), so a Team scope would have nothing real to share to.
/// Add one later if a team concept ever ships. Grouping enum, per CONVENTIONS.md A3.
/// </summary>
public enum SavedViewShareScopeConstants
{
    /// <summary>Visible only to SavedView.OwnerUserId.</summary>
    Private = 0,

    /// <summary>Visible to every user in the tenant. Still editable/deletable only by the owner.</summary>
    Tenant = 1,
}

/// <summary>
/// Which list a SavedView's FilterAst applies to. One value today (TIER0-CHUNK5-SPEC.md §0
/// Decision 1) — Ticket is the only filterable subject this chunk, since none of FEATURES.md
/// §3.7's other named consumers (Candidate/Job lists, automation, SLA rules, alerts, reports)
/// have a real caller yet. Add a value only once a second subject actually needs one. Grouping
/// enum, per CONVENTIONS.md A3.
/// </summary>
public enum SavedViewSubjectConstants
{
    TicketBoard = 0,
}

/// <summary>
/// Which of the ten in-scope predicate kinds a TransitionRule evaluates (TIER0-CHUNK16-SPEC.md
/// §3/§5). Grouping enum (CONVENTIONS.md A3) — categorises a config row, not a seeded/user-facing
/// catalog. OfferWithinBand/ApprovalGranted are deliberately absent — see the spec's §1
/// "Explicitly out of scope." Explicit, never-reused integer values.
/// </summary>
public enum RuleKindConstants
{
    ActorHasJobRole = 0,
    HasPassedStage = 1,
    FieldRequired = 2,
    CustomFieldMatches = 3,
    MinScorecards = 4,
    NotSameActorAs = 5,
    AllInterviewsComplete = 6,
    OpeningApproved = 7,
    DaysInStageAtLeast = 8,
    HasAttachment = 9,
}

/// <summary>
/// Which point a TransitionRule is enforced at (TIER0-CHUNK16-SPEC.md §3/§0 Decision 5).
/// Condition-phase rules hide/disable a transition option before submission and are the only
/// ones GetAvailableTransitions evaluates; Validator-phase rules reject the submission with an
/// error, and MoveStage evaluates both phases regardless of which one is set. Grouping enum
/// (CONVENTIONS.md A3).
/// </summary>
public enum RulePhaseConstants
{
    Condition = 0,
    Validator = 1,
}

/// <summary>
/// Which of the three in-scope post-transition actions a TransitionEffect runs
/// (TIER0-CHUNK16-SPEC.md §3/§6). Grouping enum (CONVENTIONS.md A3) — categorises a config row,
/// not a seeded/user-facing catalog.
/// </summary>
public enum EffectKindConstants
{
    SendEmail = 0,
    SetCustomField = 1,
    AddNote = 2,

    /// <summary>Chunk 54a: creates the ticket's Assignment record (facility, shift, start and end dates copied from the job) when the ticket enters a
    /// Hired-kind stage. Needs no configuration; idempotent per ticket; skipped (logged, nothing invented) when the job has no start date or duration.</summary>
    CreateAssignment = 3,

    /// <summary>Chunk 58a: records a Submittal (the candidate sent to a client contact) when the ticket enters a ClientSubmitted-milestone stage. The move dialog supplies the contact, note and
    /// presented rates; without them the facility's primary contact is used. Needs no configuration; best-effort like the other effects.</summary>
    CreateSubmittal = 4,
}

/// <summary>
/// Which prior actor a NotSameActorAs rule compares the mover against (TIER0-CHUNK16-SPEC.md
/// §4). Only one member this cut — FEATURES.md's own example is scorecard-submitter-vs-approver,
/// the exact separation-of-duties check Offer.Approve already does ad hoc
/// (TIER0-CHUNK11B-SPEC.md Decision 5), now expressible as a configurable rule. Add members here,
/// not a second enum, when a real second comparison source shows up. Grouping enum
/// (CONVENTIONS.md A3).
/// </summary>
public enum NotSameActorAsSourceConstants
{
    ScorecardSubmitter = 0,
}

/// <summary>
/// Which of the five in-scope events fires an AutomationRule (TIER0-CHUNK17-SPEC.md §3/§0
/// Decision 4). Grouping enum (CONVENTIONS.md A3) — categorises a config row, not a
/// seeded/user-facing catalog. Explicit, never-reused integer values.
/// </summary>
public enum AutomationTriggerKindConstants
{
    TicketEnteredStage = 0,
    TicketCreated = 1,
    CandidateCreated = 2,
    TagApplied = 3,
    DaysInStageAtLeast = 4,

    /// <summary>Chunk 54c: an Active assignment has at most <c>TriggerDays</c> days left (its end date is today or later), fired by the same polling job as <see cref="DaysInStageAtLeast"/> for the
    /// ticket the clinician was hired on, once per rule and assignment (an extension does not fire it again). The usual use: a "what's next?" email to the clinician at 21 days.</summary>
    AssignmentEndingInDays = 5,

    /// <summary>Chunk 58b: a submittal has had no answer from the client for longer than <c>Company.SubmittalFeedbackHours</c> (status Sent or Client reviewing). Fired by the same polling job for the ticket the candidate was sent on, once per
    /// rule and submittal (a resubmission is a new submittal and can fire again). <c>TriggerDays</c> is not used: the company setting is the threshold. The usual use: an e-mail to the client contact, or a Slack post.</summary>
    SubmittalAwaitingFeedback = 6,
}

/// <summary>
/// Which of the six in-scope actions an AutomationAction runs (TIER0-CHUNK17-SPEC.md §3/§6/§0
/// Decision 12). Grouping enum (CONVENTIONS.md A3) — categorises a config row, not a
/// seeded/user-facing catalog. NotifyReferrer's executor case is a documented stub this chunk —
/// see the spec's §6 and §1 "Explicitly out of scope." Explicit, never-reused integer values.
/// </summary>
public enum AutomationActionKindConstants
{
    SendEmail = 0,
    SetCustomField = 1,
    AddNote = 2,
    AddTag = 3,
    MoveStage = 4,
    NotifyReferrer = 5,

    /// <summary>Chunk 50b: posts a short message about the ticket the rule fired for to a Slack / Teams channel
    /// (<c>Config.ChatChannelId</c>, optional <c>Config.Value</c> as the message text). The channel's own candidate-name switch
    /// still applies, and the channel does not have to subscribe to any event for a rule to post to it.</summary>
    PostToChat = 6,

    /// <summary>Chunk 51: emails the job's Hiring Managers a "candidate ready for review" message with a one-click
    /// "Advance to {next stage}" link. Reads no config field: the ticket's current stage is the one the rule fired for.</summary>
    EmailHiringManagerForReview = 7,
}

/// <summary>
/// Cohort/Activity/Snapshot — FEATURES.md §5.2's own report-type framework, made a first-class,
/// queryable concept (TIER0-CHUNK20-SPEC.md) rather than spec prose. A grouping enum
/// (CONVENTIONS.md A3): no [Display]/[Description], carries no seeded meaning of its own, exists
/// only to label an AnalyticsService report and to group the Website's Analytics dashboard by
/// type, matching FEATURES.md's own “labelled in the UI, never joined across” instruction.
/// </summary>
public enum ReportTypeConstants
{
    /// <summary>Group by date applied/entered; follow that same set through its lifetime. The
    /// only shape that can validly compute conversion (FEATURES.md §5.2). Applies to: funnel,
    /// source-effectiveness, application-drop-off.</summary>
    Cohort = 0,

    /// <summary>Group by when the event happened — a count or a duration attached to an event's
    /// own occurrence date, never following a set forward in time. Applies to: hires-over-time,
    /// time-to-fill-hire, time-to-first-posted (TIER0-CHUNK20-SPEC.md §0 Decision 4 — a completed
    /// instance's duration, grouped by its completion date, is still “grouped by when the event
    /// happened,” not a fourth category).</summary>
    Activity = 1,

    /// <summary>Pipeline state as of right now; never date-filterable, since a past-dated filter
    /// would misrepresent the current board. Applies to: time-in-stage, pipeline-counts.</summary>
    Snapshot = 2,
}

/// <summary>What a LegalHold protects (TIER0-CHUNK21-SPEC.md §0 Decision 6). Grouping enum
/// (CONVENTIONS.md A3) — no [Display]/[Description]. A Job-scoped hold covers every Ticket
/// under that job (RecordKeepingService.IsHeld) — the realistic shape of holding a whole
/// requisition, not one ticket at a time. Candidate is deliberately not a member: nothing in
/// this codebase can hard-delete a Candidate, so a Candidate-scoped hold would protect nothing.
/// </summary>
public enum LegalHoldScopeConstants
{
    Ticket = 0,
    Job = 1,
}

/// <summary>Which category of record a RetentionPolicy governs (TIER0-CHUNK21-SPEC.md §0
/// Decision 11). Grouping enum, one member this chunk — forward-compatible the same way
/// AuditSubjectTypeConstants pre-added unused members in Chunk 3, but not speculatively
/// pre-populated: no second record class is concretely planned yet.
/// </summary>
public enum RecordClassConstants
{
    /// <summary>A Ticket and everything TicketService.Delete's tombstone-then-purge lifecycle
    /// governs (29 CFR 1602.14 — 1 year from creation or the personnel action, whichever is
    /// later). See RetentionPurgeService.</summary>
    TicketApplicationRecord = 0,
}

/// <summary>What a SpamBlocklistEntry matches against (TIER0-CHUNK22-SPEC.md §0 Decision 8).
/// Value enum (CONVENTIONS.md A3) — shown in the (design-only, Angular untouched this chunk)
/// admin blocklist screen as a type dropdown.</summary>
public enum SpamBlocklistEntryTypeConstants
{
    [Display(Name = "Email address")]
    [Description("An exact, case-insensitive email address match.")]
    Email = 0,

    [Display(Name = "Email domain")]
    [Description("Everything after the @ in a submitted email address, case-insensitive.")]
    EmailDomain = 1,

    [Display(Name = "IP address")]
    [Description("An exact match against the submitting request's remote IP address.")]
    IpAddress = 2,
}

/// <summary>The outcome of a (currently always no-op, TIER0-CHUNK22-SPEC.md §0 Decision 16)
/// third-party identity verification check. Value enum.</summary>
public enum IdentityVerificationStatusConstants
{
    [Display(Name = "Not supported")]
    [Description("No real identity-verification vendor is wired in yet — NoopIdentityVerificationService's only possible result.")]
    NotSupported = 0,

    [Display(Name = "Pending")]
    [Description("A real vendor check has been requested and not yet resolved. Unused until a real IIdentityVerificationService implementation exists.")]
    Pending = 1,

    [Display(Name = "Verified")]
    [Description("A real vendor confirmed this candidate's identity. Unused until a real IIdentityVerificationService implementation exists.")]
    Verified = 2,

    [Display(Name = "Failed")]
    [Description("A real vendor could not confirm this candidate's identity. Unused until a real IIdentityVerificationService implementation exists.")]
    Failed = 3,
}

/// <summary>The pay-frequency basis of a Job's advertised CompensationRange
/// (TIER0-CHUNK23-SPEC.md §0 Decision 7, FEATURES.md §8.5). Value enum (CONVENTIONS.md A3) — a UI
/// dropdown on the job-edit form. Annual and Hourly matched what every currently-enacted
/// pay-transparency statute checked (NY Wage Transparency Law, CA SB 1162, CO Equal Pay for Equal
/// Work Act, WA Equal Pay and Opportunities Act) requires disclosed. Weekly and Daily were added
/// (2026-09-29) because the child job boards quote pay that way (travel nursing and travel therapy
/// per week, locum tenens per day) and HireHub copies those jobs across. Integer values are never
/// reused.</summary>
public enum CompensationPeriodConstants
{
    [Display(Name = "Annual salary")]
    [Description("An annual salary range, e.g. $120,000 - $150,000 per year.")]
    Annual = 0,

    [Display(Name = "Hourly wage")]
    [Description("An hourly wage range, e.g. $28.00 - $34.00 per hour.")]
    Hourly = 1,

    [Display(Name = "Weekly rate")]
    [Description("A weekly rate range, e.g. $2,100 - $2,600 per week (typical for travel nursing and travel therapy).")]
    Weekly = 2,

    [Display(Name = "Daily rate")]
    [Description("A daily rate range, e.g. $1,800 - $2,200 per day (typical for locum tenens).")]
    Daily = 3,
}

/// <summary>The status a client states for a job it owns through the IntegrationApi (Chunk 46c,
/// INTEGRATION-API-SPEC.md 5.8 and 6.2). It is applied to HireHub's lifecycle through JobService.RecordEvent
/// (Open = Opened/Reopened, OnHold, Closed, Filled, Cancelled) and read back from the job's latest status event.
/// Wire format is the member NAME. Integer values are never reused.</summary>
public enum IntegrationJobStatusConstants
{
    [Display(Name = "Open")]
    [Description("The job is open for candidates.")]
    Open = 0,

    [Display(Name = "On hold")]
    [Description("Hiring for the job is paused; it is not published.")]
    OnHold = 1,

    [Display(Name = "Closed")]
    [Description("The job was closed without being filled.")]
    Closed = 2,

    [Display(Name = "Filled")]
    [Description("The job was filled.")]
    Filled = 3,

    [Display(Name = "Cancelled")]
    [Description("The job was cancelled.")]
    Cancelled = 4,
}

/// <summary>What an <c>ExternalReference</c> row maps (Chunk 46d, INTEGRATION-API-SPEC.md 5.4): the kind of HireHub entity
/// a client's own id points at. Jobs are not here: a job has exactly one owner, so its id lives on the Job. Stored as the
/// integer; integer values are never reused.</summary>
public enum ExternalEntityTypeConstants
{
    [Display(Name = "Candidate")]
    [Description("A person; the client's candidate id maps to a HireHub Candidate.")]
    Candidate = 0,

    [Display(Name = "Application")]
    [Description("One candidate applying to one job; the client's application id maps to a HireHub Ticket (Chunk 46e).")]
    Application = 1,

    [Display(Name = "User")]
    [Description("A staff member of the client's company; the client's user id maps to a HireHub UserAccount (M20).")]
    User = 2,
}

/// <summary>What happened to one item of a batch write (<c>POST /users:batch</c> and the other <c>:batch</c>, <c>:deactivate</c>, <c>:reactivate</c>, <c>:invite</c>, <c>:unlink</c>, <c>:resumes</c> and <c>:withdraw</c> routes of the Integration API, M20). Wire format is the member NAME. Integer values are never reused.</summary>
public enum IntegrationBatchItemStatusConstants
{
    [Display(Name = "Created")]
    [Description("A new HireHub user was created (or an existing person was linked) for the external id.")]
    Created = 0,

    [Display(Name = "Updated")]
    [Description("The external id already existed and the write was applied.")]
    Updated = 1,

    [Display(Name = "Ignored")]
    [Description("Nothing was written: the write was older than the stored sourceUpdatedAt (users, jobs, candidates), the application already existed under this id (applications:batch), or there was nothing to change (a user already inactive or active, or one that needs no invite; an application already hired, rejected or withdrawn). The stored record is returned.")]
    Ignored = 2,

    [Display(Name = "Failed")]
    [Description("Nothing was written for this item; see its error. The other items are not affected.")]
    Failed = 3,
}

/// <summary>The status of an application (a Ticket) as an integration client sees it (Chunk 46e, INTEGRATION-API-SPEC.md 5.8
/// and 6.5): a stable summary a board can act on, derived from the current stage's <see cref="StageKindConstants"/> and
/// <see cref="StageMilestoneConstants"/> and never from the stage's internal name. Wire format is the member NAME.
/// Integer values are never reused.</summary>
public enum IntegrationApplicationStatusConstants
{
    [Display(Name = "In review")]
    [Description("Active, before any interview: sourced, applied, application review, screen or assessment.")]
    InReview = 0,

    [Display(Name = "Interviewing")]
    [Description("Active at an interview or onsite milestone.")]
    Interviewing = 1,

    [Display(Name = "Offered")]
    [Description("Active at the offer milestone.")]
    Offered = 2,

    [Display(Name = "Hired")]
    [Description("The candidate was hired.")]
    Hired = 3,

    [Display(Name = "Not selected")]
    [Description("The candidate was rejected.")]
    NotSelected = 4,

    [Display(Name = "Withdrawn")]
    [Description("The application was withdrawn.")]
    Withdrawn = 5,

    [Display(Name = "On hold")]
    [Description("The application is paused.")]
    OnHold = 6,
}

/// <summary>What a staff email-action link (Chunk 51) does when used. Explicit, never-reused values; stored as a number.</summary>
public enum StaffActionPurposeConstants
{
    /// <summary>Approve or reject one offer that is waiting for approval.</summary>
    OfferDecision = 0,

    /// <summary>Move one ticket from the stage it was in when the link was issued to the next stage.</summary>
    TicketAdvance = 1,

    /// <summary>Let the person choose their first (or a new) password: the invitation sent to a user an integration created, and the "forgot my
    /// password" link (M20). <c>SubjectId</c> and <c>UserId</c> are both the user's own id.</summary>
    SetPassword = 2,
}

/// <summary>The choices a staff email-action page offers (Chunk 51). Approve and Reject belong to an OfferDecision link,
/// Advance to a TicketAdvance link.</summary>
public enum StaffActionDecisionConstants
{
    Approve = 0,
    Reject = 1,
    Advance = 2,
}

/// <summary>What a staff email-action link is worth right now (Chunk 51). Anything other than Valid carries no details of
/// the candidate, job or offer: the page shows only a friendly message.</summary>
public enum StaffActionStateConstants
{
    /// <summary>The link can be used.</summary>
    Valid = 0,

    /// <summary>Not a token of this tenant (unknown, malformed or another tenant's): deliberately says nothing more.</summary>
    Invalid = 1,

    /// <summary>The 72 hours are over.</summary>
    Expired = 2,

    /// <summary>The link was already used.</summary>
    Used = 3,

    /// <summary>The link is genuine and unused, but what it was for no longer holds: the offer was decided, the candidate
    /// moved, the person lost the permission or was deactivated, or a separation-of-duties rule now applies.</summary>
    NoLongerValid = 4,
}

/// <summary>Which chat product a <c>ChatChannel</c> webhook belongs to (Chunk 50b). Explicit, never-reused values; stored as a number.</summary>
public enum ChatProviderConstants
{
    /// <summary>A Slack incoming webhook (host <c>hooks.slack.com</c>).</summary>
    Slack = 0,

    /// <summary>A Microsoft Teams Workflows webhook (hosts <c>*.webhook.office.com</c> or <c>*.logic.azure.com</c>).</summary>
    Teams = 1,
}

/// <summary>The events a chat channel can subscribe to (Chunk 50b). Explicit, never-reused values; stored in a jsonb array as numbers.</summary>
public enum ChatEventKindConstants
{
    /// <summary>A candidate applied on the career site, or staff created a ticket.</summary>
    NewApplication = 0,

    /// <summary>An interviewer's feedback reminder went out (Chunk 50a).</summary>
    FeedbackOverdue = 1,

    /// <summary>An offer was submitted for approval.</summary>
    OfferAwaitingApproval = 2,

    /// <summary>A candidate accepted an offer.</summary>
    OfferAccepted = 3,

    /// <summary>A candidate declined an offer.</summary>
    OfferDeclined = 4,

    /// <summary>A ticket entered a Hired-kind stage.</summary>
    CandidateHired = 5,
}

/// <summary>
/// How long a card has been in its stage compared with the stage's TargetDays (Chunk 52a). Value enum
/// (CONVENTIONS.md A3): the board shows it to a human as a colour AND a label, and colour is never the only cue. Computed at read time
/// by BoardStageTime, never stored. Explicit, never-reused values. Rules: NoTarget when the stage has no TargetDays or is not an
/// Active-kind stage; Within when days &lt; target; AtTarget when target &lt;= days &lt;= 1.5 x target; Over when days &gt; 1.5 x target.
/// </summary>
public enum BoardStageTimeStateConstants
{
    [Display(Name = "No target")]
    [Description("The stage has no target days, or the ticket is not in an active stage")]
    NoTarget = 0,

    [Display(Name = "Within target")]
    [Description("The ticket has been in this stage for less than the target days")]
    Within = 1,

    [Display(Name = "At target")]
    [Description("The ticket has reached the target days, and is not yet 50% past it")]
    AtTarget = 2,

    [Display(Name = "Over target")]
    [Description("The ticket has been in this stage for more than 1.5 times the target days")]
    Over = 3,
}

/// <summary>
/// Where a clock stands against its due time (Chunk 60a, the SLA clock). Value enum (CONVENTIONS.md A3): a ticket's stage clock (CurrentStageEnteredAt + TargetDays) and a waiting submittal's reply clock
/// (SubmittedAt + Company.SubmittalFeedbackHours). Computed at read time by SlaClock, never stored. Explicit, never-reused values. OnTrack when more than 24 hours remain; DueSoon when due within the next
/// 24 hours (the due moment itself included); Late once the due moment has passed. The screens always show it as text and an icon, never colour alone.
/// </summary>
public enum BoardDueStateConstants
{
    [Display(Name = "On track")]
    [Description("More than 24 hours remain")]
    OnTrack = 0,

    [Display(Name = "Due soon")]
    [Description("Due within the next 24 hours")]
    DueSoon = 1,

    [Display(Name = "Late")]
    [Description("The due time has passed")]
    Late = 2,
}

/// <summary>
/// What the colour bar on a board card means (Chunk 52d). Value enum (CONVENTIONS.md A3), explicit and never reused. A company sets the
/// default (Company.BoardCardColorMode); each viewer can override it for themselves in the browser. The card always also says the same
/// thing in text (legend, tooltip, accessible label): colour is never the only cue.
/// </summary>
public enum BoardCardColorModeConstants
{
    [Display(Name = "Time in stage")]
    [Description("The bar shows how long the card has been in its stage compared with the stage's target days")]
    StageTime = 0,

    [Display(Name = "Source")]
    [Description("The bar shows where the application came from: an integration client, a referral, or direct")]
    Source = 1,

    [Display(Name = "Specialty")]
    [Description("The bar shows the job's colour, or a colour derived from its specialty")]
    Specialty = 2,

    [Display(Name = "Recruiter")]
    [Description("The bar shows the card's assignee, in the same colour as the assignee's avatar")]
    Recruiter = 3,

    [Display(Name = "Saved-view rules")]
    [Description("The bar shows the colour of the first company colour rule whose saved view matches the card")]
    Rules = 4,

    [Display(Name = "None")]
    [Description("The cards have no colour bar")]
    None = 5,
}

/// <summary>
/// One pill a board card can show (Chunk 52d): one member per pill in the 52b priority list, whose declaration order (and value) IS that
/// default priority. Company.BoardCardPills picks up to three of them, in the company's own order; null means the default priority.
/// Value enum (CONVENTIONS.md A3), explicit and never reused.
/// </summary>
public enum BoardCardPillConstants
{
    [Display(Name = "Blocked")]
    [Description("Why the card is blocked")]
    Blocked = 0,

    [Display(Name = "Feedback overdue")]
    [Description("Interviewers have not submitted their scorecards in time")]
    FeedbackOverdue = 1,

    [Display(Name = "Slot pick expiring")]
    [Description("The candidate's interview slot choice expires within 24 hours")]
    SlotExpiring = 2,

    [Display(Name = "Automation failed")]
    [Description("The latest automation run on the card had an action that failed")]
    AutomationFailed = 3,

    [Display(Name = "Next interview")]
    [Description("When the next interview is")]
    Interview = 4,

    [Display(Name = "Offer status")]
    [Description("The status of the latest offer (never the amount)")]
    Offer = 5,

    [Display(Name = "Candidate's move")]
    [Description("The candidate has slots to pick or an offer to answer")]
    CandidateMove = 6,

    [Display(Name = "Feedback progress")]
    [Description("How many interviewer scorecards are in")]
    Feedback = 7,

    [Display(Name = "Scorecard tally")]
    [Description("How many yes and no recommendations the scorecards hold (only for people who may see them)")]
    Scorecards = 8,

    [Display(Name = "In several jobs")]
    [Description("The candidate is also active on other jobs")]
    OtherJobs = 9,

    [Display(Name = "Start date")]
    [Description("The start date, when it is within 30 days")]
    StartDate = 10,

    [Display(Name = "Shift")]
    [Description("The job's shift")]
    Shift = 11,

    [Display(Name = "Fields missing")]
    [Description("Required custom fields that are empty on the card")]
    FieldsMissing = 12,

    [Display(Name = "Tags")]
    [Description("The candidate's first tag, and how many more there are")]
    Tags = 13,

    [Display(Name = "Credentials ready")]
    [Description("How many of the job's required credentials are verified and valid for the job's dates (Chunk 53a); its place in the default priority is after the offer status")]
    Readiness = 14,

    [Display(Name = "Due time")]
    [Description("When the ticket is due to leave its stage (Chunk 60a): shown from 24 hours before, e.g. \"Due in 6h\", \"Due today\", \"Late 2d\"; its place in the default priority is after the slot pick")]
    Due = 15,
}

/// <summary>Which side of the mobile app a <c>MobileSession</c> belongs to (MOBILE-APP-PLAN.md section 3.4). Explicit, never-reused values; stored as a number.</summary>
public enum MobileSessionKindConstants
{
    /// <summary>A recruiter (staff user) signed in with a password.</summary>
    Staff = 0,

    /// <summary>A candidate signed in with an emailed link or code (added by the candidate sign-in chunk).</summary>
    Candidate = 1,
}

/// <summary>The phone platform a mobile session or push registration comes from. Explicit, never-reused values; stored as a number.</summary>
public enum MobilePlatformConstants
{
    Ios = 0,
    Android = 1,
}

/// <summary>Where a candidate sign-in token was requested from (<c>CandidateLoginToken.Channel</c>, MOBILE-APP-PLAN.md section 3.3). Explicit, never-reused values; stored as a number.</summary>
public enum CandidateLoginChannelConstants
{
    /// <summary>The careers site: the email carries the link only.</summary>
    Web = 0,

    /// <summary>The mobile app: the email carries the link and a 6-digit code.</summary>
    Mobile = 1,
}

/// <summary>What a mobile <c>Notification</c> is about (MOBILE-APP-PLAN.md sections 5.4 and 6.5). Explicit, never-reused values; stored as a number. Values below 20 are the
/// recruiter side's, 20 and up the candidate side's, so a party's side can be told from the type alone.</summary>
public enum NotificationTypeConstants
{
    /// <summary>Recruiter: a ticket was created on a job the recruiter owns.</summary>
    NewApplicant = 0,

    /// <summary>Recruiter: a candidate posted a message in a conversation the recruiter is in.</summary>
    CandidateMessage = 1,

    /// <summary>Recruiter: an offer needs the recruiter's approval.</summary>
    ApprovalNeeded = 2,

    /// <summary>Recruiter: interview feedback (a scorecard) is overdue.</summary>
    ScorecardDue = 3,

    /// <summary>Recruiter: candidates are stalled past their stage's SLA (the daily digest).</summary>
    StageStalled = 4,

    /// <summary>Recruiter: an interview the recruiter is on starts soon (raised by a later chunk).</summary>
    InterviewSoon = 5,

    /// <summary>Recruiter: a candidate picked an interview slot, or accepted or declined an offer.</summary>
    CandidateActionDone = 6,

    /// <summary>Recruiter: the daily digest of candidate credentials that reached an expiry reminder (phase 2).</summary>
    CredentialsExpiring = 7,

    /// <summary>Candidate: the application moved to a stage with a different candidate-facing name.</summary>
    StatusChanged = 20,

    /// <summary>Candidate: an interview slot offer was created.</summary>
    InterviewInvite = 21,

    /// <summary>Candidate: an interview is coming up, 24 h and 1 h before (raised by a later chunk).</summary>
    InterviewReminder = 22,

    /// <summary>Candidate: an offer was extended.</summary>
    OfferReceived = 23,

    /// <summary>Candidate: a recruiter wrote to the candidate.</summary>
    NewMessage = 24,

    /// <summary>Candidate: a credential was verified or rejected (phase 2).</summary>
    DocumentReviewed = 25,

    /// <summary>Candidate: a credential is about to expire (phase 2).</summary>
    DocumentExpiring = 26,

    /// <summary>Candidate: the digest of new matching jobs (phase 2).</summary>
    JobMatches = 27,

    /// <summary>Candidate: "Is this still right?" - the availability was last confirmed 30 or more days ago (phase 2b).</summary>
    AvailabilityCheck = 28,

    /// <summary>Candidate: somebody applied through a referral link of theirs, or the referred person was hired (phase 3).</summary>
    ReferralUpdate = 29,
}

/// <summary>Where a <c>Notification</c> is in the push outbox (MOBILE-APP-PLAN.md section 7.3). Explicit, never-reused values; stored as a number.</summary>
public enum NotificationPushStatusConstants
{
    /// <summary>Waiting for the push dispatcher.</summary>
    Pending = 0,

    /// <summary>Handed to the push provider.</summary>
    Sent = 1,

    /// <summary>Not pushed on purpose: push is switched off for the type, or the party has no device. The row stays in the inbox.</summary>
    Skipped = 2,

    /// <summary>The provider refused it and the retries are used up.</summary>
    Failed = 3,
}

/// <summary>What a <c>CandidateNote</c> row records (MOBILE-APP-PLAN.md section 7.1): the existing free-text note, or one logged contact with the candidate.
/// Explicit, never-reused values; stored as a number. Rows that predate the column are <see cref="Note"/> (the column default).</summary>
public enum CandidateNoteKindConstants
{
    /// <summary>A free-text note about the candidate (the only kind before the mobile app).</summary>
    Note = 0,

    /// <summary>A phone call with the candidate.</summary>
    Call = 1,

    /// <summary>A text message (SMS) exchange with the candidate.</summary>
    Text = 2,

    /// <summary>An email exchange with the candidate that was logged by hand (emails sent from HireHub are TicketEmail rows).</summary>
    Email = 3,

    /// <summary>A voice note dictated by the recruiter (reserved for a later release).</summary>
    VoiceNote = 4,
}

/// <summary>How a logged contact went (<c>CandidateNote.Outcome</c>, MOBILE-APP-PLAN.md section 5.2 "Call/text logging"). Explicit, never-reused values; stored as a number.</summary>
public enum CandidateContactOutcomeConstants
{
    /// <summary>The candidate was reached and spoke or replied.</summary>
    Connected = 0,

    /// <summary>A voicemail was left.</summary>
    Voicemail = 1,

    /// <summary>The call was not answered and no voicemail was left.</summary>
    NoAnswer = 2,

    /// <summary>A text was sent (no reply yet).</summary>
    Texted = 3,
}

/// <summary>Where a candidate's request to have their data deleted stands (<c>CandidateDataDeletionRequest.Status</c>, MOBILE-APP-PLAN.md section 8, Apple 5.1.1(v)). Explicit, never-reused values; stored as a number.</summary>
public enum CandidateDataDeletionStatusConstants
{
    /// <summary>Requested by the candidate; waiting for staff.</summary>
    Pending = 0,

    /// <summary>Staff carried the deletion out.</summary>
    Completed = 1,

    /// <summary>Staff refused it (for example a legal hold or retention duty applies).</summary>
    Declined = 2,
}

/// <summary>Where a candidate's credential stands with the agency (<c>CandidateCredential.Status</c>, MOBILE-APP-PLAN.md section 6.3). "Expiring" and "Expired" are NOT stored: they are derived
/// from <c>ExpiresOn</c> next to this status. Explicit, never-reused values; stored as a number.</summary>
public enum CandidateCredentialStatusConstants
{
    /// <summary>Uploaded, waiting for staff to look at it.</summary>
    Submitted = 0,

    /// <summary>A staff member checked the document and accepted it.</summary>
    Verified = 1,

    /// <summary>A staff member refused it; <c>RejectionReason</c> says why and the candidate is asked to upload it again.</summary>
    Rejected = 2,
}

/// <summary>Who put a credential in the wallet (<c>CandidateCredential.UploadedVia</c>). Explicit, never-reused values; stored as a number.</summary>
public enum CredentialUploadSourceConstants
{
    /// <summary>The candidate, in the mobile app.</summary>
    Mobile = 0,

    /// <summary>The candidate, on the website (reserved).</summary>
    Web = 1,

    /// <summary>A staff member on the candidate's behalf (reserved).</summary>
    Staff = 2,
}

/// <summary>How the wallet groups credential types (<c>CredentialType.Category</c>). A display grouping only, nothing branches on it. Explicit, never-reused values; stored as a number.</summary>
public enum CredentialCategoryConstants
{
    License = 0,
    Certification = 1,
    Health = 2,
    Identity = 3,
    Other = 4,
}

/// <summary>Chunk 70: what a credential type proves for reports that must find it whatever the tenant calls it (<c>CredentialType.Role</c>; null for most types). Several types may share a role: any one satisfies the component. Explicit, never-reused values; stored as a number.</summary>
public enum CredentialTypeRoleConstants
{
    [Display(Name = "Skills checklist / competency")]
    [Description("A skills checklist or competency assessment, the evidence of current competency in a personnel file")]
    Competency = 0,

    [Display(Name = "Background check")]
    [Description("The result of the pre-employment background check")]
    BackgroundCheck = 1,
}

/// <summary>The shift a candidate prefers (<c>CandidateAvailability.Shift</c>, MOBILE-APP-PLAN.md section 6.4). Explicit, never-reused values; stored as a number.</summary>
public enum CandidateShiftPreferenceConstants
{
    Day = 0,
    Night = 1,
    Rotating = 2,
}

/// <summary>Where a candidate is willing to work (<c>CandidateAvailability.TravelPreference</c>, MOBILE-APP-PLAN.md section 6.4): near home, on a travel assignment, or either. Explicit,
/// never-reused values; stored as a number.</summary>
public enum CandidateTravelPreferenceConstants
{
    Local = 0,
    Travel = 1,
    Both = 2,
}

/// <summary>Where a candidate referral is (<c>Referral.Status</c>, MOBILE-APP-PLAN.md sections 7.1 and 11 phase 3): the link was created, somebody opened it, somebody applied through it, the application ended in a
/// hire, or the link went unused until it expired. Explicit, never-reused values; stored as a number.</summary>
public enum ReferralStatusConstants
{
    Created = 0,
    Opened = 1,
    Applied = 2,
    Hired = 3,
    Expired = 4,
}

/// <summary>
/// Where an assignment stands (Chunk 54a, <c>Assignment.Status</c>). Scheduled, Active and Completed are never stored: they are derived from the dates on read
/// (today before the start date, from the start date to the end date inclusive, after the end date), so nothing needs a nightly job. Only EndedEarly and
/// Cancelled are stored, because no date says so. Explicit, never-reused values; stored as a number (null means "let the dates decide"); serialized as the name.
/// </summary>
public enum AssignmentStatusConstants
{
    [Display(Name = "Scheduled")]
    [Description("Not started yet: today is before the start date")]
    Scheduled = 0,

    [Display(Name = "Active")]
    [Description("Under way: today is from the start date to the end date, both included")]
    Active = 1,

    [Display(Name = "Completed")]
    [Description("Ran to its end date: today is after the end date")]
    Completed = 2,

    [Display(Name = "Ended early")]
    [Description("Stopped before its end date (stored); the end date is the last day worked")]
    EndedEarly = 3,

    [Display(Name = "Cancelled")]
    [Description("Never started: called off before the start date (stored)")]
    Cancelled = 4,
}

/// <summary>What an assignment's pay and bill rates are quoted per (<c>Assignment.RatePeriod</c>, Chunk 54a). Explicit, never-reused values; stored as a number.</summary>
public enum AssignmentRatePeriodConstants
{
    [Display(Name = "Hourly")]
    [Description("Rates are per hour")]
    Hourly = 0,

    [Display(Name = "Weekly")]
    [Description("Rates are per week")]
    Weekly = 1,
}

/// <summary>Who called an assignment off (<c>Assignment.CancelledBy</c>, Chunk 67a): set together with the reason when it is cancelled before it starts or ended early. Null on rows from before the chunk, reported as "Unknown", never guessed. Explicit, never-reused values; stored as a number.</summary>
public enum AssignmentCancelledByConstants
{
    [Display(Name = "The clinician pulled out")]
    [Description("The clinician called it off")]
    Clinician = 0,

    [Display(Name = "The facility or client called it off")]
    [Description("The facility or client called it off")]
    Facility = 1,

    [Display(Name = "The agency ended it")]
    [Description("The agency ended it")]
    Agency = 2,
}

/// <summary>Who gave a facility evaluation of a placement (<c>AssignmentEvaluation.Source</c>, Chunk 67b). One evaluation per assignment and source. Explicit, never-reused values; stored as a number.</summary>
public enum AssignmentEvaluationSourceConstants
{
    [Display(Name = "Staff")]
    [Description("A staff member recorded the evaluation")]
    Staff = 0,

    [Display(Name = "Client contact")]
    [Description("A contact at the facility or client answered the evaluation request (Chunk 67b-2)")]
    ClientContact = 1,
}

/// <summary>How far a Do Not Return reaches (<c>AssignmentEvaluation.DoNotReturnScope</c>, Chunk 67b): the assignment's facility only, or every facility of its client. Explicit, never-reused values; stored as a number.</summary>
public enum DoNotReturnScopeConstants
{
    [Display(Name = "This facility")]
    [Description("Do not return to the facility of the assignment")]
    Facility = 0,

    [Display(Name = "Every facility of the client")]
    [Description("Do not return to any facility of the assignment's client")]
    Client = 1,
}

/// <summary>How thin or fat an assignment's spread is, from its margin as a share of the bill rate (Chunk 62a; the cut-offs are <c>SpreadRules.ThinBelow</c> and <c>SpreadRules.StrongFrom</c>). Not stored; shown as a word as well as a colour. Explicit, never-reused values; serialized as the name.</summary>
public enum MarginBandConstants
{
    [Display(Name = "Thin")]
    [Description("Margin below 15% of the bill rate")]
    Thin = 0,

    [Display(Name = "Healthy")]
    [Description("Margin from 15% up to 25% of the bill rate")]
    Healthy = 1,

    [Display(Name = "Strong")]
    [Description("Margin of 25% of the bill rate or more")]
    Strong = 2,
}

/// <summary>The figures of a client scorecard (Chunk 65a, DATA-INSIGHTS-CHUNK65-SPEC.md Decision 6), in display order. Explicit, never-reused values; serialized as the name.</summary>
public enum ClientScorecardFigureConstants
{
    [Display(Name = "Client response time")]
    [Description("Median days from the submittal to the client's first answer")]
    ResponseDays = 0,

    [Display(Name = "Submittal to interview")]
    [Description("Share of submitted candidates who reached an interview")]
    SubmitToInterview = 1,

    [Display(Name = "Submittal to start")]
    [Description("Share of submitted candidates who started")]
    SubmitToStart = 2,

    [Display(Name = "Opening fill rate")]
    [Description("Openings filled out of openings closed")]
    FillRate = 3,

    [Display(Name = "Speed to submit")]
    [Description("Median days from an opening to our first submittal")]
    SpeedToSubmitDays = 4,

    [Display(Name = "Extension rate")]
    [Description("Assignments extended out of assignments that reached their end, last 12 months")]
    ExtensionRate = 5,

    [Display(Name = "GP per hour")]
    [Description("Gross profit per guaranteed hour")]
    GpPerHour = 6,

    [Display(Name = "Total GP")]
    [Description("Gross profit of the days worked in the range")]
    TotalGp = 7,

    [Display(Name = "Submittals per start")]
    [Description("Submittals sent for each start")]
    SubmittalsPerStart = 8,

    [Display(Name = "GP per start")]
    [Description("Average contracted gross profit of a start")]
    GpPerStart = 9,
}

/// <summary>What happened when an ending assignment's clinician was asked what is next (<c>AssignmentRedeployOutcome.Outcome</c>, Chunk 54c). Logged by staff on the ending-soon queue; it changes nothing on the
/// assignment itself (<see cref="Extending"/> only leads the person to the extend dialog). Explicit, never-reused values; stored as a number; serialized as the name.</summary>
public enum RedeployOutcomeConstants
{
    [Display(Name = "Not interested")]
    [Description("The clinician does not want another placement with the agency right now")]
    NotInterested = 0,

    [Display(Name = "Extending")]
    [Description("The clinician is staying: the assignment is being extended (the extend dialog does the extending)")]
    Extending = 1,

    [Display(Name = "Placed elsewhere")]
    [Description("The clinician took another placement, with the agency or with someone else")]
    PlacedElsewhere = 2,
}

/// <summary>Where a staff member lands after signing in (<c>UserAccount.LandingPage</c>, Chunk 55a). The user's own choice (Edit profile); the default is the My Desk page. Explicit, never-reused values; stored as a number; serialized as the name.</summary>
public enum StaffLandingPageConstants
{
    [Display(Name = "My Desk")]
    [Description("The desk: this week's numbers and today's to-do list")]
    Desk = 0,

    [Display(Name = "Board")]
    [Description("The kanban board, as before the desk existed")]
    Board = 1,
}

/// <summary>The four numbers on My Desk that count candidates reaching a point in the pipeline each week (Chunk 55a). Each is a mapping onto <see cref="StageMilestoneConstants"/> (the mapping is documented on <c>DeskRules</c>). Explicit, never-reused values; serialized as the name.</summary>
public enum DeskMetricConstants
{
    [Display(Name = "Submittals")]
    [Description("Applications sent to the client: the first entry into a Submitted-to-client stage when the pipeline has one, otherwise the first stage past screening (Assessment, Interview, Onsite, Offer or Hired milestone)")]
    Submittals = 0,

    [Display(Name = "Interviews")]
    [Description("Applications that reached an Interview or Onsite milestone stage for the first time")]
    Interviews = 1,

    [Display(Name = "Offers")]
    [Description("Applications that reached an Offer milestone stage for the first time")]
    Offers = 2,

    [Display(Name = "Starts")]
    [Description("Applications that reached a Hired milestone stage for the first time (the stage that records the placement)")]
    Starts = 3,
}

/// <summary>Whether this week so far is above, level with or below the same point of last week (Chunk 55a). Shown as an arrow and always as words too. Explicit, never-reused values; serialized as the name.</summary>
public enum DeskTrendConstants
{
    [Display(Name = "Level")]
    [Description("The same as last week at this point")]
    Level = 0,

    [Display(Name = "Up")]
    [Description("More than last week at this point")]
    Up = 1,

    [Display(Name = "Down")]
    [Description("Fewer than last week at this point")]
    Down = 2,
}

/// <summary>The kinds of line on the My Desk to-do list (Chunk 55a), in the order the groups are shown. Explicit, never-reused values; serialized as the name.</summary>
public enum DeskTodoKindConstants
{
    [Display(Name = "Stalled candidates")]
    [Description("Candidates past their stage's target days on my jobs")]
    Stalled = 0,

    [Display(Name = "Scorecards owed")]
    [Description("Interviews I sat on where I have not submitted my scorecard")]
    ScorecardOwed = 1,

    [Display(Name = "Unread messages")]
    [Description("Candidate conversations with messages I have not read")]
    UnreadMessage = 2,

    [Display(Name = "Ending soon")]
    [Description("My clinicians' assignments that end within four weeks and nobody has followed up")]
    EndingSoon = 3,

    [Display(Name = "Awaiting client")]
    [Description("Submittals the client has not answered within the company's feedback window")]
    AwaitingClient = 4,
}

/// <summary>The fixed queues of the Queues page (Chunk 60b), in the order the rail shows them. Each is one rule on data HireHub already has (see <c>QueueRules</c>), not a setting. Explicit, never-reused values; serialized as the name.</summary>
public enum QueueKindConstants
{
    [Display(Name = "Not contacted")]
    [Description("Tickets more than 24 hours old with no e-mail, no staff message and no stage move by a person")]
    NotContacted = 0,

    [Display(Name = "Awaiting client")]
    [Description("Submittals the client has not answered within the company's feedback window")]
    AwaitingClient = 1,

    [Display(Name = "Past target")]
    [Description("Tickets past their stage's target days")]
    PastTarget = 2,

    [Display(Name = "Interviews not scheduled")]
    [Description("Tickets in an interview or onsite stage with no interview booked and no open slot offer")]
    InterviewsNotScheduled = 3,

    [Display(Name = "Feedback owed")]
    [Description("Interviews that ended with feedback still outstanding from an interviewer")]
    FeedbackOwed = 4,

    [Display(Name = "Credentials expiring")]
    [Description("Credentials that expire within 30 days or have expired and not been renewed")]
    CredentialsExpiring = 5,

    [Display(Name = "Ending soon")]
    [Description("Assignments that end within four weeks and nobody has followed up")]
    EndingSoon = 6,

    [Display(Name = "Not clear to start")]
    [Description("Scheduled starts in the next 14 days with required credentials not ready")]
    ClearToStart = 7,
}

/// <summary>The kinds of event on the Calendar (Chunk 61), one per source. Explicit, never-reused values; serialized as the name.</summary>
public enum CalendarEventKindConstants
{
    [Display(Name = "Interview")]
    [Description("A booked interview (a scheduled panel)")]
    Interview = 0,

    [Display(Name = "Offered time")]
    [Description("A time offered to a candidate in a self-scheduling link that has not been taken or expired")]
    SlotOffer = 1,

    [Display(Name = "Assignment start")]
    [Description("The first day of an assignment")]
    AssignmentStart = 2,

    [Display(Name = "Assignment end")]
    [Description("The last day of an assignment")]
    AssignmentEnd = 3,

    [Display(Name = "Credential expiry")]
    [Description("The day a candidate's credential expires")]
    CredentialExpiry = 4,

    [Display(Name = "Submittal")]
    [Description("The day a candidate was sent to a client")]
    Submittal = 5,
}

/// <summary>The right-hand side of the job-board yield diagram (Chunk 55c): the furthest point an application reached. There is no "Submitted" <see cref="StageMilestoneConstants"/> value, so the seven buckets are a mapping onto the milestones that
/// exist (the mapping is documented on <c>SourceYieldRules</c>). Explicit, never-reused values, in display order; serialized as the name.</summary>
public enum SourceYieldStageConstants
{
    [Display(Name = "Rejected early")]
    [Description("Rejected or withdrawn before ever being screened (never got past the Sourced, Applied or Application review milestones)")]
    RejectedEarly = 0,

    [Display(Name = "Awaiting screen")]
    [Description("Applied and not yet screened, still in play (an addition to the plan's six: without it a recent applicant would look like a failure)")]
    AwaitingScreen = 1,

    [Display(Name = "Screened")]
    [Description("Furthest stage reached is on the Screen milestone")]
    Screened = 2,

    [Display(Name = "Submitted")]
    [Description("Furthest stage reached is on the ClientSubmitted milestone (Submitted to client) or, in a pipeline without one, the Assessment milestone, the first stage past screening")]
    Submitted = 3,

    [Display(Name = "Interviewed")]
    [Description("Furthest stage reached is on the Interview or Onsite milestone")]
    Interviewed = 4,

    [Display(Name = "Offered")]
    [Description("Furthest stage reached is on the Offer milestone")]
    Offered = 5,

    [Display(Name = "Placed")]
    [Description("Reached a Hired stage (the stage that records the placement)")]
    Placed = 6,
}

/// <summary>
/// What kind of account a <c>Client</c> is (Chunk 57a, AGENCY-WORKFLOW-PLAN.md): the organisation a staffing agency places clinicians with. Explicit, never-reused values; serialized as the name.
/// </summary>
public enum ClientKindConstants
{
    [Display(Name = "Health system")]
    [Description("A multi-facility health system, e.g. a regional hospital network")]
    HealthSystem = 0,

    [Display(Name = "Hospital")]
    [Description("A single hospital")]
    Hospital = 1,

    [Display(Name = "Clinic")]
    [Description("A clinic, practice or other outpatient site")]
    Clinic = 2,

    [Display(Name = "MSP")]
    [Description("A managed service provider or vendor-management intermediary that orders on behalf of facilities")]
    Msp = 3,

    [Display(Name = "Other")]
    [Description("Anything else, including accounts created automatically from a job board's facility name")]
    Other = 4,
}

/// <summary>
/// What a <c>ClientContact</c> does at the client (Chunk 57a). Business contacts, never candidates. Explicit, never-reused values; serialized as the name.
/// </summary>
public enum ClientContactRoleConstants
{
    [Display(Name = "Hiring manager")]
    [Description("Decides who is hired for the job")]
    HiringManager = 0,

    [Display(Name = "Nurse manager")]
    [Description("Manages the nursing unit the clinician works on")]
    NurseManager = 1,

    [Display(Name = "Medical director")]
    [Description("Medical director or chief of the department")]
    MedicalDirector = 2,

    [Display(Name = "Credentialing")]
    [Description("Medical staff office or credentialing contact")]
    Credentialing = 3,

    [Display(Name = "Billing")]
    [Description("Accounts payable or billing contact")]
    Billing = 4,

    [Display(Name = "MSP coordinator")]
    [Description("The managed service provider's coordinator")]
    MspCoordinator = 5,

    [Display(Name = "Other")]
    [Description("Any other contact")]
    Other = 6,
}

/// <summary>
/// Where a submittal stands with the client (Chunk 58a, <c>Submittal.Status</c>). Explicit, never-reused values; stored as a number; serialized as the name.
/// Sent and ClientReviewing are the two "awaiting the client" states (Chunk 58b).
/// </summary>
public enum SubmittalStatusConstants
{
    [Display(Name = "Sent")]
    [Description("Sent to the client; no word back yet")]
    Sent = 0,

    [Display(Name = "Client reviewing")]
    [Description("The client has acknowledged it and is reviewing")]
    ClientReviewing = 1,

    [Display(Name = "Interview requested")]
    [Description("The client asked to interview the candidate")]
    InterviewRequested = 2,

    [Display(Name = "Declined")]
    [Description("The client passed on the candidate")]
    Declined = 3,

    [Display(Name = "Withdrawn")]
    [Description("Pulled back by the agency or the candidate")]
    Withdrawn = 4,

    [Display(Name = "Accepted")]
    [Description("The client accepted the candidate for the job")]
    Accepted = 5,
}

/// <summary>
/// The quick filters of the board that need more than the saved-view filter language, as the pipeline grid asks for them (Chunk 59a, <c>GET tickets/grid?chip=</c>): the same four built-in chips the board applies in the browser.
/// Explicit, never-reused values; serialized as the name.
/// </summary>
public enum TicketGridChipConstants
{
    [Display(Name = "My tickets")]
    [Description("Cards assigned to the caller")]
    MyTickets = 0,

    [Display(Name = "Past target")]
    [Description("Cards that have reached or passed their stage's target days")]
    PastTarget = 1,

    [Display(Name = "Waiting on me")]
    [Description("Cards with a candidate message the caller has not read")]
    WaitingOnMe = 2,

    [Display(Name = "Feedback due")]
    [Description("Cards where interview feedback is outstanding after the interview")]
    FeedbackDue = 3,
}

/// <summary>
/// What one hotlist item points at (Chunk 59b, <c>HotlistItem</c>): exactly one of a candidate, a job or a client contact. Explicit, never-reused values; stored by which foreign key is set, serialized as the name.
/// </summary>
public enum HotlistItemKindConstants
{
    [Display(Name = "Candidate")]
    [Description("A candidate in the talent pool")]
    Candidate = 0,

    [Display(Name = "Job")]
    [Description("A job requisition")]
    Job = 1,

    [Display(Name = "Client contact")]
    [Description("A business contact at a client")]
    ClientContact = 2,
}

/// <summary>
/// What a weekly recruiter target (Chunk 62b, <c>RecruiterTarget</c>) is a target for: the four counted desk numbers (same values as <see cref="DeskMetricConstants"/>, so a value converts by a cast) plus the weekly
/// spread (money; only visible to, and settable by, a caller with ViewRates). Explicit, never-reused values; serialized as the name.
/// </summary>
public enum RecruiterTargetMetricConstants
{
    [Display(Name = "Submittals")]
    [Description("Applications sent to the client each week (My Desk's Submittals number)")]
    Submittals = 0,

    [Display(Name = "Interviews")]
    [Description("Applications that reach an interview each week (My Desk's Interviews number)")]
    Interviews = 1,

    [Display(Name = "Offers")]
    [Description("Applications that reach an offer each week (My Desk's Offers number)")]
    Offers = 2,

    [Display(Name = "Starts")]
    [Description("Placements recorded each week (My Desk's Starts number)")]
    Starts = 3,

    [Display(Name = "Spread")]
    [Description("Weekly gross profit (bill rate minus pay rate) across the recruiter's assignments; only for a user who may see rates")]
    Spread = 4,
}

/// <summary>Where a target row stands today among the rows for the same person (or team default) and metric (Chunk 62b). Shown as words on the Targets page. Explicit, never-reused values; serialized as the name.</summary>
public enum RecruiterTargetStatusConstants
{
    [Display(Name = "In force")]
    [Description("The target that applies today")]
    InForce = 0,

    [Display(Name = "Upcoming")]
    [Description("Starts on a later date")]
    Upcoming = 1,

    [Display(Name = "Replaced")]
    [Description("A later row took over; kept as history")]
    Replaced = 2,
}

/// <summary>What a weekly digest (Chunk 63d, <c>ScheduledDigest</c>) can contain. Explicit, never-reused values; stored in a jsonb array as numbers. Spread is money: it needs ViewRates and ViewAnalytics when the digest is built, and only ever goes by e-mail.</summary>
public enum DigestSectionConstants
{
    [Display(Name = "My desk")]
    [Description("This week's submittals, interviews, offers and starts, against the target when there is one")]
    Desk = 0,

    [Display(Name = "Queues")]
    [Description("How many tickets are in each queue right now")]
    Queues = 1,

    [Display(Name = "Spread")]
    [Description("This week's spread; needs View Rates and View Analytics, and is only sent by e-mail")]
    Spread = 2,

    [Display(Name = "GP booked")]
    [Description("Gross profit booked for the next 13 weeks; needs View Rates and View Analytics, and is only sent by e-mail")]
    BookedGp = 3,
}

/// <summary>Where a weekly digest goes (Chunk 63d). Explicit, never-reused values; serialized as the name.</summary>
public enum DigestChannelConstants
{
    [Display(Name = "E-mail")]
    [Description("The owner's own e-mail address")]
    Email = 0,

    [Display(Name = "Slack or Teams")]
    [Description("One of the company's chat channels")]
    Chat = 1,
}

/// <summary>How one cell of the supply-vs-demand grid reads (Chunk 66a): bench people against open openings, from the gap and its ratio to the larger of the two (<c>SupplyDemandRules.Band</c>). Not stored; shown as a word as well as a colour. Explicit, never-reused values; serialized as the name.</summary>
public enum SupplyDemandBandConstants
{
    [Display(Name = "Balanced")]
    [Description("As many people on the bench as open openings")]
    Balanced = 0,

    [Display(Name = "Surplus")]
    [Description("More people than openings; the gap is under half of the larger number")]
    Surplus = 1,

    [Display(Name = "Strong surplus")]
    [Description("More people than openings; the gap is half of the larger number or more")]
    StrongSurplus = 2,

    [Display(Name = "Unmet")]
    [Description("More openings than people; the gap is under half of the larger number")]
    Unmet = 3,

    [Display(Name = "Strong unmet")]
    [Description("More openings than people; the gap is half of the larger number or more")]
    StrongUnmet = 4,

    [Display(Name = "Withheld")]
    [Description("Fewer than 5 people, so the count and the gap are not shown")]
    Withheld = 5,

    [Display(Name = "Not compared")]
    [Description("A catch-all (no specialty, or unknown state): shown, but not read as a gap")]
    NotCompared = 6,
}

/// <summary>Chunk 68a: why a ticket's distance line has (or has no) number. Explicit, never-reused values; serialized as the name.</summary>
public enum TicketDistanceStatusConstants
{
    [Display(Name = "Known")]
    [Description("Both the candidate's home ZIP and the job facility's ZIP have a known point, so the miles are known")]
    Known = 0,

    [Display(Name = "No home ZIP")]
    [Description("The candidate has no home ZIP on file")]
    NoCandidateZip = 1,

    [Display(Name = "Home ZIP not recognised")]
    [Description("The candidate's home ZIP is well formed but is not a ZIP Code Tabulation Area, so it has no point")]
    CandidateZipUnknown = 2,

    [Display(Name = "No facility")]
    [Description("The ticket's job is not tied to a facility")]
    NoFacility = 3,

    [Display(Name = "Facility ZIP missing or not recognised")]
    [Description("The job's facility has no ZIP, or its ZIP is not a ZIP Code Tabulation Area")]
    FacilityZipUnknown = 4,
}

/// <summary>Chunk 68c: whether the nearby-candidates list of a job has a point to measure from. Explicit, never-reused values; serialized as the name.</summary>
public enum NearbyOriginStatusConstants
{
    [Display(Name = "Known")]
    [Description("The job's facility has a known point, so the candidates within the radius were found")]
    Known = 0,

    [Display(Name = "No facility")]
    [Description("The job is not tied to a facility")]
    NoFacility = 1,

    [Display(Name = "Facility ZIP missing or not recognised")]
    [Description("The job's facility has no ZIP, or its ZIP is not a ZIP Code Tabulation Area")]
    FacilityZipUnknown = 2,
}

/// <summary>Chunk 68d: how soon the soonest assignment at a facility ends, for the placement map (day cut-offs are <c>PlacementMapRules.SoonDays</c> and <c>PlacementMapRules.MonthDays</c>). Not stored; shown as a word and a shape as well as a colour. Explicit, never-reused values; serialized as the name.</summary>
public enum PlacementEndingBandConstants
{
    [Display(Name = "Within 14 days")]
    [Description("The soonest assignment here ends within 14 days")]
    Within14Days = 0,

    [Display(Name = "Within 30 days")]
    [Description("The soonest assignment here ends in 15 to 30 days")]
    Within30Days = 1,

    [Display(Name = "Later")]
    [Description("Every assignment here runs more than 30 days more")]
    Later = 2,

    [Display(Name = "None on assignment")]
    [Description("Nobody is on assignment here today; the facility has open orders only")]
    NoneOnAssignment = 3,
}

/// <summary>Chunk 70: the assignment type of a placement for the personnel-file completeness report, read from the job's free-text employment type (<c>FileCompletenessRules.AssignmentTypeOf</c>). Unclassified placements are in neither measure. Not stored. Explicit, never-reused values; serialized as the name.</summary>
public enum FileCompletenessAssignmentTypeConstants
{
    [Display(Name = "Per diem")]
    [Description("Per diem and PRN assignments (Joint Commission HCSS-6)")]
    PerDiem = 0,

    [Display(Name = "Travel")]
    [Description("Travel, contract and locum assignments (Joint Commission HCSS-7)")]
    Travel = 1,

    [Display(Name = "Unclassified")]
    [Description("An employment type that is neither per diem nor travel; in neither measure")]
    Unclassified = 2,
}

/// <summary>Chunk 70: the three components of a complete personnel file. Not stored. Explicit, never-reused values; serialized as the name.</summary>
public enum FileComponentConstants
{
    [Display(Name = "Job credentials")]
    [Description("The credentials the job requires")]
    JobCredentials = 0,

    [Display(Name = "Competency")]
    [Description("Evidence of current competency, a skills checklist")]
    Competency = 1,

    [Display(Name = "Background check")]
    [Description("A pre-employment background check")]
    BackgroundCheck = 2,
}

/// <summary>Chunk 70: why one item of a personnel file was not held on every worked day of the month. Not stored. Explicit, never-reused values; serialized as the name.</summary>
public enum FileGapConstants
{
    [Display(Name = "missing")]
    [Description("No credential of this type was on file")]
    Missing = 0,

    [Display(Name = "expired")]
    [Description("The credential had already expired when the month's work began")]
    Expired = 1,

    [Display(Name = "not verified in time")]
    [Description("The credential was uploaded but not verified by staff when the month's work began")]
    Unverified = 2,

    [Display(Name = "lapsed during the month")]
    [Description("The credential expired before the last day worked in the month")]
    LapsedDuringMonth = 3,

    [Display(Name = "job lists no required credentials")]
    [Description("The job, its facility and its client list no required credential, so the file cannot be judged complete")]
    NoRequirementsSet = 4,

    [Display(Name = "no document type set up")]
    [Description("No credential type is set up for this component")]
    NoTypeConfigured = 5,
}
