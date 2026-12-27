

## Pipeline enums; `TicketStatusConstants` retired (2026-09-21)

`TicketStatusConstants` is **deleted**. Stages are per-tenant rows now (`PipelineStage`), seeded
by `TenantSeedDataService`.

Three new enums, and note which shape each is (see "Enum attributes: two shapes" above):

- **`StageKindConstants`** — grouping enum, no attributes. `Active / Hired / Rejected /
  Withdrawn / OnHold`. The single most load-bearing column in the pipeline model: reports, board
  grouping, open-pipeline counts and SLA rules all key off this, **never** off a stage's name.
- **`StageMilestoneConstants`** — grouping enum, no attributes. The canonical hiring bucket a
  tenant's renamed stage maps onto, so funnel normalisation survives customers inventing their
  own stage names.
- **`JobEventTypeConstants`** — value enum, `[Display]` + `[Description]` on every member.

`PermissionConstants.ManagePipelines = 31` added, in the administration numeric band.

## `JobRoleConstants`; two new `PermissionConstants` (2026-09-21, Chunk 2)

**`JobRoleConstants`** — value enum (`[Display]` + `[Description]` on every member, same shape
as `JobEventTypeConstants` above), `HiringManager / Recruiter / Coordinator / Interviewer /
Approver / Observer`. Contrast with `StageKindConstants`/`StageMilestoneConstants`: those are
grouping enums with no attributes because a tenant's stage always maps onto one of a small fixed
set of buckets for reporting; `JobRoleConstants` is a value enum because each member is itself a
named, displayable thing (a role a person holds on a job), not a bucket something else maps onto.
What each role implies permission-wise is NOT here — it's the hardcoded
`JobAuthorizationService.ImpliedPermissions` map in Services.Core, deliberately not
tenant-editable (see that project's `AGENTS.md`).

**`PermissionConstants.ViewConfidentialJobs = 32`, `ViewConfidentialFields = 33`** — added in the
administration numeric band, same as `ManagePipelines = 31` above. Both are tenant-wide-only
permissions: holding either unlocks confidential data everywhere for that permission's scope
(every confidential job, or every confidential field's values), unlike a `JobRoleActor` grant
which only unlocks confidentiality on the one job it's attached to.

## Chunk 3 — five new grouping enums, two new permissions, `IUserContextService` additions (2026-09-21)

**Five new enums, all grouping enums (no `[Display]`/`[Description]` — bare members, per the
"Enum attributes: two shapes" convention this file already documents), for `AuditEntry`
(`TenantDataContext`) and `CandidateDemographic` (`DemographicDataContext`):**
`DataClassConstants` (`Recruiting / CandidateContact / DemographicSelfId / Authentication /
Administrative`), `PurposeCodeConstants` (`RoutineRecruiting / ComplianceReview /
AdverseImpactAnalysis / DataSubjectRequest / SystemAutomation / Investigation / Support`),
`AuditSubjectTypeConstants` (`Candidate / CandidateDemographic / Ticket / Job / UserAccount`),
`AuditActionConstants` (`Create / Update / Delete / View / ListView / Export`),
`AuditResultConstants` (`Success / Denied / Error` — only `Success` is written anywhere this
chunk; `Denied`/`Error` exist for forward compatibility, see `Services.Core/AGENTS.md`).
`DemographicResponseStateConstants` (`NotPresented / Presented / Answered / Declined`) is the
sixth new enum, also grouping-shaped, for `CandidateDemographic.ResponseState`.

**`PermissionConstants.ViewDemographicAggregates = 34`, `ViewAuditLog = 35`** — added after
`ViewConfidentialFields = 33`, same administration numeric band as Chunk 2's additions.
`ViewDemographicAggregates` gates aggregate-only, cell-suppressed self-identification statistics
— never raw per-candidate demographic data (there is no permission that unlocks that; the whole
point of `DemographicDataContext`'s segregation is that no permission check is even reachable
from the ordinary service graph, see `Services.Core/AGENTS.md`). `ViewAuditLog` gates
`AuditController.Search` — read-only, nothing in this chunk can edit or delete an `AuditEntry`.

**`IUserContextService`/`UserContextModel` gained `RequestId`/`IpAddress`** (`string` /
`string?`), populated once per request by RestApi's `UserContextMiddleware` and read by
`Services.Core`'s `AuditService`. This is the same pattern `TenantId`/`UserId` already
established — ambient per-request data flows into the service layer through this interface
specifically so `Services.Core` never needs an ASP.NET Core package reference. Originally
`AuditService` took `IHttpContextAccessor` directly; that failed to build (`Services.Core.csproj`
uses plain `Microsoft.NET.Sdk`, zero ASP.NET Core references) and was replaced with this
interface extension instead — the correct fix, not a workaround, since it keeps the existing
layering rule intact rather than making an exception for one service.

## Chunk 4 — `OpeningApprovalStatusConstants`, `ApproveOpenings` (2026-09-21)

**`OpeningApprovalStatusConstants`** (`Pending`/`Approved`/`Rejected`) — a **value** enum,
`[Display]`/`[Description]` on every member, unlike Chunk 3's audit enums. `CONVENTIONS.md` A3's
line is "categorises something in code" (grouping, bare) vs. "shown to users" (value, attributed):
this is a status a human reads directly — an approvals queue, a job's opening list — so it takes
the attributed shape.

**`ApproveOpenings`** — one new `PermissionConstants` member (15 → 16). Kept separate from
`ManageJobs`, which continues to gate every other Job/Opening operation: approving an Opening is
treated as a distinct authority most tenants will want to hold separately from whoever manages
the requisition day to day (finance/exec approves headcount; a recruiter manages the req).
`TenantSeedDataService.GetCategory` needed no new case for it — it falls through to the same
default (`CandidatePipeline`) `ManageJobs` itself already falls into, which is the right category
for a Job/Opening-adjacent permission.

## Chunk 5 — filter AST enums, and why `FilterNode` itself lives here (2026-09-21)

Five new enums for the structured filter AST (TIER0-CHUNK5-SPEC.md, FEATURES.md §3.7), split
value/grouping per CONVENTIONS.md A3:

- **`FilterFieldConstants`** — value enum, `[Display]`/`[Description]` per member
  (`AssignedToUserId`, `CurrentStageId`, `CurrentStageKind`, `JobId`, `CandidateId`,
  `CreatedTimestamp`, `ModifiedTimestamp`, `CurrentStageEnteredAt`, and since Chunk 53c `LicensedIn` = 8: a 2-letter US state code, Equals/NotEquals/In only, resolved by `TicketFilterEvaluator`, not a column). User-facing eventually via
  the future visual filter builder, same reasoning as `PermissionConstants`/`JobRoleConstants`.
- **`FilterOperatorConstants`** — value enum, same reasoning and shape (`Equals`/`NotEquals`/
  `GreaterThan`/`LessThan`/`GreaterThanOrEqual`/`LessThanOrEqual`/`In`/`IsNull`/`IsNotNull`).
- **`FilterNodeTypeConstants`** — grouping enum, no attributes (`And`/`Or`/`Not`/`Compare`/
  `StageHistory`) — an internal shape discriminator, never shown to a user.
- **`StageHistoryModeConstants`** — value enum (`ChangedTo`/`Was`). `Was`'s own name is what a
  saved view's stored JSON is self-documenting about (it's really "ChangedTo with no bounds"),
  which is why it gets the attributed shape rather than being folded into an implicit default.
- **`SavedViewShareScopeConstants`** (`Private`/`Tenant`) and **`SavedViewSubjectConstants`**
  (`TicketBoard`, the only value) — both grouping enums, no attributes: internal switches, not
  text a user reads.

**`FilterNode` itself lives here too, not in `Services.Core`** — a deliberate deviation from
TIER0-CHUNK5-SPEC.md §4's literal placement, found and resolved during implementation rather
than escalated mid-spec because the fix is structural, not a product decision. `SavedView` (a
`TenantDataContext` entity) needs `FilterAst` as a strongly typed property, and this repo's
dependency order is `Infrastructure ← *DataContext ← Services.Core` (see the Projects table in
`src/AGENTS.md`) — `TenantDataContext` cannot reach a type defined in `Services.Core`.
`Infrastructure` has no EF dependency and `TenantDataContext` already depends on it for other
enums (e.g. `OpeningApprovalStatusConstants`), so this is the one place a type shared by both an
entity and the service layer can actually live. `FilterNode : AbstractValidatableModel, IModel`
(CONVENTIONS.md A5), with a recursive `Validate()` enforcing per-`NodeType` field shape,
`Value`-parses-as-the-field's-CLR-type, and the depth-6/node-count-40 cap (spec §0 Decision 10,
a denial-of-service guard, not tenant-configurable). See `Services.Core/AGENTS.md`'s Chunk 5
section for how the validated tree gets compiled, including the other documented deviation
(`TicketFilterEvaluator.Apply` had to become `async`).

## Chunk 8 — `CandidateTimelineEventTypeConstants` (2026-09-21)

**One new grouping enum** (`Created`/`SourceChanged`/`Applied`/`StageChanged`, TIER0-CHUNK8-SPEC.md
§0 Decision 8) — no `[Display]`/`[Description]`, per the "Enum attributes: two shapes" convention
this file documents: nothing seeds or displays it as its own user-facing catalog. It exists purely
so `CandidateService.GetTimeline`'s frontend consumer can pick an icon per event type without
parsing the event's own server-built `Description` string. No new `PermissionConstants` this chunk
(Decision 13) — timeline/notes-read use the existing `ViewCandidates`, tags/notes-write/resume
upload use the existing `EditCandidates`.

## Chunk 9 — `ManageOutcomeReasons` (2026-09-21)

**`PermissionConstants.ManageOutcomeReasons = 37`** — added after `ApproveOpenings = 36`, same
administration numeric band as every prior addition here. Gates both `OutcomeReason` and
`EmailTemplate` CRUD (`Nullref.HireHub.Services.Core`'s `Features/Email/` slice) —
one permission for both, since they are two halves of one tenant-configuration surface edited by
the same people (TIER0-CHUNK9-SPEC.md §0 Decision 10). `TenantSeedDataService.GetCategory` gained
a case for it (`Administration`, alongside `ManagePipelines`/`ViewAuditLog`/etc.) — this repo's
own note above about that being an easy-to-miss step (silently lands in the wrong category rather
than failing a test) was heeded, not repeated as a gap.

No new enum this chunk — `OutcomeReason.StageKind` deliberately reuses the existing
`StageKindConstants` directly (restricted to `Rejected`/`Withdrawn` at the service layer, not by
a new enum or a schema constraint), the same "reuse the existing mechanism" precedent
`TIER0-CHUNK5-SPEC.md`'s filter AST already set for this exact enum.


## Chunk 10 — `InterviewPanelStatusConstants`, `InterviewSlotOfferStatusConstants` (2026-09-21)

Two new grouping enums (TIER0-CHUNK10-SPEC.md §0 Decisions 2/8, CONVENTIONS.md A3 — state
discriminators, no `[Display]`/`[Description]`): **`InterviewPanelStatusConstants`**
(`Scheduled`/`Cancelled` only — deliberately no `Proposed`/`Completed`; "not yet confirmed" lives
entirely in `InterviewSlotOffer` instead, and "did it happen" is Chunk 11's scorecard-chain
question) and **`InterviewSlotOfferStatusConstants`** (`Open`/`Fulfilled`/`Cancelled` —
"expired" is never a fourth stored value, only a computed `ExpiresAt < UtcNow` check at read/select
time, since no background job exists anywhere in this codebase to flip a status on a timer).

No new `PermissionConstants` value this chunk (spec Decision 9) — scheduling/rescheduling/
cancelling a panel and creating/cancelling a slot offer reuse the existing `EditCandidates`
(writes) and `ViewCandidates` (reads), the same reasoning `TIER0-CHUNK9-SPEC.md` Decision 10 used
for sending a ticket email.

## Chunk 11 (scorecards half) — `ScorecardSubmissionStatusConstants`, `ScorecardRatingConstants`, `ViewScorecards`/`SubmitScorecard` (2026-09-21)

Two new enums, deliberately two different shapes (CONVENTIONS.md A3, TIER0-CHUNK11-SPEC.md §0
Decisions 6/7/§3): **`ScorecardSubmissionStatusConstants`** (`Draft`/`Submitted` — grouping enum,
no `[Display]`/`[Description]`, same two-state shape `InterviewPanelStatusConstants` already
established) and **`ScorecardRatingConstants`** (`StrongNo = 0`/`No = 1`/`Yes = 2`/`StrongYes = 3`
— **value** enum, `[Display]`/`[Description]` per member, since a rating is shown directly to a
human on every rating control, the same reasoning `OpeningApprovalStatusConstants` already used;
Greenhouse's own four-point scale, per `FEATURES.md`'s explicit instruction to copy it).
`ScorecardSubmission.OverallRecommendation` reuses this same enum rather than a second scale
(Decision 7 — one consistent vocabulary across the whole form).

**`PermissionConstants.ViewScorecards = 38`, `SubmitScorecard = 39`** — added after
`ManageOutcomeReasons = 37`, confirmed against the actual current max value before assigning
(Decision 9). `SubmitScorecard` gates every submission-side action; `ViewScorecards` is the
tenant-wide bypass for Decision 6's visibility gate. `TenantSeedDataService.GetCategory`'s switch
needed **no textual change** — both fall through to its existing `_ => PermissionCategoryConstants.
CandidatePipeline` default arm, confirmed by reading the switch directly (§2's own verification
item), the same bucket `ApproveOpenings` already lands in. Building the Scorecard/InterviewKit
catalog itself reuses the existing `ManageJobs` (Decision 9) — no third new permission for that.


## Chunk 11B — `OfferStatusConstants`, `ViewCompensation`/`ExtendOffer`/`ApproveOffer` (2026-09-21)

One new **value** enum (CONVENTIONS.md A3, TIER0-CHUNK11B-SPEC.md §0 Decision 3):
**`OfferStatusConstants`** (`Draft(0)`/`PendingApproval(1)`/`Approved(2)`/`Extended(3)`/
`Accepted(4)`/`Declined(5)`/`Rescinded(6)`/`Rejected(7)`) — a value enum, not a grouping one like
Chunk 10's `InterviewPanelStatusConstants`, because an offer's status is shown directly to both a
staff approvals queue and the candidate-facing accept/decline page as a human-facing badge, the
same reasoning `OpeningApprovalStatusConstants` already used for itself.

**`PermissionConstants.ViewCompensation = 40`, `ExtendOffer = 41`, `ApproveOffer = 42`** — added
after `SubmitScorecard = 39`, confirmed against the actual current max value before assigning
(Decision 11). `TenantSeedDataService.GetCategory`'s switch needed **no textual change** — all
three fall through to its existing `_ => PermissionCategoryConstants.CandidatePipeline` default
arm, confirmed by reading the switch directly (spec §2's own verification item), the same bucket
`ApproveOpenings`/`ViewScorecards`/`SubmitScorecard` already land in. `ExtendOffer` gates the
entire staff-side offer lifecycle before candidate response AND the `OfferLetterTemplate`/
`OfferDeclineReason` catalog CRUD; `ApproveOffer` gates only `Offer.Approve`/`Reject`, kept
deliberately separate from `ExtendOffer` (Decision 5/11's separation-of-duties reasoning extended
to the permission split itself); `ViewCompensation` is a field-level filter applied to
`OfferModel.CompensationAmount`/`CompensationCurrency`, not a resource-scoped permission.


## Chunk 12 — `PermissionConstants.ViewAnalytics`, `AnalyticsSuppressionHelper` (2026-09-21)

**`PermissionConstants.ViewAnalytics = 43`** — added after `ApproveOffer = 42`,
confirmed against the actual current max value before assigning (TIER0-CHUNK12-SPEC.md §2's own
verification item). Gates the entire `AnalyticsController` — all eight fixed reports are one
coherent "can see aggregate hiring metrics" capability, not eight separately grantable ones
(Decision 3), the same one-permission-per-surface shape `ViewAuditLog`/`ViewDemographicAggregates`/
`ViewScorecards` already use. `TenantSeedDataService.GetCategory`'s switch needed a real textual
change this time (unlike most prior additions, which fell through to the default arm unchanged):
`ViewAnalytics` was added explicitly to the `Administration` category arm alongside
`ViewDemographicAggregates`/`ViewAuditLog`/`ManageOutcomeReasons`, rather than left to fall
through to the `CandidatePipeline` default — it is a tenant-wide reporting/administration
capability in the same family as those two, not a per-candidate pipeline action, and grouping it
with them makes the seeded Permission catalog's own category labelling accurate rather than
merely convenient.

**New `AnalyticsSuppressionHelper`** (`SuppressRate(int n, decimal? rate)`) — small-N suppression
for aggregate analytics rates, deliberately NOT `DemographicDataService.ApplySuppression`'s
complementary/"Other"-folding scheme (TIER0-CHUNK12-SPEC.md §0 Decision 5, read in full before
writing this). That scheme exists to stop small self-identified demographic groups from being
re-identified — even a group's existence is the sensitive fact there. Nothing an analytics report
computes here is a protected category, so the goal is purely statistical hygiene: N is always
returned in full, and only the derived rate is nulled when N is below `MinimumSampleSize` (`5`,
independently chosen to agree with `DemographicDataService`'s own minimum cell size, not shared
as a cross-assembly constant, since the two call sites suppress for different reasons).

## Chunk 13 — `OpaqueTokenGenerator` renamed/moved from `InterviewSlotOfferTokenGenerator` (2026-09-22)

`InterviewSlotOfferTokenGenerator` (Chunk 10, `Services.Core/Features/Interview/Utilities`) is
renamed to **`OpaqueTokenGenerator`** and moved here (TIER0-CHUNK13-SPEC.md §0 Decision 3) — a
third, unrelated caller (`Ticket.PortalToken`, this chunk) alongside `InterviewSlotOffer.Token`
and `Offer.Token` (Chunk 11B, reused as-is) made the old feature-specific name actively
misleading. Behaviour is byte-for-byte identical: still 256 bits of randomness, URL-safe
base64, generated once at creation, never rotated. A pure rename/move — both existing call
sites (`InterviewSlotOfferService`, `OfferService`) were updated to the new name/namespace and
the old file deleted; no new algorithm, no behavioural change. No prior dedicated test file
existed for the generator under its old name, so `OpaqueTokenGeneratorTests` (Services.Core.
Tests, since this project has no test project of its own) is new coverage, not a moved one.

No new `PermissionConstants` value this chunk (Decision 10) — the ghosted-tickets worklist
reuses the existing `ViewCandidates`, and the two new `Company` settings (see
`TenantDataContext/AGENTS.md`) reuse the existing `ManageCompanySettings`.

## Chunk 16 — `RuleKindConstants`, `RulePhaseConstants`, `EffectKindConstants`, `NotSameActorAsSourceConstants`, two jsonb config models (2026-09-22)

Four new **grouping** enums (CONVENTIONS.md A3 — categorise a config row, not a seeded/
user-facing catalog; no `[Display]`/`[Description]`), TIER0-CHUNK16-SPEC.md §3:

- **`RuleKindConstants`** (10 members: `ActorHasJobRole`, `HasPassedStage`, `FieldRequired`,
  `CustomFieldMatches`, `MinScorecards`, `NotSameActorAs`, `AllInterviewsComplete`,
  `OpeningApproved`, `DaysInStageAtLeast`, `HasAttachment`) — ten of the twelve rule kinds
  `FEATURES.md` §5.3 lists. `OfferWithinBand` and `ApprovalGranted` are deliberately absent: no
  compensation-band/leveling concept and no generic `Approval` entity exist anywhere in this
  codebase (§2 verification, re-confirmed in Session 0).
- **`RulePhaseConstants`** (`Condition`, `Validator`) — which point a `TransitionRule` is
  enforced at; see `Services.Core/AGENTS.md` for how `MoveStage` treats both the same way.
- **`EffectKindConstants`** (`SendEmail`, `SetCustomField`, `AddNote`) — the three in-scope
  post-transition actions.
- **`NotSameActorAsSourceConstants`** (one member so far: `ScorecardSubmitter`) — which prior
  actor a `NotSameActorAs` rule compares the mover against. Deliberately a single-member enum
  rather than hard-coding the comparison: add a member here, not a second enum, when a real
  second comparison source shows up.

**Two new config models**, `TransitionRuleConfigModel`/`TransitionEffectConfigModel` — one
shared, all-nullable-fields `IModel` class per row type (not a discriminated union per kind),
covering every field any in-scope `RuleKindConstants`/`EffectKindConstants` member reads. Live in
`Infrastructure`, not `Services.Core`, for the same dependency-order reason `FilterNode` already
documents on itself: `TenantDataContext` entities (`TransitionRule`/`TransitionEffect`) need
these as strongly-typed properties on their `Config` column, and `TenantDataContext` cannot
depend on `Services.Core`. Per CONVENTIONS.md A9, every field is nullable and left unannotated
(no `[Required]`). See `TenantDataContext/AGENTS.md` for the jsonb converter mapping and the
`Ignore<T>()` gotcha both models require.

## Chunk 17 — `AutomationTriggerKindConstants`, `AutomationActionKindConstants` (2026-09-22)

Two new **grouping** enums (CONVENTIONS.md A3 — categorise a trigger/action kind, not a seeded/
user-facing catalog; no `[Display]`/`[Description]`; explicit, never-reused integer values),
TIER0-CHUNK17-SPEC.md §3:

- **`AutomationTriggerKindConstants`** (5 members: `TicketEnteredStage = 0`, `TicketCreated = 1`,
  `CandidateCreated = 2`, `TagApplied = 3`, `DaysInStageAtLeast = 4`) — which event (or, for
  `DaysInStageAtLeast`, which polled condition) an `AutomationRule` fires on.
- **`AutomationActionKindConstants`** (6 members: `SendEmail = 0`, `SetCustomField = 1`,
  `AddNote = 2`, `AddTag = 3`, `MoveStage = 4`, `NotifyReferrer = 5`) — which of the six in-scope
  actions an `AutomationAction` runs. `NotifyReferrer`'s executor case is a documented stub this
  chunk (see `Services.Core/AGENTS.md`) — the enum member itself is real and complete.

**Location correction — these do NOT live in this project, despite this file's own name and despite
this being where `TIER0-CHUNK17-SPEC.md` §3 and (at the time of writing) `CONVENTIONS.md`'s
original text both said to put them.** Both enums are actually declared in
`Nullref.HireHub.DataStorage.Domain.Types/Constants.cs`, alongside every other `*Constants` enum in
this codebase (`RuleKindConstants`/`EffectKindConstants`/`PermissionConstants`/etc., including this
same chunk's `PermissionConstants.ManageAutomations`) — first identified as stale documentation by
this chunk's own Session 1 (2026-09-22), which found that `Nullref.HireHub.Infrastructure` in the
real, current codebase holds only entity-adjacent *model* classes (`FilterNodeModel`,
`TransitionEffectConfigModel`, this chunk's own `AutomationActionConfigModel` — see above/§4 —
etc.), never enums, and that every tenant entity referencing one of these enums
`using Nullref.HireHub.DataStorage.Domain.Types;`, never `Infrastructure`. This section documents
that real location plainly, per that session's own recommendation, rather than repeating the
stale `Infrastructure` claim — **this remains the doc-home for `*Constants` enum sections in this
file regardless of which project physically declares them**, matching how every other enum section
in this same file (Chunk 3/5/16 above) already documents enums that likewise live in
`Domain.Types/Constants.cs`, not literally in this project. `CONVENTIONS.md`/this file's own
project-level framing are still worth a real correction independent of this chunk — not done here,
out of this session's own scope (documentation only, per §11's own file list).

## Chunk 20 — `ReportTypeConstants` (2026-09-23)

One new **grouping** enum (CONVENTIONS.md A3 — no `[Display]`/`[Description]`, explicit,
never-reused integer values), TIER0-CHUNK20-SPEC.md §3:

- **`ReportTypeConstants`** (3 members: `Cohort = 0`, `Activity = 1`, `Snapshot = 2`) — FEATURES.md
  §5.2's Cohort/Activity/Snapshot report-type framework, made a first-class, queryable concept.
  Labels each of `AnalyticsService`'s eight existing reports (a `ReportType` field on each report's
  own response model) and drives the new `GET /analytics/report-catalog` endpoint (`Services.Core/AGENTS.md`'s
  Chunk 20 section has the full nine-way classification table and the reasoning behind it).

Declared in `Nullref.HireHub.DataStorage.Domain.Types/Constants.cs`, same as every other
`*Constants` enum in this codebase (per the Chunk 17 location-correction note above) — this
section is this file's doc-home for it regardless, matching that same precedent.

## Chunk 21 — `LegalHoldScopeConstants`, `RecordClassConstants`, `PermissionConstants.ManageRecordRetention` (2026-09-23/24)

Two new **grouping** enums (CONVENTIONS.md A3 — no `[Display]`/`[Description]`) plus one new
permission value, `TIER0-CHUNK21-SPEC.md` §3:

- **`LegalHoldScopeConstants`** (`Ticket = 0`, `Job = 1`) — what a `LegalHold` protects: either one
  `Ticket` or an entire `Job`'s tickets. Paired with a plain `ScopeId` (`Guid`), not a real FK —
  polymorphic by design, the same shape `AuditEntry.SubjectType`/`SubjectId` already established.
- **`RecordClassConstants`** (`TicketApplicationRecord = 0`) — what a `RetentionPolicy` version
  applies to. One member today; the shape is deliberately open to more record classes later
  without a breaking change, though nothing else uses it yet (`FEATURES.md` §8.2's own scope for
  this chunk is ticket/application records only).
- **`PermissionConstants.ManageRecordRetention = 45`** — one permission covering both `LegalHold`
  and `RetentionPolicy` CRUD (open/close a hold, set a new retention policy version), confirmed as
  the correct next value directly from `Constants.cs` before use (highest prior value was `44`,
  `ManageAutomations`, per Chunk 17). Also extended `AuditSubjectTypeConstants` with `LegalHold =
  5`/`RetentionPolicy = 6`, additive, no renumbering.

Declared in `Nullref.HireHub.DataStorage.Domain.Types/Constants.cs`, same as every other
`*Constants` enum in this codebase (per the Chunk 17 location-correction note above) — this
section is this file's doc-home for it regardless, matching that same precedent.


## Chunk 22 — `SpamBlocklistEntryTypeConstants`, `IdentityVerificationStatusConstants`, `AuditSubjectTypeConstants.ApplicationIntegrityBlock`, `PermissionConstants.ManageApplicationIntegrity` (2026-09-24)

Two new **value** enums (CONVENTIONS.md A3 — `[Display]`/`[Description]` on every member, since
both are shown to a human: an admin blocklist-type picker and a candidate's identity-verification
status), one new `AuditSubjectTypeConstants` member, and one new permission, `TIER0-CHUNK22-SPEC.md`
§3 (`FEATURES.md` §5.10):

- **`SpamBlocklistEntryTypeConstants`** (`Email = 0`, `EmailDomain = 1`, `IpAddress = 2`) — what a
  `SpamBlocklistEntry` (`TenantDataContext/AGENTS.md`) matches against.
- **`IdentityVerificationStatusConstants`** (`NotSupported = 0`, `Pending = 1`, `Verified = 2`,
  `Failed = 3`) — the outcome of a (currently always no-op) third-party identity-verification
  check. Only `NotSupported` is ever actually produced by this chunk's own
  `NoopIdentityVerificationService`; `Pending`/`Verified`/`Failed` are unused until a real
  `IIdentityVerificationService` implementation exists (`Services.Core/AGENTS.md`).
- **`AuditSubjectTypeConstants.ApplicationIntegrityBlock = 7`** — appended additively, following
  `TIER0-CHUNK21-SPEC.md`'s own precedent of appending `LegalHold = 5`/`RetentionPolicy = 6`
  without renumbering anything; confirmed `RetentionPolicy = 6` was still the ceiling before
  adding. Used by `AnonymousApplicationService.Submit` to audit-log every blocklist/duplicate
  rejection (`SubjectId = Guid.Empty` — no single `Candidate`/`Ticket` resource exists to attach it
  to at that point in the flow).
- **`PermissionConstants.ManageApplicationIntegrity = 46`** — confirmed `45`
  (`ManageRecordRetention`) was still the ceiling before adding. Category:
  `PermissionCategoryConstants.Administration` (`TenantSeedDataService.GetCategory`'s switch,
  alongside `ManageAutomations`/`ManageRecordRetention`). Admin's default role already gets every
  `PermissionConstants` value (`permissionsByValue.Keys.ToList()`), so no Recruiter/Manager
  role-list change was needed. Gates the admin spam-blocklist CRUD surface
  (`ApplicationIntegrityController`, `RestApi/AGENTS.md`) — one permission, repeated per-action
  (not class-level; see that file's Chunk 22 section for why).

All four declared in `Nullref.HireHub.DataStorage.Domain.Types/Constants.cs`, same as every other
`*Constants` enum in this codebase (per the Chunk 17 location-correction note elsewhere in this
file) — this section is this file's doc-home for them regardless, matching that same precedent.


## Chunk 23 — `CompensationPeriodConstants` (2026-09-24)

One new **value** enum (CONVENTIONS.md A3 — `[Display]`/`[Description]` on every member, since
it's a UI dropdown on the job-edit form), `TIER0-CHUNK23-SPEC.md` §3 (`FEATURES.md` §8.5):

- **`CompensationPeriodConstants`** (`Annual = 0`, `Hourly = 1`) — the pay-frequency basis of a
  `Job`'s advertised `CompensationRange` (`TenantDataContext/AGENTS.md`). Two members this chunk,
  deliberately not pre-populated further — checked against every currently-enacted
  pay-transparency statute this chunk's own research turned up (NY Wage Transparency Law, CA SB
  1162, CO Equal Pay for Equal Work Act, WA Equal Pay and Opportunities Act), none of which
  requires a distinct monthly/weekly/daily/contract-rate disclosure category. Adding a third
  member later is a one-line, additive, non-breaking change plus a migration, not a rename — the
  same restraint `TIER0-CHUNK21-SPEC.md`'s own `RecordClassConstants` single starting member
  already used.

**`PermissionConstants`'s ceiling is unchanged at `46` (`ManageApplicationIntegrity`, Chunk 22)
after this chunk** — confirmed before writing any code (Decision 8): `CompensationMin`/`Max`/
`Currency`/`Period` are plain, directly-editable `Job` fields with no dedicated write path of
their own, already covered by `JobController`'s existing `ManageJobs` gate. No new permission, no
`AuditSubjectTypeConstants` change (this chunk touches no audited-subject-type flow).

Declared in `Nullref.HireHub.DataStorage.Domain.Types/Constants.cs`, same as every other
`*Constants` enum in this codebase (per the Chunk 17 location-correction note elsewhere in this
file) — this section is this file's doc-home for it regardless, matching that same precedent.

## Chunk 67a (2026-10-29): new enums

- `AssignmentCancelledByConstants` { Clinician 0, Facility 1, Agency 2 }; `CandidateTimelineEventTypeConstants.AssignmentFellOff = 5`; `AuditSubjectTypeConstants.AssignmentCancellationReason = 20`. Declared in `DataStorage.Domain.Types/Constants.cs`.

## Chunk 67b-1 (2026-10-29): new enums and permission

- `AssignmentEvaluationSourceConstants` { Staff 0, ClientContact 1 }; `DoNotReturnScopeConstants` { Facility 0, Client 1 }; `PermissionConstants.ManageDoNotReturn = 49`; `AuditSubjectTypeConstants.AssignmentEvaluation = 21`. All in `DataStorage.Domain.Types/Constants.cs`.
