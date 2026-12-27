

## `Features/Notification` (M4, mobile inbox)

`INotificationPublisher.Publish(partyIds, type, payload)` only writes `Notification` rows (generic title/body, ids in `DataJson` with `type`, `route`, `tenantSlug`), pre-skips push for parties that switched it off, never throws, and is safe in every host. The trigger points go through `INotificationEvents` (`NotificationEvents`: TicketCreated, MessagePosted, OfferNeedsApproval, OfferExtended, SlotOfferCreated, CandidateActed, StageChanged, FeedbackDue, StalledCandidates): best effort, never throws, called after the originating save. Slices take it as a trailing optional `INotificationEvents?` constructor parameter (null in tests and seeders, DI uses the longest constructor); `IntegrationApplicationService` must keep a single public constructor (IntegrationApi architecture test), so it takes the parameter without a shorter overload. `INotificationService` serves inbox, mark read / read-all and preferences for either side (caller party via `MobileSessionEngine`). Never put a candidate name, compensation or anything clinical in a notification title/body.

## `Features/Pipeline` and the rewritten `MoveStage` (2026-09-21)

**New slice `Features/Pipeline`.** `PipelineService` deliberately has **no stage-delete
operation**: a stage with tickets on it, or with transition rows pointing at it, cannot be
removed without the draft-and-remap migration flow (`FEATURES.md` §5.3), which is a later chunk.
A caller needing deletion is the signal to build that flow, not to improvise one.

`ReorderStages` writes ordinals in two passes with a negative offset in between, because
`(PipelineId, Ordinal)` is uniquely indexed and assigning final values directly would transiently
collide.

**`TicketService.MoveStage` is the one real piece of logic in this chunk.** Contract:

1. Same-stage move is a no-op and writes nothing.
2. The target stage must belong to the ticket's job's pipeline, or the call is rejected.
3. A forward jump writes a synthetic `WasSkipped = true` row for **each** bypassed stage, then
   the real row. All share one `OccurredAt`. Without these, "reached stage N or later" is
   uncomputable and intermediate stage counts are silently inflated — the defect Greenhouse
   documents in its own funnel reporting.
4. A backward move writes exactly one row and **no** skip rows — moving back does not mean the
   candidate un-reached anything.
5. `Ticket.CurrentStageId`/`CurrentStageEnteredAt` are updated in the same `SaveChanges`.

`Create` writes the initial transition with `FromStageId = null`. A ticket without one is
invisible to every cohort report forever, so this is not optional.

**`Delete` removes transitions explicitly** rather than relying on the FK cascade: EF will not
cascade to dependents it is already tracking (it reports the relationship as severed), so the
behaviour would otherwise differ between the in-memory tests and Postgres. Note the comment on
that method — hard-deleting stage history is the wrong long-term behaviour for an ATS and should
become a soft delete with a retention policy and legal-hold check.

**Custom field upsert semantics were preserved** through the move from EAV to jsonb: partial
upsert (absent keys untouched), and an empty value clears the entry **without removing the key**,
so required fields stay discoverable. The dictionary is replaced rather than mutated in place —
EF compares converted-property snapshots, and mutating in place is the classic way to have an
edit silently not persist.

## Chunk 2 — Resource-scoped authorization: `Features/Authorization` (2026-09-21)

**New slice `Features/Authorization/Services/JobAuthorizationService.cs`** — the one place
job-scoped permission logic lives (TIER0-CHUNK2-SPEC.md). `JobService`/`TicketService` and
RestApi's `CheckJobPermissionFilter`/`CheckJobListPermissionFilter` all call through
`IJobAuthorizationService` rather than duplicating any of this:

- **Additive, never subtractive** (spec §0): a caller who already holds a permission tenant-wide
  via `Role.Permissions` is completely unaffected by this chunk — `HasTenantWidePermission` is
  checked first everywhere, as a fast path, and a hit always wins. A `JobRoleActor` grant only
  ever *adds* reach for someone who does **not** hold the tenant-wide permission, scoped to the
  job(s) they're actually on. There is no way for a grant to take permission away.
- **`HasResourcePermission`** resolves a route id that might be a `Job` or a `Ticket` — a Ticket
  resolves to its `Job` via `Ticket.JobId` first, then the same job-scoped check runs. It also
  special-cases `Ticket.AssignedToUserId == callerId`: that alone grants `ViewCandidates` on that
  one ticket, even with zero `JobRoleActor` rows and zero `Role` permissions (the "assigned
  interviewer sees their own ticket" relationship grant, FEATURES.md §3.6) — but grants nothing
  else, and nothing on any other ticket.
- **Confidentiality is layered on top, not folded in.** `HasJobPermission`/`HasResourcePermission`
  say nothing about `IsConfidential` — a caller who passes them can still be denied by
  `CanViewConfidentialJob` separately. `JobService.Get`/`TicketService.Get`/`GetHistory` all check
  both, in that order.
- **Default-deny confidentiality 404s, it does not 403.** A confidential `Job`/`Ticket` a caller
  can't see is nulled out *before* `ThrowIfNotFound` runs, the same shape as "doesn't exist" —
  its existence is itself something to hide. See `JobService.Get`/`TicketService.Get`/
  `TicketService.GetHistory` for the pattern (null the entity, let the existing not-found path do
  the rest, no separate branch).
- **`TicketVisibility`** (`Features/Ticket/Utilities/TicketVisibility.cs`; moved out of `TicketService.ApplyVisibility` in Chunk 52a, which is now a one-line wrapper) is the list-scoping half, shared by `TicketService.ListBoard`/`List` and `BoardSignalsService.ListSignals` so the two see exactly the same tickets: a caller without tenant-wide
  `ViewKanbanBoard` gets `WHERE JobId IN (accessible job ids)` before anything else runs, and
  regardless of that, a ticket whose job is confidential is filtered out unless the caller can see
  confidential jobs. `TicketService.StripConfidentialFields` is the field-level half — it mutates
  `TicketModel.CustomFieldValues` **after** materialisation, once per batch, because dictionary
  key removal isn't expressible in the jsonb `Project()` projection.

**Known gap, not closed this chunk:** `TicketController.Create`/`Update` stayed on the plain
`[HasPermission(EditCandidates)]` rather than `[HasJobPermission]`, because those routes have no
`{id}` segment to resolve a job from before the request body is bound — `CreateTicketModel.JobId`
only exists inside the body. A caller with only a job-scoped grant (no tenant-wide
`EditCandidates`) cannot create or edit tickets on their own job yet. Fixing this needs either a
model-binding-time check or a service-level check inside `TicketService.Create`/`Update` itself,
not just a controller attribute — left as an open item for whichever chunk revisits ticket
creation next.

**Known gap, not closed this chunk:** an applicant who is also an employee at the same tenant
isn't hidden from their own hiring manager — `FEATURES.md` §3.6's internal-applicant case was
explicitly deferred in TIER0-CHUNK2-SPEC.md's scope and is not implemented in any form here.

## Chunk 3 — `Features/Audit`, `Features/Demographic`, and audit coverage on `CandidateService` (2026-09-21)

**New slice `Features/Audit/Services/AuditService.cs`** (`IAuditService`) — the single place
every audited action writes through (TIER0-CHUNK3-SPEC.md §6). `ServiceBase`-derived, ordinary
`TenantContext` access, nothing else. `Log(...)` does a two-phase write: insert with
`Hash = string.Empty` (SequenceNumber isn't known until after that insert), `SaveChangesAsync`,
compute the real SHA-256 hash from the now-known `SequenceNumber` + every other column +
`PreviousHash`, `SaveChangesAsync` again — all inside one transaction with
`SELECT pg_advisory_xact_lock(hashtext(current_schema()));` serializing writes **per tenant
schema** (so tenants never contend with each other), skipped entirely when
`TenantContext.Database.IsRelational()` is false (the EF Core InMemory provider used by
`Services.Core.Tests` has no transactions/raw SQL — see `TenantDataContext/AGENTS.md`'s note on
this same limitation: `SequenceNumber` never auto-increments under InMemory, so
`AuditServiceTests`' ordering assertions work around it rather than relying on it).
`RequestId`/`IpAddress` come off `IUserContextService` (populated once per request by RestApi's
`UserContextMiddleware`), not a direct `IHttpContextAccessor` — this project has zero
ASP.NET Core package references and TIER0-CHUNK3-SPEC.md doesn't add one just for this (see
`Infrastructure/AGENTS.md` for the interface change).

**`CandidateService.Create`/`Update` now take `IAuditService` and log one `AuditEntry` each**,
right after their own `SaveChangesAsync`. **`List`/`Get` do NOT audit at the service layer** —
that coverage is RestApi's `[HasAudited]` action filter instead (see `RestApi/AGENTS.md`), so a
read that never reaches this service (denied earlier by `[HasPermission]`) also never gets
audited, and a read that does reach it gets audited exactly once regardless of how many rows it
returns. `CandidateServiceAuditTests` covers the service-layer half of this split;
**the RestApi-filter half has no test coverage** — this repo has no
`RestApi`/controller-integration test project (the gap `src/AGENTS.md`'s "Known gaps" section
already names), so `[HasAudited]`'s actual behavior on `CandidateController.List`/`Get` is
unverified beyond a build check. Worth prioritizing a minimal controller-test harness before this
pattern spreads to more controllers.

**New slice `Features/Demographic/Services/DemographicDataService.cs`**
(`IDemographicDataService`) — the ONLY code path that constructs a `DemographicDataContext`
(TIER0-CHUNK3-SPEC.md §8). Deliberately does **not** derive from `ServiceBase`/take
`IServiceConfiguration`: its constructor takes `DbContextOptions<DemographicDataContextType>`
directly (a singleton registered in `RestApi/Nullref.HireHub.Hosting/DataContexts/DataContextRegistration.cs`),
`IUserContextService`, and `IAuditService`, and builds its own context the same way
`ServiceConfiguration` builds `TenantContext` for every ordinary service — so no service that
only asks for `IServiceConfiguration` has any constructor path to demographic data at all. Every
`Submit`/`Decline`/`GetAggregates` call is audited via `IAuditService`, written to the **tenant**
schema's `AuditEntry` (not the demographic schema) — this service logs that a demographic
read/write happened, it never reads the audit log itself. `GetAggregates` applies minimum-cell-
size-5 + complementary suppression (`ApplySuppression`, `internal static` — FEATURES.md §8.4):
any group under 5 folds into `"Other"`, and if suppression would leave exactly one group hidden,
the smallest **shown** group folds in too, because showing every group but one next to a known
total lets the hidden one be recovered by subtraction. `DemographicDataServiceTests` covers this
through the public API (seeding real rows via `TestBase.OpenDemographicContext()`), not by
calling `ApplySuppression` directly — there is no `InternalsVisibleTo` from this project into
`Services.Core.Tests`, and adding one just to unit-test one static method wasn't judged worth the
extra surface.

**`TenantSeedDataService.GetCategory()`** — extended for the two new permissions
(`ViewDemographicAggregates`, `ViewAuditLog` → `Administration`). Forgetting this for a new
`PermissionConstants` member doesn't fail loudly — the permission still gets seeded (reflection
over the enum), it just silently lands in the wrong category. `TenantSeedDataServiceTests`'
`Seed_CreatesOnePermissionRowPerPermissionConstantsValue` uses `Enum.GetValues<PermissionConstants>
().Length` rather than a hardcoded count, so it stayed green through this chunk's two additions
without needing a change — keep that pattern for future permission additions.

**`TenantProvisioningService.CreateTenantAsync`** now also calls
`Migrations.Program.MigrateDemographic` right after `MigrateTenant`, so a new tenant gets both
schemas provisioned — **but the demographic schema's initial migration doesn't exist yet** (see
`DemographicDataContext.Migrations/AGENTS.md`), so this call will fail against a real Postgres
until that migration is generated on Windows. Untested against real Postgres this chunk for the
same reason.

### Test suite additions this chunk

`Services.Core.Tests` went from 68 to 78 tests: `AuditServiceTests` (hash-chain write/read
behavior — first-entry-null-`PreviousHash`, second-entry-chains-to-first, actor/anonymous
handling, `Search` filtering), `CandidateServiceAuditTests` (Create/Update write exactly one
entry each; List/Get write zero at the service layer), `DemographicDataServiceTests`
(schema isolation — a `Submit`/`Decline` call writes to the demographic schema and its audit
entry to the tenant schema, never the reverse; suppression rules; row reuse on
Submit-then-Decline). `TestBase` gained a third in-memory database
(`DemographicOptions`/`OpenDemographicContext()`/`GetDemographicService()`) alongside the
existing tenant/admin ones — all three share one connection-string-suffix per test instance so
everything opened from any of them within one test reads/writes the same data.

**Explicitly not covered, and not coverable without new infrastructure:** the
`pg_advisory_xact_lock` concurrent-write serialization itself (needs a real Postgres integration
test — no such harness exists in this repo) and the `[HasAudited]` RestApi filter's actual
runtime behavior (needs a controller/integration test project — also doesn't exist). Both are
named explicitly in `AuditService`'s and `AuditActionFilter`'s own doc comments and in the test
files' class-level doc comments, not silently skipped.

## Chunk 4 — Job vs Opening, effective-dated dimensions (2026-09-21)

**`JobService` gains Opening operations** (`ListOpenings`/`CreateOpening`/`ApproveOpening`/
`RejectOpening`/`CloseOpening`) plus `SetRecruiter`/`GetRecruiterHistory`. `RecordEvent` now
gates its `Opened` event on `Company.RequireOpeningsForJobs`: when true, a Job needs at least one
`Approved` Opening before it can be recorded as Opened. Default `false` — zero behaviour change
until a tenant opts in.

**`TicketService.MoveStage` gains the second gate.** `MoveTicketStageModel.OpeningId` (new,
optional) is resolved and validated only when the target stage's `Kind` is `Hired`: it must
belong to the ticket's own Job, be `Approved`, and be neither already filled nor already closed.
When `Company.RequireOpeningsForHires` is true, `OpeningId` is required; when false, it's
honoured if supplied (best-effort attribution) but never required — additive both ways, same
principle `TIER0-CHUNK2-SPEC.md` established. On success, `Opening.FilledByTicketId`/`ClosedAt`
are set in the **same `SaveChangesAsync`** as the stage-transition row — this must never become
two separate saves, same rule `Ticket.CurrentStageId`/`CurrentStageEnteredAt` already follows.

**Effective-dated dimensions — deliberately two duplicated helpers, not one shared abstraction.**
`JobService.SetRecruiter` and `CandidateService`'s private `WriteSourceHistory` both do the same
five things (load the current open-ended history row if any; no-op if the value hasn't changed;
close the current row; open a new one, backdating `ValidFrom` to the entity's own
`CreatedTimestamp` on a genuine first-ever set; update the cache column) — copy-pasted rather than
factored into a generic `EffectiveDatedHistoryService<TEntity, TValue>`. At two call sites this
buys nothing a generic version wouldn't also need (both dimensions still need their own DbSet,
their own filtered-unique-index, their own model) and would add an abstraction with no second
real use yet. Revisit only once a third dimension actually exists and the copy-paste demonstrably
hurts.

**`CandidateService.Create`/`Update` no longer assign `Candidate.Source` directly.** Before this
chunk they did — a real pre-existing gap this chunk closes, not something `TIER0-CHUNK4-SPEC.md`
called out explicitly (the spec only named a new dedicated `SetSource` method). Leaving `Update`'s
direct assignment in place would have meant the ordinary "edit candidate" flow silently bypassed
history, defeating the point of effective-dating the dimension at all — so both `Create` (when
`model.Source != null`) and `Update` now route through the same private `WriteSourceHistory`
helper `SetSource` itself calls. `WriteSourceHistory` no-ops on an unchanged value, so this adds
no new database writes to the common case of an update that doesn't touch `Source`.

**Bug fix (2026-09-27): the career-site application path never set `Candidate.Source`.**
`AnonymousApplicationService.Submit` created a brand-new `Candidate` for a first-time
applicant but never called anything like `WriteSourceHistory` — unlike `CandidateService.
Create` (`Source` from the caller), CSV import (`"CSV Import"`), and the referral path
(`"Referral"`). Fixed by adding `ICandidateService` as a constructor dependency and calling
`SetSource(candidate.Id, new SetCandidateSourceModel { Source = "Career Site" })` right after
the primary `SaveChangesAsync`, only for a brand-new candidate (`isNewCandidate == true`) —
an existing candidate re-applying keeps whatever `Source` was set at their original creation,
matching the existing precedent that `Source` is only ever set at candidate-creation time.
Deliberately a second, independent `SaveChangesAsync` (via `SetSource` →
`WriteSourceHistory`), the same non-transactional secondary-write pattern this method already
uses for identity verification (Chunk 22) — nothing depends on this being atomic with the
primary Candidate+Ticket save.

### Test suite additions this chunk

`Services.Core.Tests` went from 78 to 102 tests: `JobOpeningTests` (OpeningCode uniqueness,
approve/reject/close, the `RequireOpeningsForJobs` gate on `RecordEvent`),
`JobRecruiterHistoryTests` and `CandidateSourceHistoryTests` (open-on-first-set,
close-and-reopen-on-change, no-op-on-same-value — mirrored across the two dimensions),
`TicketServiceOpeningGateTests` (the `RequireOpeningsForHires` gate on `MoveStage`, every
Opening-validation failure mode, atomic fill-and-hire, and that a non-Hired-kind move ignores the
gate entirely). `TenantSeedDataServiceTests`' permission-count assertion needed no change — it
already asserts against `Enum.GetValues<PermissionConstants>().Length` rather than a hardcoded
number (the pattern `TIER0-CHUNK3-SPEC.md`'s own note asked future chunks to keep).

## Chunk 5 — `Filtering/` (FilterNode's evaluator), `SavedViewService`, `TicketService.List` wiring (2026-09-21)

**New `Filtering/TicketFilterEvaluator.cs`** compiles a validated `FilterNode`
(TIER0-CHUNK5-SPEC.md §6; `FilterNode` itself lives in `Infrastructure`, not here — see that
project's `AGENTS.md` for why) into a LINQ predicate over `Ticket`. Two deliberate, documented
deviations from the spec's literal §6 text, both worth knowing before touching this file:

- **`ITicketFilterEvaluator.Apply` is `async`/`Task<IQueryable<Ticket>>`, not the synchronous
  signature the spec wrote.** A `StageHistory` node cannot be compiled as a correlated `Any()`
  subquery inside the same hand-built `Expression` tree as the rest of the predicate — confirmed
  against the InMemory provider, a manually assembled `Expression.Call(Queryable.Any, ...)`
  closing over the outer `Ticket` parameter produces an untranslatable `NavigationTreeExpression`;
  the equivalent real C#-compiled `context.Set.Any(h => h.TicketId == t.Id)` syntax works fine,
  but this evaluator builds the tree by hand. Each `StageHistory` node is instead resolved
  eagerly — one extra query per node, bounded by `FilterNode.MaxNodeCount` (40) — into a concrete
  `List<Guid>` of matching `TicketId`s, which folds into the rest of the predicate as a plain
  `Contains` check. Chunk 53c's `LicensedIn` node is resolved the same way (see the Chunk 53c section).
- **`StageHistory` deliberately does not exclude `WasSkipped` rows.** "Was this ticket ever in
  stage X" (a saved-view filter question) is a different question from "did the funnel actually
  pass through stage X" (§3.2's conversion-counting rule; see `MoveStage`'s notes above). Don't
  copy this method's query shape into a future reporting/funnel chunk assuming it excludes
  skips — it doesn't, on purpose.

The evaluator assumes its `FilterNode` is already validated (`TicketListQueryModel`/`SavedView`
both validate on the way in per CONVENTIONS.md A5) and will throw on a malformed tree rather than
a friendly `RequestValidationException`.

**New `Features/SavedView/Services/SavedViewService.cs`** — ownership, not a permission, gates
`Update`/`Delete` (spec §0 Decision 7): every user may `Create`/`List`/`Get` their own views and
any `Tenant`-shared view; only `OwnerUserId` may rename, edit, delete or reshare their own. A
caller naming someone else's view (or a `Private` view they don't own) gets the same
not-found-shaped response `TicketService.Get` already uses for a confidential job
(TIER0-CHUNK2-SPEC.md) — never a distinguishable 403 that would confirm the view exists and
belongs to someone else. **Correction (Chunk 6, 2026-09-21):** this line originally said
"`KeyNotFoundException`-shaped," which is wrong for `TicketService.Get` specifically —
`Get` uses `ThrowIfNotFound()`, which throws `Nullref.Common.ModelBases.Exceptions.
EntityNotFoundException`, not `System.Collections.Generic.KeyNotFoundException`. Only
`SavedViewService.Get`/`GetOwned` themselves throw the literal `KeyNotFoundException` (direct
`throw new KeyNotFoundException(...)`, not `ThrowIfNotFound()`) — the two happen to be
different exception types that both 404-shape the same way at the point nothing currently
catches either of them (see `src/AGENTS.md`'s Known Gaps and `RestApi/AGENTS.md`'s Chunk 6
section for why that matters).

**`TicketService.List` wiring** (spec §8): `TicketListQueryModel.FilterAst`/`SavedViewId` are
mutually exclusive (`IValidatableObject`, since the model already derives from `PagingModel` and
can't also derive from `AbstractValidatableModel` — CONVENTIONS.md A5's second branch). The
resolved `FilterNode` — either the ad-hoc `FilterAst` or a `SavedView`'s stored one — is applied
via `_filterEvaluator.Apply(...)` immediately after the existing `AssignedTo`/`StageId`/
`StageKind` ad-hoc `Where`s and before `OrderByDescending`, so it's `AND`ed with them and with
`ApplyVisibility`'s row-level scoping — the AST narrows, never widens, past what visibility
already allows. A `SavedViewId` naming a view that doesn't exist, or isn't visible to the caller,
throws `ArgumentException` (matching the spec's own pseudocode) rather than silently ignoring it.

### Test suite additions this chunk

New `Filtering/FilterNodeTests.cs` (24 cases — depth/size cap, every per-`NodeType` shape
mismatch, `Value`-doesn't-parse-as-field-type), `Filtering/TicketFilterEvaluatorTests.cs` (16
cases — every `FilterOperatorConstants` value, both `StageHistoryModeConstants` values including
the not-excluding-`WasSkipped` case, `And`/`Or`/`Not` composition at depth > 1),
`Features/SavedView/Services/SavedViewServiceTests.cs` (9 cases — ownership enforcement on
`Update`/`Delete`, `ShareScope` visibility on `Get`/`List`), plus new cases in
`TicketServiceTests` for `FilterAst`, `SavedViewId`, a tenant-shared view owned by someone else,
a nonexistent/invisible `SavedViewId`, and both-supplied.


## Chunk 6 — `Features/PublicCareerSite`, `JobService.Update`, `CompanyService.Update`'s missing `.Validate()` (2026-09-21)

**New slice `Features/PublicCareerSite/Services/PublicCareerSiteService.cs`**
(`IPublicCareerSiteService`) — `ListJobs`/`GetJob`/`GetCompany`/`GetFeedXml`, the read side of the
anonymous career site (TIER0-CHUNK6-SPEC.md). **Deliberately does NOT take an explicit `tenantId`
parameter on any method, unlike what the spec's §4 literally specified (Decision 6).** Confirmed
during implementation that `AddHireHubDataContexts` already registers `TenantDataContextType` as
**transient**, resolving a fresh context on every injection by reading
`IUserContextService.TenantId` at that moment — that's the entire mechanism that makes ordinary
`ServiceBase`/`TenantContext` access "just work" for every other service in this codebase, and the
new `PublicTenantResolutionMiddleware` (`RestApi/AGENTS.md`) sets that same ambient `TenantId` for
an anonymous request exactly the way the existing JWT-claim path sets it for an authenticated one.
So `PublicCareerSiteService` derives from `ServiceBase` like everything else and uses
`TenantContext` normally — simpler and consistent, not a special case. It does inject
`AdminDataContextType adminContext` directly (same documented pattern `ServiceBase`'s own doc
comment describes for "a service that also needs the Admin DB"), because `GetFeedXml` needs the
tenant's `Slug` for building each job's public URL, and `Slug` lives in the Admin DB, not the
tenant schema.

`VisibleJobsQuery()` is the one place the visibility rule lives: `x.IsPosted && x.IsOpen &&
!x.IsConfidential` — see `TenantDataContext/AGENTS.md`'s `IsPosted` note for why `IsPosted` is
checked independently of `IsOpen` rather than assumed. `GetJob` throws via
`job.ThrowIfNotFound(nameof(GetJob))`, same not-found shape every other service uses — but note
`RestApi/AGENTS.md`'s Chunk 6 section: there is no global handler that turns that exception into a
404, so the controller catches it locally.

`GetFeedXml` builds a generic Indeed-schema XML document (`<source><job>...`) — title, a
synthetic `referencenumber`, the job's public URL (`{PublicSiteBaseUrl}/careers/{slug}/jobs/
{id}`, `PublicSiteBaseUrl` from `IConfiguration`), company name, `city` (from `Job.Location`,
unparsed — no address model exists), and `description`. Real per-board push integrations
(Indeed/LinkedIn/ZipRecruiter partner APIs) are out of scope — this is one pull feed any
aggregator can point at, not an integration with any specific partner's push API; partner
agreements are a product/BD decision, not something this chunk can build regardless.

**New `Features/Tenant/Utilities/SlugGenerator.cs`** — pure static helper,
`Base(value, maxLength)`/`WithSuffix(baseSlug, suffix, maxLength)`. See
`AdminDataContext/AGENTS.md` for the generation scheme and why `Tenant.Slug` is immutable once
set. `TenantProvisioningService.GenerateUniqueSlug` (new private method) loops
`SlugGenerator.WithSuffix` against `AdminContext.Tenant.AsNoTracking().AnyAsync(...)` until it
finds a free slug — no advisory-lock serialization (same reasoning `Opening.OpeningCode`'s Chunk 4
note gives: a duplicate under a rare concurrent-create race is a retryable unique-constraint
violation, not a broken evidentiary chain).

**`JobService` gains `Update`** (`UpdateJobModel`: `Title`/`Description`/`Location`) — closes a
real, pre-existing gap this chunk's `Description`/`Location` fields would otherwise have made
worse: before this chunk `Job` had no update path at all (create, then append lifecycle events
only), so there was no way for a tenant to ever set or change these new fields after creation.
`Update` calls `model.Validate()` first (CONVENTIONS.md A5) and touches only those three
columns — `IsOpen`/`IsPosted`/`RecruiterUserId`/everything event-driven stays untouched, on
purpose, so this can't be used as a backdoor around `RecordEvent`'s state machine.

**`CompanyService.Update` was missing `model.Validate();` as its first line** — a pre-existing gap
(CONVENTIONS.md A5 requires it), found while adding `PrimaryColorHex`'s hex-format validation:
without the call, that new `UpdateCompanyModel.Validate()` override (custom `ValidationResult` for
a malformed `#RRGGBB` value) would silently never run. Fixed by adding the call; both the
new-entity and existing-entity branches of `Update` now also set the four new branding fields.

### Test suite additions this chunk

New `Features/Tenant/Utilities/SlugGeneratorTests.cs` (slugification, fallback-to-`"tenant"`,
truncation, `WithSuffix`), new cases in `JobServiceTests` (`Create_SetsDescriptionAndLocation`,
`Update_ChangesTitleDescriptionAndLocation_ButNothingElse`, `RecordEvent_Posted_SetsIsPostedAndPostedAt`,
a `Theory` over `Closed`/`Cancelled`/`Filled` confirming each clears `IsPosted`,
`RecordEvent_Opened_DoesNotImplyPosted`), new `Features/Company/Services/CompanyServiceTests.cs`
(`Update_SavesBrandingFields`, a `Theory` of malformed hex strings confirming rejection,
`Update_AllowsANullPrimaryColorHex`), and new
`Features/PublicCareerSite/Services/PublicCareerSiteServiceTests.cs` (the full
`IsPosted`/`IsOpen`/`IsConfidential` visibility matrix, not-found on a hidden or nonexistent job,
company branding passthrough, feed XML well-formedness and escaping). Existing
`TenantProvisioningServiceValidationTests` needed a one-line fix (`Slug` is now `[Required]`, so
its hand-built `Tenant` fixture needed one).

## Chunk 7 — `Features/Application/` (2026-09-21)

**Three services, deliberately not one**, each with a different caller/trust boundary
(TIER0-CHUNK7-SPEC.md §0/§5–§8):

- **`JobQuestionService`** — authenticated, `ManageJobs`-gated, per-job screener-question CRUD.
  `Add` is idempotent on a duplicate `(JobId, CustomFieldId)` (same idempotency shape
  `JobService.CreateActor` already established for a duplicate grant — returns the existing row
  rather than throwing) and rejects a 26th question (`MaxQuestionsPerJob = 25`, Decision 2).
  `Reorder` copies `PipelineService.ReorderStages`'s exact two-pass negative-offset technique
  against `(JobId, DisplayOrder)`, for the same reason: that column pair is uniquely indexed, so
  writing final ordinals directly would transiently collide with whichever question still holds
  the target value.
- **`AnonymousApplicationService`** — anonymous, ambient `TenantContext` (Decision 3, no explicit
  `tenantId` parameter, same post-Chunk-6-correction shape `PublicCareerSiteService` uses). The
  one genuinely complex method is `Submit`; see the de-duplication rule below. `GetQuestions` and
  `Submit`'s re-check both reuse `PublicCareerSiteService.VisibleJobsQuery`'s predicate, now
  factored out into `Features/PublicCareerSite/Utilities/PublicJobVisibility.IsVisible` — the
  first real duplication of that specific rule, so it moved rather than being copy-pasted a
  second time.
- **`LocalDiskResumeStorageService`** — no permission gate at all (it's called from both the
  anonymous upload action and the authenticated `GetResume` action; the *controller* actions gate
  access, this service just stores/retrieves bytes). A stated placeholder (Decision 7) — content
  in a flat directory named by a fresh server-generated `Guid`, content type in a `.meta` sidecar,
  no database table. `Read` returns `null` rather than throwing for both an unknown key and a
  malformed one (a defensive `Guid.TryParseExact` check, not a reaction to a real path-traversal
  attempt found anywhere — `storageKey` only ever originates from this service's own `Store`
  output today).

**Why `Submit` doesn't call `ITicketService.Create` or `ICandidateService.Create`:** neither
existing method's model has a way to express "atomically create the Candidate and the Ticket in
one `SaveChangesAsync`," and splitting this into two separate saves would reintroduce exactly the
two-phase-write risk `JobService.MoveStage`'s Chunk 4 note already warns against. `Submit` builds
the `Candidate` (if new) + `Ticket` + its initial `TicketStageTransition` by hand, add()s all
three to one `TenantContext`, and calls `SaveChangesAsync` once.

**The de-duplication rule (Decision 4), exactly as implemented:** a non-null `Email` is matched
case-insensitively against `Candidate.Email`; a match with a *live* `Ticket` on the same `Job`
("live" = current stage's `Kind` is `Active` or `OnHold` — `Hired`/`Rejected`/`Withdrawn` are
terminal) rejects with `InvalidOperationException` (409-shaped at the controller, same "business
rule rejection, not a not-found" precedent `TicketServiceOpeningGateTests` already established for
this exception type); a match with no live ticket reuses the existing `Candidate` and creates a
new `Ticket`; no match, or a null `Email`, always creates a new `Candidate`. This rule applies
**only** to this public path — `TicketService.Create` (internal, staff-facing) is untouched and
still allows a staff member to knowingly open a second `Ticket` for someone.

**Why required-ness is enforced only here (Decision 6):** `CustomField.IsRequired` has existed
since Chunk 1 as a flag nothing ever read. `Submit` is the first and only call site that reads it
(via each job's `JobCustomField.IsRequiredOverride ?? CustomField.IsRequired`), and only because
it's the one call site representing an actual applicant filling out an actual form —
`TicketService.Create`/`Update` (a recruiter manually entering a candidate) has no reason to be
blocked by a flag meant for a public form, and making it retroactively load-bearing there would be
an unrequested breaking change to the internal tool.

**Required-question enforcement can't be a pure model `IValidatableObject` check** — it needs the
job's own question list, which isn't available to `SubmitApplicationModel.Validate()` in
isolation. It runs inside `Submit`, immediately after `model.Validate()`, the same two-step shape
`TicketService.List`'s `SavedViewId` resolution already uses for a check needing data beyond the
model itself.

**The visibility re-check (step 2 of `Submit`) uses the identical predicate `GetQuestions` uses**,
and rejects with the same not-found shape a nonexistent job gets — never a distinguishable
"closed since you loaded the form" message, which would leak that the job existed and changed
state.

### Test suite additions this chunk

`Services.Core.Tests` went from 198 to 233 tests: `JobQuestionServiceTests` (Add's next-ordinal
assignment, idempotent duplicate-add, effective-`IsRequired` resolution including the
duplicate-add-doesn't-apply-a-new-override edge case, the 25-question cap, Remove's job-scoping,
Reorder's collision-free rewrite and incomplete-list rejection), `AnonymousApplicationServiceTests`
(GetQuestions ordering/visibility, every de-duplication combination — new email, matching email
with no live ticket, matching email with a live ticket, matching email after the first ticket
reaches a terminal stage, null email always creates new — required-question rejection/acceptance,
the visibility re-check on `Submit` for every posted/open/confidential combination, the initial
`TicketStageTransition`'s `ActorUserId == null`/`IsAutomated == true`, first-pipeline-stage
placement, resume key/filename persistence onto `Candidate`, funnel-event batch writes and the
25-event cap both over and at the limit), `LocalDiskResumeStorageServiceTests` (byte/content-type
round-trip, distinct server-generated keys, null on an unknown or malformed key, fail-fast
constructor on missing `ResumeStoragePath`). The throwaway `AnonymousWriteRiskTests.cs`
(TIER0-CHUNK7-SPEC.md §2's pre-flight check) was deleted once these real tests existed, per its
own doc comment — see `TenantDataContext/AGENTS.md`'s Chunk 7 section for what it found.

## Chunk 8 — `ResumeParsingService`, candidate timeline/notes/tags, staff resume upload (2026-09-21)

**Pre-flight confirmed the resume-parsing engine works cleanly in this environment** — the single
biggest flagged risk in TIER0-CHUNK8-SPEC.md §2, mirroring Chunk 7's own biggest-risk pattern.
Before writing `ResumeParsingService`'s real body, a throwaway harness restored
`Nullref.Docuparse.Models`/`.Parsing` for the first time against this solution and called
`Nullref.Docuparse.Parsing.ResumeDocumentParser.Default.Parse` against both a plain `.txt` sample
and a real `.pdf` sample: both returned a fully populated `ResumeStandardItem.PersonalData`
(GivenName/FamilyName/Email/Phone all extracted correctly) in well under a second, with no
exception, no hang, and — confirmed by grepping the decompiled assemblies for `HttpClient`/
`WebRequest` call sites, per the spec's own research — no network call. **One real gotcha found
during the pre-flight, not in the spec:** the harness first threw
`FileNotFoundException: ... Nullref.Common.ModelBases, Version=2026.826.2040.0 ...` — `Nullref.
Docuparse.Parsing` has its own transitive dependency on an older `Nullref.Common.ModelBases`
build than this solution's centrally-pinned `2026.906.1725`. This turned out to be harmless once
the solution's own `Nullref.Common.ModelBases` package reference was present in the same output
folder (unsigned assemblies resolve by simple name under .NET's default `AssemblyLoadContext`,
not by exact version) — confirmed by a second harness run with a real `PackageReference` to both
packages side by side, which parsed cleanly. **Not a spec deviation, but worth recording**: no
`Directory.Packages.props` conflict or explicit downgrade/override was needed; the newest pinned
`Nullref.Common.ModelBases` version wins and Docuparse is content with it. **The real
implementation was written, not the null-stub fallback** — Decision 3's fallback path was not
needed this chunk.

**New `Features/Application/Services/ResumeParsingService.cs`** (`IResumeParsingService`) —
constructor-injects `Nullref.Docuparse.Parsing.IResumeDocumentParser` (registered by
`services.AddDocuparse()` in RestApi's `Program.cs`), never the static `ResumeDocumentParser.
Default` singleton directly, so a fake can stand in for tests (see `ResumeParsingServiceTests`,
which actually uses the real `ResumeDocumentParser.Default` for its happy-path case, since the
pre-flight already proved it works — a fake is only needed by `CandidateService`'s own tests,
which don't want to exercise the real SDK on every run). `Parse` checks `CanParse` first, wraps
the real call in `try`/`catch` logging at `Warning` and returning `null` on any failure — never
throws to its caller (Decision 3). Only `FirstName`/`LastName`/`Email`/`Phone` are projected
(Decision 2); `MiddleName` is dropped, `WorkHistory`/`Education`/`Skills`/etc. are never touched.

**New `Features/Application/Utilities/ResumeUploadConstraints.cs`** — the content-type allow-list
(`application/pdf`/`.msword`/`.wordprocessingml.document`) and 10 MB size cap, extracted from
where `PublicApplicationController` (Chunk 7) had them inlined as `private static` members, so
the new staff-facing `CandidateController.UploadResume` action reuses the exact same values
rather than a second copy that can drift (TIER0-CHUNK8-SPEC.md §2's own "verify before writing
any code" item).

**`CandidateService` gains `AddTag`/`RemoveTag`/`AddNote`/`GetNotes`/`GetTimeline`/`UploadResume`**
(§7), and its constructor grows to also take `IResumeStorageService`, `IResumeParsingService`,
`IJobAuthorizationService` (the last only used by `GetTimeline`). Every existing call site that
constructs a `CandidateService` directly (the `MockData.TestHarness` console app, plus every
Candidate-feature test's `BuildService()` helper) needed updating for the wider constructor — a
mechanical propagation, not a design change; the harness never calls `UploadResume`, so its own
`IResumeStorageService`/`IResumeParsingService` instances are throwaway/config-minimal (see that
project's `Program.cs`).

- **`AddTag`/`RemoveTag` idempotency (Decision 9/10):** adding an already-present tag (case-
  sensitive) or removing an absent one is a no-op success, mirroring `JobService.CreateActor`'s
  duplicate-grant precedent. The 20-tag cap is checked only on a genuinely new tag — re-adding an
  existing tag succeeds even when the candidate is already at the cap, since Decision 9's
  duplicate-add rule takes priority. The list is replaced wholesale on every mutation (`entity.Tags
  = [.. entity.Tags, tag]`), never mutated in place — `TicketService`'s own doc comment on the
  equivalent jsonb `CustomFieldValues` case already warns that EF compares converted/array-column
  snapshots and an in-place mutation is the classic way to have an edit silently not persist.
- **`AddNote`/`AddTag`/`RemoveTag` call NO `IAuditService.Log`** (Decision 14) — only `Create`/
  `Update`/the new `UploadResume` do. This is a deliberate, spec-mandated asymmetry, not an
  oversight: adding a tag or note is the same class of action `Update`'s existing audit coverage
  already represents at the whole-candidate level, and per-field/per-note audit granularity isn't
  asked for by any decision here.
- **`GetTimeline` deliberately never reads `AuditEntry`** (Decision 6) — **this directly
  contradicts `FEATURES.md` §4's own suggested implementation** ("Timeline is assembled from §3.2
  + §3.8"), and is flagged prominently here per the spec's own "stop and tell" instruction, though
  it was resolved as a straightforward permission-boundary call rather than escalated: `AuditEntry`
  sits behind the separate `ViewAuditLog` permission specifically so "who looked at this candidate"
  stays narrower than "can view this candidate at all," and folding it in would also make the
  timeline absurdly noisy (every `View`/`ListView` read logs a row). The timeline instead merges,
  per candidate: one `Created` event (`Candidate.CreatedTimestamp`); one `SourceChanged` event per
  `CandidateSourceHistory` row (`ValidFrom`); and, per `Ticket` the candidate has, one `Applied`
  event (the ticket's initial, `FromStageId == null` transition) plus one `StageChanged` event per
  later non-`WasSkipped` `TicketStageTransition` — `WasSkipped` rows are excluded on purpose, same
  reasoning `MoveStage`'s own doc comment gives (synthetic bookkeeping for funnel counting, not a
  real human move). Confidentiality is enforced **identically to `TicketService.GetHistory`** — a
  ticket on a job the caller can't see (`IJobAuthorizationService.CanViewConfidentialJob`)
  contributes nothing, silently, not a distinguishable partial result.
- **`UploadResume` stores then parses independently** (Decision 3/4) — a parse failure can never
  undo or block a store that already succeeded; `ResumeUrl`/`ResumeFileName` are persisted and
  `IAuditService.Log`'s `Update` entry is written regardless of whether `ParsedFields` came back
  null. This closes the real Chunk-7 gap where only `AnonymousApplicationService.Submit` could
  ever set those two `Candidate` fields — confirmed, per the spec's own verify-first item, that
  `CandidateService.Create`/`Update` genuinely never touched `ResumeFileName` before this chunk.

**`PublicApplicationController.UploadResume`** (RestApi) now also calls `IResumeParsingService.
Parse` right after `IResumeStorageService.Store` succeeds and returns `ParsedFields` in its
existing `UploadResumeResponse` — purely additive (Decision 5), no route/method/existing-field
change. `Program.cs` now calls `builder.Services.AddDocuparse()` once, alongside every other
service registration.

### Test suite additions this chunk

`Services.Core.Tests` went from 233 to 267 tests: `ResumeParsingServiceTests` (a REAL parse via
`ResumeDocumentParser.Default` — the pre-flight already proved it works — plus unsupported-
extension-returns-null and malformed-bytes-for-a-supported-extension-doesn't-throw, both
regardless of that finding per Decision 3), `CandidateTagTests` (idempotency both directions,
case-sensitivity, the 20-tag cap and its duplicate-add exception, trim/`MaxLength` enforcement,
`Update` not wiping existing tags), `CandidateNoteTests` (author attribution from
`UserContextService.UserId`, trimming, empty-body rejection, oldest-first ordering, zero
`AuditEntry` rows written), `CandidateTimelineTests` (every event source, `WasSkipped` exclusion,
confidential-job exclusion and the JobRoleActor-grant override, chronological ordering) —
**one implementation-time gotcha found while writing these**: seeding a `Ticket` on a
confidential job as the *same* no-permission caller the test later checks fails, because
`TicketService.Create` itself calls `TicketService.Get` right after creating, which applies the
identical confidentiality check — a caller who can't see a confidential job can't even see the
ticket they just created on it. Fixed by seeding as `SignInAsAdmin()` first, then switching to
the test's actual no-permission/granted caller before calling `GetTimeline` — not a
`CandidateService`/`TicketService` bug, just a fixture-ordering detail worth recording for the
next test that seeds fixtures on a confidential job. `CandidateResumeUploadTests` (persists both
`ResumeUrl`/`ResumeFileName`, returns `ParsedFields` on a successful fake parse, still succeeds
with `ParsedFields == null`, writes exactly one `Update`-action `AuditEntry`, throws on an unknown
candidate).

## Chunk 9 — `Features/Email/`, the `MoveStage` OutcomeReason gate, and the audit-boundary decision (2026-09-21)

**New slice `Features/Email/{Models,Services,Utilities}`** (TIER0-CHUNK9-SPEC.md), split three
ways deliberately, not folded into one service:

- **`EmailTemplateService`/`OutcomeReasonService`** — plain CRUD, `ManageOutcomeReasons`-gated at
  the controller. `SaveEmailTemplateModel.Validate()` enforces the fixed four-token allow-list via
  a small shared static, `Features/Email/Utilities/EmailTemplateTokens` (`Allowed` array +
  `FindDisallowedTokens`) — extracted here specifically so `EmailTemplateService`'s save-time
  check and `TicketEmailService`'s ad-hoc-send defensive re-check (below) can never drift apart.
  `OutcomeReasonService.Delete` is the one real `Restrict`-backed check this chunk adds (rejects
  if referenced by any `TicketStageTransition.OutcomeReasonId`); `EmailTemplateService.Delete`
  deliberately has no equivalent check — see `TenantDataContext/AGENTS.md`'s Chunk 9 section for
  why (both FKs pointing at `EmailTemplate` are `SetNull`, so there's nothing to guard against).
- **`IEmailSender`/`LoggingEmailSender`** — a stated placeholder (Decision 8), same "no real
  vendor decision made here" restraint `LocalDiskResumeStorageService` already established for
  resume storage. Writes `{EmailOutboxPath}/{guid}.txt` (`To: ...\nSubject: ...\n\n{body}`) and
  logs at `Information`. Fails fast at first use if `"EmailOutboxPath"` is empty/unset, the exact
  same `?? throw` shape `LocalDiskResumeStorageService` uses for `"ResumeStoragePath"`. Unlike
  `IResumeParsingService.Parse`'s best-effort SDK-failure swallowing, a failed send here is not
  caught — a real operational problem worth surfacing, not a best-effort feature.
- **`IEmailRenderingService`/`EmailRenderingService`** — pure string substitution, no
  `IServiceConfiguration`/database access of its own, deliberately kept separate from
  `TicketEmailService` (which does the loading/orchestration) so it stays small and trivially
  unit-testable on its own. Has two overloads: `Render(EmailTemplate, ...)` for a saved template,
  and `Render(string subject, string body, ...)` for `TicketEmailService`'s ad-hoc-send case where
  there's no `EmailTemplate` entity to pass in — both funnel through the same substitution logic.
  An unknown `{{...}}` left in text (shouldn't be reachable given save-time validation, but
  rendered defensively anyway) is simply left as literal text, never throws.
- **`ITicketEmailService`/`TicketEmailService`** — `List(ticketId)` (same 404-shaped
  confidentiality rule `TicketService.GetHistory` already uses — returns `[]` for a ticket on a
  job the caller can't see, not an error) and `Send(ticketId, model)`: loads Ticket→Job (same
  confidentiality check `TicketService.Get` uses, nulling the entity and letting
  `ThrowIfNotFound` do the rest rather than a distinguishable 403) →Candidate; rejects if
  `Candidate.Email` is null/empty (`InvalidOperationException`, a clear rejection, not a silent
  no-op); resolves Subject/Body either from a named `EmailTemplate` (rendered via
  `IEmailRenderingService`) or ad hoc (re-validated against `EmailTemplateTokens` — reused, not
  duplicated); calls `IEmailSender.Send`; writes one `TicketEmail` row
  (`SentByUserId = UserContextService.UserId`, `SentAt = DateTime.UtcNow`); calls
  `IAuditService.Log` (see the audit-boundary note below).

**Audit boundary decision, corrected during implementation — read `TIER0-CHUNK9-SPEC.md`
Decision 12 for the full record:** `TicketEmailService.Send` logs against
`AuditSubjectTypeConstants.Candidate` with the candidate's own `Id`, not the ticket's. The spec's
original stated reason for this ("`Ticket` doesn't exist in `AuditSubjectTypeConstants` today")
was checked at this chunk's own §2 pre-flight and found to be **false** — `Ticket = 2` already
exists there, unused by any call site before or after this chunk. The outcome (`Candidate`, not
`Ticket`) is unchanged, but the real reason is a principled one: this codebase's audit discipline
(Chunk 3's original scoping, Chunk 8's `CandidateService.Create`/`Update`/`UploadResume`
precedent) keys every audited action to *the person something happened to or about*, not to
whatever transient container the action passed through. Worth knowing if a future chunk is
tempted to add the "obvious" `AuditSubjectTypeConstants.Ticket` audit call somewhere — that member
staying unused is deliberate, not an oversight.

**`TicketService.MoveStage` gains the OutcomeReason gate** (Decision 2/§7), alongside the
pre-existing Opening-on-Hired gate from Chunk 4 — read straight from the real method body before
adding this, per the spec's own §2 instruction, not paraphrased from this file. The two gates are
independent (Decision 11): a stage has exactly one `Kind`, so in practice at most one is ever
active per call. Mirrors the Opening gate's exact exception-throwing style —
`InvalidOperationException` for "a required value wasn't supplied" (missing `OutcomeReasonId` on
a Rejected-kind move), `ArgumentException` for "the supplied value doesn't fit" (wrong `StageKind`
on the referenced reason, or an `OutcomeReasonId` supplied on a target that forbids one). The
resolved `OutcomeReasonId` is written onto the transition row in the same `SaveChangesAsync` the
move already uses — including onto the real (non-skip) row when a forward jump also writes
synthetic `WasSkipped` rows, never onto those synthetic rows themselves.

**Known gap, restated, not newly introduced:** `TicketController`'s new
`POST /tickets/{id}/emails` action stays on plain `[HasPermission(EditCandidates)]`, same
reasoning `Create`/`Update` on that controller already have (no route `{id}` segment exists to
resolve a job scope from... actually there IS an `{id}` here, but the send action reuses the
existing `EditCandidates` gate per the spec's own Decision 10 rather than introducing
`[HasJobPermission]` for one new action — a caller with only a job-scoped grant and no tenant-wide
`EditCandidates` cannot send an email on their own job's tickets yet, the exact same category of
gap this file's Chunk 2 section already documents for `Create`/`Update`.

### Test suite additions this chunk

`Services.Core.Tests` went from 267 to 310 tests: `TicketServiceOutcomeReasonGateTests` (every
branch — missing-on-Rejected rejects, wrong-`StageKind`-on-Rejected rejects, nonexistent-reason
rejects, valid-on-Rejected succeeds and records it, optional-on-Withdrawn both with and without a
reason, wrong-`StageKind`-on-Withdrawn rejects, forbidden-on-other-`StageKind` rejects,
coexistence with the pre-existing Opening gate on a Hired-kind move is unaffected),
`EmailTemplateServiceTests`/`OutcomeReasonServiceTests` (CRUD, token-allow-list rejection naming
the offending token, duplicate-name rejection, `StageKind` restriction, the `Restrict`-vs-no-op
delete-check asymmetry between the two services), `EmailRenderingServiceTests` (every token
substitutes, both the `EmailTemplate` and ad-hoc-string overloads, an unknown token left as
literal text doesn't throw), `TicketEmailServiceTests` (template-based and ad-hoc send-and-log
round trips including the one `AuditEntry` written, ad-hoc unknown-token rejection, no-email-on-
file rejection, unknown-ticket rejection, `List` ordering and the empty-for-invisible-ticket
case), `LoggingEmailSenderTests` (expected `.txt` file content, a distinct file per call, fail-fast
constructor on missing `EmailOutboxPath`).


## Chunk 10 — `Features/Interview/` slice (2026-09-21)

Three-way split (TIER0-CHUNK10-SPEC.md §5/§6), mirroring the `Features/Email/` slice's own
services/models/utilities shape from Chunk 9:

- **`InterviewSchedulingService`** — staff-facing `List`/`Create`/`Update`/`Cancel` over
  `InterviewPanel`. Loads the ticket/job with the same confidentiality-aware pattern
  `TicketEmailService.Send` already established (a caller who can't see the job can't schedule its
  interviews either). Validates every participant via the shared `InterviewParticipantValidator`
  (Decision 3). `Update` replaces the participant set wholesale rather than diffing adds/removes
  — simpler and safer for this small collection.
- **`InterviewSlotOfferService`** — staff-facing CRUD over `InterviewSlotOffer` plus the public,
  token-keyed `GetByToken`/`SelectSlot`. `SelectSlot` **delegates panel creation to
  `IInterviewSchedulingService.Create`** rather than duplicating its participant-loading/
  calendar-sync logic, per the spec's own §6 instruction — it marks the chosen option
  `WasSelected`, calls `Create` with the offer's stored `ParticipantUserIds` and the option's
  `Start`/`End`, sets the new panel's `InterviewSlotOfferId` back to this offer, and marks the
  offer `Fulfilled`. `GetByToken`/`SelectSlot` collapse "wrong token", "cancelled", "already
  fulfilled", and "expired" into the exact same not-found result — an anonymous caller must never
  be able to distinguish which reason a link failed for.
- **`ICalendarSyncService`/`NoopCalendarSyncService`** — the third stated placeholder in this
  codebase, after `LocalDiskResumeStorageService` (Chunk 7) and `LoggingEmailSender` (Chunk 9), and
  notably the simplest: it needs no configuration at all, makes no network call, and produces no
  artifact a test can inspect — it only logs and returns.

**Shared utilities, not duplicated per service (spec §6's own instruction):**
`InterviewParticipantValidator.Validate` (the `JobRoleActor` query checking Decision 3's
Interviewer/HiringManager-only rule, throwing `ArgumentException` naming the first offending
`UserId`) is called by both `InterviewSchedulingService.Create`/`Update` and
`InterviewSlotOfferService.Create`. `InterviewSlotOfferTokenGenerator.Generate` (256 bits via
`RandomNumberGenerator.GetBytes(32)`, URL-safe base64) is called only by
`InterviewSlotOfferService.Create`, generated once, never rotated.

**Create-vs-Update/Cancel audit-logging asymmetry (Decision 11), stated plainly so it doesn't read
as an oversight:** `InterviewSchedulingService.Update` and `.Cancel` each call
`IAuditService.Log` (`AuditSubjectTypeConstants.Candidate`, the ticket's `CandidateId`,
`AuditActionConstants.Update`, `DataClassConstants.Recruiting`,
`PurposeCodeConstants.RoutineRecruiting`) — the same call shape `TicketEmailService.Send` already
uses. `.Create` does **not** audit — creating a panel or an offer is a first-time, lower-risk
event; only a change to an already-confirmed plan (reschedule, cancel) is judged worth a log
entry. `InterviewSlotOfferService.Create`/`Cancel` are not audited at all (the spec's Decision 11
scopes the audit call to `InterviewSchedulingService` only).

No new `PermissionConstants` this chunk (Decision 9) — every new service method is gated at the
controller, reusing `EditCandidates`/`ViewCandidates` exactly as `TicketEmailService` already is.

**Post-implementation fix (2026-09-21, found in review):** the first cut of
`InterviewSlotOfferService.SelectSlot` called `InterviewSchedulingService.Create` directly.
`Create`'s confidentiality gate (`LoadVisibleTicketAndJob`) is keyed on the *caller's* UserId via
`IJobAuthorizationService.CanViewConfidentialJob` — fine for a staff caller, but `SelectSlot`'s
real caller is the anonymous public candidate (`UserContextService.UserId == Guid.Empty`, no
`JobRoleActor` grant of any kind), so this silently broke self-scheduling for every confidential
job's ticket: `SelectSlot` would 404 as if the ticket didn't exist, for a candidate holding a
perfectly legitimate offer `Token` a staff member gave them. `Job.IsConfidential` controls which
**staff members** may see a job; it has nothing to do with whether the one candidate a staff
member already created this specific offer for may confirm their own interview — the same
reasoning `AnonymousApplicationService`'s candidate-facing flow already follows (it never
re-applies a staff confidentiality check to a candidate's own application).

Fixed by adding **`IInterviewSchedulingService.CreateFromSelfScheduling`** — same body as
`Create`, routed through a shared private `CreateCore(ticketId, model, skipConfidentialityCheck,
callerName)`, but loading the ticket/job via a new `LoadTicketAndJob` helper with **no**
confidentiality gate at all, instead of `LoadVisibleTicketAndJob`. `SelectSlot` now calls
`CreateFromSelfScheduling`, not `Create`. `TicketController`'s staff-facing actions are untouched
and still call `Create`, which still applies the full gate. `CreateFromSelfScheduling` is not a
caller-supplied flag on any staff-facing surface — it's a distinct interface method, documented on
the interface itself as "SelectSlot-only, never expose this on a staff-facing surface," so a
future caller can't accidentally opt a staff request out of the gate. Regression test:
`InterviewSlotOfferServiceTests.SelectSlot_SucceedsForATicketOnAConfidentialJob` (creates a
confidential-job ticket/offer as a signed-in Admin, then switches to `Guid.Empty`/no permissions
to simulate the real anonymous caller before calling `SelectSlot`, asserting it still succeeds).
The existing staff-facing confidentiality tests for `InterviewSchedulingService.Create`/`Update`/
`Cancel`/`List` are unchanged and still pass, since their call paths still go through
`LoadVisibleTicketAndJob` exactly as before.

## Chunk 11 (scorecards half) — `Features/Scorecard/` slice (2026-09-21)

Three-way split (TIER0-CHUNK11-SPEC.md §5/§6), same `Models`/`Services`/`Utilities` shape prior
slices already use:

- **`ScorecardService`** — catalog CRUD for `Scorecard`/`ScorecardCategory`/`ScorecardAttribute`,
  `ManageJobs`-gated at the controller (Decision 9). `Create` rejects a second `Scorecard` for a
  `Job` that already has one. `AddCategory`/`AddAttribute` enforce the 4-category/6-attribute
  caps by counting existing rows before insert (`MaxCategories`/`MaxAttributesPerCategory`
  constants on the class). `DeleteAttribute` **and** `DeleteCategory` both check for any
  referencing `ScorecardSubmissionRating` before deleting and reject if found (§4's `Restrict`
  FK) — `DeleteCategory` checks every attribute under it, not just a direct FK, since the schema's
  own `Restrict` only protects the attribute row itself, not its parent category's cascade.
- **`InterviewKitService`** — CRUD for `InterviewKit`/`InterviewKitFocusAttribute`/
  `CustomQuestion`, `ManageJobs`-gated. `Create` rejects if the panel's job has no `Scorecard` yet,
  or the panel already has a kit (Decision 3). Focus-attribute/custom-question-attribute
  membership (every id actually belongs to the panel's job's `Scorecard`) is checked here, not in
  the model, since it needs `TenantContext`; the model's own `Validate()` only checks the
  6-focus-attribute cap and no-duplicates (a plain count, no DB access needed) — a cap violation
  therefore throws `RequestValidationException` (via `.Validate()`), while a membership violation
  throws `ArgumentException`, and callers/tests should expect the right one for the right
  reason. `Update` replaces focus attributes and custom questions wholesale, same "replace the
  small collection" style `InterviewSchedulingService.Update` already established.
  **`GetAttributeCoverage(ticketId, excludeInterviewKitId?)`** (Decision 5) — loads the ticket's
  job's `Scorecard`, every `InterviewPanel` on the ticket, every `InterviewKit` on those panels
  (excluding the one being edited), then counts in memory how many of those kits focus on each
  attribute. Purely a read; never blocks a save.
- **`ScorecardSubmissionService`** — a participant's own `CreateOrUpdateMine`/`SubmitMine`, plus
  `List`/`GetMine` with Decision 6's visibility gate, `SubmitScorecard`/`ViewScorecards`-gated.
  `CreateOrUpdateMine` validates the caller is an `InterviewPanelParticipant` on the kit's panel
  (Decision 8, throws `ArgumentException` naming the caller, same shape
  `InterviewParticipantValidator` already established) **before** checking rating/answer
  membership against the kit's own focus attributes/custom questions (also `ArgumentException`);
  rejects with `InvalidOperationException` if the caller's existing submission is already
  `Submitted`. `SubmitMine` rejects (`InvalidOperationException`) if `OverallRecommendation` is
  still null, or if already `Submitted` (no "unsubmit and revise").

**Decision 6's visibility gate, exact mechanics (the single most important behavioural rule in
this chunk, so stated precisely rather than just "gate it"):** `List(interviewKitId)` loads every
submission row for the kit, finds the caller's own (if any), and checks
`IJobAuthorizationService.HasTenantWidePermission(callerId, ViewScorecards)`. If the caller holds
that permission, **or** their own row's `Status == Submitted`, every row is returned. Otherwise —
own row still `Draft`, or no own row at all — only the caller's own row (or an empty list) is
returned; every other interviewer's row, `Draft` or `Submitted`, stays invisible. This makes "own
`Draft`/`Submitted` always visible to self" fall out for free (the caller's own row, when present,
is always in the returned set in every branch), rather than needing a separate special case.

**A genuinely surprising build gotcha found while wiring this slice up, worth recording so a
future chunk doesn't re-lose the hour:** `.Validate()` (CONVENTIONS.md A5's "call `.Validate()` as
the first line") is **not** `Nullref.Common.ModelBases.ValidationExtensions` (that class only has
`ThrowIfNotFound*` overloads) — it's `Nullref.HireHub.Infrastructure.ValidatableObjectExtensions.
Validate<T>(this T? item) where T : IValidatableObject`, a project-local extension in
`Infrastructure`. Every prior feature service happened to already need a plain
`using Nullref.HireHub.Infrastructure;` for some enum/constant it referenced directly, so the
extension was silently in scope; `ScorecardService`/`InterviewKitService` (unlike
`ScorecardSubmissionService`, which needed `ScorecardRatingConstants` directly and so already had
the `using`) referenced no `Infrastructure` type directly at first, so the compiler correctly
reported "no argument given for `validationContext`" — a `.Validate(ValidationContext)`
overload-resolution failure, not a missing-method error, which is what makes it non-obvious.
Fixed by adding a plain `using Nullref.HireHub.Infrastructure;` to both files. `using static
Nullref.Common.ModelBases.ValidationExtensions;` is still the right import for `ThrowIfNotFound`,
but does nothing for `.Validate()` — a future new feature slice that calls `.Validate()` and
references no `Infrastructure` type otherwise needs this same plain `using` too.

## Chunk 11B — the `Features/Offer/` slice: state machine, separation of duties, ViewCompensation (2026-09-21)

`Features/Offer/{Models,Services,Utilities}` (TIER0-CHUNK11B-SPEC.md §5-§6): `OfferLetterTemplateService`/
`OfferDeclineReasonService` are plain catalog CRUD, same shape Chunk 9's `EmailTemplateService`/
`OutcomeReasonService` already established. `OfferLetterTemplateService.Create`/`Update` call
`model.Validate()` first (CONVENTIONS.md A5), which enforces `OfferLetterTokens`' own six-token
allow-list (`{{candidate.first_name}}`, `{{candidate.last_name}}`, `{{job.title}}`,
`{{company.name}}`, `{{offer.compensation}}`, `{{offer.start_date}}`) — a second, small,
purpose-built allow-list deliberately kept separate from Chunk 9's `EmailTemplateTokens`
(Decision 6), not an extension of it. `OfferLetterRenderingService` is pure token substitution
mirroring `IEmailRenderingService`'s shape but its own class — different token set, different
entity, no shared base needed for two small stateless renderers.

**`OfferService` is the state machine.** Every status-changing method calls a private
`RequireStatus(entity, expected, methodName)` guard as its first real check after loading the
entity, rejecting with `InvalidOperationException` naming both the expected and actual status —
the full graph (`Draft -> PendingApproval -> Approved -> Extended -> {Accepted | Declined}`,
`Extended -> Rescinded`, `PendingApproval -> Rejected` terminal) is enforced this way rather
than through a generic state-machine library, the same direct-and-explicit style every prior
chunk's status transitions already use. `Create` additionally checks Decision 4's one-live-
offer-per-ticket rule (`Draft`/`PendingApproval`/`Approved`/`Extended` all count as live) before
any status guard applies, since there is no existing `Offer` row yet to guard against.

**Decision 5's separation-of-duties check lives entirely inside `Approve`**, not as a separate
reusable validator (unlike Chunk 10's `InterviewParticipantValidator`) — it is a single query
joining `ScorecardSubmission -> InterviewKit -> InterviewPanel` and filtering to the panel's
`TicketId`, checking whether the calling `UserId` appears as `ScorecardSubmission.
InterviewerUserId` on any row anywhere in that join for this ticket, regardless of submission
`Status` (`Draft` counts, not only `Submitted` — the spec's wording is "has this UserId
submitted a scorecard," which this reads as "created a scorecard row for themselves," not
"finalized one"). A conflict throws `InvalidOperationException` naming the `UserId` and the
reason, mirroring `Opening.ApproveOpening`'s own plain-exception style rather than a bespoke
exception type.

**`Extend` freezes the rendered letter (Decision 7)** by calling `IOfferLetterRenderingService.
Render` once and writing the result straight onto `Offer.RenderedSubject`/`RenderedBody` — no
later read ever re-renders from the template. **Token generation reuses
`InterviewSlotOfferTokenGenerator.Generate()` directly** (`Features/Interview/Utilities`,
referenced across feature-slice boundaries within the same project) rather than duplicating a
near-identical generator — the spec's own §6 flagged this as worth checking, and the existing
generator turned out to have nothing `InterviewSlotOffer`-specific about it (plain 256-bit
random, URL-safe base64), so no new utility class was written for this chunk.

**The public `GetByToken`/`Accept`/`Decline` trio mirrors `InterviewSlotOfferService`'s own
token discipline exactly**: a private `LoadExtendedOfferByToken` returns `null` (never throws
itself) unless the offer exists AND is currently `Extended`, so a wrong token and a right-
token-wrong-status offer (already `Accepted`/`Declined`/`Rescinded`, or still `Draft`/
`PendingApproval`/`Approved` with no token at all) collapse to the identical `ThrowIfNotFound`
shape. Neither `Accept` nor `Decline` calls any email service or `TicketService.MoveStage`
(Decision 10, verified directly in code — no such call exists in either method).

**Decision 11's `ViewCompensation` field-stripping is a private `StripCompensationIfNeeded
(OfferModel model)` helper**, called after every read/write that returns an `OfferModel` —
checks `IJobAuthorizationService.HasTenantWidePermission(..., ViewCompensation)` and nulls out
`CompensationAmount`/`CompensationCurrency` when absent, the exact `TicketService.
StripConfidentialFields` pattern (re-read directly before writing this, per spec §2) applied to
a single model instead of a batch of custom-field values. `PublicOfferModel` has no
compensation field at all (Decision 11/§5) — nothing to strip on the candidate-facing side.

**The same `.Validate()`-needs-`using Nullref.HireHub.Infrastructure`-directly gotcha
documented above bit this chunk too**, in exactly the two new catalog services
(`OfferLetterTemplateService`/`OfferDeclineReasonService`) — both initially omitted the plain
`using Nullref.HireHub.Infrastructure;` import (having no other reason to reference that
namespace, unlike `OfferService` which already needed it for `PermissionConstants`), and both
failed to compile with `CS7036` until it was added. Recorded here a second time because it is
exactly the kind of easy-to-repeat mistake a feature slice with no other `Infrastructure`
dependency will keep hitting.


## Chunk 12 — `Features/Analytics` (fixed dashboard) (2026-09-21)

New feature slice, `Features/Analytics/{Models,Services,Utilities}` — `AnalyticsModels.cs` (the
eight report/row models, every rate/percentage/median field carrying its N alongside it, per
Decision 4), `AnalyticsService.cs` (`IAnalyticsService`, one method per report), and a small
`Utilities/AnalyticsMath.cs` (`Median(IReadOnlyCollection<double>)` — no existing median helper
anywhere in this codebase, confirmed by search before writing this one; EF Core's InMemory
provider used throughout the test suite has no server-side median translation, so every median is
computed over an already-materialised in-memory `List<double>`, which is fine at this fixed
dashboard's data volumes). `AnalyticsService` is an ordinary `ServiceBase`-derived,
`[ScopedLifetime]` service constructed the normal way against `TenantContext` — no analog to
`DemographicDataService`'s special direct-context-construction pattern, since this reads only the
ordinary tenant schema, never the separate demographic database.
(Chunk 52f: it now also takes `IJobAuthorizationService`, for the confidential-job check of the two flow reports below.)

**Maturity gating (Decision 6/7) applies only to `GetFunnel` and `GetSourceEffectiveness`** — the
two forward-looking cohort-pass-through reports. `GetMaturityWindow(pipelineId)` sums
`TargetDays` across that pipeline's `Active`-kind stages; if any of them is null, or the sum is
zero, it falls back to `DefaultMaturityWindowDays = 30`. `OnHold`/terminal-kind stages'
`TargetDays` are excluded from the sum even when set — they don't describe how long an *active*
candidate should take to convert. A cohort member (identified by the ticket's own initial
transition, `FromStageId == null`) newer than `now - maturityWindow` is excluded from the cohort
denominator entirely, and reported via `ExcludedForMaturity` rather than silently dropped.
`GetTimeInStage`/`GetTimeToFillHire`/`GetHiresOverTime`/`GetPipelineCounts`/
`GetTimeToFirstPosted` are deliberately NOT gated — they are either snapshot-shaped (current
counts) or inherently completed-only (a median only ever includes instances that already reached
their terminal event), so there is nothing premature to exclude (Decision 6's own reasoning,
confirmed in each method by inspection rather than assumed).

**`AnalyticsSuppressionHelper.SuppressRate` (Infrastructure) is applied to every rate field**:
`FunnelStageModel.PassThroughRate` (suppressed on the PRIOR stage's `ReachedCount`, per the
spec's own model sketch — not the current stage's), `SourceEffectivenessRowModel.
PassThroughToHiredRate` (on `ApplicationCount`), `ApplicationDropOffReportModel.SubmittedRate`
(on `StartedCount`) and `QuestionDropOffRowModel.AnsweredRate` (on `ViewedCount`). Medians
(`MedianHistoricalDays`/`MedianTimeToFillDays`/`MedianTimeToHireDays`/
`MedianDaysToFirstPosted`) are never suppressed — the spec's model sketch gives them no
suppression rule, consistent with Decision 6: they are completed/historical metrics already
excluded from suppression's target (forward-looking cohort *rates*), and each is separately null
whenever its own N (an explicit adjacent count field) is zero.

**§2's two flagged "confirm at implementation time" items, resolved:**
- **Time-to-fill does not touch `JobEvent.Approved` at all**, sidestepping the "a Job can have
  more than one `Approved` event" question entirely: `Opening` already carries its own per-
  headcount `ApprovedAt`/`ClosedAt` (confirmed by reading `Entity/Opening.cs` directly), so
  `GetTimeToFillHire` computes `ClosedAt - ApprovedAt` per `Opening` where `FilledByTicketId` is
  set — unambiguous regardless of how many times the parent Job itself was (re)approved. This is
  cleaner than the JobEvent-anchor question the spec's §2 raised, not a workaround for it.
- **A Job CAN have more than one `Approved` and more than one `Posted` `JobEvent`** — confirmed
  by reading `JobService.RecordEvent` directly: nothing prevents recording the same event type
  twice (a `Reopened` job being re-approved; a job unposted then reposted). `GetTimeToFirstPosted`
  uses the EARLIEST `Approved` and the EARLIEST `Posted` per Job — the earliest approval is when
  the requisition first cleared to go live, and the earliest posting is the actual "first
  posted" moment the report name promises; a later re-approval/repost is not a second "first."
  Covered by `AnalyticsServiceTests.GetTimeToFirstPosted_UsesEarliestApprovedAndEarliest
  PostedWhenAJobHasMultipleOfEach`.

**Pipeline scoping (Decision 9):** `GetFunnel`/`GetApplicationDropOff` are the two reports where
omitting `jobId` resolves to the tenant's single default pipeline (`Pipeline.IsDefault`) rather
than merging different pipelines' stage sets — `GetApplicationDropOff`'s `jobId` is additionally
non-optional at the model level, since screener questions are job-scoped via `JobCustomField`
regardless. The other reports don't have a stage-set-merging problem to avoid:
`GetSourceEffectiveness` groups by source string, `GetHiresOverTime` groups by date bucket, and
`GetPipelineCounts` already returns one row per `PipelineStage` row tenant-wide (stages from
different pipelines are already distinct rows, nothing to merge).

**`GetApplicationDropOff` orders its `Questions` by `JobCustomField.DisplayOrder`** (that job's
own screener form order), not `CustomField.DisplayOrder` (the tenant-wide default order a field
would get on a job that hasn't customised it) — the report's own doc comment on
`ApplicationDropOffReportModel.Questions` makes this explicit, and
`AnalyticsServiceTests.GetApplicationDropOff_...` deliberately sets the two orders to disagree to
prove which one wins.

**`GetHiresOverTime` buckets weekly (Monday-anchored)** — `FEATURES.md`'s own wording says
"week/month" without picking one, and the response model (`HiresOverTimeBucketModel`) has no
granularity switch; adding one would be exactly the report-builder-grade UI Decision 1 already
rules out of scope for this chunk, so weekly was picked as the one fixed granularity and
documented here rather than left ambiguous.

**Tests:** `AnalyticsServiceTests` (13 new) — `AnalyticsSuppressionHelper.SuppressRate`'s
threshold boundary; the maturity-window computation (full-sum, one-null-falls-back,
OnHold/Hired-kind `TargetDays` excluded even when set); a synthetic funnel fixture with a
`WasSkipped` row (confirmed counted toward "reached") and one immature cohort member (confirmed
excluded from `CohortSize` and counted in `ExcludedForMaturity`), with hand-computed pass-through
including a suppressed case; the multi-`Approved`/multi-`Posted` time-to-first-posted case;
source effectiveness's effective-dated attribution (a candidate with two `CandidateSourceHistory`
rows, confirming the ticket attributes to the source in effect at ticket creation, not the
current one); time-in-stage's stalled/non-stalled/no-target-stage cases; application drop-off's
low-N suppression and `JobCustomField.DisplayOrder` ordering; and a reflection-based check that
every `AnalyticsController` action carries `[HasPermission(ViewAnalytics)]` (see `RestApi/
AGENTS.md` for why this is reflection-based rather than a full HTTP integration test — this
project has no `RestApi.Tests` project at all, and the existing `CheckPermissionFilterTests`
already covers the filter's own runtime behavior generically).

## Chunk 13 — `TicketService.GetPublicStatus`/`GetGhostedTickets` (2026-09-22)

Two new methods on the existing `ITicketService`/`TicketService` (not a new service — both
are ordinary reads over `Ticket`, the same resource `TicketService` already owns,
TIER0-CHUNK13-SPEC.md §6):

**`GetPublicStatus(string portalToken)`** — the anonymous public status portal. Looks a
`Ticket` up by `PortalToken` alone (`ThrowIfNotFound` → `EntityNotFoundException` →
`PublicPortalController` maps to 404, same pattern every other `Public*Controller` uses), then
projects: `Job.Title`; `Company` branding (`Name`/`LogoUrl`/`PrimaryColorHex`, the same fields
the existing `PublicCareerSiteModel.PublicCompanyModel` projection already uses — confirmed
by reading it first, spec §2 — kept as a separate `PublicTicketStatusModel` rather than reused
directly, matching how `PublicOfferModel`/`PublicJobModel` are each their own hand-written
response type rather than shared ones); the stage label (`PipelineStage.CandidateFacingName`,
or the Decision 9 Kind-based fallback — `Active`→"In Progress", `Hired`→"Hired",
`Rejected`→"Not Moving Forward", `Withdrawn`→"Withdrawn", `OnHold`→"On Hold" — a small,
hardcoded lookup in `TicketService.ResolveStageLabel`, not a second configurable text field);
the assigned recruiter's name/email from `UserAccount` when `AssignedToUserId` is set, or both
left null otherwise (Decision 8 — no company-wide fallback contact is ever invented); and,
only when the current stage's `Kind` is `Rejected`/`Withdrawn` AND
`Company.ShowOutcomeReasonToCandidates` is true, `OutcomeReason.Name` from the specific
`TicketStageTransition` that moved the ticket into its current stage (matched on `TicketId` +
`ToStageId == CurrentStageId`, most recent `OccurredAt`) — never any `OutcomeReasonId` ever
recorded on any older transition for this ticket, confirmed against `OutcomeReason.cs`'s own
doc comments before writing the query (spec §2).

**`GetGhostedTickets()`** — the guaranteed-outcome-notification worklist. Returns `[]`
immediately when `Company.GuaranteedOutcomeNotificationEnabled` is false (Decision 5, zero
query cost). Otherwise, a Ticket is "ghosted" precisely when (TIER0-CHUNK13-SPEC.md §0
Decision 6): (a) `CurrentStage.Kind` is `Rejected` or `Withdrawn`; (b) at least
`GhostedThresholdDays` (`= 3`, a `TicketService`-own `public const int`, same "commit to a
number and justify it briefly" style `AnalyticsService.MinimumSampleSize`/
`DefaultMaturityWindowDays` already used) have elapsed since `CurrentStageEnteredAt`; and (c)
no `TicketEmail` row for that ticket has `SentAt >= CurrentStageEnteredAt`. Keying off
`CurrentStageEnteredAt` rather than "ever emailed" is deliberate and tested: a ticket
rejected, emailed, then reactivated and re-rejected genuinely restarts the clock — the old,
already-notified rejection does not suppress the new one
(`GetGhostedTickets_RejectedEmailedThenReactivatedAndReRejected_
OnlyConsidersThePostReactivationWindow`). Implemented as three queries rather than one
correlated subquery (candidate tickets past threshold; a `TicketId → max(SentAt)` dictionary
for just those tickets; candidate/job name lookups for the survivors) — simpler to read and
correct under the EF Core InMemory provider than a single deeply-nested LINQ query, and this
worklist is read-only and only ever runs when a tenant has opted in, so it isn't a hot path
worth hand-optimising into one round trip.

**`CompanyModel`/`UpdateCompanyModel`/`CompanyService`/its `ToModel()` extension** all gained
the two new `Company` booleans (plain passthrough fields, no new validation) —
TIER0-CHUNK13-SPEC.md §0 Decision 10: both settings are read/written through the existing
`CompanyController`, already gated by the existing `ManageCompanySettings`, not a new spec
section but implied directly by that decision and by `RequireOpeningsForJobs`/
`RequireOpeningsForHires`'s own precedent of living on the same model/controller.

No new `PermissionConstants` value this chunk — see `Infrastructure/AGENTS.md`.

## Chunk 14 — talent pool, bulk actions, referrals (2026-09-22)

**`CandidateListQueryModel.InTalentPoolOnly`** (TIER0-CHUNK14-SPEC.md §0 Decision 1) — added to
`CandidateService.List`'s existing `Where` chain, in the same additive style every other filter
on that method already uses (confirmed by reading it in full first, spec §2). Matches
`FEATURES.md`'s own talent-pool definition directly: a `Candidate` with zero `Tickets`, OR one
whose every `Ticket.CurrentStage.Milestone` is `StageMilestoneConstants.Sourced` ("Sourced by a
recruiter; has not applied" — confirmed against `Infrastructure/StageMilestoneConstants.cs`
before writing the query, spec §2). A `Candidate` with even one `Ticket` past the Sourced
milestone is no longer pool-only. No new entity, no new storage concept — this is a read-only
query change, nothing else.

**`TicketService.BulkMoveStage`** (`ITicketService`, TIER0-CHUNK14-SPEC.md §0 Decisions 3-6) —
covers both bulk stage move AND bulk reject-with-template: moving a batch to a Rejected-kind
stage with `OutcomeReasonId` set is the "reject" half (reusing `MoveStage`'s own existing
Rejected/Withdrawn gate unchanged — this method calls `MoveStage` per ticket rather than
reimplementing any of its validation, spec §2), and a supplied `EmailTemplateId` additionally
calls the existing `ITicketEmailService.Send` for each successfully-moved ticket's candidate (the
"-with-template" half). **This is the one place in this chunk, and the first in this project,
where authorization is checked inside a SERVICE rather than at the controller** — a deliberate,
documented departure from `CONVENTIONS.md` §9's otherwise-universal rule (Decision 4). The reason
is mechanical, not stylistic: `[HasJobPermission]` (`CheckJobPermissionFilter`, read in full
before writing this, spec §2) resolves exactly one route parameter to a job; a bulk request names
many tickets that can legitimately span different jobs with different job-scoped grants, and no
single route parameter can express that. So `BulkMoveStage` calls
`IJobAuthorizationService.HasResourcePermission(userId, ticketId, JobResourceKind.Ticket,
MoveTicketStage)` directly, per ticket — the exact same tenant-wide-then-job-scoped resolution
`CheckJobPermissionFilter` performs, reused rather than duplicated, since
`HasResourcePermission` already existed for precisely this shape (Chunk 2). A ticket the caller
isn't authorized for, or that fails `MoveStage`'s own validation (wrong pipeline, missing
`OutcomeReasonId`, etc.), is recorded as a `Failed` `BulkActionResultModel` and does **not** abort
the rest of the batch (Decision 5 — partial-success/per-item throughout, mirrored by
`CandidateService.BulkTag`/`ImportCsv` below, one shared reporting convention across all three
bulk-shaped features this chunk adds). A move that succeeds but whose email send then fails is
reported as its own distinct failure (`"Moved but email failed: ..."`) rather than silently
swallowed or treated as a full success — the stage change already committed and is not rolled
back. `TicketService.BulkActionMaxItems = 200` (a new constructor dependency, `ITicketEmailService`,
was added to make the email-send path possible — every existing test-suite call site went through
`TestBase.GetTicketService()`, updated once there rather than edited individually, plus a new
`TestBase.GetTicketEmailService()` helper wired with the existing `FakeEmailSender`) rejects an
oversized batch (Decision 6) up front, before touching a single ticket — no partial writes at all
in that case.

**`CandidateService.BulkTag`** (`ICandidateService`, not `ITicketService` — tagging is a
`Candidate` concept, per spec §5's own stated correction over an earlier draft signature in the
same section) needs none of `BulkMoveStage`'s per-item authorization exception: no job-scoping
exists for `Candidate` today, so a single tenant-wide `EditCandidates` check at the controller
(same gate `AddTag`'s own single-item endpoint already uses) is sufficient. The method itself just
loops `AddTag` per candidate, catching and recording per-item failures — `AddTag`'s own
idempotency (re-tagging an already-tagged candidate) and 20-tag cap are inherited unchanged, not
reimplemented. `CandidateService.BulkActionMaxItems = 200`, defined separately from
`TicketService`'s own constant of the same name and value (Decision 6) since `CandidateService`
has no dependency on `TicketService`.

**`CandidateService.ImportCsv`** (TIER0-CHUNK14-SPEC.md §0 Decisions 2/5/6) — imports plain
`Candidate` rows into the talent pool, **never** a `Ticket` (a recruiter still explicitly creates
one afterward through the existing `TicketService.Create`, which already accepted an existing
`CandidateId` with zero changes needed, confirmed per spec §2). Fixed 5-column schema, header row
required: `FirstName,LastName,Email,Phone,Source`. Parsing goes through the `CsvHelper` NuGet
package (raw records read via `CsvReader.Parser.Record`, not a mapped class) rather than a
hand-rolled splitter, so RFC4180 quoting/escaping is handled by the library instead of
reimplemented — `MissingFieldFound`/`BadDataFound` are both no-ops so malformed data still
surfaces as a per-row result rather than a parser exception. A blank
`Source` column defaults to `"CSV Import"`; `FirstName`/`LastName` are required per row, and a
row missing either (or with the wrong column count) is recorded as a per-row `Failed`
`CsvImportRowResultModel` (keyed by 1-based `RowNumber`, header counted as row 1) rather than
aborting the rest of the file — same partial-success shape as the bulk actions above.
`CandidateService.CsvImportMaxRows = 500` rejects an oversized file up front, before importing a
single row.

**`CandidateService.Refer`** (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9) — the one method in this
chunk reachable with **zero permissions of any kind**, by design (see `RestApi/AGENTS.md` for the
controller-level gate this depends on). Creates a ticket-less `Candidate` in the talent pool via
the existing `Create` (which itself writes through `WriteSourceHistory` — Decision 8's "no
direct-write path to Source" rule from Chunk 4 still holds, unchanged), with `Source`
unconditionally `"Referral"` — `ReferCandidateModel` doesn't even expose a `Source` field, since
overriding it would defeat the point of this specific endpoint. `Candidate.ReferredByUserId` (a
bare `Guid?`, no FK, same style as `TicketStageTransition.ActorUserId`/`Job.RecruiterUserId`/
`CandidateNote.AuthorUserId` — see `TenantDataContext/AGENTS.md`) is then set directly to
`UserContextService.UserId` and saved in a second write — not folded into `Create` itself, since
`Create`'s signature is shared with the ordinary staff-entry path and has no reason to grow a
referral-specific parameter. A non-blank `ReferCandidateModel.Note` is passed straight to the
existing `AddNote`, rather than persisted as a new column — the implementer's documented choice
from the spec's own §4 sketch comment, which explicitly left this open. **Do not add a permission
check to this method** — see `RestApi/AGENTS.md`'s note on `CandidateController.Refer` for why
that would defeat the entire feature.

No new `PermissionConstants` value this chunk (Decision 10) — see `Infrastructure/AGENTS.md`.


## Chunk 15 — `[Required]` pass over every service-layer `IModel` (2026-09-22)

Every class implementing `IModel` (directly, via `AbstractValidatableModel`, or transitively
through a base class such as `PagingModel`) under `Features/*/Models/` was reviewed and given
`[Required]` (`System.ComponentModel.DataAnnotations`) on its non-nullable `string` and
non-nullable value-type properties. `using System.ComponentModel.DataAnnotations;` was added to
every touched file that didn't already have it. Consolidated here from two now-deleted
`_chunk-notes/services-models-batch-*.md` scratch files.

**The rule, calibrated against `Permission/Models/PermissionModel.cs`:**

- Non-nullable `string` property → `[Required]`.
- Non-nullable value-type property (`Guid`, `int`, `DateTime`, an enum, etc.) → `[Required]`,
  including ones with a meaningful "0/default means unset" convention documented in a doc comment
  (e.g. `AuditEntrySearchModel.Page`/`PageSize`) — a non-nullable type is non-nullable regardless of
  what a default value happens to mean at runtime.
- Nullable value types (`Guid?`, `DateTime?`, etc.) and nullable reference types (`string?`, and
  non-string reference types generally) → **not** annotated, even where a doc comment implies the
  value is conceptually always populated (e.g. `SavedViewModel.FilterAst`, typed `FilterNode`,
  defaulted to `null!`).
- `List<T>`/`Dictionary<K,V>` collection properties → **not** annotated, matching the convention
  already established elsewhere in this codebase (`Tags`, `ParticipantUserIds`, `Options`,
  `CandidateIds`, `Counts`, `Permissions`, `RoleList`, `CustomFieldValues`).

**Files touched** (all in `Features/*/Models/`, alongside their model classes):
`Application/Models/FunnelEventModel.cs`, `Application/Models/JobQuestionModel.cs`,
`Audit/Models/AuditEntryModel.cs`, `Auth/Models/LoginModel.cs`,
`Candidate/Models/CandidateModel.cs`, `Company/Models/CompanyModel.cs`,
`CustomField/Models/CustomFieldModel.cs`, `Demographic/Models/DemographicModels.cs`,
`Email/Models/EmailModel.cs`, `Interview/Models/InterviewModel.cs`,
`Permission/Models/PermissionModel.cs`, `Job/Models/JobModel.cs`, `Offer/Models/OfferModel.cs`,
`Pipeline/Models/PipelineModel.cs`, `PublicCareerSite/Models/PublicCareerSiteModel.cs`,
`Role/Models/RoleModel.cs`, `SavedView/Models/SavedViewModel.cs`,
`Scorecard/Models/ScorecardModel.cs`, `Tenant/Models/CreateTenantModel.cs`,
`Ticket/Models/TicketModel.cs`, `UserAccount/Models/UserAccountModel.cs`.

**Reviewed, left unchanged** (no qualifying property, or every property already covered/nullable):
`Application/Models/ResumeParsingModels.cs`, `Application/Models/SubmitApplicationModel.cs`
(already had `[Required]` on `FirstName`/`LastName` from a prior pass), `Email/Models/EmailModel.cs`'s
`SendTicketEmailModel` (every property nullable by its own mutual-exclusivity design),
`Job/Models/JobModel.cs`'s `SetJobRecruiterModel`/`CreateOpeningModel`/`RejectOpeningModel`/
`CloseOpeningModel`, `Offer/Models/OfferModel.cs`'s `DeclineOfferModel`/`ExtendOfferModel`,
`Pipeline/Models/PipelineModel.cs`'s `ReorderPipelineStagesModel` (a bare `List<Guid>`),
`Scorecard/Models/ScorecardModel.cs`'s `SaveInterviewKitModel`/`SaveScorecardSubmissionModel`.

**Judgment calls worth preserving:**

- `OfferModel.CompensationAmount`/`CompensationCurrency` are intentionally nullable per that
  model's own doc comment, so left unannotated despite being value/string types.
- `CandidateListQueryModel` reaches `IModel` only through its `PagingModel` base, not a direct
  declaration; only its own directly-declared property (`InTalentPoolOnly`) was in scope for this
  pass — inherited `Page`/`PageSize` live in `PagedResultModel.cs`, a different file, not touched.
  `TicketListQueryModel` (same `PagingModel` inheritance shape) had no qualifying properties of its
  own — `AssignedTo`/`StageId`/`StageKind`/`FilterAst`/`SavedViewId` are all nullable.
- `SavedViewModel.FilterAst` (`FilterNode`, a non-nullable reference type defaulted to `null!`) was
  deliberately left unannotated — the rule applies to non-nullable *string/value* types only; a
  non-string, non-value reference type is out of scope even when its default hints it's
  conceptually required.

No properties were removed, renamed or reordered — only `[Required]` attributes and the
`DataAnnotations` `using` were added. No `dotnet build` was run (no SDK available in the
environment this work was done in); every edited file was re-read in full afterward as the only
available correctness check.

**This is now the REQUIRED convention for any new or edited `IModel` in this project going
forward** — see `CONVENTIONS.md`'s Amendments for the one-line pointer.

## Chunk 16 — `Features/Workflow/` slice, `MoveStage` rule/effect integration (2026-09-22)

New `Features/Workflow/` slice (TIER0-CHUNK16-SPEC.md §7): `Models/` (`StageTransitionModel` +
`Create`/`UpdateStageTransitionModel`, `TransitionRuleModel` + `Create`/`UpdateTransitionRuleModel`,
`TransitionEffectModel` + `Create`/`UpdateTransitionEffectModel`, `AvailableTransitionModel`,
plain-POCO `RuleEvaluationResultModel`/`EffectExecutionResultModel`), `Utilities/Extensions.cs`
(`ToModel()`), and three services:

- **`WorkflowService`** — CRUD for `StageTransition`/`TransitionRule`/`TransitionEffect`.
  `EnsureUnique` re-checks both filtered-uniqueness rules from `TenantDataContext/AGENTS.md` in
  the service layer (so a violation is a clean `ArgumentException`, not a raw Postgres constraint
  error); `EnsureStageBelongsToPipeline` guards `FromStageId`/`ToStageId` against a stage from a
  different pipeline. Deleting a `StageTransition` cascades its own `TransitionRule`/
  `TransitionEffect` rows and never touches `TicketStageTransition` history.
- **`TransitionRuleEvaluationService`** — `ResolveStageTransition(pipelineId, fromStageId,
  toStageId)` prefers a specific (`FromStageId` set) match over a global one, filtered on
  `IsActive`; returns `null` when nothing is configured for the pair. `EvaluateAll`/
  `EvaluateConditions` run one private evaluator per `RuleKindConstants` member over both phases.
- **`TransitionEffectExecutionService`** — `Execute` runs a transition's configured effects in
  `Ordinal` order, each wrapped in its own try/catch-and-log so one effect throwing never blocks
  a later-`Ordinal` effect or the already-committed move.

**`TicketService.MoveStage` integration point** — the rule-evaluation step sits immediately after
the existing Kind-based gates (Opening resolution for a Hired-kind target, `OutcomeReason`
validation for Rejected/Withdrawn) and before any `TicketStageTransition` row is written:
`ResolveStageTransition` is called for the `(job.PipelineId, entity.CurrentStageId, target.Id)`
triple; a `null` result now only means the move has no rules or effects (the workflow check, `EnsureMoveAllowed`, runs
before this step and already refused any move the pipeline's workflow does not allow — see
"Enforced pipeline workflow" at the end of this file; this replaces the Chunk 16 "no configuration =
unconditional move" behaviour). When a `StageTransition` IS resolved, `EvaluateAll` runs
**both** phases regardless — a `Condition`-phase rule exists to drive UI-side hiding
(`GetAvailableTransitions`, below) but is never trusted client-side only, so it is enforced at
`MoveStage` submission time exactly like a `Validator`-phase rule. A failure throws
`InvalidOperationException` with the rule's own configured `Message`, the same exception shape
every other `MoveStage` gate already uses, so `BulkMoveStage`'s existing per-ticket try/catch
picks it up with zero changes to `BulkMoveStage` itself. Effects run *after* the method's
existing `SaveChangesAsync` has committed the transition row/`CurrentStageId` cache/Opening fill
together — deliberately outside that atomic write, since effects are best-effort and must never
roll back or block an already-committed move.

**`GetAvailableTransitions(ticketId)`** (new on `ITicketService`) evaluates only `Condition`-phase
rules, once per reachable stage, for UI greying — it never omits a stage regardless of rule
outcome, only marks it available/unavailable with a reason.

**Two documented deviations from a mechanism the spec assumed exists (Session 2, both narrow,
low-risk):**

1. `ActorHasJobRole` queries `TenantContext.JobRoleActor` directly (`Where(x => x.JobId == jobId
   && x.UserId == userId).Select(x => x.JobRole)`) rather than through
   `IJobAuthorizationService`, because that service has no "does this user hold role X on this
   job" method — only `HasJobPermission`/`HasTenantWidePermission`/`HasResourcePermission`/
   `GetAccessibleJobIds`/`CanViewConfidentialJob`/`GetJobIdsWithActorGrant`, none of which take an
   explicit `JobRoleConstants` to check against. The query mirrors exactly what
   `JobAuthorizationService.HasJobPermission` already does internally.
2. `CustomFieldMatches` implements a local `CompareCustomFieldValue(actual, expected, op)` helper
   in `TransitionRuleEvaluationService` rather than delegating to `TicketFilterEvaluator`, since
   that evaluator only builds Expression trees against typed `Ticket` properties (via
   `FilterFieldConstants`, which has no `CustomField` member) and exposes no raw-string
   comparison helper to reuse. Supports the same `FilterOperatorConstants` set, with numeric
   operators attempting `decimal.TryParse` on both sides before falling back to ordinal string
   comparison.

`AllInterviewsComplete` needed no deviation — `InterviewPanelStatusConstants` has no `Completed`
member, so "complete" reads as "every non-`Cancelled` panel's `ScheduledEnd` is in the past," the
same proxy the spec itself already reasoned through.

**35 new tests:** `Features/Workflow/Services/WorkflowServiceTests.cs` (7),
`TransitionRuleEvaluationServiceTests.cs` (17), `TransitionEffectExecutionServiceTests.cs` (4),
`Features/Ticket/Services/TicketServiceWorkflowTests.cs` (6), including the §12 regression
`MoveStage_WithNoConfiguredStageTransitionForThePair_BehavesExactlyAsBeforeThisChunk`. See
`RestApi/AGENTS.md` for the controller actions exposing this slice.

## Chunk 17 — `Features/Automation/` slice, four `Fire(...)` call sites (2026-09-22/23)

New `Features/Automation/` slice (TIER0-CHUNK17-SPEC.md §5-§7): `Models/` (`AutomationRuleModel` +
`Create`/`UpdateAutomationRuleModel` + `AutomationRuleQueryModel`, `AutomationActionModel` +
`Create`/`UpdateAutomationActionModel`, `AutomationRunModel` + `AutomationRunActionResultModel` +
`AutomationRunQueryModel`), `Utilities/Extensions.cs` (`ToModel()`/`ToEntity()` pairs — `Condition`
mapping reuses the `SavedView` feature's own `FilterNode` extensions rather than duplicating them),
and three services:

- **`AutomationTriggerService`** (`IAutomationTriggerService.Fire`) — the entry point every
  event-based trigger call site (below) and the polling background service (`RestApi/AGENTS.md`)
  both call. No generic event bus exists in this codebase (§0 Decision 5), so `Fire` is called
  explicitly, after the caller's own `SaveChangesAsync`. **Never throws out to its caller** — a
  firing failure is logged and swallowed, so the ticket move/candidate create/tag apply that
  triggered the call is never blocked or undone by a downstream automation failure. `Fire` checks,
  in order: (1) `isAutomationOriginated` — no-ops immediately if true (the re-entrancy guard, §0
  Decision 13); (2) `Company.AutomationsEnabled` — no-ops if false (§0 Decision 15b, the tenant
  kill switch); (3) looks up active `AutomationRule`s matching `TriggerKind` (+ `TriggerStageId`
  for `TicketEnteredStage`) scoped by `JobId` (null, tenant-wide, or matching the ticket's own
  job — a candidate-only firing has no resolvable `JobId`, so it can only ever match a tenant-wide
  rule, since `Candidate` itself carries no `JobId`); then, per matching rule (`FireOne`),
  evaluates the optional `Condition` via `ITicketFilterEvaluator.Apply` (`await`ed — that method's
  real signature is `Task<IQueryable<Ticket>> Apply(...)`, async, not the synchronous signature an
  earlier draft of this chunk's own spec assumed; corrected in a Session 0 spec-correction pass
  before any code was written, see `PROGRESS.md`), hands a pass to
  `IAutomationActionExecutionService.Execute`, and writes one `AutomationRun` row either way
  (condition pass or fail) so "why didn't this fire" is answerable from the audit log, not just
  "why did it."
  - (Chunk 54c: `AssignmentEndingInDays` is the second time-based kind; it has its own once-per-(rule, ticket) dedupe and shares the batch cap, see the 54c section.)
  - **`DaysInStageAtLeast` dedupe (§0 Decision 7)** and **the batch cap (§0 Decision 15a,
    `AutomationBatchMaxItems = 100`)** both live in `FireOne`, scoped specifically to
    `DaysInStageAtLeast` — every event-based trigger kind fires for exactly the one
    ticket/candidate whose event just happened, so a per-call "how many tickets does this affect"
    count is always 1 for those kinds and the cap could never bind there. Dedupe: a firing is
    skipped when an `AutomationRun` already exists for `(AutomationRuleId, TicketId)` with
    `TriggeredAt >= Ticket.CurrentStageEnteredAt` — a ticket that later re-enters the same stage
    gets a fresh `CurrentStageEnteredAt` and can fire again. Batch cap: when evaluating a
    `DaysInStageAtLeast` rule for one ticket, `FireOne` separately counts how many tickets
    tenant-wide (honoring the rule's `JobId` scope) currently satisfy the rule's own staleness
    threshold; exceeding `AutomationBatchMaxItems` refuses the whole call (zero actions, one
    `AutomationRun` with `AutomationTriggerService.BatchCapExceededError` as `Error`) rather than
    letting the current ticket proceed silently while many others also proceed on their own
    separate `Fire` calls. This makes the cap enforceable and testable from a single `Fire` call
    without needing the polling service (a later session) to exist first — **the polling service
    built against this behavior and does not duplicate either concern**, confirmed directly
    against this method's real implementation (see `RestApi/AGENTS.md`).
- **`AutomationActionExecutionService`** (`IAutomationActionExecutionService.Execute`) — same
  `Ordinal`-ordered, per-action try/catch, never-throws shape
  `ITransitionEffectExecutionService.Execute` already established (Chunk 16): one action's failure
  is logged and recorded on its own `AutomationRunActionResult`, never stopping a later-`Ordinal`
  action in the same rule. Six action kinds: `SendEmail`/`SetCustomField`/`MoveStage` each throw a
  clear `InvalidOperationException` when `ticketId` is null (caught, recorded `Succeeded = false`);
  `AddNote`/`AddTag` resolve `CandidateId` from the ticket when present, otherwise from the
  firing's own `CandidateId` (the one action-kind pair that works for every trigger kind, including
  the two candidate-only ones); `MoveStage` calls `ITicketService.MoveStage` with
  `IsAutomationOriginated = true` (both the DI-cycle reason and the re-entrancy-guard reason are
  the same call — see below); `NotifyReferrer` throws a `NotImplementedException` naming the
  missing mechanism (**documented stub — §0 Decision 12/§1 out-of-scope: no internal
  staff-notification mechanism, email-to-`UserAccount` or otherwise, exists anywhere in this
  codebase yet**), caught by `Execute`'s own try/catch like any other failure — never a crash,
  never a silent fake success. `SetCustomField` reproduces `TransitionEffectExecutionService`'s own
  partial-upsert semantics locally (that helper is private to `TicketService`, no other entry
  point to call through — same reasoning that method documents on itself). `AddNote` writes a
  plain `CandidateNote` directly (bypassing `CandidateService.AddNote`) so it can attribute to
  `AutomationActionExecutionService.SystemActorUserId` (`Guid.Empty`, §0 Decision 9's fixed system
  actor) rather than whatever human happens to be signed in for the current request/call.
  **`SendEmail` is NOT attributed to the system actor** — `ITicketEmailService.Send` has no
  actor-override parameter (a Chunk 9 type, out of this chunk's scope to change), so an
  event-triggered `SendEmail` action is attributed to whichever human is signed in for that HTTP
  request; only the poller-driven `DaysInStageAtLeast` path (no HTTP request, no signed-in user)
  naturally comes out as the sentinel already. Flagged, not fixed, consistent with Chunk 16's own
  precedent for the identical gap.
  - **Circular-DI resolution, the one genuinely tricky part of this class:** `MoveStage`/`AddTag`
    call back into `ITicketService`/`ICandidateService`, both of which now also depend on
    `IAutomationTriggerService` (the four `Fire` call sites below) — constructor-injecting
    `ITicketService`/`ICandidateService` directly here would close a real cycle
    (`TicketService → IAutomationTriggerService → IAutomationActionExecutionService →
    ITicketService`, and the same shape for `CandidateService`) that a standard DI container
    cannot construct. Resolved by taking `IServiceProvider` as a constructor dependency instead
    and calling `GetRequiredService<T>()` only at the point a `MoveStage`/`AddTag` action actually
    runs — this breaks the cycle without changing what either underlying call does or how it's
    attributed. **A future session must not reintroduce a direct `ITicketService`/
    `ICandidateService` constructor dependency on this class — it will not build.**
- **`AutomationService`** (`IAutomationService`) — CRUD for `AutomationRule`/`AutomationAction`
  (+ `ListRuns`), `[ScopedLifetime]`, no constructor dependency beyond `IServiceConfiguration` (it
  never calls `Fire`/`Execute`, so it has no part in the circular-DI resolution above). Built
  closely against `WorkflowService.cs`'s real shape — the same "CRUD over a small config object
  graph, gated by one permission" precedent. `List` (paged, A10 — `.Include(x => x.Actions)` then
  `Mapper(...).ApplySearch().ApplySort().ToPagedModel()`), `Get`, `Create`/`Update` (`.Validate()`
  first per A5; a provided `JobId` checked against `TenantContext.Job` via
  `ThrowIfNotFoundAsync`), `Delete`, `AddAction`/`UpdateAction`/`DeleteAction` (mirrors
  `WorkflowService.AddEffect`/`UpdateEffect`/`DeleteEffect`), `ListRuns` (paged, scoped to one rule,
  newest `TriggeredAt` first). **`Delete` explicitly loads and removes both `AutomationAction` and
  `AutomationRun` rows**, not left to the FK alone — `AutomationRunConfiguration.cs` really does
  configure `Cascade` for `AutomationRun.AutomationRuleId` (confirmed directly, correcting §0
  Decision 8's "runs stay for audit" framing, per the spec's own explicit instruction to re-check
  this), and EF's InMemory provider does not auto-cascade to untracked dependents the way a real
  Postgres FK does, so the explicit removal is what makes both the test assertion and the real
  Postgres behavior true. `ListRuns`'s query-parameter type is `AutomationRunQueryModel` (a new,
  empty `IValidatableObject` subclass of `PagingCriteriaModel`, per CONVENTIONS.md A10's own
  documented pattern), not the bare `PagingCriteriaModel` an earlier draft of the spec's pseudocode
  literally showed — `PagingCriteriaModel` does not itself implement `IValidatableObject`, so a
  bare parameter there would not satisfy A5's `.Validate()`-first rule and would not compile.

**Four `Fire(...)` call sites**, each after the host method's own `SaveChangesAsync` (so a firing
never observes a half-committed state): `TicketService.Create` (`Fire(TicketCreated, ...)`),
`TicketService.MoveStage` (`Fire(TicketEnteredStage, ...)`, after effect execution —
`isAutomationOriginated` is threaded through to both this `Fire` call and to the transition's own
`actorId`), `CandidateService.Create` (`Fire(CandidateCreated, ...)`), `CandidateService.AddTag`
(`Fire(TagApplied, ...)`; not reached on the idempotent duplicate-tag no-op path, which returns
earlier). `DaysInStageAtLeast` has no event call site — it is fired only from
`AutomationPollingBackgroundService` (`RestApi/AGENTS.md`).

**`IAutomationService`'s `[QueryMethod]`/`[CommandMethod]` attributes were added in Session 5, not
Session 3.** Session 3 wrote the interface with no `Nullref.Analyzers.CommandQueryGenerator`
attributes at all — every sibling feature service (`IWorkflowService`, `IPipelineService`,
`ICandidateService`, etc.) carries them, and without them there is nothing an
`IMediator`-dispatching controller (every controller in this codebase, with no exception) could
call. Session 5 added `[QueryMethod]` to `List`/`Get`/`ListRuns` and `[CommandMethod]` to
`Create`/`Update`/`Delete`/`AddAction`/`UpdateAction`/`DeleteAction` — the identical split
`IWorkflowService`/`IPipelineService` use between their own reads and writes — with **no change to
the method bodies** (the class implementing the interface is untouched). This is a small, real,
in-scope fix to a file an earlier session had called finished, not a design change; the generator
itself turns each attributed method into a source-generated `{MethodName}{FeatureName}Command`/
`Query` class plus its `IRequestHandler` (feature name = the interface name with its leading `I`
and trailing `Service` stripped), which `AutomationController` (`RestApi/AGENTS.md`) dispatches
through `IMediator`, exactly as `PipelineController` already does for `IWorkflowService`. The
generator's output is not written to disk (a Roslyn source generator), so there is no physical
`Features/Automation/Commands/`/`Queries/` folder to browse — the namespaces
(`...Automation.Commands`, `...Automation.Queries`) only exist at compile time.

**53 new tests** across `Features/Automation/Services/AutomationTriggerServiceTests.cs` (8),
`AutomationActionExecutionServiceTests.cs` (9), `AutomationRecipeExpressibilityTests.cs` (4, one
per `FEATURES.md` §5.4 recipe — the "auto-reject after N days" recipe's test documents a real,
still-open functional gap: `AutomationActionConfig` has no `OutcomeReasonId` field, so a
`MoveStage` action targeting a `Rejected`-kind stage always fails `TicketService.MoveStage`'s own
`OutcomeReasonId`-required gate; the recipe's *shape* is fully expressible and fires correctly,
which is what §0 Decision 14 actually asks this chunk to prove, but it is not yet functionally
complete — a future chunk adding a real send should add an optional `OutcomeReasonId` field,
honored only by the `MoveStage` case), `AutomationCallSiteTests.cs` (6, one per call site via a
recording spy `IAutomationTriggerService`), `AutomationServiceTests.cs` (13),
`AutomationPollingBackgroundServiceTests.cs` (2, see `RestApi/AGENTS.md`). `TestBase.cs` grew
`GetAutomationTriggerService()`/`GetAutomationActionExecutionService()`/`GetAutomationService()`
plus a private `NoopAutomationTriggerService` (used by `MockData.TestHarness` and by every
`CandidateService`/`TicketService` test double that doesn't specifically exercise automation, so
`Company.AutomationsEnabled` defaulting `false` combined with a real no-op double keeps all
pre-existing tests' behavior unchanged).

## Chunk 18 — `Features/Sla/` slice, a Chunk 12 correction to `GetTimeInStage` (2026-09-23)

New `Features/Sla/Services/StaleCandidateAlertService.cs` (TIER0-CHUNK18-SPEC.md §5):
`IStaleCandidateAlertService.SendDigests()`, `[ScopedLifetime]`, no `[QueryMethod]`/
`[CommandMethod]` attributes at all — unlike every other feature service in this codebase, it is
never called from a controller, only from `AutomationPollingBackgroundService`'s SLA loop
(`RestApi/AGENTS.md`), so there is no REST-callable command/query for it and none should be added.
`SendDigests` is the *only* place `Company.SlaAlertingEnabled` is checked (its first line, before
touching `GetTimeInStage` or any `JobRoleActor`/`UserAccount` query) — see `TenantDataContext/
AGENTS.md` for why this must never be nested inside, or combined with, `Company.AutomationsEnabled`.

**A correction to already-shipped Chunk 12 behavior, not new-chunk-only content:**
`AnalyticsService.GetTimeInStage`'s stalled-ticket computation now requires `stage.Kind ==
StageKindConstants.Active` in addition to `stage.TargetDays.HasValue` before flagging a current
ticket as stalled. Before this chunk, the method flagged *any* stage with `TargetDays` set,
regardless of `Kind` — nothing validated that `TargetDays` could only be set on an `Active`-kind
stage, so a tenant could (accidentally or otherwise) set it on a `Rejected`/`Hired`/`Withdrawn`/
`OnHold`-kind stage and have every ticket that ever landed there reported as perpetually stalled
forever, directly contradicting `StageKindConstants.OnHold`'s own doc comment ("excluded ... from
time-in-stage SLA breaches"), a claim the pre-Chunk-18 code did not actually enforce. This gap had
never been caught because the existing test
(`GetTimeInStage_CountsStalledOnlyWhenTargetDaysIsSetAndExceeded`) only ever exercised
`Active`-kind stages. Fixed by adding the `Kind == Active` guard directly in `GetTimeInStage`
(`Features/Analytics/Services/AnalyticsService.cs`), covered by a new regression test,
`GetTimeInStage_NeverFlagsANonActiveStageAsStalledEvenWithTargetDaysSet` (a `Rejected`-kind stage,
`TargetDays = 5`, a ticket sitting in it 100 days, asserting zero stalled tickets) — this test
fails against the pre-fix code path and passes after it. **A future session must not "fix" this
back** by removing the `Kind` check to make some other stage type flag as stalled again; the
`Kind == Active` requirement is the deliberately-corrected behavior, not an oversight.

**`StalledTicketModel` extended additively** with `JobId` (`Guid`), `JobTitle` (`string`),
`StageName` (`string`) — no existing field renamed or removed, so every pre-existing caller/test of
`GetTimeInStage` is unaffected. Needed because the Analytics dashboard's own stalled-list table is
already scoped to one job at a time (so never needed `JobId`/`JobTitle`), but `SendDigests` groups
stalled tickets **by recruiter across every job they recruit for**, which needs `JobId` to resolve
`JobRoleActor` rows and `JobTitle`/`StageName` to build the digest's own table columns
(`FEATURES.md` §7.5). `GetTimeInStage(jobId: null)` was already confirmed to compute tenant-wide,
across every pipeline, with no filtering at all when `jobId` is omitted — unlike `GetFunnel`/
`GetApplicationDropOff` (`TIER0-CHUNK12-SPEC.md` §0 Decision 9), which fall back to the tenant's
default pipeline when `jobId` is omitted, `GetTimeInStage`'s per-ticket, per-stage shape has no such
restriction, so no new query method was written for this chunk — `SendDigests` calls this one,
now-corrected method directly.

**Two genuine, non-obvious departures from Chunk 17's own `AutomationRule`/`AutomationRun`
patterns — both deliberate, not gaps a future session should "fix" to match Chunk 17:**

- **Per-recruiter digest grouping, not per-job (Decision 6).** `SendDigests` groups every stalled
  ticket by the `UserId` of each live `Recruiter`-role `JobRoleActor` on the ticket's job, then
  builds exactly one email per recipient covering every stalled ticket across every job they
  recruit for tenant-wide. A recruiter running several open reqs gets one nightly email, not one
  per req. This matches the real product this codebase is modeled on (per `FEATURES.md` §7.5's own
  single, un-scoped subject line, "Please Review Stale Applicants!", never "... for Job X") and
  avoids flooding a busy recruiter's inbox. `JobRoleActor`'s unique index really is `(JobId,
  JobRole, UserId)`, not `(JobId, JobRole)` — more than one `Recruiter` per job is a real, supported
  state, so a job with two recruiters notifies both, never an arbitrary pick of one (Decision 5). A
  `Recruiter`-role actor whose `UserAccount.IsActive` is `false` is skipped entirely (Decision 7,
  the same liveness gate `AuthService`'s login query already applies), and a job with zero live
  `Recruiter` actors is silently excluded from that run's digest — never escalated to a fallback
  recipient (Decision 14, a known, accepted gap, not a bug).
- **No dedupe ledger, unlike `AutomationRun` (Decision 9).** Every run recomputes the tenant's
  *entire* current stalled set from scratch (via `GetTimeInStage`) and emails every affected,
  still-live recipient, with nothing recording "this ticket was already included in a previous
  digest" the way `AutomationRun` exists specifically to stop a `DaysInStageAtLeast` *action* from
  re-firing every 15-minute tick against a ticket that hasn't moved. This is not the same problem:
  `AutomationRun`'s dedupe protects against a repeated **action** (an email/move that changes
  candidate state); this digest is a nightly informational nag that is *supposed* to keep
  reminding the recruiter every night until the underlying stall is actually resolved — exactly the
  reference product's own behavior. **A future session must not add a dedupe ledger here to "match"
  `AutomationRun`'s pattern** — doing so would make the digest quietly stop reminding recruiters
  about tickets that are still genuinely stalled, which is a regression, not a fix. For the same
  reason, no persisted "digest sent" audit log exists either (Decision 10) —
  `LoggingEmailSender`'s own outbox file already durably records every attempted send, which is
  sufficient at this codebase's current stub-email-sender stage; a real "sent digests" history view
  is flagged as a natural future addition, not built here.

**Email mechanism** — a fixed, hardcoded HTML/plain-text body built directly in
`StaleCandidateAlertService.BuildBody`, sent via the existing `IEmailSender.Send(toEmail, subject,
body)` (Chunk 9's placeholder signature, unchanged). Deliberately **not** a new `EmailTemplate` row
and **not** routed through `TicketEmailService` (Decision 11) — that service's entire design is
one-`EmailTemplate`-rendered-against-one-`Ticket`'s-one-candidate, with a `TicketEmail` audit row
against that one ticket; this digest spans many tickets/candidates/jobs in a single message to a
`UserAccount`, not a candidate, a shape `TicketEmailService` has no way to express. The body follows
`FEATURES.md` §7.5's table shape (Candidate / Days in Current Stage / Job / link) with one
deliberate addition — a **Stage** column — since a per-recruiter digest can span stages with
different `TargetDays` values (HireHub's SLA is per-stage, unlike the single tenant-wide number the
reference product's screenshot showed). Each row's link is `{AppBaseUrl}/tickets/{ticketId}}` when
the optional `AppBaseUrl` configuration key (`RestApi/AGENTS.md`) is set, degrading to the raw
`TicketId` — never a broken URL — when it isn't.

**11 new tests** in `Features/Sla/Services/StaleCandidateAlertServiceTests.cs` (9) and
`Features/Analytics/Services/AnalyticsServiceTests.cs` (extended, +2: the `Kind == Active`
regression test, plus asserting the stalled row's new `JobId`/`JobTitle`/`StageId`/`StageName`
fields) — covering the no-op-when-disabled/no-stalled-tickets cases, the two-recruiters-on-one-job
fan-out, the zero-recruiters-on-a-job drop, the one-recruiter-two-jobs single-digest merge, the
inactive-recruiter skip, per-recipient try/catch isolation, and the `AppBaseUrl` link/fallback
behavior. `Features/Automation/Services/AutomationPollingBackgroundServiceTests.cs` gained 2 more
(`RestApi/AGENTS.md`) proving the SLA loop's independence from the automation-poll loop's own flag
and cadence.

## Chunk 19 — `Features/JobKickoff/` slice (2026-09-23)

New `Features/JobKickoff/{Models,Services,Utilities}` (TIER0-CHUNK19-SPEC.md §4-§5):
`IJobKickoffService`/`JobKickoffService`, `[ScopedLifetime]`. `Models/JobKickoffModel.cs`
(`JobKickoffModel`/`SaveJobKickoffModel`) follows `ScorecardModel`/`SaveScorecardModel`'s own
`AbstractValidatableModel`/`IModel` pattern exactly — no deviation was needed once confirmed
against the real precedent, copied from the spec's own §4 sketch verbatim. `Utilities/
Extensions.cs`'s `ToModel()` maps every field 1:1, the same shape `Scorecard`'s own
`Extensions.cs` uses.

`Get`/`Create`/`Update` carry **no permission check in the service at all** — that's the
controller's plain `[HasPermission]`/`[HasJobPermission]` gate (Decision 7; `RestApi/AGENTS.md`).
`Create` rejects a second kickoff for a job already holding one (`InvalidOperationException`,
matching `ScorecardService.Create`'s own duplicate-rejection shape); `Update` deliberately does
**not** touch any of the three `...ApprovedAt`/`...ApprovedByUserId` pairs, even when one or more
is already set (Decision 6, a stated Known Gap — see `src/AGENTS.md`).

**Each `SignAs*` method (`SignAsHiringManager`/`SignAsRecruiter`/`SignAsCoordinator`) follows the
identical shape: a real `JobRoleActor` membership check first** — does the caller hold a
`JobRoleActor` row for `(JobId, THAT specific JobRole, caller's UserId)` — **confirmed exception
type: `ArgumentException`**, not the spec's own illustrative `UnauthorizedAccessException`
placeholder. Confirmed against both `InterviewParticipantValidator.Validate` (Chunk 10) and
`ScorecardSubmissionService.CreateOrUpdateMine`'s own "not an `InterviewPanelParticipant`" check
(Chunk 11 Decision 8) — both throw `ArgumentException` for this exact class of check ("the caller
does not hold the required relationship"), which the spec's own Decision 7 text names explicitly
as the precedent to match; verified directly in `JobKickoffService.cs` before writing this, not
taken on Session 2's own report alone. `InvalidOperationException` stays reserved for the
already-signed-slot rejection (a second sign attempt on an already-signed role, regardless of who
attempts it) and the duplicate-`Create` rejection — the same two-exception-type split
`ScorecardService`/`ScorecardSubmissionService` already use. No permission check inside `SignAs*`
either beyond the controller's job-scoped `ViewCandidates` floor — the real authorization **is**
the membership check itself; unlike `ScorecardSubmission.Submit` (Chunk 11 Decision 9), no
defense-in-depth permission is layered on top, since there is no broader claim a permission would
need to narrow (a kickoff sign-off's authorization already is exactly "does the caller hold this
exact role on this exact job").

**The deliberate divergence from `ScorecardService`'s own read-gate pattern (Decision 7) — flagged
here explicitly so a future reader does not "fix" it back to match the nearest precedent.**
`JobKickoffService.Get` is reached through the controller's job-scoped
`[HasJobPermission(ViewCandidates, Job)]`, **not** the plain tenant-wide
`[HasPermission(ManageJobs)]` `ScorecardService`'s own `GetScorecard` action uses on the same
`JobController` (confirmed by reading `JobController.cs` directly). This is not a copy error:
copying `ScorecardService`'s gate verbatim would silently lock a job-scoped-only `Coordinator` (no
tenant-wide `ManageJobs` — `Coordinator`'s own `ImpliedPermissions` entry is only
`[ViewCandidates, ViewKanbanBoard, AssignTickets]`) out of ever reading the very document they are
being asked to sign off on, defeating the feature's own purpose. `ViewCandidates` is the actual
common floor every one of the six `JobRoleConstants` members implies. **A future chunk that
"normalizes" `JobKickoff.Get`'s permission gate to match `ScorecardService.Get` would reintroduce
exactly the bug this decision was written to avoid.**

**Test coverage:** `Features/JobKickoff/Services/JobKickoffServiceTests.cs`, 21 new tests (586
total, up from 565) — one-kickoff-per-job enforcement; empty-`Objectives`/`Qualifications`
rejection on both `Create` and `Update`; each of the three sign actions accepting the correct role
holder and rejecting a caller holding a *different* one of the three roles or none at all; a
second sign attempt on an already-signed slot rejected regardless of who attempts it;
`IsFullySignedOff` correct across all eight combinations of the three slots (a `[Theory]`); a
job-scoped-only `Coordinator` able to `Get`/sign their own slot but unable to pass `ManageJobs` for
`Create`/`Update` (asserted directly against `IJobAuthorizationService`, the real mechanism the
controller attributes call, alongside the actual service workflow); and `Update` after a signature
exists leaving every `...ApprovedAt`/`...ApprovedByUserId` pair untouched **by value**, not merely
non-null.


## Chunk 20 — `Features/Analytics` report-type framework (2026-09-23)

`TIER0-CHUNK20-SPEC.md` — formalizes FEATURES.md §5.2's Cohort/Activity/Snapshot report-type
framework as a first-class, queryable concept: a new `ReportTypeConstants` grouping enum
(`Infrastructure/AGENTS.md`'s Chunk 20 section), a `ReportType` field on every report response
model, a new `GET /analytics/report-catalog` endpoint (`RestApi/AGENTS.md`'s Chunk 20 section),
and a real cohort-anchoring bug fix in `GetApplicationDropOff` — split across three sessions
(0: spec verification, 1: backend, 2: Angular/documentation/closeout) per the spec's own §10.

**Full classification of all eight existing reports** (spec §0 Decision 3, verified against the
real, current `AnalyticsService.cs` rather than assumed from spec prose):

| Report | `ReportType` | Why |
|---|---|---|
| `funnel` | Cohort | Groups by each ticket's own cohort entry date, follows the same ticket forward via its max ordinal reached among non-terminal-failure stages (Rejected/Withdrawn are excluded from both the funnel rows and the max-ordinal calc — a 2026-09-27 fix, see PROGRESS.md's Chunk 37 entry); maturity-gated. |
| `source-effectiveness` | Cohort | Identical shape to `funnel` — same per-ticket cohort entry date, same maturity gating. |
| `application-drop-off` | Cohort | Newly classified this chunk (Chunk 12 left it unclassified) — groups a session by its own `Started`-event date and follows that exact session through the question funnel to submission; the one shape that can validly compute a conversion rate (`SubmittedRate`, per-question `AnsweredRate`). |
| `time-in-stage` | Snapshot | No date-range parameter at all — `CurrentCount`/`StalledCount` are both "as of right now" state. |
| `pipeline-counts` | Snapshot | No date-range parameter, pure "tickets currently sitting in each stage right now." |
| `hires-over-time` | Activity | Groups hire events by the week they occurred (`TicketStageTransition.OccurredAt`) — group-by-event-date, no cohort-following, no gating. |
| `time-to-fill-hire` | Activity | Filters by each event's own occurrence date (`Opening.ClosedAt` / the hire transition's `OccurredAt`) — group-by-event-date, same as `hires-over-time`. |
| `time-to-first-posted` | Activity | Same shape — filters by the earliest `Posted` `JobEvent`'s own `OccurredAt`. |

**No fourth "completed-outcome" category invented** for `time-to-fill-hire`/`time-to-first-posted`
(spec §0 Decision 4), despite Chunk 12 Decision 6's "opposite shape from Cohort" phrasing inviting
that reading. Activity's own definition — "group by when the event happened" — already covers a
completed instance grouped by its completion date; a duration is just that event's payload, the
same way `hires-over-time`'s payload is a bare count. Considered and rejected explicitly, not
silently resolved.

**A real, verified query-shape bug in already-shipped Chunk 12 code, fixed within this chunk's own
small scope (mirroring Chunk 18's own precedent above for finding and fixing a Chunk-12 gap):**
`GetApplicationDropOff` filtered every individual `ApplicationFunnelEvent` by the request's date
range independently — `x.OccurredAt >= rangeFrom && x.OccurredAt <= rangeTo` at the query level —
then counted each event type's distinct `SessionId`s separately, rather than anchoring cohort
membership once on each session's own `Started`-event date and following that whole session
forward regardless of when its later events land, the way `GetFunnel`/`GetSourceEffectiveness`
both correctly do. Concretely: a session that started before the window and submitted inside it
had its `Started` event excluded from `StartedCount` but its `Submitted` event included in
`SubmittedCount` — `SubmittedCount` could exceed `StartedCount`, capable of pushing `SubmittedRate`
above 100%, a mathematically broken result for a rate this chunk's own suppression contract
guarantees is either a real ratio or `null`. **Fix:** pull every `ApplicationFunnelEvent` for the
one required `jobId` (no date filter at the query level — bounded by one job's own application
traffic, not tenant-wide volume, so Chunk 12 Decision 8's performance concern doesn't apply),
compute each session's own entry date from its `Started` event (`ApplicationFunnelEvent`'s own doc
comment confirms exactly one `Started` row per session, "created once per form load" — no
fallback needed), gate cohort membership on that entry date falling in `[rangeFrom, rangeTo]`, then
count `StartedCount`/`SubmittedCount`/every question's `ViewedCount`/`AnsweredRate` from **all** of
a cohort session's events regardless of when they individually occurred. Covered by two regression
tests in `AnalyticsServiceTests.cs`:
`GetApplicationDropOff_SessionStartedBeforeWindowAndSubmittedInsideIt_IsExcludedFromBothCounts`
(confirmed failing against the pre-fix code, passing after) and
`GetApplicationDropOff_SessionStartedInsideWindowAndSubmittedAfterIt_IsCountedInBoth` (guards
against the fix becoming "only count events strictly inside the window," which would just move the
bug rather than remove it). **Deliberately no maturity gating added** to this report (a separate,
reasoned non-fix, not an oversight) — the forward-looking-cohort failure mode maturity gating
guards against is calibrated to a hiring pipeline's weeks-long timescale
(`PipelineStage.TargetDays`); an application session's own completion timescale is minutes to
hours, and there is no `TargetDays`-equivalent concept anywhere in the `CustomField`/
`JobCustomField`/`ApplicationFunnelEvent` model to derive an analogous window from. Flagged as a
known, accepted small gap for a future chunk to revisit only if it proves to matter in practice.

**`hires-over-time`/`pipeline-counts` — spec §4's (a)/(b) wrapper-model choice resolved as (a):
new wrapper models, changing these two methods' return types.** `HiresOverTimeBucketModel`/
`PipelineStageCountModel` are each one *row*, not the report, so neither had anywhere to hang a
`ReportType` field — the spec left the choice open between (a) a new thin wrapper
(`HiresOverTimeReportModel { ReportType, List<HiresOverTimeBucketModel> Buckets }` /
`PipelineStageCountsReportModel { ReportType, List<PipelineStageCountModel> Stages }`), breaking
`IAnalyticsService.GetHiresOverTime`/`GetPipelineCounts`'s return types, versus (b) leaving them
returning the bare `ListItemsModel<T>` unchanged and relying on the catalog endpoint alone for
these two reports' `ReportType`. The spec's own stated tie-breaker for (b) — "prefer (b) if
`analytics.ts` already destructures these two endpoints' response shape in a way a wrapper change
would break" — turned out not to apply: Session 0's verification found `analytics.ts` assigns the
raw HTTP response straight onto a bare-array-typed signal with no `.items` unwrapping anywhere,
which was **already** a real, pre-existing type mismatch against the current (pre-Chunk-20)
`ListItemsModel<T>` shape, unrelated to and unaffected by this chunk's own (a)/(b) choice (fixed in
Session 2, `Website/AGENTS.md`'s Chunk 20 entry). With that tie-breaker inapplicable, (a) was
chosen for the reason the spec itself gives it: consistency with every other report exposing its
own `ReportType` on its response model, at a real C#-side diff cost confirmed small before
choosing — every call site of `GetHiresOverTime`/`GetPipelineCounts`/`HiresOverTimeBucketModel`/
`PipelineStageCountModel` was grepped first, and only `AnalyticsService`'s own interface+impl and
`AnalyticsController`'s two actions referenced these return types anywhere in `.cs` code, with no
existing test touching either method at all.

**`GetReportCatalog`** — a pure, static, no-database-access method (`[QueryMethod]`, still
dispatched through `IMediator` like every other method here, per this codebase's blanket rule) —
returns a fixed, hand-written eight-row list (`AnalyticsReportCatalogEntryModel`:
`ReportName`/`DisplayName`/`ReportType`/`RequiresJobId`/`Description`), one per report in the
classification table above; `application-drop-off` is the only `RequiresJobId = true` row. **Note
on the spec's own "nine rows" wording** (§7/Definition of done): that count is **models** (the
eight report models plus `AnalyticsReportCatalogEntryModel` itself = nine), not catalog rows — the
catalog itself returns exactly eight, matching Decision 3's table and the real, pre-existing
`AnalyticsController_EveryActionRequiresViewAnalytics` test's own eight-report baseline. Confirmed
by the lead session (`PROGRESS.md`, "confirming Session 1's '8 vs 9 rows' question") as an internal
miscount in the spec's own prose, not a real design question — no spec or code change needed.

No new `PermissionConstants` value (`report-catalog` reuses `ViewAnalytics`, the same single-
capability gate every other `AnalyticsController` action already uses) and no entity/migration —
`ReportTypeConstants` is code/API-only, never persisted.

## Chunk 21 — Record-keeping, holds, and retention: `Features/RecordKeeping/` (2026-09-23/24)

`TIER0-CHUNK21-SPEC.md` — six sessions (0: spec verification, 1: schema, 2: `TicketService`/
`JobService` rewrite, 3: `Features/RecordKeeping/` services, 4: purge worker, 4b: purge-worker
defect fixes, 5: REST/documentation/closeout). Retrofits soft-delete/tombstoning onto the one
entity in this codebase that could actually be hard-deleted (`Ticket`), adds a first-class
`LegalHold`/`RetentionPolicy` model, and ships a background purge worker that is the one place in
this codebase that ever physically, permanently removes a row as a matter of normal, ongoing
operation.

**Two real, verified findings that reframed this chunk before any code was written (Decisions
2/3, confirmed against the real source, not assumed from `FEATURES.md` prose):**
1. `TicketService.Delete` was this codebase's only hard-delete path with real personnel-record
   character -- its own doc comment already said, in almost `FEATURES.md` §8.2's exact words, that
   destroying stage history is wrong because that history is the evidentiary record a
   discrimination charge asks for. Every other `TenantContext.<X>.Remove(...)` call site in the
   solution (`JobRoleActor`/`CustomField`/`AutomationRule`/etc., `JobCustomField`,
   `StageTransition`/`TransitionRule`/`TransitionEffect` -- the last two only found by Session 0's
   own re-grep, not literally named in the spec's own enumeration) is ordinary tenant
   configuration with no personnel-record character.
2. That same hard delete's real blast radius was larger than "destroys stage history": four FKs
   onto `Ticket` (`Offer`/`TicketEmail`/`InterviewPanel`/`InterviewSlotOffer`) were configured
   `Cascade`, so deleting a `Ticket` also silently destroyed the candidate's `Offer` (compensation,
   letter content), every `TicketEmail` (including a sent rejection email), and the
   interview-scheduling record -- exactly the artifacts `FEATURES.md` §8.2's own "preserve
   artifacts" bullet names. A fifth, related, smaller bug was found and **reported, not fixed**:
   `AutomationRun`'s FK onto `Ticket` was configured `Restrict`, not `Cascade`, so the pre-chunk
   hard delete would already have thrown a Postgres FK violation for any ticket with automation
   history -- a latent defect the EF Core InMemory test provider (every test in this project) never
   surfaced. Moot once `Delete` never physically removes a `Ticket` again (below), but recorded as
   a second, independent, real defect in the exact code this chunk corrected.

**`TicketService.Delete` -- rewritten from a hard delete to a tombstone.** Same route
(`DELETE /tickets/{id}`), same `EditCandidates` permission, same 204 contract, same "gone from a
subsequent `GET`" behavior a caller sees -- only the underlying mechanism changed. It now sets
`Ticket.IsDeleted`/`DeletedAt`/`DeletedByUserId` instead of removing rows, writes one
`IAuditService.Log(Ticket, id, Delete, Recruiting, RoutineRecruiting)` entry (the first audit
coverage extension beyond `TIER0-CHUNK3-SPEC.md`'s original `Candidate`/`CandidateDemographic`-only
scope), and is idempotent -- a second `Delete` on an already-tombstoned ticket is a no-op, not an
exception (its own lookup uses `.IgnoreQueryFilters()` for exactly this reason: `TenantDataContext`
Chunk 21's own `HasQueryFilter(x => !x.IsDeleted)` on `Ticket` would otherwise hide an
already-tombstoned ticket from `Delete`'s own lookup and turn the required no-op into a
not-found). Deliberately does **not** check `LegalHold` -- that check lives in the purge worker
only (below), since tombstoning destroys nothing a hold needs to protect against. Nothing under a
tombstoned `Ticket` (its `TicketStageTransition` history, `Offer`, `TicketEmail`,
`InterviewPanel`/`InterviewSlotOffer`) is touched by an interactive delete any more -- proven
directly by `TicketServiceTests.Delete_CascadedOfferAndTicketEmailRows_SurviveTheDelete`, closing
the Decision 3 cascade-destruction gap for the two FKs it exercises (the underlying mechanism --
nothing under `Ticket` is removed at all any more -- covers `InterviewPanel`/`InterviewSlotOffer`
identically, though they were not separately seeded in that same test).

**`JobService`** -- `RecordEvent`'s existing `Posted` branch now also writes one
`JobPostingSnapshot` row (`Title`/`Description`/`Location` -- the three fields the public career
site actually renders), capturing "the job posting as it appeared [to candidates]" at the one
moment it actually went live; a re-post after an edit writes a second, distinct row. A plain
content edit or a non-`Posted` event (`Closed`, etc.) writes nothing. New
`GetPostingHistory(jobId)` (`[QueryMethod]`) reads these rows newest-first -- the REST route
(`GET /jobs/{id}/posting-history`, `ManageJobs`) was added in Session 5, see `RestApi/AGENTS.md`.

**`Features/RecordKeeping/` -- `IRecordKeepingService`.** Hold open/close/list, retention-policy
set/get-current/get-history, and the "comparable position" compliance query -- a mixed
command+query interface, the same shape `IAuditService`'s own `Log`+`Search` already established.
`[ScopedLifetime]`, `IAuditService` as an explicit sibling-service dependency (the same shape
`DemographicDataService` already uses) -- every hold/retention-policy write is audited.
`OpenHold`'s existence check for a `Ticket`-scoped hold deliberately uses `.IgnoreQueryFilters()`,
not a bare lookup -- a litigation hold opened *after* a ticket has already been tombstoned is
exactly the scenario this mechanism exists for, and a bare lookup would make an already-tombstoned
ticket permanently unholdable, defeating the point of the purge worker's own hold check
(confirmed correct by the lead session, `PROGRESS.md`). `CloseHold` throws on an already-closed
hold (a closed hold is never re-opened -- a matter held again later opens a new row instead, so the
history of "held, released, held again" survives as separate rows). `SetRetentionPolicy` closes
the currently-open row for a `RecordClass` (if any) and always opens a new one -- the same
close-and-replace shape `JobService.SetRecruiter` uses for `JobRecruiterHistory`, but unlike
`SetRecruiter` it does **not** no-op on an unchanged value: every deliberate retention-policy-
setting action is its own event worth its own effective-dated row. `GetComparablePositions` pulls
every `Ticket` for a job with `.IgnoreQueryFilters()` (including a tombstoned-but-not-yet-purged
one -- a charge can legitimately ask about a candidate whose ticket was later deleted), and for
each reconstructs its stage as of a past date from `TicketStageTransition` alone (excluding
`WasSkipped` rows, the same convention `AnalyticsService` already applies) -- no new table, no new
index, gated by `ViewAuditLog` (reused, not a new permission) at the controller.

**`IRetentionPurgeService.PurgeEligibleTickets`** -- background-only (no `[CommandMethod]`/
`[QueryMethod]`, never REST-callable, the same shape `IStaleCandidateAlertService.SendDigests`
already has), called once per tenant per tick by `AutomationPollingBackgroundService`'s third loop
(`RestApi/AGENTS.md`). No-ops immediately if `Company.RetentionPurgeEnabled` is not `true`, and
again if no current `RetentionPolicy` exists for `TicketApplicationRecord` (never guesses a
duration). For each tombstoned ticket whose retention anchor --
`Max(Ticket.CreatedTimestamp, its latest terminal-kind (Hired/Rejected/Withdrawn)
TicketStageTransition.OccurredAt)`, a direct implementation of 29 CFR 1602.14's "1 year from
creation or the personnel action, whichever is later" -- is at or before the policy's cutoff, it
re-checks `LegalHoldChecks.IsHeld` (a ticket-scoped OR job-scoped hold -- a `Job`-scope hold covers
every ticket under it) **immediately before acting, every run, not cached**: a held ticket is
skipped and a `Denied` audit entry is written every time it's checked, for as long as the hold
stays open -- deliberately not deduplicated, since a repeated compliance record is the point, not
noise. An unheld, eligible ticket is physically removed.

**Two real defects found in Session 4, both fixed in Session 4b -- this is the one place in this
chunk where "verify before writing code" turned up genuinely new information, not just confirmed
old assumptions, and it is worth reading `RetentionPurgeService`'s own class doc comment in full,
not just this summary:**

1. **The `TenantContextBase<Guid>` FK-`Restrict`-override bug (first found in the "Chunk 16
   follow-up" `PROGRESS.md` entry, 2026-09-22) is now confirmed to affect the live, in-process EF
   model that actually executes deletes -- not merely generated migration SQL, which is all that
   finding had been checked against until now.** `TenantContextBase<Guid>.OnModelCreating` calls
   `ApplyConfigurationsFromAssembly` (where every entity's own `.OnDelete(DeleteBehavior.X)` call
   runs) and then, inside its own `CreateMappings`, unconditionally forces every foreign key on
   every non-owned entity type back to `Restrict` -- regardless of what that FK's own
   `Configuration` class said. Concretely, this meant `PurgeEligibleTickets`, exactly as spec'd
   (relying on `Offer`/`TicketEmail`/`InterviewPanel`/`InterviewSlotOffer`'s configured `Cascade`
   to take those rows down with the `Ticket`), could never actually purge a ticket that had gone
   through a real interview loop with scorecards -- which is the common case for a terminal ticket,
   not an edge case -- because the FK violation threw before the purge could complete.
   `RetentionPurgeService` no longer relies on cascade/SetNull for anything reachable from
   `Ticket`: before removing a `Ticket` row it explicitly queries and removes every real
   descendant row anywhere underneath it, leaves first, in dependency order. **The full list --
   verified by grepping every `HasForeignKey`/`HasOne` call in `TenantDataContext/Configuration/`
   for a transitive path down to `Ticket`, not assumed from the spec's own four-name list -- turned
   out to be fourteen entity types deep**, not four:
   `ScorecardSubmissionAnswer`/`ScorecardSubmissionRating`/`CustomQuestion`/
   `InterviewKitFocusAttribute`/`ScorecardSubmission`/`InterviewPanelParticipant`/`InterviewKit`/
   `InterviewPanel`/`InterviewSlotOption`/`InterviewSlotOffer`/`Offer`/`TicketEmail`/
   `AutomationRun`/`TicketStageTransition`, then `Ticket` itself. **There is no structural
   guarantee this list stays complete as the schema evolves** -- this is a real, load-bearing
   maintenance note, flagged prominently in `RetentionPurgeService`'s own class doc comment: a
   future chunk that adds a new child table scoped under `Ticket`, `InterviewPanel`, or
   `InterviewSlotOffer` needs its own removal added to this list too, or that new table's rows
   will silently block every future purge of any ticket that has one. This was a deliberate
   engineering choice (an explicit, individually-reviewable list of queries, not a generic
   reflection-based graph walk) for the one place in the codebase that permanently destroys data --
   but it means this list is not self-maintaining, and nobody currently checks it for
   completeness except a human reading this note. The underlying `TenantContextBase<Guid>` bug
   itself remains unfixed at its source (out of this chunk's scope -- an external package, and a
   codebase-wide issue affecting every other service that relies on a configured `Cascade`/
   `SetNull` FK, not just this one) and every other service in this codebase equally affected has
   not been individually audited.
2. **One poisoned ticket could silently contaminate every ticket enumerated after it in the same
   tenant's sweep.** All tickets in one tenant's sweep share a single `TenantContext`
   (`[ScopedLifetime]`, one instance per tenant per tick, not one per ticket). When one ticket's
   delete failed partway through, its staged-but-uncommitted removals stayed in the
   `ChangeTracker`, so the next ticket's own `SaveChangesAsync` was forced to flush that leftover
   state too and failed for a reason unrelated to it -- worse than "one ticket's failure is
   isolated," the partial-failure principle this loop was supposed to mirror from
   `AutomationPollingBackgroundService`. **Fix:** each ticket's delete now runs inside its own
   `TenantContext.Database.BeginTransactionAsync()`, committed on success; on any exception the
   transaction is rolled back **and** `TenantContext.ChangeTracker.Clear()` is called before the
   loop continues to the next ticket. The transaction gives each ticket's multi-table delete a
   real atomic unit against a real (Postgres) database; `ChangeTracker.Clear()` is what actually
   fixes the contamination, since a rolled-back transaction only undoes what reached the database,
   not what a failed attempt left behind as tracked, staged entity state in the shared context.
   Against EF Core's InMemory provider (every test in this project), `BeginTransactionAsync()` is
   a documented no-op -- already suppressed tenant-wide in `TestBase`, the same "InMemory can't
   give the real guarantee, but the surrounding logic should still run" reasoning
   `AuditService.Log`'s own `isRelational` check already established.

**`Company.RetentionPurgeEnabled` -- default `false`, independent of `AutomationsEnabled`/
`SlaAlertingEnabled`. Turning purging on for a tenant is two separate, deliberate steps, both
required -- neither alone does anything:** (1) set a `RetentionPolicy` for
`TicketApplicationRecord` via `SetRetentionPolicy` (a tenant is seeded with a default 365-day/
"29 CFR 1602.14" policy at provisioning time, so most tenants already have step 1 done); **and**
(2) flip `Company.RetentionPurgeEnabled` to `true` (via `CompanyModel`/`UpdateCompanyModel`/
`CompanyService`, exposed from the start -- Decision 14's own corrective to `AutomationsEnabled`'s
original ship-without-exposure mistake). Soft-delete/tombstoning (`TicketService.Delete`) is
**always** on regardless of this flag -- a recruiter can hide a ticket from their board the moment
this chunk ships; nothing is ever physically purged until a tenant does both of the above. Neither
step alone is sufficient: a tenant with the flag on but no policy gets zero purge activity (never
guesses a duration); a tenant with a policy but the flag off also gets zero purge activity.

See `TenantDataContext/AGENTS.md` for `LegalHold`/`RetentionPolicy`/`JobPostingSnapshot`'s own
entity shapes and `Ticket`'s new tombstone columns/query filter, `RestApi/AGENTS.md` for
`RecordKeepingController`/the third background loop, and `PROGRESS.md`'s "Chunk 21" entries
(Sessions 0 through 5) for the full session-by-session record.


## Chunk 22 — `Features/ApplicationIntegrity/` slice, `AnonymousApplicationService.Submit` rewrite (2026-09-24)

`TIER0-CHUNK22-SPEC.md` §6–§8 (`FEATURES.md` §5.10) — four sessions (0: spec verification, 1:
schema, 2: `Features/ApplicationIntegrity/` services, 3: `Submit` rewrite/`TicketModel`/
`TicketListQueryModel` wiring, 4: REST/documentation/closeout).

**`Features/ApplicationIntegrity/` — `IApplicationIntegrityService`/`ApplicationIntegrityService`.**
`[ScopedLifetime]`, `ServiceBase(IServiceConfiguration, IConfiguration)` — the CRUD half mirrors
`OutcomeReasonService`'s shape, the `IConfiguration`-constructor-injection half mirrors
`StaleCandidateAlertService`'s. `ListBlocklistEntries`/`AddBlocklistEntry`/`RemoveBlocklistEntry`
carry `[QueryMethod]`/`[CommandMethod]` (REST-callable, `RestApi/AGENTS.md`'s
`ApplicationIntegrityController`); `IsBlocklisted`/`EvaluateHeuristics` carry neither — plain,
internal-caller-only methods `AnonymousApplicationService` calls directly, the same
"internal-caller-only, no attribute" shape `IRetentionPurgeService.PurgeEligibleTickets` already
established for its own background-only caller.

- **`AddBlocklistEntry`** normalizes `Value` to lowercase and does its own pre-check for an
  existing `(Type, Value)` row, throwing `DuplicateSpamBlocklistEntryException` — **not** relying
  on the database, because the generated migration's composite index came out non-unique despite
  the entity's `[Indexed(..., isUnique: true)]` attributes (`TenantDataContext/AGENTS.md`'s Chunk
  22 section), and the EF Core InMemory test provider doesn't enforce a unique index at all
  regardless. Same plain `class X(string message) : Exception(message)` shape as
  `DuplicateTenantException`/`DuplicateUserEmailException`
  (`ApplicationIntegrityServiceExceptions.cs`).
- **`IsBlocklisted(email, ipAddress)`** — lowercases `email`, extracts its domain (substring after
  `@`), and checks all three `SpamBlocklistEntry` types in one `AnyAsync` call. The hard block
  (Decisions 8/9) — only this method, never a heuristic, ever rejects a submission outright.
- **`EvaluateHeuristics(candidateId, jobId, email, phone, ipAddress)`** — soft-flag-only, never
  throws, never blocks (Decision 9). **First-match-wins, in this exact order** — the spec's own
  explicitly-named "easiest place to get this session wrong" risk was computing all four
  independently instead of short-circuiting once one has already fired:
  1. **IP velocity** — counts `AuditEntry` rows (`SubjectType = Ticket, Action = Create,
     IpAddress = <this IP>, OccurredAt >= windowStart`); no `.IgnoreQueryFilters()` needed
     (`AuditEntry` carries no query filter of its own). Fires at
     `ApplicationIntegrityIpVelocityThreshold` (default `5`) within
     `ApplicationIntegrityVelocityWindowMinutes` (default `60`).
  2. **Email-domain velocity** (only if `email` non-null) — a live query against `Ticket`/
     `Candidate` joined in-memory (domain isn't a captured audit field), with an explicit,
     self-documented `.IgnoreQueryFilters()` — the third such call site in this codebase, after
     `RetentionPurgeService`'s purge worker and `RecordKeepingService.GetComparablePositions` —
     so a tombstoned spam batch still counts toward the pattern. Fires at
     `ApplicationIntegrityEmailDomainVelocityThreshold` (default `10`, deliberately higher than
     the IP threshold — a shared corporate/university domain producing several genuine applicants
     in an hour is normal in a way a shared IP producing five submissions usually isn't).
  3. **Cross-job duplicate** (only if `email` non-null) — distinct `JobId` count for this
     `candidateId`'s `Ticket` rows (also `.IgnoreQueryFilters()`) within the window. Fires at
     `ApplicationIntegrityCrossJobDuplicateThreshold` (default `3`).
  4. **Phone reuse** (only if `phone` non-null) — the same `Phone` value already recorded against
     a *different* `Candidate` row (`.IgnoreQueryFilters()`).
  Returns `null` if nothing crosses a threshold. All four keys read via
  `configuration.GetValue("Key", default)`, the same safe-default shape
  `AutomationPollingIntervalMinutes`/`SlaDigestIntervalMinutes`/`RetentionPurgeIntervalMinutes`
  already established — a missing key degrades to the default, never a startup failure. See
  `RestApi/AGENTS.md`'s Chunk 22 section for why none of the four keys is actually present in
  `appsettings.json` (following the majority precedent of the first two sibling keys above, not
  `RetentionPurgeIntervalMinutes`'s own minor inconsistency).

**`IIdentityVerificationService`/`NoopIdentityVerificationService`**
(`Features/ApplicationIntegrity/Services/IdentityVerificationService.cs`) — mirrors
`NoopCalendarSyncService`'s shape verbatim: `ILogger<T>`-only constructor, `[ScopedLifetime]`, one
`LogInformation` call, no network call, no persisted artifact. `RequestVerification` always
returns `IdentityVerificationStatusConstants.NotSupported` (Decision 16 — no real
identity-verification vendor SDK exists in this codebase's local feed the way
`Nullref.Docuparse.*` did for resume parsing; `Nullref.Geolocation.ApiGateway.ApiClient` exists but
is a live, uncosted third-party dependency this chunk declines to adopt, Decision 18). **Known
Gap:** turning `Company.IdentityVerificationEnabled` on today has no real effect beyond setting
`Candidate.IdentityVerificationStatus` to `NotSupported` — flagged prominently in
`Website/AGENTS.md`'s design note so a future admin-facing pass doesn't present it as a working
feature.

**`AnonymousApplicationService.Submit` rewrite — what's new vs. what's a rule-preserving fix
(Decision 3/11):**

- **New, additive:** constructor gains `IApplicationIntegrityService`/
  `IIdentityVerificationService`. A hard blocklist check (`IsBlocklisted(model.Email, ipAddress)`)
  runs first, immediately after `model.Validate()` and the required-question check and before any
  `Candidate`/`Ticket` row is touched — a match logs one `ApplicationIntegrityBlock`/`Denied`
  `AuditEntry` (`SubjectId = Guid.Empty`, since no `Candidate`/`Ticket` exists yet to attach it to
  — the same `routeParam: null → SubjectId = Guid.Empty` convention `RestApi/AGENTS.md`'s
  `[HasAudited]`-on-a-list-action note already documents) and throws
  `ApplicationBlockedException`. Immediately before the existing `SaveChangesAsync`, unless
  `model.OptOutOfIntegrityChecks`, `EvaluateHeuristics(...)` runs and a non-null result sets
  `ticket.IntegrityFlagged`/`IntegrityFlagReason` on the in-memory `Ticket` (no second save for
  this part). After the existing `SaveChangesAsync` and Candidate/Ticket audit-log calls: if the
  candidate is newly created and `Company.IdentityVerificationEnabled`, `RequestVerification` runs
  and `Candidate.IdentityVerificationStatus` is set with its own small, deliberately
  non-transactional second `SaveChangesAsync` (Decision 17 — nothing else depends on this being
  atomic with ticket creation).
- **Rule-preserving fix, not a behavior change (Decision 3/11):** the existing Tier-1 rule — same
  `Candidate` (matched by email), same `Job`, still-live `Ticket` → reject — is completely
  unchanged. Only its exception type changed: the old bare `throw new
  InvalidOperationException(...)` is now an `ApplicationIntegrityBlock`/`Denied` audit log
  followed by `throw new DuplicateApplicationException(...)` with the identical message text. This
  closes the real, pre-existing gap `TIER0-CHUNK22-SPEC.md` §0 Decision 3 found: with no global
  exception-handling middleware anywhere in `RestApi`, the old `InvalidOperationException`
  surfaced as an unhandled 500, not the 409 `TIER0-CHUNK7-SPEC.md` originally described — see
  `RestApi/AGENTS.md`'s Chunk 22 section for the fix's controller-side half and the explicit
  correction to that spec's own claim.
- `ToTicketModel` maps `IntegrityFlagged`/`IntegrityFlagReason` through, additively.

**`DuplicateApplicationException`/`ApplicationBlockedException`**
(`Features/Application/Services/AnonymousApplicationServiceExceptions.cs`) — plain, message-only,
matching `TenantProvisioningExceptions.cs`/`UserAccountServiceExceptions.cs`'s one-file-two-
exceptions shape exactly. `PublicApplicationController.Apply` (`RestApi/AGENTS.md`) catches
`DuplicateApplicationException` → `Conflict(new { error = ex.Message })` (the message is safe to
surface — it's the same "you already have a live application for this job" text the old exception
carried) and `ApplicationBlockedException` → `403` with a **deliberately generic** body (never the
exception's own message, which is for logs only) — a candidate or anyone inspecting network
traffic can never learn which of email/domain/IP matched, or that a blocklist exists at all.

**`SubmitApplicationModel.OptOutOfIntegrityChecks`** (`bool`, `[Required]`, default `false`,
Decision 14) — suppresses Decision 4 Tier-2/Decision 5's heuristic computation **only**. It never
suppresses the blocklist hard block or the Tier-1 duplicate rule — both fire identically regardless
of this flag, verified by dedicated tests (`Submit_OptOutOfIntegrityChecks_DoesNotSuppressThe
BlocklistHardBlock`/`...Tier1DuplicateRule`). "Opt-out that carries no penalty" only makes sense
applied to a mechanism that could otherwise cost an innocent candidate a false positive — the
heuristics are exactly that; the Tier-1 rule is basic per-(candidate,job) data integrity, not a
fraud heuristic; and letting a candidate self-declare past the admin blocklist would turn the
opt-out into a spam bypass. When `true`, `Submit`'s response/timing/created-record shape are
otherwise identical to the non-opted-out path.

**`TicketModel`/`TicketListQueryModel`/`TicketService.List`** — `TicketModel` gained
`IntegrityFlagged` (`[Required]` bool)/`IntegrityFlagReason` (string?), mapped through `ToModel()`.
`TicketListQueryModel` gained `IntegrityFlagged: bool?`. `TicketService.List`'s filter chain gained
`.WhereNotNull(query.IntegrityFlagged, value => x => x.IntegrityFlagged == value)` — **this
codebase's real, current `WhereNotNull` idiom** (`AssignedTo`/`StageId`/`StageKind` all use it),
not the spec's own illustrative `.WhereIf(...)` sketch (CONVENTIONS.md A10) — the same kind of
mechanical divergence Chunk 22 Session 0 already flagged for
`ApplicationIntegrityController`'s per-action vs. class-level `[HasPermission]`
(`RestApi/AGENTS.md`'s Chunk 22 section). This, plus the existing `GET /tickets` endpoint, is the
whole "review queue" this chunk builds (Decision 15) — no new endpoint, no new screen.

See `TenantDataContext/AGENTS.md` for the schema, `RestApi/AGENTS.md` for
`ApplicationIntegrityController`/`PublicApplicationController`'s two new catch blocks and the
Decision 3 correction, `Infrastructure/AGENTS.md` for the two new enums/permission, and
`PROGRESS.md`'s "Chunk 22" entries (Sessions 0 through 4, plus two lead-session entries) for the
full session-by-session record, including the mid-chunk concurrent-writer/`PROGRESS.md` incident
(CONVENTIONS.md Amendment A16).


## Chunk 23 — `CompensationRange` on `Job`, `PublicCareerSiteService` surfacing (2026-09-24)

`TIER0-CHUNK23-SPEC.md` §5–§7 (`FEATURES.md` §8.5) — three sessions (0: spec verification, 1:
schema and service, 2: public surfacing/documentation/closeout).

**`JobModel`/`CreateJobModel`/`UpdateJobModel`/`JobPostingSnapshotModel`**
(`Features/Job/Models/JobModel.cs`) — all four gained `CompensationMin`/`CompensationMax`
(`decimal?`)/`CompensationCurrency` (`string?`)/`CompensationPeriod`
(`CompensationPeriodConstants?`), none `[Required]` (genuinely optional data).
`CreateJobModel`/`UpdateJobModel` each gained an identical `Validate(ValidationContext)` override
— duplicated between the two rather than factored into a shared helper, matching this codebase's
own existing per-model `Validate()` convention (e.g. `RejectOfferModel`/`RescindOfferModel`) —
enforcing:
- **all four set together or all left null** (Decision 6) — the load-bearing rule the rest of this
  chunk's "never a partial range" guarantee depends on;
- `CompensationMin`/`CompensationMax` each `>= 0`;
- `CompensationMin <= CompensationMax` when both are set (`Min == Max` is explicitly valid — a
  fixed, non-negotiable rate);
- `CompensationCurrency` exactly 3 characters when set.

**`JobService.Create`/`Update`** — set the four fields from the incoming model onto the entity,
alongside `Title`/`Description`/`Location`.

**A real, pre-existing bug found and fixed here, load-bearing for the validation above actually
firing: `JobService.Create` did not call `model.Validate()` at all before this chunk — only
`Update` did.** Confirmed directly against the live file, not assumed from the spec's own quoted
snippet (which only showed the entity initializer). This meant `CreateJobModel`'s brand-new
`Validate()` override — including the all-four-or-none check — would have had zero effect on
`Create` even after being written, silently defeating the very rule this chunk exists to add.
Fixed by adding `model.Validate();` as `Create`'s first line, matching `CONVENTIONS.md` A5 exactly
(and matching `Update`'s own existing first line and `CompanyService.Create`'s own precedent) —
the same class of gap as `CompanyService.Create`'s pre-existing `RetentionPurgeEnabled`-omission
bug `TIER0-CHUNK22-SPEC.md` Session 0 found and fixed. Verified behavior-preserving for every
existing caller (every `new CreateJobModel` in the solution already sets a non-empty `Title`, the
only field `[Required]` before this chunk).

**`JobService.RecordEvent`'s `Posted` branch** — gained, at the top of the existing `if
(eventType == JobEventTypeConstants.Posted)` block:
1. **Decision 4's enforcement check** — loads `Company` (`AsNoTracking`, single row), and if
   `RequireCompensationRangeForPosting == true` and any of the entity's four compensation fields
   is unset, throws `InvalidOperationException` before writing anything — the exact same
   "load `Company`, check one flag, throw from inside `RecordEvent`" shape
   `RequireOpeningsForJobs` (`Opened` branch)/`RequireOpeningsForHires`
   (`TicketService.MoveStage`) already established. Default `false` — zero behavior change for
   every tenant that hasn't opted in, verified by a dedicated test.
2. **Decision 12's snapshot capture** — the existing `JobPostingSnapshot` write (already
   capturing `Title`/`Description`/`Location`) now also carries the four compensation fields —
   `null` on all four when the job has no range set, same as any other unset job.

**`Features/Job/Utilities/Extensions.cs`'s `ToModel()`** (both `Job`→`JobModel` and
`JobPostingSnapshot`→`JobPostingSnapshotModel` overloads) — map the four fields through. **This
step was initially missed on the first implementation pass** and only caught by the round-trip
persistence tests failing (the value came back `null` after `Create`/`Update` despite the entity
being correctly set) — recorded here as a process note: `JobService.Create`/`Update`/`RecordEvent`
wiring the entity side correctly is not sufficient on its own; the model-mapping side is a
separate, easy-to-forget checklist item.

**`Company.RequireCompensationRangeForPosting`** — exposed through
`CompanyModel`/`UpdateCompanyModel`/`CompanyService.Create`/`Update`/`Extensions.ToModel()` from
the start, defaulting `false`, round-tripping correctly for a newly-created tenant.

**`Features/PublicCareerSite/` — the public-surfacing half (§7, this session).**
`PublicJobModel`/`PublicJobDetailModel` (`Features/PublicCareerSite/Models/PublicCareerSiteModel.cs`)
each gained the same four compensation fields. `PublicCareerSiteService.ListJobs`/`GetJob`'s
existing projections gained the same four fields as a straight, unconditional field copy — no
branching needed, because Decision 6's model-layer validation already guarantees the database
never holds a partial range to reason about. `GetCompany` is untouched (compensation is a `Job`
concept, not a `Company` one).

**`GetFeedXml`'s new, optional `<salary>` element** (Decision 11) — added inside the existing
`jobs.Select(job => new XElement("job", ...))` projection, after `<description>`, present only
when all four fields are set on that job (omitted entirely, not an empty element, otherwise —
matching every other optional element in this feed). Built by a small, private
`FormatSalary(min, max, currency, period)` local helper (kept inline in this method, not a new
public utility — it has exactly one caller), producing a free-text value in the documented format,
e.g. `"120,000 - 150,000 USD per year"` — the same "no strict internal schema, no guessed
structure" precedent this feed already uses for `<city>` (raw, unsplit `Job.Location`). Recorded
as a Known Gap, not a certified integration (Decision 11): no research was done into any specific
aggregator's own strict `<salary>` schema beyond Indeed's own documented practice of accepting a
free-text value here.

**Deliberately no `ViewCompensation`-style permission gate anywhere in this surface** (Decision 9)
— see `TenantDataContext/AGENTS.md`'s Chunk 23 section for the full reasoning contrasted against
`Offer.CompensationAmount`'s existing gate. `PublicCareerSiteService` itself needed no permission
change at all — it already has no caller/permission concept (anonymous, tenant-resolved-by-slug).

**Tests added, all from `TIER0-CHUNK23-SPEC.md` §8:**
- `JobServiceTests.cs` (Session 1): persistence of all four fields on `Create`/`Update` (fully
  supplied and fully absent), `Min == Max` acceptance, rejection of a partial range via model
  validation *before any persistence* (asserted by the absence of any persisted side effect, not
  merely that the call throws — the test that actually proves which layer did the rejecting, per
  the spec's own "easiest place to get this session wrong" note), rejection of `Min > Max`/
  negative `Min`/`Max`/a wrong-length `Currency` (`[Theory]`, 5 cases each for `Create`/`Update`),
  `RecordEvent(Posted)` success/failure combinations against
  `RequireCompensationRangeForPosting` (including a raw-entity-write test bypassing the model
  layer entirely, proving `RecordEvent`'s own guard is independent), and
  `JobPostingSnapshot` capturing the range (or all four `null`) on every `Posted` event.
- `CompanyServiceTests.cs` (Session 1): `RequireCompensationRangeForPosting` defaults `false` and
  round-trips through `Create`/`Update`.
- `PublicCareerSiteServiceTests.cs` (Session 2): `ListJobs`/`GetJob` include the four fields when
  fully set and return all four `null` when not; `GetFeedXml` includes a `<salary>` element in the
  documented format for a job with a full range and omits it entirely for one without.

**Known Gaps carried forward (see `TenantDataContext/AGENTS.md`'s Chunk 23 section for the full
list):** no jurisdiction engine; no ISO 4217 currency validation; no compensation-based
search/filter; `RequireCompensationRangeForPosting` is tenant-wide and forward-only. Plus one
independent, pre-existing finding, unrelated to this chunk's own scope but surfaced while
sanity-checking `RestApi.Tests` in Session 1: `RestApi.Tests.Controllers.JobControllerIT`'s own
`Fake.Of<JobModel>()` + bare `response.Content.ReadFromJsonAsync<JobModel>()` arrange/assert
pattern throws on any faked, non-null enum-valued property (`RestApi/Program.cs` configures a real
`JsonStringEnumConverter`; `ReadFromJsonAsync<T>()`'s own default options have none) — confirmed
pre-existing and independent of this chunk (reproduced against a stashed, unmodified baseline);
`JobModel.CompensationPeriod` is simply one more nullable enum for `Fake.Of<T>()` to intermittently
populate, on top of `JobRoleActorModel.JobRole`/`OpeningModel.ApprovalStatus`/others already
hitting the same gap elsewhere in that same test class. Not fixed here — a `RestApi.Tests`-wide
test-infrastructure fix, out of this chunk's scope.

See `TenantDataContext/AGENTS.md` for the schema and this chunk's own verified
no-jurisdiction-engine finding, `RestApi/AGENTS.md` for why no route changed, and
`Infrastructure/AGENTS.md` for `CompensationPeriodConstants`.

## Chunk 26 — `Company.Address` (2026-09-24)

Closes a real, previously-flagged frontend/backend gap (see `TenantDataContext/AGENTS.md`'s Chunk
26 section for the full finding and citation) — the Angular Company-settings form's Address
`<textarea>` had nothing on the backend to save it into. `CompanyModel`/`UpdateCompanyModel`
(`Features/Company/Models/CompanyModel.cs`) both gained `Address` (`string?`, no validation —
freeform text, same as `Website`/`Headline`/`CareerSiteDescription`, none of which have validation
rules either), positioned right after `Website` in each class, matching the entity's own field
order.

**`CompanyService.Create`/`Update` both wire `Address` explicitly** — set in `Create`'s entity
initializer (`Address = model.Address,`) *and* in `Update`'s assignment block (`entity.Address =
model.Address;`). Called out deliberately: this exact file already carries an inline comment
documenting a real, previously-fixed bug where `RetentionPurgeEnabled`/`IdentityVerificationEnabled`
were wired into `Update` but missing from `Create`'s initializer (`TIER0-CHUNK22-SPEC.md` Session
0), so a newly-created tenant silently got the wrong default until a later `Update` call. `Address`
does not repeat that mistake — both code paths were written and verified together.

`Features/Company/Utilities/Extensions.cs`'s `ToModel()` maps `Address = entity.Address,` through,
so a `GET` returns whatever was last saved.

**Tests:** `CompanyServiceTests.cs`'s existing `Create_SavesBrandingFields`/
`Update_SavesBrandingFieldsOnTheExistingRow` (the branding-fields round-trip group — `Address` is
the same shape/risk category as `CareerSiteDescription`: an optional freeform string, no
validation) both extended with an `Address` value and a matching assertion, rather than adding new
`[Fact]`s — no new test-only concern to isolate.

## Chunk 27 — `offer-acceptance`/`interviewer-load` reports (2026-09-24)

Implements the two §5.2 metrics Chunk 12/20 each explicitly deferred — their own `ROADMAP.md`
entries name "offer-acceptance/decline-reason breakdown" and "interviewer load/calibration" as
"straightforward on top of data this codebase already has, just outside the decisions log's
eight-report list." Both land on the exact architecture the eight fixed reports already
established (`AnalyticsModels.cs`/`AnalyticsService.cs`/`AnalyticsSuppressionHelper`/
`AnalyticsMath.Median`/`GetReportCatalog`), reusing `PermissionConstants.ViewAnalytics` — no new
permission, no new entity, no migration.

**`offer-acceptance` — Cohort, with this chunk's own maturity-gate interpretive call.** Groups
`Offer` rows by `ExtendedAt` within the requested window and follows each to its eventual outcome,
the same "group by date, follow through its lifetime" shape as Funnel/SourceEffectiveness. No
`PipelineStage.TargetDays`-style maturity window applies to an offer, so this chunk substitutes
"has this offer reached a terminal status" (anything other than `Extended`) for the fixed-day-count
gate the other Cohort reports use — an offer still sitting in `Extended` hasn't resolved yet and is
excluded from every count/rate, reported via `ExcludedForMaturity` for transparency, the same
"never silently drop" principle Decision 7 already established. `Rescinded` (a company-initiated
withdrawal before the candidate ever responded) is likewise excluded from `AcceptanceRate`'s
denominator and reported as its own count — it is not a candidate decision, so folding it into
either Accepted or Declined would misrepresent what the rate measures. Decline-reason breakdown
follows `SourceEffectivenessRowModel`'s own `"(unspecified)"` convention for a null grouping value
(here, a null `OfferDeclineReasonId`).

**`interviewer-load` — Activity, with an embedded non-windowed snapshot field.** The calibration
half (per-interviewer `SubmittedCount`/`MedianOverallRating`, plus the report-level
`TenantMedianOverallRating` baseline) groups `ScorecardSubmission` rows by their own `SubmittedAt`
occurrence date — the same shape TimeToFillHire/HiresOverTime/TimeToFirstPosted already use.
`UpcomingPanelCount` is deliberately a current, non-date-ranged snapshot (Scheduled panels with a
future `ScheduledStart`) embedded in the same response. This does not make the report Snapshot:
`TimeInStageReportModel` (classified Snapshot) already embeds a non-windowed `StalledTickets` list
alongside its snapshot-proper `Stages`, so a report mixing a snapshot field into its dominant shape
is precedented in either direction — the read here is that Activity stays dominant because the
calibration half is this report's primary, date-filterable content, and "load" is a small
supplementary field riding along, not the other way around. `InterviewerDisplayName` falls back to
`"(unknown user)"` when no `UserAccount` row exists for the bare `InterviewerUserId` Guid — the
same no-FK reasoning `TicketStageTransition.ActorUserId` already documents for itself.

**Median, not mean, for `MedianOverallRating`/`TenantMedianOverallRating`** — reuses
`AnalyticsMath.Median` on `OverallRecommendation` cast to `double` (`StrongNo`=0..`StrongYes`=3),
per `FEATURES.md`'s own "median-with-distribution rather than bare means" statistical-hygiene
principle, the same one every other report in this feature already follows. The suppression
threshold for this one double-valued median is applied as a direct comparison against
`AnalyticsSuppressionHelper.MinimumSampleSize` (`ratings.Count >= MinimumSampleSize ? Median(...) :
null`) rather than through `SuppressRate`, since that helper's signature is `decimal?`-specific
(built for a rate, not a median) — no new overload was added for a single call site; this chunk
reuses the existing public constant directly instead.

**Angular follow-up flagged, not built:** this chunk is backend-only, matching Chunk 12's own
original scope — the real `AnalyticsComponent` already groups widgets by report-catalog type, but
wiring two new widgets for `offer-acceptance`/`interviewer-load` into it is a natural follow-up for
a future chunk, the same "backend first, Angular work followed in a later chunk" pattern Chunk 12
itself established.

**Tests:** `AnalyticsServiceTests.cs` gained two new regions (`GetOfferAcceptance_*`/
`GetInterviewerLoad_*`) covering the happy path, the small-N suppression boundary on
`AcceptanceRate`/`MedianOverallRating`, the `"(unspecified)"` decline-reason label, the
`ExcludedForMaturity`/`RescindedCount` exclusion behavior, and `UpcomingPanelCount`'s
Scheduled-and-future-only filter. `GetReportCatalog_ReturnsOneRowPerExistingReport_*` and
`AnalyticsController_EveryActionRequiresViewAnalytics` (both pre-existing, hardcoded-count tests)
were updated from 8/9 to 10/11 rows/actions to match the catalog's and controller's real, grown
counts — the same kind of test-count bump the catalog's own historical §7 wording-discrepancy note
already discusses for the previous 8-vs-9 mismatch, here a real, deliberate growth rather than a
spec-wording issue.

## Chunk 40 — `UserAccountService.ListDirectory` / `UserDirectoryEntryModel` (2026-09-27)

`IUserAccountService.ListDirectory()` (`[QueryMethod]`) — same shape as `List()` (an
`OrderBy(x => x.LastName)` query over `TenantContext.UserAccount`) but projecting straight to the
new, deliberately minimal `UserDirectoryEntryModel` (`UserId`/`FirstName`/`LastName` only —
`UserAccountModel.cs`) instead of the full `UserAccountModel` (`Email`/`RoleList`/`IsActive`).
Exists so `RestApi/Controllers/UserAccountController.cs`'s new `ListDirectory` action, gated on
`ViewKanbanBoard` rather than `ManageUsers`, has nothing beyond id/name to disclose to a caller who
only has board access. Like `List()`, deliberately **not** filtered to `IsActive` users — a
deactivated user's name may still need to resolve for historical ticket data. See
`RestApi/AGENTS.md`'s Chunk 40 section for the controller/permission side and the frontend
(`TicketLookupService`) caller.

**Tests:** `UserAccountServiceTests.ListDirectory_ReturnsMinimalShape_OrderedByLastName` — 2 seeded
users, asserts the returned `FirstName`/`LastName`/`UserId` match what was seeded and that the
`LastName` ordering holds.

## Chunk 43 — candidate sign-in and hub slices, shared `CandidateFacingStatusBuilder` (2026-09-29)

New feature slices under `Features/`: candidate authentication (token issue/verify, magic-link
request) and the candidate hub read model. Points to know:
- `ICandidateTokenService`/`CandidateTokenService` mint and validate `CandidateBearer` tokens
  (60 min, claims via `CandidateClaimTypes`); `ICandidateContextService` is the per-request view of
  the signed-in candidate (Email, TenantId, Slug).
- `CandidateLoginToken` entity, tenant table `candidate_login_token`. Tokens are 256-bit opaque,
  stored only as a SHA-256 hash, valid 15 minutes, single use; at most 3 links per email per 15
  minutes. `verify` is not atomic (tracked `SaveChanges`), so concurrent calls with one token can
  both succeed.
- `request-link` never does its work on the request: `CandidateLinkDispatcher` (bounded channel,
  1000) feeds `CandidateLinkBackgroundService`, which calls `CandidateLinkSender`. This equalizes
  timing between known and unknown addresses. If `PublicSiteBaseUrl` is empty nothing is sent and a
  warning is logged.
- Hub identity is (tenant, lowercased email) across **all** `Candidate` rows with that email, not
  a single candidate id. Pending actions: `ScheduleInterview` for an open, unexpired
  `InterviewSlotOffer`; `RespondToOffer` for `Offer.Status == Extended` with a token (`Offer` has no
  expiry field, so there is no expiry check).
- `Ticket/Utilities/CandidateFacingStatusBuilder` (internal) builds the candidate-facing status
  and is now shared by the hub and `TicketService.GetPublicStatus`; change it in one place and both
  surfaces move. See `RestApi/AGENTS.md`'s Chunk 43 section for the scheme, middleware and config.

## Recruiter <-> candidate messaging (Features/Message)

- Two services over one internal engine: `MessageService` (staff, identity = `UserContextService.UserId`)
  and `CandidateMessageService` (identity = `ICandidateContextService`, fail-closed like
  `CandidateHubService.CurrentEmail()`). Shared thread logic lives in `Utilities/ConversationEngine`
  (internal); display names and job titles in `Utilities/MessageDisplayContext`; mappers in
  `Utilities/Extensions`. Change the engine in one place and both sides move.
- A thread has exactly one staff party and one candidate party (enforced in `Start`), one thread per
  (ticket, staff party, candidate party): starting again posts into the existing thread.
  `Party` is an exclusive arc (`StaffUserId` or lower-cased `CandidateEmail`), created lazily.
- Authorization is positional: non-participant 403 (`ForbiddenException`), unknown 404, only the
  author may soft-delete. Read state and archive are per participant.
- Staff side hides deleted tickets and confidential jobs the caller cannot view (404).
  Candidate start requires owning the ticket (else 404); recipient = `AssignedToUserId`, falling back
  to `Job.RecruiterUserId`, else `RequestValidationException("TicketId", ...)`.
- Staff posts email the candidate (link `{PublicSiteBaseUrl}/careers/{slug}/my/messages/{id}`), at most
  one per 10 minutes per participant (`LastNotifiedTimestamp`); failures are swallowed.
- `RetentionPurgeService` also removes a purged ticket's conversations, participants and messages
  (`Conversation.TicketId` is a bare Guid, no FK).
- Not built: audit logging of staff messages, paging, resurfacing archived threads on new messages.
- Written without dotnet, then built and tested in the cloud workspace (.NET SDK 10.0.401): solution
  builds 0 errors; full `Services.Core.Tests` 835/835 and `RestApi.Tests` 463/463.

## Chunk 45 — API tokens (`Features/ApiToken`) (2026-09-29)

Machine-to-machine API tokens: an admin creates a named token, a machine caller presents it as
`Authorization: Bearer hh_...` on `/api/v1/machine/*`. The HTTP side (scheme, middleware,
controllers) is in `RestApi/AGENTS.md` (Chunk 45).

- **Storage is the ADMIN database** (`AdminDataContext.Entity.ApiToken`, table `admin.api_token`,
  migration `20260929170000_AddApiToken`): a bare token has to be resolved to a tenant BEFORE any
  tenant schema can be opened, exactly like `UserMapping` for a staff JWT's email. Columns: TenantId
  (indexed), Name (<=100), Description (<=500), TokenHash (SHA-256 lowercase hex, unique), ExpiresAt
  (null = never), LastUsedAt, CreatedByName (the admin's display name; the base `CreatedBy` stays
  empty because the Admin context has no per-caller stamping), plus the base audit columns.
- **Token format**: `"hh_" + OpaqueTokenGenerator.Generate()` (256 bits; the prefix makes leaked
  tokens recognisable to secret scanners). Only `ApiTokenHasher.Hash(token)` is stored and used as a
  cache key; the plaintext exists only in `CreatedApiTokenModel.Token`, returned by `Create` once.
  Nothing logs a token or a hash. `ApiTokenModel` has no hash and no token.
- **`IApiTokenService`/`ApiTokenService : ServiceBase`** (+ `AdminDataContextType`, `IApiTokenCache`):
  `List` (caller's tenant, newest first), `Create`, `Delete` (hard delete; another tenant's id is
  indistinguishable from an unknown one -> not found; also evicts the cache entry). `Create` expiry:
  `NeverExpires` -> null; else a supplied future `ExpiresAt` (a past one is a validation error);
  else now + 365 days. Name/Description are trimmed; the length rules are checked on the trimmed text.
- **`IApiTokenValidationService`/`ApiTokenValidationService : AdminServiceBase`** - deliberately NOT
  a `ServiceBase`: it runs inside authentication, before the request's tenant is known, and
  `IServiceConfiguration` would open the tenant DbContext against an unset TenantId. No CQRS
  attributes (the auth handler calls it directly). `Validate(string?)`: null/blank/over 256 chars ->
  null with no hashing and no DB; hash; cache; on a miss one indexed lookup by hash that also
  enforces `ExpiresAt`; cache the positive result; then a best-effort `LastUsedAt` write (only on a
  miss, so at most once per TTL, try/catch + warning - telemetry must never fail auth; no
  `ExecuteUpdate`, the InMemory provider does not support it).
- **`ApiTokenCache`** (`[SingletonLifetime]`, `ConcurrentDictionary`, no MemoryCache dependency):
  keyed by hash, POSITIVE results only, absolute 5-minute TTL (ctor overload for tests), each entry
  carries the token's `ExpiresAt` and it is re-checked on EVERY hit, so an expiring token stops
  working at that instant, not up to a TTL later. Sweeps expired entries once it holds 1024.
  `Delete` evicts in-process, so revocation is immediate on the instance that served the delete;
  with several API instances the others keep serving it until their entry lapses (<= 5 min).
- **No permission was added** for managing tokens (`ManageCompanySettings` gates the controller): a
  new `PermissionConstants` member has no backfill path for other existing roles (the built-in Admin role is the exception: `UserPermissionResolver` grants it every permission, see Chunk 54a).
- **Tests** (`Services.Core.Tests/Features/ApiToken`): creation/hash storage/never-plaintext,
  expiry defaults and validation, list scoping/order, delete scoping, validation-service paths,
  cache hit/TTL/expiry-on-hit/eviction, thread-safety smoke test, hasher vectors.
- **Known gaps**: no negative caching, so a flood of bad tokens costs one indexed Admin-DB lookup
  each (rate limiting runs after auth); tenant deletion does not clean up `api_token` rows (no
  tenant-deletion path exists yet - add it when one does); hard delete loses history; no per-token
  scopes; no IP allow-list; `LastUsedAt` is at most once per TTL; existing environments need the
  Admin migrations runner to create the table; migration SQL verified only via `dotnet ef migrations
  script` (not run against a real Postgres).

## Chunk 46b — integration clients (`Features/IntegrationClient`) and token binding (2026-09-30)

Backend of INTEGRATION-API-SPEC.md section 4. **`Features/IntegrationClient`** (Models, Services, Utilities):
- `IIntegrationClientService` (`[QueryMethod] List`, `[CommandMethod] Create/Update/Deactivate/Activate`, so the mediator types
  `ListIntegrationClientQuery`, `CreateIntegrationClientCommand`, ... are generated) is a tenant-scoped `ServiceBase` service that
  also takes `AdminDataContextType` explicitly (like `ApiTokenService`) for each client's tokens and `LastSeenAt`, and
  `IIntegrationClientCache` for eviction. Tenant isolation is structural (`TenantContext` is the caller's schema; a client id of
  another tenant is not found) and every Admin-DB read additionally filters `TenantId`.
- Rules: name/source label required and trimmed, lengths from `IntegrationClient.MaxLengthValues` (checked on trimmed text);
  slug `^[a-z0-9]+(-[a-z0-9]+)*$`, <= 50, **immutable** (no slug on `UpdateIntegrationClientModel`); duplicate slug ->
  `ConflictException("slug_taken")` (pre-check plus a catch of the unique-index violation for the race); `DefaultPipelineId` must
  exist and `DefaultRecruiterUserId` must be an existing **active** `UserAccount` (both -> `RequestValidationException`, 422; an
  unchanged stored value is not re-checked on update). `JobService.SetRecruiter` validates nothing, so this is stricter than what a
  pushed job needs; it just keeps a job from being assigned to a dead account. Deactivate/Activate are idempotent, return the model
  and always evict the cache entry.
- `IIntegrationClientCache`/`IntegrationClientCache` (singleton, 1-minute absolute TTL, key (tenant, client), **positive
  (active) results only**, sweep above 1024 entries, modelled on `ApiTokenCache`). `IntegrationClientSnapshot` is what it holds.
- `IIntegrationClientResolver` (`ResolveActive(clientId)`; scoped, tenant DB + cache) is what the IntegrationApi middleware calls;
  it has no CQRS attributes. `IIntegrationClientContextService` (scoped: `ClientId, Name, Slug, SourceLabel, DefaultPipelineId,
  DefaultRecruiterUserId, TokenId, HasClient`) is what Integration services will read the caller from.
- Model note: `IntegrationClientModel.Tokens` is a collection, so it is not `[Required]` (CONVENTIONS A9) and is optional in the
  generated schema, though always populated.

**ApiToken changes:** `CreateApiTokenModel.IntegrationClientId` (required, non-empty; `Validate` rejects `Guid.Empty`);
`ApiTokenService.Create` checks the client exists in the caller's tenant schema (else `RequestValidationException` on
`IntegrationClientId`, 422) and stores it; `ApiTokenModel` gains `IntegrationClientId` and `IntegrationClientName` (resolved from the
tenant DB in `List` in one query, null for a legacy token or a client that no longer resolves); `ApiTokenIdentity` gains
`IntegrationClientId` (last positional parameter), filled by `ApiTokenValidationService`, so it rides in the token cache;
`IApiTokenContextService` gains `IntegrationClientId`. **Known limitation: there is no bind or re-bind operation** for tokens that
already exist (the spec has none); legacy tokens keep working for `GET /ping` only and are replaced, not migrated.

Tests (`Services.Core.Tests`): `Features/IntegrationClient/Services` (service, cache, resolver) and the updated ApiToken tests;
`TestBase.SeedIntegrationClient` is the shared seed helper (a second tenant is built inline with its own in-memory tenant database).
Cache eviction across IntegrationApi instances is not tested (single process only). 972 tests passing after this chunk (was 904).
Not verified against real Postgres (the unique-index race branch is only exercised by reasoning, since in-memory EF has no unique
indexes).

## Chunk 47 — demo staff sign-in (`Features/DemoSite`) (2026-09-30)

`IDemoSignInService` (`[QueryMethod] ListStaffAccounts`, `[QueryMethod] SignIn(DemoStaffLoginRequestModel)`, generating `ListStaffAccountsDemoSignInQuery`
and `SignInDemoSignInQuery`) / `DemoSignInService : AdminServiceBase` (anonymous and pre-tenant like `AuthService`; takes `IConfiguration`, `ITokenService`
and the per-tenant `DbContextOptions` factory). It reads `DemoSite:StaffLoginsEnabled` and `DemoSite:StaffAccounts` by hand (no binder), resolves each
configured email through the Admin `UserMapping`, requires the mapped tenant to be created and to have the configured slug, then loads the active
`UserAccount` from that tenant's schema. `ListStaffAccounts` returns key, tenant slug/name, the real `FullName`, config `title`/`persona`/`blurb` and
never the email; `SignIn` issues `ITokenService.CreateToken(userId, email)` and the same `LoginResponseModel` as `AuthService.Login`. Everything that
is off, unknown, missing or inactive throws `DemoSignInDisabledException` (the controller's bare 404). Not audited, exactly like `AuthService.Login`.
`DemoSignInService.ReservedSlug = "demo"` is excluded from tenant slug generation.

## Chunk 46c — `Features/Integration`, integration jobs on `JobService`, external jobs on the career site (2026-09-30)

- **`Features/Integration`** (mediator feature "Integration"): `IntegrationJobService` (`Upsert`, `Get`, `List` -> `UpsertIntegrationJobCommand`,
  `GetIntegrationJobQuery`, `ListIntegrationJobQuery`), `IntegrationPostingService` (`List`, `Get`, `GetQuestions`), `IntegrationCompanyService` (`Get`),
  `IntegrationCareerSiteLinks` (`{PublicSiteBaseUrl}/careers/{slug}`, slug from the Admin `Tenant` row; null without either). Models:
  `UpsertIntegrationJobModel` (manual validation: lengths, all-or-nothing compensation, absolute http(s) `ExternalUrl` required when posting, `Status`
  required), `IntegrationJobModel` (`Applied`, `Created` flags), `IntegrationPostingModel` (tombstones), `IntegrationQuestionModel`, and the feed types
  `IntegrationFeedModel<T>` / `IntegrationFeedQueryModel` (custom rather than `PaginatedResponseModel`: page from 1, page size max 200 rejected not clamped,
  inclusive `updatedSince`, `nextUpdatedSince`). Every query filters on the context's client id; a client id is never a parameter.
- **`JobService`** gained internal (attribute-less, so no mediator command) `CreateFromIntegration(clientId, push, pipelineId, recruiterUserId)` and
  `UpdateFromIntegration(id, push)` taking `IntegrationJobPush` (a record in `Job/Models`). Status comes from `IntegrationJobStatusResolver` (the latest
  Opened/Reopened/OnHold/Closed/Filled/Cancelled event; none means Open). Company rules run BEFORE any write as coded 422s; `openings_required` only for a new
  job going Open (mirrors `RecordEvent`). Machine events have a null `ActorUserId` (`ApplyEvent` maps `Guid.Empty` to null). `postToCareerSite: false` on a
  posted job flips `IsPosted` directly (no Unposted event type exists). The staff guard: `Update` and `RecordEvent` (all types except Approved and Created)
  throw `ConflictException("job_managed_by_integration")` for a client-owned job.
- **Career site:** `PublicJobModel`/`PublicJobDetailModel` gained `ExternalUrl` and `ExternalSourceLabel`; the Indeed feed `<url>` uses the external URL;
  `AnonymousApplicationService.Submit` throws `ConflictException("apply_on_source_site")` for a visible job with `ExternalUrl`.
- `IntegrationClient` models and the context/snapshot gained `CanReadPostings` (the snapshot's last positional parameter, default false).
- Tests: `Services.Core.Tests/Features/Integration/Services` (see that project's AGENTS.md).

## Chunk 46d — `IntegrationCandidateService` and `AuditEntryHasher` (2026-09-30)

- **`Features/Integration`** gained `IntegrationCandidateService` (`Upsert`, `Get`, `UploadResume`, `Delete` -> `UpsertIntegrationCandidateCommand`, `GetIntegrationCandidateQuery`,
  `UploadResumeIntegrationCandidateCommand`, `DeleteIntegrationCandidateCommand`) and `IntegrationCandidateModel` (`UpsertIntegrationCandidateModel` with manual validation,
  `IntegrationCandidateModel`, `UploadIntegrationCandidateResumeModel`). Everything is keyed by the client's own external id through its `ExternalReference`; the caller is
  `IIntegrationClientContextService`. It writes the Candidate directly (never `CandidateService.Create`, which fires `CandidateCreated`; owner decision: no automations for
  integration traffic) and sets the source through `CandidateService.SetSource`. The client-facing view is the reference's `ClientProfile` (what that client sent), not the shared row.
- **Audit:** `Features/Audit/Utilities/AuditEntryHasher` is the only hash/verify code. `AuditService` has two constructors: the DI one takes an optional
  `IIntegrationClientContextService` (actor columns are filled when it `HasClient`), the one-argument one (tests, MockData) records no machine actor. `AuditEntryModel` exposes
  `ActorApiTokenId` / `ActorIntegrationClientId`. See `src/AGENTS.md` (Chunk 46d) for the append-only hash rule before changing anything here.
- `IntegrationTime.ToStoredPrecision` truncates to whole microseconds for values echoed right after a save.

## Chunk 46e — `IntegrationApplicationService`, status mapper and view builder (2026-09-30)

`Features/Integration`: `IntegrationApplicationService` (`Upsert`, `Get`, `List`, `Withdraw`), `IntegrationApplicationViewBuilder` (shared by the service and
`IntegrationCandidateService.Get`; reuses `CandidateFacingStatusBuilder`), `IntegrationApplicationStatusMapper` (`Map` + the `Matches` expression), `IntegrationApplicationModel`.
The ticket is built by hand (one `SaveChanges` with the first automated transition and the application `ExternalReference`), never via `ITicketService.Create`.
`ApplicationIntegrityService` takes a nullable IP; `AutomationTriggerService.Fire` returns early for tickets with `IntegrationClientId` and for candidate-only triggers when the
candidate has a Candidate `ExternalReference`. `AnonymousApplicationService` writes `Source = "Career Site"` (since Chunk 49c "Flyer / QR" when `SubmitApplicationModel.Source` is `flyer`; any other value is ignored). `TicketModel` gained `IntegrationClientId`, `IntegrationClientName`,
`Source`, `ExternalSubmission` (`Ticket/Utilities/Extensions.cs` maps them). `ConflictException` has an optional `Extensions` dictionary.

## Chunk 46f — Integration model descriptions (2026-09-30)

The properties of the `Features/Integration/Models` classes carry `[System.ComponentModel.Description("...")]` attributes. They are the text of the IntegrationApi's public OpenAPI document (`openapi-v1.json`): the
Nullref Swagger library copies the attribute (or an empty string) onto every property schema and nothing else survives. Write them for a board's developer, never with chunk numbers, spec section numbers or owner decisions (a test in
IntegrationApi.Tests fails the build on those and on an undescribed property). XML `<summary>` comments stay internal. They do not affect the RestApi's `swagger.json` (these models are not in it; `ApiSpecTest` proved it).

## Integration writes are batch-only (after M20)

The IntegrationApi has no single-item write route any more (a single item is a batch of one), so the single-item methods above are internal building blocks, not commands: they carry no `[CommandMethod]`, are not reachable over HTTP, and are what the batch methods fall back to when a batch's one save is refused (and what the service tests drive). The mediator-facing methods are:
- `IIntegrationUserService`: `UpsertBatch` (100 items), `DeactivateBatch`, `ReactivateBatch`, `SendInviteBatch` (`IntegrationUserActionBatchModel`, 250 items), `Get`, `List`. Internal: `Upsert`, `Deactivate`, `Reactivate`, `SendInvite`.
- `IIntegrationJobService`: `UpsertBatch` (250), `Get`, `List`. Internal: `Upsert`.
- `IIntegrationCandidateService`: `UpsertBatch` (250), `UnlinkBatch` (`IntegrationCandidateActionBatchModel`, 250), `UploadResumeBatch` (`UploadIntegrationCandidateResumesModel`, 20 files, built by the controller from the multipart `externalIds` + `files`; an item the controller marked `TooLarge` fails with 413 `payload_too_large`), `Get`. Internal: `Upsert`, `UploadResume`, `Delete`, `BeginBatch`.
- `IIntegrationApplicationService`: `UpsertBatch` (250), `WithdrawBatch` (`IntegrationApplicationWithdrawBatchModel`, 250), `Get`, `List`. Internal: `Upsert`, `Withdraw`.

Every batch answers one result per item in the order sent (`Created`, `Updated`, `Ignored`, `Failed` with `IntegrationBatchErrorModel { Code, Status, Message }`); `Ignored` also means "nothing to change" on the action batches (a user already inactive or active, an application already over). A repeated external id inside one request fails its later items with `duplicate_in_batch`. Single-item methods are keyed by a string external id; the batch methods are not (architecture test in IntegrationApi.Tests). Contract: `INTEGRATION-API-SPEC.md` 6.0.

## Chunk 48 -- setup status, starter pipeline templates, sample jobs (2026-09-30)

- `Features/Setup` (`ISetupService.GetStatus`, `[QueryMethod]`, `SetupStatusModel`): every flag is computed from existing data on each call, nothing is stored.
  `CompanyProfileDone` = logo or headline non-blank. `PipelineReady` = a non-default pipeline exists, or the default no longer equals `DefaultPipelineSeed`
  (name, description, active flag, stage count, and per stage name, candidate-facing name, kind, milestone, selection flag, target days, in Ordinal order). A
  tenant with no default pipeline reads as not ready. `FirstJobCreated` = any job; `FirstJobPosted` = any `IsPosted` job; `TeammateAdded` = more than one ACTIVE
  `UserAccount`. `CareerSiteUrl` comes from `IIntegrationCareerSiteLinks` (null when `PublicSiteBaseUrl` is unset).
- `DefaultPipelineSeed` (public static, in `TenantSeedDataService.cs`) is the single definition of the seeded default pipeline: `SeedDefaultPipeline` and `SetupService`
  both read it. Change the seed and "edited" changes with it (existing tenants that kept the old stages would then read as edited).
- `Pipeline/Utilities/PipelineTemplateCatalog` (static, keys `general`, `healthcare`, `hourly`, `engineering`; lookup is case-insensitive). Every template ends Hired then
  Rejected because rejecting moves a ticket to a stage of kind Rejected. Milestones matter to the integration status mapper (Interview/Onsite -> "Interviewing",
  Offer -> "Offered"), so Credential check, Reference check and Trial shift are `Assessment`.
- `PipelineService.CreateFromTemplate` builds the pipeline and every stage in one `SaveChanges`. Unknown key or a name over 150 chars -> `RequestValidationException`
  (422). `MakeDefault` clears the old default in its own save, then sets the new one, inside a transaction only when the provider is relational (the InMemory tests have
  none): a single save could hit the filtered unique index on `is_default`. There is still no public "set default" endpoint.
- `Job/Utilities/JobTemplateCatalog` (11 samples, 2-3 per pipeline template; `JobTemplateModel.PipelineTemplateKey` links a sample to its industry). Descriptions are plain text
  (LF). No pay range and no location: the user fills those in. `CreateJobModel` accepts `Summary`/`EmploymentType` on create; `UpdateJobModel` does not.
- Tests: `Features/Setup/Services/SetupServiceTests`, `Features/Pipeline/Services/PipelineTemplateTests` (stage order and Hired/Rejected flags for every template, default swap,
  validation, sample-job catalog shape).

## Chunk 51 -- email actions for hiring managers (2026-09-30)

`Features/StaffAction`: `IStaffActionTokenService` (`Issue`; `[QueryMethod] Resolve`; `[CommandMethod] Execute`) and `IStaffActionNotifier`. Token = `OpaqueTokenGenerator.Generate()`, stored only as `StaffActionTokenHasher` (SHA-256 of `"staff-action:"+token`), 72 h, single use via an atomic claim (`ExecuteUpdate` on relational, load-and-save on InMemory). Every check is repeated at click time (`Evaluate`); `Execute` then acts as the token's user (`ActAs`) and calls `IOfferService`/`ITicketService`, resolved lazily from `IServiceProvider` to avoid a DI cycle (OfferService -> notifier -> token service -> OfferService). If the action throws, the link stays used and a Denied audit entry is written. `OfferService` has a 4-arg convenience constructor (no notifier) for Activator/tests/MockData. `OfferSeparationOfDuties.HasScorecardConflict` is shared by in-app and email approval. Emails never contain compensation.

## Chunk 50a -- reminders for overdue interview feedback (2026-09-30)

`Features/Feedback/Services/FeedbackReminderService.cs` (`SendReminders()` and `SendReminders(DateTime nowUtc)`; background-only, no `[CommandMethod]`) plus `Utilities/FeedbackReminderRules.cs` (pure timing: `DueNumber`, `CatchUpWindow` = 2 days after reminder 2 was due). The only gate is `Company.FeedbackRemindersEnabled`, checked in the service (the worker calls it for every tenant). Order matters: the `FeedbackReminder` row is saved first, then the email is sent; a failed send removes the row so the next tick retries; a `DbUpdateException` on the unique index means another run already sent it. Reminder 2 also sends a separate copy to each active Recruiter of the job (skipping the interviewer, and skipping recruiters who cannot see a confidential job). Panels without an `InterviewKit` are skipped. A run at 3N+ with nothing sent sends only reminder 2. Link base is `AppBaseUrl`, else `PublicSiteBaseUrl`, else no link. Chunk 50b publishes `FeedbackOverdue` from `SendReminders` (after the interviewer loop). `CompanyModel`/`UpdateCompanyModel` carry the two settings (`UpdateCompanyModel` defaults them to on / 24 and validates 1 to 168). `RetentionPurgeService` removes `FeedbackReminder` rows with their panel.

## Chunk 50b -- chat notifications (2026-09-30)

`Features/Chat`: `ChatChannelService` (List/Get/Create/Update/Delete/Test, max 25 channels, unique names ignoring case, blank URL on update keeps the saved one and is revalidated against the provider), `ChatWebhookUrlRules` (allowlist: https, port 443, ASCII DNS name, no user-info or IP literal; Slack `hooks.slack.com`, Teams a subdomain of `webhook.office.com` / `logic.azure.com`; needs a path), `ChatPayloadBuilder` (Slack `{text, blocks}` with `& < >` escaped everywhere including the fallback text; Teams adaptive card 1.4), `IChatNotifier.Notify(ChatEvent)` (never throws; skips confidential jobs; candidate name only when the channel allows it; link `{AppBaseUrl or PublicSiteBaseUrl}/tickets/{id}`) and `PostToChannel` (used by the `PostToChat` automation action, which records a failure when refused). `IChatDeliveryQueue` is a bounded in-memory channel (500); `IsConsumerRunning` is set only by the RestApi worker, so a host without the worker refuses posts. `ChatDeliveryService` retries transient failures (timeout, network, 408, 429, 5xx) 3 times with 2/10/30 s backoff (Retry-After up to 60 s); other 4xx and redirects are permanent. The Test action posts once on the request thread: a documented exception to "never post on the request thread". `ISecretProtector` and `IChatWebhookSender` are implemented in Hosting (Services.Core has no Microsoft.Extensions.Http).
Hooks: `TicketService` (Create -> NewApplication, MoveStage into a Hired-kind stage -> CandidateHired), `AnonymousApplicationService.Submit`, `OfferService` (SubmitForApproval, Accept, Decline), `FeedbackReminderService` (one `FeedbackOverdue` per panel and reminder number, with the count of interviewers reminded and no names). Each takes a nullable `IChatNotifier?` last constructor parameter plus a secondary constructor with the old signature (tests use `Activator.CreateInstance`). `IntegrationApplicationService` deliberately does not publish.

## Enforced pipeline workflow (2026-09-30)

Every stage change is checked against the pipeline's workflow. **No new entity and no migration:** the workflow is the existing `StageTransition` table (Chunk 16), now
populated by default and consulted by every move. A nullable `FromStageId` still means "from any **Active-kind** stage" (JIRA's "Any status"), so Reject/Withdraw/Put on hold are one
row per target.

- **`Features/Pipeline/Utilities/PipelineTransitionDefaults.Build(stages)`** (overloads for `PipelineStage` and `PipelineStageModel`) is the one definition of a sensible hiring
  workflow, keyed by `Kind`/`Milestone`/`Ordinal`, never `Name`. Rules, in generation order (the first rule to claim a from-to pair keeps it and its name): Extend offer (Active stage
  at Interview..before Offer milestone, before an Offer stage -> Offer), Renegotiate (Offer -> last Interview/Onsite stage before it), Accept offer (Offer -> each Hired; a pipeline with
  no Offer stage gets "Hire" from its last Active stage), Advance (Active -> next Active), Send back (Active -> previous Active), Fast-track (first Active -> later Interview/Onsite
  stages; Screen -> every later Active stage that is not Offer), Reject / Withdraw (from any Active stage, and from OnHold, to each Rejected / Withdrawn stage), Put on hold (any Active
  -> each OnHold), Resume (OnHold -> each Active), Reopen (Rejected -> first Active, "Reopen at screening" -> first Screen stage; Withdrawn -> first Active). Hired stages are
  terminal. A rule that cannot apply (no Offer, no Rejected, ...) is skipped.
- **`PipelineWorkflowResolver.Load`** builds a `ResolvedWorkflow` (`IsAllowed`, `AllowedTargets`, `DescribeRefusal`). **Legacy rule:** a pipeline with NO `StageTransition` row at
  all uses the defaults derived on the fly (stable MD5-based synthetic ids, `UsesDefaults`); as soon as ANY row exists only that pipeline's persisted **active** rows apply (persisted
  rows are never merged with defaults, so a tenant can delete or deactivate a default to forbid a move). Consequence: a legacy pipeline whose only rows were hand-made keeps only
  those moves; add the others through the workflow editor, or clear its rows to fall back to the defaults. A from-stage that is not in the pipeline (a stray ticket) is allowed to move.
- **`ITransitionRuleEvaluationService.IsMoveAllowed / EnsureMoveAllowed`** is the ONE check. `EnsureMoveAllowed` throws `ConflictException` (409, code
  `workflow_transition_not_allowed`, extensions `fromStageId`, `toStageId`, `allowedStageIds`) with a message naming both stages and the allowed targets. `TicketService.MoveStage` calls it
  first (before the Opening/OutcomeReason gates), so drag and drop, `BulkMoveStage` (per-ticket error text), automation MoveStage actions, the offer/hire flow, integration withdraw (still
  `withdraw_blocked`) and email-link actions (`StaffActionTokenService`: Advance turns "no longer valid" when the move is not allowed) are all covered. A ticket's first placement
  (Create, anonymous apply, integration apply) is not a move. `GetAvailableTransitions` lists a forbidden stage as `IsAvailable=false` with the refusal as its reason.
- **Persistence (`PipelineTransitionMaintenance`, nothing here saves):** rows are added at tenant seed (`SeedDefaultPipeline`), in `PipelineService.CreateFromTemplate`, and on
  `AddStage`/`UpdateStage`/`ReorderStages`, which diff the default pair set before and after and only add newly-appearing pairs and remove disappeared ones that carry no rules or effects,
  so tenant renames, deletions and rule-bearing rows survive. `WorkflowService.Create` on a pipeline with no rows first materialises the defaults (so a first hand-made transition does
  not shrink the pipeline to that single move) and adopts an existing default row for the same pair by renaming it. Deleting the last row reverts the pipeline to on-the-fly defaults.
  There is no stage delete, so "deleting a stage deletes its transitions" does not apply.
- **`PipelineService.GetWorkflow(id)`** (`[QueryMethod]`, `GET /api/v1/pipelines/{id}/workflow`, `ViewKanbanBoard`) returns `WorkflowModel { PipelineId, PipelineName, Stages, Transitions }`
  (`PipelineTransitionModel { Id, Name, FromStageId?, ToStageId }`), transitions ordered from-any first, then from ordinal, to ordinal, name. On-the-fly ids match no row.

## Chunk 52a -- board card signals (`Features/BoardSignals`) (2026-09-30)

`IBoardSignalsService.ListSignals()` (`[QueryMethod]`, generated `ListSignalsBoardSignalsQuery`; the overload `ListSignals(DateTime nowUtc)` has no attribute and exists so tests pass the clock) returns `ListItemsModel<BoardCardSignalsModel>`, one row per ticket `ListBoard` returns, for `GET /api/v1/tickets/board/signals` (`[HasJobListPermission(ViewKanbanBoard)]`). No schema change. `TicketVisibility.Resolve(auth, userId)` runs the permission questions once, `.Apply(queryable)` filters any Ticket query (the "other applications" count uses it too, so a count never reveals a ticket on a job the viewer cannot see).

**Batched:** 1 ticket query (joined stage/job/candidate facts) + 1 query per signal family (panels, kits, participants, submitted scorecards, reminders, slot offers, extended offers, latest offers, party, unread, notes, other applications, legal holds, automation runs, required fields, company delay), joined in memory with `ticketId in (...)`. 17 query executions in the InMemory test whatever the ticket count (50 and 200 tickets both 17), and about 26 SQL statements per request on Postgres (measured once, for a user without a conversation party; the unread query adds one) including the repeated permission lookups. The count is a `QueryContextFactory` counter (`BoardSignalsQueryCountTests`), NOT a SQL count; see Services.Core.Tests/AGENTS.md.

**Shared code (nothing copied):** `BoardStageTime` (`Utilities/`, static, clock passed in) is the one "days in stage" calculation; `AnalyticsService.GetTimeInStage` now calls it (`IsStalled`, `WholeDays`), so the board and the SLA report/digest agree on days. `CandidateHub/Utilities/CandidatePendingActions` holds the two "pending action" queries (open unexpired slot offer, Extended offer with a token) that `CandidateHubService` and `IntegrationApplicationViewBuilder` each used to carry a copy of; they now return small projections (ticket, token, expiry), so the compensation amount and the rendered letter are no longer read for them either. `Message/Utilities/UnreadMessages` is the one "unread" predicate (`ConversationEngine.UnreadCounts` and the board's per-ticket count; the board also skips archived conversations, like the inbox badge).

**Stage time state** (`BoardStageTimeStateConstants` in `Domain.Types/Constants.cs`, a value enum with `[Display]`/`[Description]`): NoTarget for a stage with no target (or 0) or a non-Active kind (OnHold included); Within below the target; AtTarget from the target up to and including 1.5 x target; Over beyond. It is computed on FRACTIONAL days (the card's `DaysInStage` is the truncated whole number, as the SLA report always showed), so every Over card is also "stalled" in the SLA report (`days > target`) but an AtTarget card past the target is stalled and not Over.

**Permission rules (all server side):** the tally (`ScorecardYesCount`/`NoCount`, Strong counts with its plain side) needs `ViewScorecards` tenant-wide, and is null for a viewer who is an interviewer on one of the ticket's Scheduled panels that has a kit and has no Submitted scorecard there (a Draft does not count); it is also null when nobody has submitted. The offer contributes `OfferStatus` and `OfferStartDate` only (latest by `CreatedTimestamp`, any status). Required-field counting leaves out `IsConfidential` fields without `ViewConfidentialFields`. Unread is the current user's staff `Party` only (no party = 0).

**Decisions where the plan and the code differed:**
1. "Required fields missing" uses the effective per-job rule the public application form uses (`JobCustomField.IsRequiredOverride ?? CustomField.IsRequired`, only the fields attached to the ticket's job), not `CustomField.IsRequired` over every field as the plan's table said; otherwise a field that does not apply to a job would flag every card. A value that is absent, null or whitespace is missing.
2. `HasLegalHold` = open hold on the ticket or on its job. The plan said "or its candidate", but `LegalHoldScopeConstants` has only Ticket and Job (a candidate hold was deliberately not built, see the enum comment).
3. Feedback: `FeedbackExpected`/`Submitted` count interviewers of Scheduled panels that have ended and have a kit (a panel without a kit cannot receive a scorecard, the reminder service skips it too); null when there is no such panel. `FeedbackOverdue` = a missing interviewer and `now >= FeedbackReminderRules.FirstDueAt(panel end, Company.FeedbackReminderAfterHours)` (clamped 1-168, used even if `FeedbackRemindersEnabled` is off, since it describes the card, not the mailer); never true on a Hired/Rejected/Withdrawn ticket. `FeedbackRemindersSent` is the highest `ReminderNumber` over the ticket's Scheduled panels.
4. `PendingCandidateAction` and `SlotOfferExpiresAt` are only set for a live ticket (Active or OnHold stage), like the Integration API; `ScheduleInterview` wins over `RespondToOffer`.
5. `AutomationFailed` = the LATEST run in the last 7 days (any rule, whether or not its condition passed) has an action result with `Succeeded = false`; evaluated in memory because results are a jsonb list.
6. `ListSignals` orders by `CurrentStageEnteredAt`, then id; the UI keys by `TicketId`.

**Known gaps:** not paged (like `ListBoard`); the tally is null both for "not allowed" and "nothing submitted" (the UI cannot tell them apart, deliberately); `ColorRuleId` and `JobColor` arrived in 52d and `IsBlocked`/`BlockedReason` in 52c; the Angular client is generated but no board code calls it until 52b; the per-request permission lookups (`HasTenantWidePermission` = 2 queries each, several pairs per request on this endpoint) are not cached by `JobAuthorizationService`, same as the board.

## Chunk 52c -- blocked flag, stage limits, auto-hide closed cards (2026-09-30)

**Blocked.** `Ticket.BlockedReason` (max 280) is the flag: non-null means blocked, there is no boolean to drift from it; `BlockedAt` and `BlockedByUserId` say when and who. `ITicketService.Block(id, BlockTicketModel)` (`[CommandMethod]`, generated `BlockTicketCommand(id, model)`) and `Unblock(id)` (`UnblockTicketCommand(id)`). `BlockTicketModel.Validate` trims the reason and requires 3 to 280 characters (`ValidationException` -> 400). Both load the ticket through `ApplyVisibility`, so a ticket the caller cannot see is a 404 (the controller only checks the tenant-wide `EditCandidates`). Block on an already blocked ticket replaces the reason. Unblock on a ticket that is not blocked is a no-op: no write, no audit. Both audit as `Ticket` + `Update` (`DataClass` Recruiting, purpose RoutineRecruiting) (the audit entry records who, what and when, not the reason, which is on the ticket; no new audit constants). **Blocking never touches the stage**: `MoveStage` neither reads nor clears the reason, and a test moves a blocked ticket and checks it is still blocked.

**Timeline.** `CandidateTimelineEventTypeConstants.TicketBlocked = 4`: `CandidateService.GetTimeline` adds one event for each ticket that is blocked NOW (at `BlockedAt`, with the reason). Clearing removes the event and is visible only in the audit log; the timeline is "what needs attention", not a history.

**Digest.** `StaleCandidateAlertService`'s table gains a "Blocked" column: `BLOCKED: {reason}` or `-`, so a stalled candidate that is waiting on someone says why. It only annotates tickets already stalled by the stage-target rule; a blocked ticket that is not stalled is not added (decision: the digest is about time in stage, and the board's Blocked-only filter is the place to list blocked cards). The digest is plain text, so the reason is written as is.

**Signals.** `BoardCardSignalsModel.IsBlocked` and `BlockedReason`, from a new column on the existing ticket query (`TicketRow.BlockedReason`): no extra query. The company lookup is now `LoadCompanySettings()` (feedback delay plus hide days in one query) and replaces the old "company delay" query, so the total is still 17 and `BoardSignalsQueryCountTests` still asserts 50 == 200 tickets (its seed now has blocked tickets and hidden old Hired tickets).

**Auto-hide.** `Company.BoardHideClosedAfterDays` (default 14; null = never hide). `TicketVisibility.ApplyAutoHide(query, days, now)` hides a ticket whose stage kind is Hired, Rejected or Withdrawn and whose `CurrentStageEnteredAt` is more than N days before now (exactly N days is still shown). OnHold is not a closed kind and is never hidden; a null setting hides nothing. `TicketVisibility.LoadHideClosedAfterDays()` reads the setting (no Company row = 14). `ListBoard` and the signals query both call it, so the two lists still return the same ids (the 52a test that proves it stays green). Hiding is the board only: `List`, search, the candidate hub and the ticket itself still show the ticket. The stale "every open ticket" doc comment on `ListBoard` now describes this. The stage-time terminal test in `BoardSignalsServiceTests` sets the setting to null because it uses 40-day-old Hired/Rejected tickets.

**Stage limits.** `PipelineStage.MinTickets` / `MaxTickets` (int?) on `PipelineStageModel`, `CreatePipelineStageModel`, `UpdatePipelineStageModel`; `StageLimitRules.Validate` (internal) is called by both `Validate` overrides and by `PipelineService.AddStage` / `UpdateStage`: `0 <= Min <= Max` when both are set, negatives refused. Limits are advisory: `MoveStage` does not read them.

**Company.** `CompanyModel.BoardHideClosedAfterDays` (default 14) and `UpdateCompanyModel.BoardHideClosedAfterDays` (`[Range(1, 365)]`, constants `MinBoardHideClosedAfterDays` / `MaxBoardHideClosedAfterDays`). PUT replaces every field like the rest of the model: an OMITTED property means 14 (the C# default), an explicit `null` means never hide. `MockData/Seeding/Finishing.cs` copies the field.

**Decisions where the plan left room.** (1) Audit reuses Ticket + Update. (2) The timeline shows only a current block. (3) The digest annotates rather than adds rows. (4) No Company row = 14 days. (5) The migration back-fills 14 with SQL (see the TenantDataContext notes). (6) "Older than N days" measures from `CurrentStageEnteredAt`, the moment the ticket reached the closed stage.

**Known gaps:** nobody is notified when a card is blocked; the reason is free text and may name a person (the dialog says to describe what is being waited for); the hide setting is per company, not per pipeline or per viewer; an old ticket that is re-opened (moved back to Active) is shown again at once.

## Chunk 52d -- board colour settings (`Features/BoardSignals`, `Features/Company`, `Features/Job`) (2026-09-30)

**Value enums** (`Domain.Types/Constants.cs`, `[Display]` + `[Description]`): `BoardCardColorModeConstants` (StageTime 0, Source 1, Specialty 2, Recruiter 3, Rules 4, None 5) and `BoardCardPillConstants` (15 members, 0 to 14: in 52b's priority order Blocked, FeedbackOverdue, SlotExpiring, AutomationFailed, Interview, Offer, CandidateMove, Feedback, Scorecards, OtherJobs, StartDate, Shift, FieldsMissing, Tags, then Readiness = 14 added by Chunk 53a; the card puts the readiness pill right after Offer).

**Palette.** `BoardSignals/Utilities/BoardColorPalette` is the one server list of palette keys (violet, cyan, blue, slate, amber, teal, rose, green); `Normalize(key)` trims and lower-cases and returns null for anything else; `ValidKeysText` is the sentence used in error messages. Angular keeps its own copy (`shared/utils/board-palette.ts`); a test on each side pins the eight keys. `BoardCardPillRules` (`MaxPills = 3`) validates `Company.BoardCardPills` (at most 3, known values, no repeats) and `ToStored` turns an empty list into null.

**Rules service.** `IBoardColorRuleService` (`Services/BoardColorRuleService.cs`): `List`, `GetSettings`, `Create`, `Update`, `Delete`, `Reorder`, models in `Models/BoardColorRuleModel.cs` (`BoardColorRuleModel` with the saved view's current name, `SaveBoardColorRuleModel` which validates the palette key, `ReorderBoardColorRulesModel { RuleIds }`, `BoardColorSettingsModel { ColorMode, Pills, Rules }`). At most `MaxRules` = `BoardSignalsService.MaxColorRules` (10). Only a Tenant-shared TicketBoard view can be used: someone else's private view is a `KeyNotFoundException` (404, its existence is not confirmed), the caller's own private view is a `RequestValidationException` (400, says to share it first). A new rule gets ordinal max + 1. `Reorder` needs every rule id exactly once; because `Ordinal` has a unique index it first parks every rule at ordinal + 1000, then writes the final values, inside one transaction when the provider is relational.

**Evaluation (`BoardSignalsService`).** The constructor now takes `ITicketFilterEvaluator`. `ListSignals(BoardCardColorModeConstants? colorMode = null)` (and the clock overload): the effective mode is the caller's `colorMode` or, when omitted, the company's (`LoadCompanySettings` now also reads it, still one query). Rules are evaluated ONLY when the effective mode is Rules: one query for the rules, then one query per rule (`filterEvaluator.Apply` on the visible-ticket query, ids only), first rule by ordinal wins, and it stops early once every ticket has a match. So the signals request costs the 17 queries plus (in Rules mode) 1 + one per rule; `BoardSignalsQueryCountTests` asserts baseline + 1 + 4 for 4 rules and that the count does not grow with the tickets. `BoardCardSignalsModel` gained `JobColor` (a column of the ticket query, no extra query) and `ColorRuleId`.

**Saved views.** `SavedViewService.Delete`, and un-sharing a view (a `ShareScope` other than Tenant) that a colour rule uses, throw `ConflictException("saved_view_in_color_rule", ...)` (409) instead of cascading; the rule has to be removed first. (The plan only named delete; un-sharing would leave a rule that colours other people's boards from a private view, so it is refused too.)

**Company and job.** `CompanyModel` / `UpdateCompanyModel` gain `BoardCardColorMode` (`[Required]`, default StageTime) and `BoardCardPills` (validated in `UpdateCompanyModel.Validate`); PUT replaces every field, so an OMITTED colour mode means StageTime and omitted pills mean null (the Angular company form round-trips both for that reason). `JobModel`, `CreateJobModel`, `UpdateJobModel` gain `Color` (a palette key or null, validated and normalised; a bad key is a 400). Integration-managed jobs cannot be updated (409 `job_managed_by_integration`), so their colour cannot be set by staff; Specialty mode then derives it from the specialty (a documented gap). `MockData/Seeding/Finishing.cs` copies the two company fields.

**Known gaps:** the colour rules are company-wide (no per-pipeline or per-viewer rules); a rule filter that names a field the viewer cannot see still colours by it (the colour reveals nothing beyond membership of a shared view); one view can be used by several rules on the API (the admin screen offers each view once); the Rules mode cost grows with the number of rules (capped at 10).

## Chunk 52e -- saved views on the board (`Features/SavedView/Utilities`, `Features/Ticket`, `Features/BoardSignals`) (2026-09-30)

No schema change. `GET tickets/board` (`ITicketService.ListBoard(Guid? savedViewId = null)`) and `GET tickets/board/signals` (`IBoardSignalsService.ListSignals(..., Guid? savedViewId = null)`, both overloads) take an optional saved view. The lookup and the filter live in ONE helper, `SavedViewTicketFilter` (`ResolveFilter` = one query, the owner or a Tenant-shared view else `KeyNotFoundException`; `Apply` = ResolveFilter + `ITicketFilterEvaluator.Apply`, a no-op with no id). `TicketService.List`, `ListBoard` and `BoardSignalsService.ListSignals` all call it, so the board and its signals cannot disagree.

- **Order.** Visibility first, then auto-hide, then the view (it is ANDed on, so it never widens access). In the signals service the view narrows `visibleTickets` right after the auto-hide, so every per-ticket family is keyed by the narrowed ids, and the colour-rule queries run over the narrowed set. "Other applications" is deliberately not narrowed (it looks at the candidate's other tickets, not at this board). A view costs exactly one extra query; no view costs none, so the 17-query count is unchanged.
- **404, not 500.** `List` used to throw `ArgumentException` for a view the caller may not use; nothing maps that, so the API answered 500. The shared helper throws `KeyNotFoundException` (mapped to 404 by `NotFoundExceptionHandler`), so `List` now answers 404 as well; the two `List_WithSavedViewId...` tests were updated. This is the only behaviour change to the existing endpoint.
- **No seeded default views.** The plan asked for four tenant-shared default views "only if `FilterFieldConstants` can express them". It cannot: the filter AST holds absolute values only (a Guid for `AssignedToUserId`, an absolute `DateTime` for `CurrentStageEnteredAt`), with no "me" token, no relative date and no per-stage target, so a shared "My tickets" would show the seeder's tickets to everyone and "Past target" cannot be written. Nothing is seeded (the first-run wizard and MockData create no saved views); the four defaults are built-in client-side chips (see the Website notes). Extending the evaluator with a current-user token and a "days in stage over target" comparison would make them expressible later.
- **Board stage limits** are counted from the tickets the board loaded, so with a saved view on they count the view's tickets, not the whole board (a known gap: the plan's "quick filters never change a limit count" holds for the client-side filters only).

**Tests:** `BoardSavedViewTests` (7): no view = everything on both; a tenant-shared view of someone else's narrows board and signals to the same ids; own private view; someone else's private view and an unknown id are `KeyNotFoundException` on both; the view never widens past a confidential job; board and signals agree for every view.


## Chunk 52f -- flow reports (`Features/Analytics`) (2026-09-30)

Two new methods on `IAnalyticsService` / `AnalyticsService` (no schema change, no migration): `GetStageFlow(jobId, from, to)` and `GetStageDurations(jobId, stageId, from, to)`, both `[QueryMethod]` (queries `GetStageFlowAnalyticsQuery` / `GetStageDurationsAnalyticsQuery`), with models in `Analytics/Models/StageFlowModels.cs` and the two pure calculations in `Analytics/Utilities/StageFlowReplay.cs` (`Replay`, `CompletedStays`, `RollingAverage`, `StartOfDayUtc`). `AnalyticsService` now takes `IJobAuthorizationService` as a second constructor argument (it was `IServiceConfiguration` only); every test that builds it passes `GetJobAuthorizationService()`.

**Replay.** One query loads the real (`WasSkipped = false`) moves of the job's not-deleted tickets up to the end of `to` (a `Ticket.Any(...)` subquery inside the transitions query, so the `Ticket` query filter drops deleted tickets); the days are then replayed in memory. Skip rows are ignored on purpose: they name a stage the ticket jumped over and share the timestamp of the real move, which carries the destination. A day ends at 00:00 UTC of the next day (a move exactly at midnight belongs to the next day). A ticket counts from the day of its first move; A -> B -> A ends up in whichever stage its last move before the day's end put it; a ticket whose latest stage is not in the job's pipeline is counted nowhere. Bands are the job's pipeline stages in `Ordinal` order, all kinds (Hired, Rejected and Withdrawn included); `Counts[i]` of each day belongs to `Stages[i]`.

**Durations.** A stay is a real move into the stage closed by the ticket's next real move (A -> B -> A is two stays in A); an open stay (still in the stage) is not a duration and is left out. A stay belongs to the range by the day it ended, so a stay that began before `from` still counts. Days are rounded to 2 decimals; `AverageDays` is the mean of the rounded values; `RollingAverageDays` is the mean of the point and the 9 before it (points in exit order, then ticket id) and is `null` for the first 9 points, so a rolling line only starts once it is a real 10-point average. `TargetDays` is the stage's own (`null` when unset). A point carries only `TicketId`, `ExitDate`, `DaysInStage`, `RollingAverageDays`: no candidate name (a test pins the property list).

**Range.** `from > to`, or more than 180 days counting both ends (180 is allowed, 181 is not), is a `RequestValidationException` (HTTP 422). The same limit applies to durations, to keep the payload bounded. The controller defaults missing dates to the trailing 90 days ending today (UTC), like the other reports.

**Permission and job access.** `ViewAnalytics` at the controller, plus a job check in the service that the plan asked for but the older reports never had: an unknown job, a stage that is not in the job's pipeline, or a **confidential job the caller cannot see** (no `ViewConfidentialJobs` tenant-wide and no `JobRoleActor` row on the job) is a 404 (`EntityNotFoundException`), never a 403, so a confidential job's existence is not confirmed. Deliberately NOT `TicketVisibility.Resolve`: that scopes by `ViewKanbanBoard`, so an analytics-only user would see no job at all, whereas every other analytics report treats `ViewAnalytics` as tenant-wide. Known gap, unchanged: the older reports (funnel, time-in-stage, ...) still ignore confidential jobs.

**Small N (decided here; the plan only said "same rule").** The existing threshold is `AnalyticsSuppressionHelper.MinimumSampleSize = 5` (the older reports suppress a derived *rate* and always show N). These two reports have no rates, only counts and single points that stand for individual tickets, so the whole series is withheld instead: Flow is `IsSuppressed` when fewer than 5 distinct tickets were in the job's pipeline on at least one day of the range (`Days` empty, `Stages` still listed, `TicketCount` = N always shown); Stage time is `IsSuppressed` when fewer than 5 stays ended in the range (`Points` empty and `AverageDays` null, `StayCount` = N and `TargetDays` still shown). Both carry `MinimumSampleSize` so the UI does not hard-code 5.

**Found on a real Postgres:** `DateOnly.ToDateTime(TimeOnly.MinValue)` gives `Kind = Unspecified`, which Npgsql refuses as a `timestamp with time zone` parameter (the in-memory provider accepts it, so the first 52f tests did not catch it). All day boundaries now go through `StageFlowReplay.StartOfDayUtc` (Kind = Utc), covered by a test.

**Guardrails:** no demographic dependency (a test checks the constructor); no per-ticket queries (`StageFlowQueryCountTests`: the same 3 queries for 5 and for 60 tickets).

## M2 -- MobileSession, Device, MobileAuth, RecruiterMobile slices

`MobileAuthService` is an `AdminServiceBase` (login/refresh run before a tenant is known). Refresh token = `{tenantSlug}.{base64url(random32)}`, stored as SHA-256 hex in `MobileSession.RefreshTokenHash`; each refresh inserts a NEW row and revokes the old one as `Rotated`; a rotated token presented again revokes all live rows of that (party, device) and deactivates its push registration. `MobileSessionEngine` holds issue/rotate/revoke. `IAuthService.VerifyCredentials` is the shared password check; `ITokenService.CreateToken` takes a lifetime and extra claims (`hirehub_session_id`). `UserPermissionResolver` shared with `UserAccountService`. `StaffLoginThrottle` is an in-memory singleton (per process).

## M3 -- candidate mobile auth (CandidateAuth + MobileAuth slices)

`CandidateLoginToken` gains `Channel` (`CandidateLoginChannelConstants` Web/Mobile), `CodeHash` (SHA-256 of `{rowId}:{code}`, salted by the row id, `CandidateLoginCode`) and `FailedAttempts` (burn at `MaxFailedAttempts` = 5 by stamping `ConsumedAt`). `CandidateLinkRequest`/`ICandidateLinkSender.Send` carry the channel; the mobile email has the link and a 6-digit code, the web email is unchanged; both channels share the 3 per 15 minutes throttle. `CandidateMobileAuthService` (an `AdminServiceBase`, anonymous, opens the tenant context from the slug in the body): `SearchAgencies`, `RequestLink` (enqueue only; unknown tenant is silent), `Verify`, `VerifyCode` (a wrong guess is charged to every live code of the email; the review-demo code short-circuits when all `DemoSite:Candidate*` settings match the tenant slug), failures are `CandidateLinkInvalidException`. `MobileAuthService.Refresh` has a candidate branch (the party's email must still be a Candidate of the tenant, else the device is revoked as `AccountDisabled`) and mints the CandidateBearer JWT via `ICandidateTokenService.CreateToken(..., additionalClaims)`. `MobileSessionService` and `DeviceService` resolve the caller party from `ICandidateContextService` first (candidate), else the staff user (`MobileSessionEngine.FindCallerPartyId/GetOrCreateCallerPartyId`).

## M7 -- RecruiterMobile aggregates

`CandidateNote` gains `Kind` (`CandidateNoteKindConstants` Note/Call/Text/Email/VoiceNote, default Note), `Outcome?` (`CandidateContactOutcomeConstants` Connected/Voicemail/NoAnswer/Texted) and `DurationSeconds?`; `CandidateNoteModel` carries them. `Features/RecruiterMobile`: `RecruiterTodayService` (`Get`/`GetAt(clock)`; sections capped at 10 with totals; hiring-manager mode when the user has neither ViewKanbanBoard nor MoveTicketStage tenant-wide: only ToReview, ScorecardsOwed, offer approvals), `RecruiterJobService` (`List`, `GetBoard`/`GetBoardAt`, 25 per page), `RecruiterTicketService` (`Move`/`Reject`/`GetTransitions` pre-validate what the mobile payload can get wrong, then delegate to `ITicketService.MoveStage`: workflow, rules, effects and history stay the web's), `RecruiterCandidateService` (search, card, timeline, notes, contact log, resume). `Utilities/RecruiterVisibility` is the candidate/ticket visibility (tenant-wide ViewCandidates, else job grants or assigned tickets, plus the confidential-job layer); the board side reuses `TicketVisibility`. "My jobs" = open jobs where I am `RecruiterUserId` or hold any `JobRoleActor` row. Timeline = one capped query per source (transitions, notes, emails, messages) merged in memory (`MaxTimelinePage` 40); message text is shown only to conversation participants. Every aggregate is a fixed number of queries: `RecruiterMobileQueryCountTests` measures a small and a large data set in one tenant and requires equal counts. Tests: `RecruiterMobileTestBase` (on `BoardSignalsTestBase`) has the seeders; `CreatedTimestamp` must be forced AFTER the first `SaveChanges` (the insert stamps it), as `SeedTicketAt`/`SeedNote` do.

## M9 -- recruiter approvals, interviews, scorecards, review (`Features/RecruiterMobile`)

`RecruiterApprovalService` (`List`: offers pending MY approval via the shared `Utilities/ApprovalRules.OffersForApprover` (the Today rule: designated Approvers, separation of duties), pending openings (`ApproveOpenings`), job kickoffs whose unsigned slot is one of my `HiringManager`/`Recruiter`/`Coordinator` roles on an open job; `ApproveOffer`/`RejectOffer` -> `IOfferService.Approve/Reject` (the email link's decision logic without the token), `ApproveOpening`/`RejectOpening` -> `IJobService`, `SignKickoff` -> `IJobKickoffService.SignAs*`). The decisions pre-check what the web's services only throw as invalid-operation/argument exceptions (a 500 there) and answer coded `ConflictException` (`offer_not_pending_approval`, `separation_of_duties`, `opening_not_pending_approval`, `kickoff_already_signed`) or `CodedForbiddenException` (`not_job_role_holder`); a missing or hidden-confidential target is a 404; a reject needs a note (<= 500). No notification is published on a decision (the web publishes none either). `RecruiterInterviewService` (`List`/`ListAt`: my Scheduled panels in a window (default now..+7d, max 62 days) with `JoinUrl` (http/https location only), other interviewers and `ScorecardState`, plus `ScorecardsDue` (the Today owed rule, 60 days, 50 rows)). `RecruiterScorecardService` (`Get` the whole form in one call, `Save` = the autosave upsert, `Submit`): keyed by the INTERVIEW PANEL id, not by a submission id (a draft does not exist before its first save and a kit belongs to one panel); the rules are `IScorecardSubmissionService`'s (participant only, 403 `not_interview_panel_participant`; no kit 404 `no_interview_kit`; 409 `scorecard_already_submitted`; 422 without an overall recommendation). `RecruiterReviewService.Review` is the hiring manager's thumbs up/down: there is no review/feedback entity outside scorecards, so it is recorded as a `CandidateNote` ("Hiring manager review: thumbs up. comment") through `IRecruiterCandidateService.AddNote`, gated by the HiringManager `JobRoleActor` of the job (403 `not_hiring_manager`) rather than `EditCandidates`. Messaging reuses `IMessageService` unchanged (re-hosted by the MobileApi controller).

## M10 (candidate mobile, `Features/CandidateMobile`)

Four `[ScopedLifetime]` services behind `[QueryMethod]`/`[CommandMethod]` (generated requests `GetHomeCandidateApplicationQuery`, `SelectSlotCandidateInterviewCommand`, `AcceptCandidateOfferCommand`, `UpdatePhoneCandidateProfileCommand`, ...): `CandidateApplicationService` (Home aggregate, applications, detail with a candidate-facing timeline), `CandidateInterviewService`, `CandidateOfferService`, `CandidateProfileService` (profile, phone, data-deletion request). The candidate is identified ONLY by `ICandidateContextService` through `Utilities/CandidateOwnership` (tenant + lower-cased email; another tenant's session owns nothing); ownership predicates are `Ticket.Candidate.Email.ToLower() == email`. Response models are hand-picked projections (`CandidateMobileModels.cs`): never an internal stage name, transition note/actor, offer approval field or token. **Token and session callers share one core:** `OfferService` (`AcceptCore`/`DeclineCore`, session entry points `AcceptForCandidate`/`DeclineForCandidate`) and `InterviewSlotOfferService` (`SelectSlotCore`, `SelectSlotForCandidate`); the new interface members carry no attribute (they are called by the CandidateMobile services, not through the mediator) and any hand-written `IOfferService`/`IInterviewSlotOfferService` fake must implement them. `CandidatePendingActions` records now also carry the row `Id`. `CandidateDataDeletionRequest` (tenant entity, one Pending per email) is written by `CandidateProfileService`; staff read it through `IRecordKeepingService.ListDataDeletionRequests` (`GET record-keeping/data-deletion-requests`). Tests: `Features/CandidateMobile` over `NotificationTestBase` (`CandidateMobileTestBase`).

## M13 (CandidateCredential feature)

`Features/CandidateCredential`: `CredentialTypeService` (tenant lookup; defaults from `CredentialTypeCatalog`, 20 medical types, seeded by `TenantSeedDataService` for new tenants and lazily by `List` for a tenant whose table is empty; the starter wizard's `credentials` step adds missing ones by name), `CandidateCredentialService` (the candidate's wallet, keyed by the session's Party; files through `IDocumentStorageService`; any real edit sends the credential back to Submitted and resets the reminders when the expiry or file changed), `StaffCredentialService` (reached through the candidate id; verify/reject notify through `INotificationEvents.CredentialReviewed`, the rejection reason is in the push body), `CredentialExpiryService` (daily reminders, candidate push plus email when no push device, one recruiter digest per recruiter, `NotificationTypeConstants.CredentialsExpiring`); Chunk 53b adds the manual `SendRenewalReminder`, see "Chunk 53b" below). `CredentialFileRules` (15 MB, allow-list, magic bytes), `CredentialExpiry` (Expiring is <= 30 days, `DueThreshold`), `CredentialMapping`. `RecruiterTodayModel.CredentialsExpiring` is the Today card (expiring within 30 days or expired within the last 30, not rejected or superseded, only candidates on the caller's open jobs). It has its own query (`RecruiterTodayService.FillCredentialsExpiring`), separate from the Chunk 53b radar (`CredentialExpiryRadarService`); the two apply the same "not rejected, not superseded" rule but different windows and scopes. Gotcha: a service that assigns a navigation on an entity after loading the related row with `AsNoTracking` makes EF try to insert the related row on the next save; load it tracked (as `Create` does) or detach.

## M14 (CandidateAvailability feature, job credential requirements)

`Features/CandidateAvailability`: `CandidateAvailabilityService` (the candidate's own answer, keyed by the session's Party: `Get`, `Save` = upsert that also counts as a confirmation and clears `StaleReminderSentAt`, `Confirm` = "Still accurate", 404 when nothing was saved yet), `StaffCandidateAvailabilityService.Get(candidateId)` (read-only for the web page, same model; also `ForEmail` used by the recruiter card), `AvailabilityReminderService` (`SendStaleReminders`; candidates whose `ConfirmedAt` is 30 days old or more get one `NotificationTypeConstants.AvailabilityCheck` = 28 push per confirmation, idempotent through `StaleReminderSentAt`; generic copy, route `/candidate/availability`). `AvailabilityRules` normalises and validates: windows sorted and merged when overlapping or touching, states trimmed, de-duplicated and 2-letter codes upper-cased, weeks 1..104 and min <= max, a rate needs its period (a period without a rate is dropped); limits 10 windows, 60 states, 20 specialties, notes 1000; coded 422s (`window_order`, `window_out_of_range`, `too_many_windows`, `too_many_items`, `item_too_long`, `weeks_out_of_range`, `weeks_order`, `rate_out_of_range`, `rate_period_required`, `shift_invalid`, `travel_invalid`, `rate_period_invalid`). Stale means `ConfirmedAt <= now - 30 days` and only exists when a row exists.

`Features/CandidateCredential`: `JobCredentialRequirementService` (`List`, `Replace` = PUT of the whole list, max 30; coded 422s `too_many_requirements`, `duplicate_requirement`, `credential_type_invalid`, `credential_type_inactive`) and `CredentialChecklists.Build(context, email, jobIds, today)` (two queries for any number of jobs). **The checklist rule**: M (`RequiredCount`) counts the required items only, nice-to-have items are listed but never counted; an item is **done** when the candidate's best credential of that type is Submitted or Verified and not expired (`ExpiresOn < today` UTC). Best credential per type: Verified, then Submitted, then Rejected, then Expired, newest first within a state. States shown: Missing, Submitted, Verified, Rejected, Expired; Rejected, Expired and Missing are not done. `VerifiedCount` is also returned. `CandidateHomeModel.Availability` (`CandidateAvailabilityPromptModel`: `hasAvailability`, `confirmedAt`, `isStale`), `CandidateApplicationDetailModel.CredentialChecklist` and `RecruiterCandidateCardModel.Availability` + `Checklists` (each open Active/OnHold application whose job has requirements) carry them to the apps.

## Chunk 53a: credential readiness (written 2026-10-03, NOT compiled or run: no .NET SDK on the device)

`Features/CandidateCredential`: `CredentialReadinessRules` (pure: `CheckDate(jobStart, today)` = the job start date when set and not in the past, else today; `JobEnd(checkDate, durationWeeks)`; `Evaluate(credentials, checkDate, jobEnd)` returns a `ReadinessVerdict` with `Reason` null = ready), `CredentialReadinessEngine` (static, two queries: the job requirements for the tickets' jobs, then the candidate wallets joined by the party's `CandidateEmail`; the wallet query is skipped when there are no requirements) and `CredentialReadinessService` (`ForTickets(ids)`, `ForTickets(ReadinessTicket[], today)` and `[QueryMethod] GetChecklist(ticketId)`, generated `GetChecklistCredentialReadinessQuery(Guid TicketId)`; an invisible ticket is a `KeyNotFoundException`, so a 404). Reason order of precedence: Expired, Unverified, ExpiresBeforeEnd, Missing (`CredentialReadinessReasonConstants` 0 to 3). A credential is ready only when Verified and not expired on the check date and, if the job has `DurationWeeks`, not expiring before start + duration. Only REQUIRED requirements count in `Required`/`Satisfied`; the checklist also lists nice-to-haves with `IsRequired = false`.
- **Why a static engine.** `BoardSignalsService` and `TransitionRuleEvaluationService` are built with `new` in MockData and in tests, so adding a constructor parameter would break them. They call `CredentialReadinessEngine.ForTickets(context, tickets, today)` directly.
- **Board.** `BoardCardSignalsModel.Readiness` (`CredentialReadinessModel { Required, Satisfied, Missing[{TypeId, Name, Reason}] }`), null when the job requires nothing. `BoardSignalsService.LoadReadiness` runs for live tickets only and adds at most 2 queries whatever the ticket count (test `CredentialReadiness_AddsAtMostTwoQueries_WhateverTheTicketCount`). No demographic data, no billing content.
- **Policy.** `Company.BlockSubmitWhenCredentialsMissing` (default false). `ITransitionRuleEvaluationService.EvaluateCompanyPolicies(ticketId, targetMilestone)` returns a `RuleEvaluationResultModel`; it only does anything for the **Offer** milestone (there is no "Submitted" milestone in `StageMilestoneConstants`, so Offer is the submit/offer side) with the setting on. `TicketService.MoveStage` throws `CodedUnprocessableException("transition_rule_failed", ...)` with "Required credentials are not ready: BLS (missing), TB test (expired)."; `GetAvailableTransitions` marks such stages unavailable with the same reason; the staff-action advance link goes stale. No new `RuleKind`; bulk moves go through `MoveStage`, so they are covered.
- **Company PUT.** `CompanyModel`/`UpdateCompanyModel`/`StarterSetupService.ToUpdate`/MockData `Finishing` all carry the field (PUT replaces every field).
- **Tests:** `Features/BoardSignals/CredentialReadinessSignalsTests` (rules, wallet by email, counts, service, checklist), `BoardSignalsQueryCountTests`, `Features/Workflow/Services/CredentialsReadyPolicyTests`, `CompanyServiceTests` (2). None compiled or run.

## Chunk 53b: credential expiry radar (written 2026-10-03, NOT compiled or run: no .NET SDK on the device)

No schema change and no migration: `CandidateCredential.LastReminderAt` already existed (set by the daily job). Nothing to add to `RetentionPurgeService`.
- **`ICredentialExpiryRadarService.GetExpiring(days = 90, recruiterUserId = null)`** (`[QueryMethod]`, generated `GetExpiringCredentialExpiryRadarQuery(days, recruiterUserId)`; the overload `GetExpiring(DateOnly today, days, recruiterUserId)` has no attribute and exists so tests pass the clock) returns `CredentialExpiryRadarModel { Today, Days, Weeks[13], AlreadyExpired, LookbackDays, Items, Truncated, OnAssignmentAvailable }` (models in `CandidateCredential/Models/CredentialExpiryRadarModels.cs`). Five queries however many credentials: credentials, candidates by email, visible live tickets (plus the permission lookups of `TicketVisibility.Resolve`).
- **What is on the radar:** a credential with an expiry date from today - 90 days (`CredentialExpiryRadar.ExpiredLookbackDays`) to the end of the last week, not Rejected, of an active type, owned by a person who also has a `Candidate` row (matched by email, decision D4; a wallet with no candidate is left off), and not superseded by a newer non-rejected credential of the same person and type (same rule as `CredentialExpiryService.IsSuperseded`). One row per person and type. At most `MaxRows` = 2000 (`Truncated`).
- **Weeks (`CredentialExpiryRadar`, pure):** rolling, counted from today (week 0 = today..today+6), not calendar Mondays, so 13 weeks are exactly 91 days and `days=90` fills them. `days` is clamped to 7..182 and rounded up to whole weeks (`WeekCount`); `Days` in the answer is the last day covered (90 for 13 weeks). All dates are `DateOnly` and the "today" is the UTC date (`CredentialMapping.TodayUtc`), so no time zone or DST change can move a bar. A credential expiring today is not expired; yesterday is "Already expired".
- **Stacking:** `CredentialCategoryConstants` rolls up to `CredentialRadarGroupConstants` (`License` -> Licence, `Certification` -> LifeSupport [BLS, ACLS, PALS... and board certification, which the catalog files under Certification], `Health` -> Health, `Identity` and `Other` -> Other). Counts only, no rates.
- **Visibility:** the active-application job (`ActiveTicketJob`/`ActiveTicketId`, the most recently moved Active-stage ticket) comes only from tickets `TicketVisibility` lets the caller see, so a confidential job is never named to a viewer without access; the `recruiterUserId` filter (assigned to the ticket, or recruiter of its job) uses the same visible tickets, so it cannot be used to probe a confidential job. A caller with `ViewCandidates` but no `ViewKanbanBoard` (tenant-wide or per job) sees no active job and an empty recruiter filter. The candidate list itself is not scoped by job (it is not anywhere else either).
- **`OnAssignment`** (filled in by Chunk 54a, see the 54a section below): true when the credential expires inside the person's Scheduled/Active assignment dates on a ticket the caller can see; `OnAssignmentAvailable` is true. The Angular page shows the column when the flag is true.
- **`ICredentialExpiryService.SendRenewalReminder(credentialId)`** (`[CommandMethod]`, generated `SendRenewalReminderCredentialExpiryCommand(credentialId)`; `SendRenewalReminderOn(today, nowUtc, id)` for tests) sends the same reminder as the daily job at once: `INotificationEvents.CredentialExpiring` (in-app, pushed when the candidate has push) and the same email when there is no push device and email is not switched off (`SendEmailIfNoPush`), then records `LastReminderAt` (before raising, so a crash never repeats one). It leaves `LastReminderDays` alone so the automatic schedule is undisturbed. 422 codes: `no_expiry`, `rejected`, `no_email`, `already_renewed`, `reminded_recently` (a reminder, automatic or manual, within `ManualReminderCooldownHours` = 24); unknown id is a 404. Adding two members to `ICredentialExpiryService` meant the `CountingExpiry` spy in `CredentialExpiryBackgroundServiceTests` had to implement them.
- **Tests:** `CandidateCredential/CredentialExpiryRadarRulesTests` (pure: week edges 0/6/7/84/90/91, clamp, year end, leap day, DST dates, stacking, lookback), `CredentialExpiryRadarServiceTests` (edges through the service, category stacking, exclusions, active ticket, recruiter filter, confidential job, job-scoped viewer, 54a seam), `CredentialRenewalReminderTests`. None compiled or run.

## Chunk 54a: assignment record (built 2026-10-03, NOT compiled or run)

Feature folder `Features/Assignment/` (`AssignmentRules` pure, `AssignmentModels`, `AssignmentService`). Entities `Assignment` and `AssignmentExtension` are in the tenant context (see that AGENTS.md).

- **Status is stored only for `EndedEarly` and `Cancelled`; Scheduled / Active / Completed are DERIVED ON READ from the dates and today (`AssignmentRules.Derive`).** There is no nightly job, so nothing can be stale and nothing needs a clock service beyond the `DateOnly` today the service already takes (`FixedClockAssignmentService` in the tests overrides it). Filters on status must therefore be date expressions, not a column compare (`IntegrationAssignmentService` does this in the database).
- **`IAssignmentService`:** `GetForTicket(ticketId)` (`TicketAssignmentModel { TicketId, Assignment?, CanRecord, Suggestion? }`; `CanRecord` = Hired ticket with no assignment, `Suggestion` = job facility (text and, since 57a, `FacilityId`) / shift / dates when the job has them), `ListForCandidate(candidateId)` (newest first, only tickets `TicketVisibility` lets the caller see, so a confidential job is never listed to someone without access), `Create`, `Update`, `Extend`, `EndEarly`, `Cancel` (all `[QueryMethod]`/`[CommandMethod]`; generated `<Method>AssignmentQuery/Command` types in `Features.Assignment.*`), and the internal `CreateFromHire(ticketId)` used by the `CreateAssignment` effect. In code the namespace `Features.Assignment` shadows the type name, so write `TenantEntity.Assignment`.
- **Error codes.** 422: `not_hired`, `invalid_dates`, `extend_not_forward`, `not_started`, `already_completed`, `invalid_last_day`, `not_early`, `already_started`, `assignment_closed`. 409: `assignment_exists`. 403: `view_rates_required` (a write carrying a rate without `ViewRates`).
- **Admin always has every permission.** `UserPermissionResolver.Resolve` (the one place effective permissions are computed: `UserAccountService.GetEffectivePermissions`, the job authorization service and the mobile staff login all use it) returns every `PermissionConstants` value when any of the user's roles is the built-in Admin role (`Name == "Admin"` and `!IsEditable`), whatever the role's stored list says. So a permission added after a tenant was provisioned (ViewRates, and any later one) reaches existing tenants' administrators with no data migration. New tenants also get the full list stored (`TenantSeedDataService`). Recruiter and other roles are exactly their stored lists (Recruiter has no `ViewRates`). The `Permission` catalog table is still only filled at provisioning; existing tenants lack the new catalog row (display only).
- **Rates.** `PayRate`, `BillRate`, `RatePeriod` (`Hourly` | `Weekly`) and the computed margins (`MarginPerHour`, `MarginPerAssignment`) are stripped from every answer unless the caller holds `PermissionConstants.ViewRates` (47, held by Admin only); `CanViewRates` on the model says which. Weekly rates convert with the guaranteed hours per week when present. No other billing content exists.
- **Hire effect.** `EffectKindConstants.CreateAssignment` (3) is a `TransitionEffect` on the default transitions into Hired-kind stages (`PipelineTransitionDefaults` flag `CreatesAssignment`; `PipelineTransitionMaintenance.ToEntity`/`Sync` carry it; `Sync` removes effects explicitly). `TransitionEffectExecutionService` now takes `IAssignmentService` (constructor change: every `new TransitionEffectExecutionService(...)` in tests and MockData was updated). **No dates are invented:** when the job has no start and end date, no assignment is created and the drawer offers "Record assignment" (`CanRecord`) with the suggestion pre-filled. Idempotent per ticket (unique `TicketId` index plus an `AnyAsync` guard, because InMemory does not enforce unique indexes). A pipeline with no persisted workflow rows gets no automatic assignment (the effect rides on the persisted default `StageTransition` rows). There is NO backfill for existing tenants or already-Hired tickets: the migration is schema only, and mock data is regenerated instead.
- **Extend** only moves the end date forward and writes an `AssignmentExtension` (who, when, previous end, note). **End early** and **Cancel** close the assignment: on an early end `EndDate` becomes the last day worked and the end it had (extensions included) is kept in the nullable `PlannedEndDate` (set only by End early; Cancel leaves `EndDate` alone and `PlannedEndDate` null; `AssignmentModel.PlannedEndDate` carries it so the UI shows "planned end" beside the last day worked), `EndReason` is required (3+ characters) for end early. Closed assignments reject every change (`assignment_closed`). Every change writes an audit entry (`AuditSubjectTypeConstants.Assignment` = 10).
- **Retention:** `RetentionPurgeService` deletes `AssignmentExtension` then `Assignment` (children first) before tickets.
- **Credential radar seam filled.** `CredentialExpiryRadarService` resolves `TicketVisibility` once and passes it to `LoadVisibleLiveTickets` and `LoadAssignmentWindows`; a window is a visible ticket's assignment with `Status == null && EndDate >= today` (so Scheduled / Active / Completed-today, never closed ones). `OnAssignment` is true when `Start <= ExpiresOn <= End` for one of the person's candidate ids; `OnAssignmentAvailable` is now true.
- **Integration API:** read-only, see `IntegrationApi/AGENTS.md`. Never rates.
- **Not done / follow-ups:** `openapi-v1.json` and `model.g.cs` are NOT regenerated (the `OutputApi` test regenerates them in Debug; Release fails while stale), no `ApiClient` wrapper, and the unrelated need to give Admin newer permissions is solved in `UserPermissionResolver` (next bullet).
- **Tests:** `Features/Assignment/AssignmentRulesTests`, `AssignmentServiceTests`, plus additions to `CredentialExpiryRadarServiceTests`, `TenantSeedDataServiceTests`, `PipelineTransitionDefaultsTests`, `PipelineWorkflowTests`, `TransitionEffectExecutionServiceTests`, `RetentionPurgeServiceTests`. None compiled or run.

## Chunk 54b: assignment timeline (built 2026-10-03, NOT compiled or run)

`Features/Assignment/`: `AssignmentTimelineService` (`IAssignmentTimelineService.Get(from?, to?, recruiterUserId?, facility?)`, `[QueryMethod]` so the generator makes `GetAssignmentTimelineQuery`), `AssignmentTimelineRules` (pure) and `AssignmentTimelineModels` (`AssignmentTimelineModel` > `AssignmentTimelineRowModel` > `AssignmentTimelineBarModel` > `AssignmentTimelineMarkerModel`, `AssignmentTimelineRecruiterModel`, value enum `AssignmentMarkerKindConstants` CredentialExpiry = 0 / JobStart = 1). Read-only. It is a separate service from `AssignmentService` so that service's constructor did not change.

- **Rows and bars.** One row per clinician (grouped by e-mail when the candidate has one, so two candidate rows of one person are one row; else by candidate id), name only. One bar per assignment that overlaps the window (`StartDate <= to && EndDate >= from`, both ends inclusive) on a ticket `TicketVisibility` lets the caller see, so a confidential job is never drawn (or marked) for someone without access. Status is derived exactly as in 54a (`AssignmentRules.Derive`). **Cancelled assignments are left out** (they never ran). Bars carry `OriginalEndDate` (the smallest `PreviousEndDate` of the extensions, null when never extended) so the UI can draw the extension tail from the day after it, `PlannedEndDate` for an early end, `ExtensionCount`, the job's recruiter (`Job.RecruiterUserId`, else `Ticket.AssignedToUserId`) and `CanExtend` (caller holds EditCandidates tenant-wide and the assignment is not ended early; the extend endpoint still decides).
- **Limits (documented on `AssignmentTimelineRules`).** Window at most 18 calendar months (`from.AddMonths(18)`): longer is 422 `window_too_large`, reversed is 422 `invalid_window` (never a silent clamp). With no window: from one month before today for nine months; one end given derives the other nine months away. At most 200 rows (`MaxRows`) and 1000 bars (`MaxBars`), then `Truncated`. `Facilities` and `Recruiters` (at most 100 each) list what the caller may filter by inside the window before the filters are applied. The recruiter filter keeps `Ticket.AssignedToUserId == r || Job.RecruiterUserId == r` (the radar's rule); facility is a case-insensitive exact match.
- **Markers.** Credential diamonds come from `ICredentialExpiryRadarService.GetExpiring(today, MaxDays)` (the 53b query, its longest horizon of 182 days, so **diamonds stop at `MarkerHorizonEnd` = today + 181** and `MarkersMayBeIncomplete` repeats the radar's `Truncated`; a bar running past that has no diamonds beyond it). Radar rows are matched to a clinician by candidate id or e-mail (the radar names a person by their oldest candidate row). Only Scheduled and Active bars get diamonds (same rule as `OnAssignment`); a credential that already lapsed inside an Active bar is kept with `IsExpired`. `DaysBeforeEnd` = end date minus expiry date. A Scheduled bar also gets a `JobStart` marker when `Job.StartDate` falls on a day of the assignment. Markers name the type and date, never a number, state or file.
- **No money.** The models have no rate, margin, pay, bill or hours field at all, so there is nothing to strip for a caller without ViewRates (a test reflects over the property names). No demographic data.
- **Clock.** `Today()` is virtual (the tests use a fixed-clock subclass); the radar is called with the same `today`.
- **Tests:** `Features/Assignment/AssignmentTimelineRulesTests` (window, caps, edges, tail, markers) and `AssignmentTimelineServiceTests`. Not compiled or run.

## Chunk 54c: ending-soon redeployment queue (built 2026-10-03, NOT compiled or run)

`Features/Assignment/`: `AssignmentRedeploymentService` (`IAssignmentRedeploymentService`: `[QueryMethod] ListEndingSoon(int days = 28)` -> `ListEndingSoonAssignmentRedeploymentQuery`, `[CommandMethod] Redeploy(assignmentId, RedeployModel)` and `RecordOutcome(assignmentId, RecordRedeployOutcomeModel)`), `RedeploymentRules` (pure) and `RedeploymentModels` (`EndingSoonModel`, `EndingSoonAssignmentModel`, `RedeployMatchModel`, `RedeployOutcomeModel`, `RedeployModel`, `RedeployResultModel`, `RecordRedeployOutcomeModel`). Rule-based only: no AI, nothing demographic, no pay or bill rate in any model.

- **The queue.** Assignments with no stored status (so never ended early or cancelled), `StartDate <= today`, and `EndDate` from today through today + `days` (both edges included), on tickets `TicketVisibility` lets the caller see, soonest first, at most 200 (`Truncated`). `days` is 1 to 90, else 422 `invalid_days` (never a silent clamp). Everything per row (candidates, party by e-mail, availability, licences, open jobs, existing tickets, latest outcomes, extension counts) is loaded once for the whole queue.
- **Matching reuses `JobMatchFinder`/`JobMatchRules`.** `JobMatchFinder.Find` got an optional `refine` callback (and a blank e-mail skips its live-application lookup). `RedeploymentRules.Refine` keeps the rules' score and drops, adds **one ranking term** (a job starting 1 to 21 days after the end date: +30 for the day after, one less per day, +10 on day 21; none for the end date itself, earlier, later or no start date), a **licence term** (+20 when the candidate is licensed in the job's state through a VERIFIED licence still valid on the last day; never a drop; since Chunk 53c this comes from `LicenceStateEngine`, so a compact licence counts for its member states and an unverified or rejected upload no longer counts) and replaces the candidate-voiced reasons with staff-voiced ones ("ICU", "TX licence", "Nights, as now", "Starts 3 days after the end date"). A job with no reason is not listed. A clinician with no availability row is still matched: their past windows are dropped and their current job's specialty is used (`UsedAvailability` false says so). The top 3 per row; the current job and closed jobs never; a confidential job only for a caller with access (`ViewConfidentialJobs` or a role on it). 53c (the licence map) is NOT built: licences come from the credential wallet only.
- **`Redeploy` ("Add to pipeline").** Composes `ITicketService.Create` (so the new-applicant notification and the "ticket created" automations are the normal ones), then sets `Ticket.Source = "Redeployment"` and audits Ticket/Create. Idempotent: an existing ticket for the clinician and job (any stage, any source) is returned with `Created = false`, nothing added or audited; this check runs before `job_closed`. 404 for an assignment or job the caller cannot see; 422 `assignment_cancelled`, `same_job`, `job_closed`. There is no unique index on (candidate, job) in the schema, so the guarantee is the check, not a constraint: two simultaneous clicks could in theory create two tickets.
- **`RecordOutcome`.** Adds a row to `assignment_redeploy_outcome` (NotInterested / Extending / PlacedElsewhere + note, 500 characters at most, who); rows are only added, the queue shows the newest. Audited as Assignment/Update. It does not touch the assignment: "Extending" only logs and the Angular page then opens the existing extend dialog.
- **Automation.** New trigger `AutomationTriggerKindConstants.AssignmentEndingInDays` (= 5, "Assignment ending in N days"; `TriggerDays` 1 to 90, validated by the rule models). `Automation/Utilities/AssignmentEndingTrigger.EligibleTicketIds` is the one definition of "due" (Active assignment, last day within N days, live ticket), shared by `AutomationPollingBackgroundService.PollTenant` (who to fire for) and `AutomationTriggerService.FireOne` (the batch cap, which now binds for this kind as well). `FireOne` fires it **once per (rule, ticket)**: any earlier `AutomationRun` for the pair, whatever its outcome, is the answer, so an extension does not fire it again and each N is its own rule. The ticket is the hired ticket, so a SendEmail action mails the candidate.
- **Clock.** `Today()` is virtual (fixed-clock subclass in the tests).
- **Tests:** `Features/Assignment/RedeploymentRulesTests` (pure) and `AssignmentRedeploymentServiceTests`; `Automation/Services/AutomationTriggerServiceTests` and `AutomationPollingBackgroundServiceTests` (new cases at the end/middle); `RecordKeeping/Services/RetentionPurgeServiceTests`. Not compiled or run.

## Chunk 55a: My Desk (built 2026-10-03, NOT compiled or run)

`Features/Desk`: `DeskService` (`IDeskService`: `[QueryMethod] GetMine(string? timeZone = null)` -> `GetMineDeskQuery(string TimeZone)`, plus `GetMineAt(DateTime nowUtc, string? timeZone)` for tests), `DeskRules` (pure: 12-week window, Monday-to-Sunday week edges in the caller's IANA zone, UTC when unknown, last-week-to-date comparison, trend) and `DeskModels`. Counts come from `TicketStageTransition` (`WasSkipped` rows ignored): per metric, the first entry per ticket over all history (`GroupBy` + `Min`), then kept only if inside the window, so moving back and forth never counts twice and one person with two applications counts twice. **Milestone mapping (changed in 58a):** Submittals = the first entry into a `ClientSubmitted` stage when the ticket's pipeline has one, else the old approximation Assessment/Interview/Onsite/Offer/Hired (first stage past screening) for a pipeline without it, both through `DeskRules.StepReached`; Interviews = Interview/Onsite, Offers = Offer, Starts = Hired (the day the placement was recorded). "Mine" = tickets visible through `TicketVisibility` (confidential jobs included) that are assigned to the caller, or on a job where the caller is `RecruiterUserId` or holds a Recruiter/Coordinator `JobRoleActor` role. To-do: `IRecruiterTodayService.GetDeskSectionsAt` (new, additive; same stalled / scorecard-owed / unread rules as the mobile `GetAt`, which is unchanged), ending soon (the 54c predicate over mine tickets, minus assignments with a logged redeploy outcome, `ViewCandidates`), each group capped at `RecruiterTodayService.SectionCap` with the real total. Expiring credentials: `ICredentialExpiryRadarService.GetExpiring(utcToday, 30, userId)`, `ViewCandidates` only; absent otherwise. Hiring-manager mode drops the stalled and unread groups, like mobile.

`UserAccount.LandingPage` (`StaffLandingPageConstants` Desk = 0, Board = 1, default Desk): `CurrentUserModel.LandingPage` (required) and `UpdateCurrentUserModel.LandingPage` (optional; null leaves it alone); `UserAccountService.UpdateCurrent` / `GetCurrent` carry it. Use `TenantEntity.Assignment` for the entity in files that import `Features.Assignment`.

**Tests:** `Features/Desk/DeskRulesTests` (pure) and `DeskServiceTests` (milestone counts, first entry only, window and week edges, time zone, visibility, empty tenant, to-do assembly, hiring-manager mode, credentials tile permission); two landing-page tests in `UserAccountServiceTests`. **Not run.**

## Chunk 55c: job-board yield (built 2026-10-03, NOT compiled or run)

`IAnalyticsService.GetSourceYield(DateOnly from, DateOnly to, string? specialty)` (`[QueryMethod]`, query `GetSourceYieldAnalyticsQuery`), no schema change. Models in `Features/Analytics/Models/SourceYieldModels.cs` (`SourceYieldReportModel`, `SourceYieldSourceModel`, `SourceYieldStageModel`; enum `SourceYieldStageConstants` in DataStorage.Domain.Types). Pure rules in `Utilities/SourceYieldRules.cs`.

- **Source name:** the integration client's `Name` when `IntegrationClientId` is set, else `Ticket.Source` (trimmed, case-insensitive grouping), else "Manual (recruiter-added)". Sub-source text on integration tickets is ignored. Two clients with the same name stay separate rows (`SourceKey`).
- **Cohort:** tickets whose first transition (`FromStageId == null`, `CreatedTimestamp` as fallback) falls in `[from, to]`, UTC days. Range over 366 days or `from > to` is a `RequestValidationException`.
- **Buckets (7):** RejectedEarly, AwaitingScreen (the addition to the plan's six), Screened, Submitted, Interviewed, Offered, Placed. The reach rule is the funnel's: Rejected and Withdrawn stage kinds do not count towards ordinal reach, skipped transition rows still count as reached. A ticket lands in its furthest milestone; one that never got past the first stage and is still open is AwaitingScreen, one rejected or withdrawn before Screened is RejectedEarly. There is no Submitted milestone, so Assessment maps to Submitted (as 55a does).
- **Small-N:** a source with fewer than `AnalyticsSuppressionHelper.MinimumSampleSize` (5) tickets keeps `TicketCount` and `IsSuppressed = true`; stage counts, `PlacedCount` and `PlacementRate` are withheld. `ChartedTicketCount` counts unsuppressed sources only.
- **Visibility:** the confidential-job rule only (the 52f precedent: `ViewConfidentialJobs` tenant-wide or a role grant on the job), NOT `TicketVisibility` board scoping. Deliberate; the permission gate is `ViewAnalytics` on the controller.
- **No maturity gating:** recent applicants show as AwaitingScreen; the page says so.
- **Tests:** `Features/Analytics/Services/SourceYieldRulesTests` (pure) and `SourceYieldTests`. **Not run.**

## Chunk 55b: recruiter conversion leaderboard (built 2026-10-03, NOT compiled or run)

`IAnalyticsService.GetRecruiterConversion(DateOnly from, DateOnly to)` (`[QueryMethod]`, query `GetRecruiterConversionAnalyticsQuery`), no schema change. Models in `Features/Analytics/Models/RecruiterConversionModels.cs` (`RecruiterConversionReportModel`, `RecruiterConversionRowModel`, `RecruiterConversionStepModel`; the step enum is 55a's `DeskMetricConstants`). Pure rules in `Utilities/RecruiterConversionRules.cs` (`Attribute`, `Summarise`, `Ratio`, records `RecruiterSpan` and `StepEntry`). It reuses `DeskRules.Metrics` and `DeskRules.Milestones` so the leaderboard and My Desk can never disagree about what a submittal is.

- **Counting:** same as 55a: per ticket and step, the first non-skipped transition into a mapped milestone over ALL history, kept only if it falls in `[from, to]` (UTC days). Four grouped queries (one per step), then one ticket query, one `JobRecruiterHistory` query and one user-name query; no per-row queries. Range over 366 days or `from > to` is a `RequestValidationException`.
- **Attribution rule (documented in `RecruiterConversionRules`):** each step is credited to the recruiter on the ticket's JOB at the moment of that transition, from `JobRecruiterHistory` (row covers `ValidFrom <= at < ValidTo`, or open). Tickets keep NO assignment history (`Ticket.AssignedToUserId` is a bare current value), so "the ticket's assigned recruiter at the time" can only be answered through the job. Fallbacks, in order, when no history row covers the moment or the covering row has no recruiter: (1) the ticket's current `AssignedToUserId`, (2) the job's current `RecruiterUserId`, (3) nobody: the single **Unassigned** row, always last. Steps are attributed independently, so after a hand-over a ratio can pass 100% (the submittal was the old recruiter's, the interview the new one's); the page says so.
- **Small-N:** a recruiter with fewer than `AnalyticsSuppressionHelper.MinimumSampleSize` (5) submittals keeps `SubmittalCount` and `IsSuppressed = true`; `StepCounts` is empty and `PlacementCount` and `SubmitToInterviewRatio` are null. `TeamStepCounts` and the team ratio include everyone (team ratio null under 5 team submittals).
- **Order:** non-suppressed rows by placements, then offers, interviews, submittals, name; suppressed rows after them by N; Unassigned last.
- **Visibility:** the confidential-job rule only (the 52f/55c precedent), not `TicketVisibility` board scoping. Names shown are staff users' names, nothing demographic.
- **Caveat (still true for a pipeline WITHOUT a Submitted-to-client stage):** the DEFAULT pipeline (New, Screening, Interview, Offer, Hired) has no stage on the Assessment or ClientSubmitted milestone, so on it Submittals and Interviews have the same first entry and every ratio is about 100%. Since 58a the healthcare template and the six medical templates have a "Submitted to client" stage and count real sends (`DeskRules.StepReached`, used by the desk and by `AnalyticsService.GetRecruiterConversion`); the rule is chosen per pipeline of the stage entered, so the two rules never mix for one application.
- **Tests:** `Features/Analytics/Services/RecruiterConversionRulesTests` (pure) and `RecruiterConversionTests` (hand-over mid-ticket, change at the exact boundary, fallbacks, first entry only, entry before range, skipped rows ignored, step milestones, small-N at 4 versus 5, team totals, empty tenant, range edges, over a year, sort order, confidential job). **Not run.**

## Chunk 55d: demand and openings flow (built 2026-10-03, NOT compiled or run)

`IAnalyticsService.GetDemand(string? groupBy)` and `GetOpeningsFlow(DateOnly from, DateOnly to)` (both `[QueryMethod]`, queries `GetDemandAnalyticsQuery` and `GetOpeningsFlowAnalyticsQuery`), no schema change. Models in `Features/Analytics/Models/DemandModels.cs` and `OpeningsFlowModels.cs`; the maths is in the pure `Features/Analytics/Utilities/DemandRules` and `OpeningsFlowRules`.
- **Demand** counts open openings (`Job.IsOpen`, `Opening.OpenedAt` set, and `ClosedAt` null or earlier than `OpenedAt`, which is the reopened case) per job, then groups jobs by specialty and state. `groupBy` accepts only `specialty,state` (anything else is a 422). Specialties merge case-insensitively; a job with none lands in the catch-all row (`DemandRules.NoSpecialtyKey = "~none~"`, shown "No specialty"). A job whose location has no state lands in the `unknown` column ("Unknown state"). Rows and columns are ordered by count, catch-alls last. No small-N: these are counts of requisitions, not people.
- **State** comes from the new static `Features/Job/Utilities/JobLocationState.Parse(location)`: a trailing two-letter US state or DC ("City, ST", "City, ST 12345", "City ST" only when upper case). Never guessed from a city name. `Website/src/app/shared/utils/job-filter.ts` holds a hand-kept TS port; change both together (the specs mirror each other).
- **Openings flow** is weekly (Monday starts, `DateOnly`, last week `IsPartial` while it runs past now). Opened = `OpenedAt` in the week, filled = `ClosedAt` in the week with `FilledByTicketId`, closed-unfilled = `ClosedAt` without it. `OpenBacklog` is the count open at week end and, unlike Demand, does NOT require `Job.IsOpen` (a requisition that was open that week was backlog). A **reopened** opening (`ClosedAt < OpenedAt`) is counted as opened in its new week, not as closed, and `ReopenedCount` reports them. Range is at most 366 days, `from <= to`, else 422.
- **Visibility:** the confidential-job rule only (`VisibleOpenings()`, same as 55b/55c).
- **Tests:** `JobLocationStateTests`, `DemandRulesTests`, `OpeningsFlowRulesTests` (pure) and `DemandFlowTests` (DB). **Not run.**

## Chunk 53c: licence map and licence-state filter (built 2026-10-03, NOT compiled or run)

`Features/CandidateCredential/`: `LicenceStateService` (`ILicenceStateService`: `ForCandidates(ids)`, `ForCandidates(ids, today)` and `[QueryMethod] GetForCandidate(candidateId)` -> `GetForCandidateLicenceStateQuery`; 404 for an unknown candidate), `Utilities/LicenceStateRules` (pure), `Utilities/LicenceStateEngine` (static, takes the tenant context like `CredentialReadinessEngine`, so `AssignmentRedeploymentService` needed no constructor change), `Utilities/NursingLicensureCompact` and `Models/LicenceStateModels` (`LicenceKindConstants` Single/Compact, `LicenceStatusConstants` Valid/Expired, `LicenceStateModel`, `CandidateLicenceStatesModel`). No schema change, no AI, nothing demographic, no billing.

- **What counts.** Only `Verified` credentials of `Category.License`, owned by the party with the candidate's lower-cased e-mail (decision D4). Registrations named DEA / CDS / controlled substances are left out (they are prescribing registrations, not licences to practise; the plan said any licence-category type, this is a small deliberate narrowing). Single-state licences need a recognisable `IssuingState` (`USStates.Normalize`); one without is skipped, never guessed. A type whose name or issuing text matches `compact|NLC` (the seeded type is **"Compact (NLC) licence"**, not the plan's "Compact/NLC licence") expands to every NLC member state; if its home state (the issuing state) is a known non-member it covers that state only (kind Single).
- **One entry per state**, in code order. Valid beats expired, then Single beats Compact, then the later expiry. `ExpiresOn` is the latest expiry among the licences of the winning status (null if one never expires). Valid = no expiry date or expiry on or after today.
- **The NLC list is unverified.** `NursingLicensureCompact.Members` (38 states: AL AZ AR CO CT DE FL GA ID IN IA KS KY LA ME MD MS MO MT NE NH NJ NM NC ND OH OK PA SC SD TN TX UT VT VA WV WI WY) is the ONE place the list lives. It was written from knowledge on 2026-10-03 and could not be fetched in the build environment. `VerifiedAgainstSource` is `false` and the API sends it as `compactListVerified`, so the profile shows a note. **Someone must re-check it against the NCSBN site (`SourceUrl`) and then set `VerifiedAgainstSource = true` and update `WrittenOn`.** Massachusetts is listed in `EnactedNotImplemented` and not expanded; DC is not a member; Guam and the other territories are not US states here. `LicenceStateRulesTests` asserts the flag is `false` and the date, so flipping it forces whoever does it to update that test deliberately.
- **`licensedIn` filter.** `FilterFieldConstants.LicensedIn = 8`; `FilterNodeModel` accepts a 2-letter state code for it (Equals/NotEquals/In only). `TicketFilterEvaluator.BuildLicensedIn` resolves the candidate ids eagerly (`LicenceStateEngine.CandidateIdsLicensedIn`: valid states only, so an expired licence is excluded) and folds them in as `Contains` on `Ticket.CandidateId`; `NotEquals` negates. This is why it works in saved views (`SavedViewTicketFilter`) and board chips with no further code. One extra query per `LicensedIn` node.
- **Candidate list.** `CandidateListQueryModel.LicensedIn` (comma separated codes, validated against `JobLocationState.Codes`, an invalid code is a validation error, HTTP 400 like the other `IValidatableObject` query models); `CandidateService.List` applies it with `WhereIf`. A filter that matches nobody returns an empty page.
- **Job locations are not re-parsed here.** The job-to-state link reuses 55d's `JobLocationState.Parse`; a job without a parseable state gets no link (Website) and is never guessed.
- **54c.** `RedeploymentRules.LicenceStates(IEnumerable<LicenceStateModel>, endDate)` replaced the tuple version; `AssignmentRedeploymentService` calls `LicenceStateEngine.ForCandidates`. Behaviour change: unverified uploads no longer give the +20, compact licences do.
- **Tests:** `Features/CandidateCredential/LicenceStateRulesTests` (pure), `LicenceStateServiceTests`, `LicenceStateFilterTests` (evaluator, saved view, board chip, candidate list); the 54c tests were updated and two added. Not compiled or run.

## Chunk 57a: clients, facilities, contacts (2026-10-08)

- **`Features/Client`.** `IClientService` / `ClientService` (`[ScopedLifetime]`): `List` (paged by name, case-insensitive search, `IncludeInactive`), `Get`, `Create`, `Update`; `ListFacilities(clientId?, includeInactive)` (all clients when null, ordered by client then facility name), `CreateFacility`, `UpdateFacility`; `ListContacts` (primary first), `CreateContact`, `UpdateContact`. Queries are `[QueryMethod]`, writes `[CommandMethod]`, so the generator makes `ListClientQuery`, `GetClientQuery`, `ListFacilitiesClientQuery`, `ListContactsClientQuery` and `Create/UpdateClientCommand`, `Create/UpdateFacilityClientCommand`, `Create/UpdateContactClientCommand`. Reads need only a sign-in; writes are gated by `ManageClients` on the controller. Every change is audited (`Client`, `Facility`, `ClientContact` subject types).
- **Counts on `ClientModel`.** `FacilityCount` (active facilities), `OpenJobCount` (open jobs at the client's facilities, confidential jobs only when the caller has `ViewConfidentialJobs` or a grant) and `ActivePlacementCount` (assignments running today, not ended early or cancelled, on tickets `TicketVisibility` lets the caller see). A fixed number of queries however many clients.
- **Rules.** 409 `client_name_taken` / `facility_name_taken` (case-insensitive; the unique index is the backstop), 422 `facility_not_in_client` (a contact's facility must belong to the client), `facility_not_found` / `facility_inactive` from `FacilityLookup.RequireUsable` (a record may keep a facility that was retired after it was chosen). One primary contact per scope (the whole client, or one facility): saving a primary demotes the others in the same save. Retire by saving `IsActive` false; there is no delete.
- **`FacilityLookup` / `IFacilityResolver`.** Static helper over the tenant context (no constructor change for `JobService`, which tests and MockData build by hand). `ResolveOrCreate(context, name, externalId, clientHint)` resolves the external id first, then the name case-insensitively across the tenant (active before retired, oldest first), else creates a client (reusing one of the same name, kind Other) and a facility, checking the context's `Local` view first so one batch names a new facility once. It stages only: the caller's save persists it. `Find` is the read-only half; the integration push calls it before the company rules and `ResolveOrCreate` after, so a refused push stages nothing. `IFacilityResolver` is the injectable wrapper.
- **Jobs and assignments.** `JobModel` gains `FacilityId`, `ClientId`, `ClientName` (list and get include `ClientFacility.Client`); `CreateJobModel.FacilityId` wins over the text; `UpdateJobModel.FacilityId` (null leaves it) and `ClearFacility`. Integration push: `UpsertIntegrationJobModel.FacilityExternalId` (max 100) flows through `IntegrationJobPush.FacilityExternalId`; a push with neither field clears the facility. Assignments: `FacilityId` on create / update / suggestion / model plus `ClientId`, `ClientName`; create and update are a full replace of the details.
- **Seeded roles.** The Recruiter role (`TenantSeedDataService`) and the starter recruiting-lead role (`StarterCatalog`) hold `ManageClients`; Admin always does.
- **Not done:** mobile models keep only the `Facility` string; contacts have no retention rule; nothing but the Integration API calls the resolver (the CSV import in the plan does not exist).

## Chunk 58a: submittals and the Submitted-to-client stage (2026-10-08)

- **`Features/Submittal`.** `ISubmittalService` / `SubmittalService` (`[ScopedLifetime]`; ctor `(IServiceConfiguration, IJobAuthorizationService, IAuditService)`): `[QueryMethod] ListForTicket(ticketId)` -> `ListForTicketSubmittalQuery` (`TicketSubmittalsModel { TicketId, CanViewRates, FacilityId/Name, ClientId/Name, SuggestedContactId, Items }`, newest first; a ticket with none is a 200), `[CommandMethod] Create(ticketId, SubmittalDetailsModel)` -> `CreateSubmittalCommand`, `[CommandMethod] UpdateStatus(ticketId, submittalId, UpdateSubmittalStatusModel)` -> `UpdateStatusSubmittalCommand`, and the internal `CreateFromMove(ticketId, actorUserId, details?)` the effect calls (no command, no permission check: the move was already allowed). Create and UpdateStatus are audited (`AuditSubjectTypeConstants.Submittal`). Visibility is `TicketVisibility` (a confidential job or a job the caller has no access to is a 404 for all three). **Rates:** returned and accepted only with `ViewRates` tenant-wide (`jobAuthorizationService.HasTenantWidePermission`); Create refuses a rate without it (403 `view_rates_required`), `CreateFromMove` silently drops it (the move itself already refused it).
- **`SubmittalContacts`** (static, over the tenant context): `Suggest(facilityId)` = the facility's own primary active contact, else the client-wide primary active contact, else null; `Validate(facilityId, contactId)` = 422 `contact_not_found` / `contact_inactive` / `contact_not_at_client` (a job with no facility accepts any active contact). A missing contact on Create falls back to `Suggest`; an invalid one in `CreateFromMove` also falls back (logged), because the effect runs after the move has committed.
- **`SubmittalRules`** (`IsAwaitingClient` = Sent or ClientReviewing, used by 58b; `RespondedAtAfter`: Sent clears the response time, Withdrawn keeps it, every other status stamps now) and **`StageMilestoneOrder`** (`Of`, `AtOrAfter`, `Before`: `ClientSubmitted` is 45, between Assessment 40 and Interview 50; use it for every "at or after this milestone" question, never the enum integers).
- **The effect.** `EffectKindConstants.CreateSubmittal` (4) is a `TransitionEffect` on the default FORWARD transitions into an active stage whose milestone is `ClientSubmitted` (`PipelineTransitionDefaults`: `DefaultTransition.CreatesSubmittal`, the arrow is named "Submit to client" (`SubmitToClient`); a send-back, Resume or Reopen into it has no effect, so only moving forward writes a row; `PipelineTransitionMaintenance.ToEntity` carries it and `IsPlainDefault` accepts it so `Sync` keeps and drops it with the default row). A move that skips the stage writes no submittal because no transition into the stage is used. `TransitionEffectExecutionService.Execute(..., SubmittalDetailsModel? submittal = null)` now takes the details (ctor gained `ISubmittalService?` as the last parameter, with a 3-argument overload so existing `Activator` builds keep working). **Limit:** changing a stage's milestone to ClientSubmitted later does not add the effect to rows that already exist (`Sync` only adds default rows that are missing), and a move on a pair with no persisted row runs no effects; the drawer's "Record submittal" covers both.
- **Moves.** `MoveTicketStageModel.Submittal` (`SubmittalDetailsModel { ClientContactId?, Note?, BillRatePresented?, PayRatePresented? }`, ignored for any other target). `TicketService.MoveStage` validates it BEFORE moving (model validation, rates need ViewRates -> 403, `SubmittalContacts.Validate` -> 422) so a bad pick refuses the move instead of silently recording nothing. `TransitionRuleEvaluationService.EvaluateCompanyPolicies` (53a's credentials guard) now fires for `Offer` or `ClientSubmitted`.
- **Templates.** `PipelineTemplateCatalog.SubmittedToClient()` ("Submitted to client", `ClientSubmitted`, TargetDays 2, selection stage) sits before the interview-type stage in `healthcare` and in all six `medical-*` templates (the plan said "between Screen and Interview"; in the medical templates that means after the credential / licence check, which is where the client is sent the candidate). The `general`, `hourly` and `engineering` templates have none.
- **Desk and leaderboard.** `DeskRules.StepReached(transitions, stages, metric)` is the one query shape: Submittals counts the non-skipped transitions into a `ClientSubmitted` stage, or into an approximation milestone of a pipeline that has no such stage (`!stages.Any(...)`, translated to SQL); the other metrics are unchanged. `DeskService` and `AnalyticsService.GetRecruiterConversion` call it. `SourceYieldRules` maps `ClientSubmitted` to the Submitted step; `IntegrationStatusMapper` needs no change (an unlisted milestone reads as InReview).
- **Board signals.** `BoardCardSignalsModel.LatestSubmittal` (`BoardSubmittalSignalModel { SubmittedAt, ContactName, Status }`), loaded in `BoardSignalsService` with one more query (newest per ticket, contact names in the same query shape).
- **Purge.** `RetentionPurgeService` loads and removes a ticket's submittals before the ticket (FKs are Restrict).
- **Not done:** (58b built the list and the awaiting queue) duplicate and ownership protection is 58c below, no mobile model carries submittals, nothing reads `ClientRespondedAt` for a response-time metric yet.

## Chunk 57b: client and job Summary (2026-10-08)

- **`Features/Summary`.** `ISummaryService` / `SummaryService(IServiceConfiguration, IJobAuthorizationService)`: `GetClient(clientId)` and `GetJob(jobId)` call one private `Build(scope, ...)`; `Today()` and `NowUtc()` are virtual so tests fix the clock. Models in `Models/SummaryModels.cs` (`SummaryModel`, `SummaryScopeConstants`, `SummaryStageCountModel`, `SummaryJobModel`, `SummaryPlacementModel`); rules in `Utilities/SummaryRules.cs` (`EndingSoonDays = 28`, `MaxListRows = 50`, `OrderByFunnel`; the no-reply test moved to `SubmittalRules` in 58b).
- **Counting.** Tickets go through `TicketVisibility.Resolve(...).Apply(...)`; a confidential job the caller cannot see (`HasTenantWidePermission(ViewConfidentialJobs)` or `GetJobIdsWithActorGrant`) is left out, and `GetJob` for it is a 404. Live candidates = stage kind Active, grouped by milestone and ordered by `StageMilestoneOrder` (zeros dropped); a client counts only its open jobs. Openings = Approved, `ClosedAt == null`, `FilledByTicketId == null`. Placements = `Status == null && StartDate <= today && EndDate >= today` on visible tickets; a client's are matched by `Assignment.FacilityId` to `ClientFacility.ClientId`. Awaiting = latest submittal Sent or ClientReviewing; no reply = still waiting more than 48 hours after `SubmittedAt`.
- **Filter fields.** `FilterFieldConstants.ClientId = 9`, `FacilityId = 10` (also in `FilterNodeModel` `GuidFields` / `NullableFields`). `TicketFilterEvaluator.BuildCompare` picks the left expression with a switch (`t.Job.FacilityId`; `Convert(t.Job.ClientFacility.ClientId, Guid?)`). `SavedViewTicketFilter.ApplyScope(evaluator, context, tickets, clientId, facilityId)` builds an Equals or And node.
- **Scoped lists.** `TicketService.ListBoard(savedViewId, clientId, facilityId)` and both `BoardSignalsService.ListSignals` overloads AND the scope after the saved view; `AssignmentTimelineService.Get(..., clientId)` filters on `BarRow.ClientId`; `AssignmentRedeploymentService.ListEndingSoon(days, clientId)`.
- **Rule 11.** `FacilityId` / `ClientId` on `CandidateMobileApplicationModel`, `CandidateJobDetailsModel` (`CandidateApplicationService` now includes `ClientFacility`) and `RecruiterJobModel`. The `Facility` strings stay.
- **Tests.** `TestBase.SeedClientWithFacility(name, facilityName, params jobIds)` is shared (the private copy in `ClientServiceTests` is gone). Do not call `Fake.Of<T>` for models with `DateTime` fields (`SummaryModel`, `EndingSoonModel`, `AssignmentTimelineModel`): it throws "un-representable DateTime"; build them with `new`.
- **MockData.** `BoardStory` adds a tenant-shared board saved view "All of {client}" per profile client with a `ClientId` Equals filter.
- **Not done:** (58b made the no-reply threshold the company setting `SubmittalFeedbackHours`) no client credential requirements in the count (57c).

## Chunk 58b: submittals list (2026-10-09)

- **`Features/Submittal`.** `SubmittalService.List(SubmittalListQueryModel)` (`[QueryMethod]` -> `ListSubmittalQuery`; `NowUtc()` is protected virtual so tests fix the clock). Query model: `PagingCriteriaModel` plus `Mine`, `Awaiting` (every still-waiting submittal), `NoReply` (the overdue subset), `Status`, `ClientId`, `From` (inclusive), `To` (exclusive), `Search` (candidate, job, facility, client). Rows are `SubmittalListItemModel` (no rates, with `IsAwaiting`, `IsNoReply`, `DaysWaiting`, `ClientResponseNote`). Visibility is `TicketVisibility` (job-scoped ViewKanbanBoard plus the confidential-job rule). Oldest first when awaiting or noReply, else newest first; page size capped at 200.
- **One definition of "awaiting".** `SubmittalRules` (pure: `DefaultFeedbackHours = 48`, `IsAwaitingClient`, `IsNoReply(status, submittedAt, nowUtc, hours)` strictly greater than the window, `NoReplyCutoff`, `DaysWaiting` floor, never negative) and `SubmittalQueries` (`FeedbackHours(context)` reads `Company.SubmittalFeedbackHours`, `Awaiting(q)`, `NoReply(q, now, hours)`, `MyTickets(context, visibility, userId)` = assigned to me, or a job I run as recruiter or Recruiter / Coordinator job role). `SummaryService`, `DeskService` and the automation use these; do not write the status test or the cutoff inline again.
- **Company.** `CompanyModel` / `UpdateCompanyModel.SubmittalFeedbackHours` (`Min`/`MaxSubmittalFeedbackHours` 1 to 720); mapped in `CompanyService`, `Company/Utilities/Extensions.cs` and `StarterSetupService`.
- **Summary.** `SummaryRules.NoReplyAfterHours` and `IsNoReply` were removed; `SummaryModel.NoReplyAfterHours` carries the company value.
- **Desk.** `DeskTodoKindConstants.AwaitingClient = 4`; `BuildAwaitingClient` lists the caller's overdue submittals (oldest first, `ItemCap` rows, `Total` counted), inside the `canReadCandidates` block after Ending soon. `DeskTodoItemModel.ContactName` is new.
- **Automation.** `AutomationTriggerKindConstants.SubmittalAwaitingFeedback = 6`. `Automation/Utilities/SubmittalAwaitingTrigger` (`EligibleTicketIds(context, hours, jobId, now)`, `LatestWaitingSentAt`) is the one definition of "due"; `AutomationTriggerService` dedupes once per (rule, submittal) by comparing the last run with the newest waiting submittal's sent time and shares the batch cap; `TriggerDays` is ignored. `AutomationPollingBackgroundService` (RestApi) polls it with the company hours.
- **Tests.** `SubmittalListTests`, `SubmittalRulesTests`; changed: automation trigger and polling, company, desk, summary and summary-rules tests.
- **Not done:** no job filter on the list, no response-time metric, no Slack / Teams text for the new trigger.

## Chunk 57c: client credential requirements (2026-10-09)

- **Merge rule.** `CandidateCredential/Utilities/CredentialRequirementRules.Merge(IEnumerable<RequirementClaim>)`: per credential type the claim from Job beats Facility beats Client (`CredentialRequirementSourceConstants` Job 0, Client 1, Facility 2). It is the one definition used by `CredentialReadinessEngine` and `SummaryService.CountRequiredCredentials`. A job's optional row beats a required client row (that is how a job opts out).
- **Engine.** Only the requirement query in `CredentialReadinessEngine` changed: job rows (all, no IsRequired filter), then one join query for the client and facility rows of the jobs, then `Merge`, then optional rows are dropped when `includeOptional` is false. `EvaluatedRequirement.Source` and `CredentialReadinessItemModel.Source` carry the origin (default Job). Query count per call went from 1 to 3 (`BoardSignalsQueryCountTests` comment updated).
- **Service.** `ClientCredentialRequirementService` (`List(clientId)` returns client-wide rows then facility rows; `Replace(clientId, SetClientCredentialRequirementsModel{FacilityId?, Items})` replaces one scope, max 30). Coded 422s: `facility_not_in_client`, `too_many_requirements`, `duplicate_requirement`, `credential_type_invalid`, `credential_type_inactive`. Audited as Client Update. Mediator names `ListClientCredentialRequirementQuery`, `ReplaceClientCredentialRequirementCommand`.
- **Summary.** `JobFacts` gained `FacilityId` and `ClientId`; the credentials count is the union for a client and the merge for a job (0 when closed).
- **Tests.** `CredentialRequirementRulesTests`, `ClientCredentialRequirementServiceTests`, `BoardSignals/ClientCredentialReadinessTests`; `SummaryServiceTests` has four new tests and a `RequireFromClient` helper.

## Chunk 58c: duplicate and ownership protection (2026-10-09)

- **`Features/Submittal/Utilities/SubmittalDuplicates`** is the only query for "was this candidate already sent to this client": `Find(context, ticketId, nowUtc, ownershipDays, visibility?)` and `LoadSettings` (90 days, warn only when the tenant has no Company row). Match = same candidate record or same trimmed lower-cased email (blank never matches), same CLIENT (any facility), `SubmittedAt >= now - days`, not Withdrawn; newest first, at most `MaxMatches` (5). `SubmittalDuplicateRules` is the pure part (`Counts`, `Cutoff`, `NormalizeEmail`, `Message`). Do not write a second copy of this query.
- **`SubmittalService.CheckDuplicates(ticketId)`** (`[QueryMethod]`, mediator `CheckDuplicatesSubmittalQuery`): visibility via `LoadVisibleTicket` (404 otherwise), a confidential job's title left out for a caller who cannot see that ticket. `SubmittalService` now takes `ITransitionRuleEvaluationService`; `Create` calls `EvaluateDuplicateSubmittalPolicy` and throws `CodedUnprocessableException("transition_rule_failed", ...)` when `Company.BlockDuplicateSubmittals` is on and a duplicate exists. `CreateFromMove` does not re-check (the move's `EvaluateCompanyPolicies` already did).
- **`TransitionRuleEvaluationService.EvaluateCompanyPolicies`** reads the company's switches in one query and still returns at once for any milestone other than Offer or ClientSubmitted; for ClientSubmitted it adds the duplicate message when the switch is on. The message has no viewer, so it never names a confidential job.
- `Company.SubmittalOwnershipDays` / `BlockDuplicateSubmittals` are on `CompanyModel`, `UpdateCompanyModel` (range 1 to 365; an omitted value falls back to 90 / false), `CompanyService.Create` / `Update`, `Extensions.ToModel` and `StarterSetupService.ToUpdate`.
- **Tests.** `Features/Submittal/SubmittalDuplicateTests` (also holds `SubmittalDuplicateRulesTests`); `TestBase.GetSubmittalService()` now wires `GetEnforcingTransitionRuleEvaluationService()`. Real-clock note: `Create` and the engine use `DateTime.UtcNow`, so tests that go through them seed submittals relative to the real now; edge tests call `SubmittalDuplicates.Find` with a fixed `nowUtc`.

## Chunk 59a: pipeline grid (2026-10-09)

- **`Features/Ticket/Services/TicketGridService`** (`ITicketGridService.List`, `[QueryMethod]`, mediator `ListTicketGridQuery`): the board's tickets (`TicketVisibility`, `ApplyAutoHide`, `SavedViewTicketFilter.Apply` / `ApplyScope`) plus `ApplyFilters` (pipeline, assignees / unassigned, blocked, flagged, MyTickets, search), then, for a signal chip only, the signals of every remaining id (`TicketGridChipRules.Matches`, a copy of the Angular `matchesBuiltInChip`: change both), then count, order (`ApplyOrder`), page (default 25, cap 200). The page is projected to a private row class and enriched in a fixed number of queries: signals (`ListSignals(now, colorMode, savedViewId, clientId, facilityId, ids)`), assignee names, integration client names, confidential custom field stripping (needs ViewConfidentialFields), licence states (`LicenceStateEngine.ForCandidates`, valid only) and `AvailableFrom` (Party then CandidateAvailability); the last two only with tenant-wide ViewCandidates. `NowUtc()` is virtual so tests fix the clock.
- **`TicketGridColumns`** (Utilities) is the one column vocabulary: `BuiltIn`, `Default`, `Sortable`, `cf:<guid>` custom fields, `ParseOrder`, `NormalizeColumns` (candidate first, deduped, null when empty, at most 40, 422 `grid_columns_invalid`) and `NormalizeOrder` (422 `grid_sort_invalid`). The Angular `grid-columns.ts` repeats the built-in keys: change both.
- **`BoardSignalsService.ListSignals(nowUtc, ..., onlyTicketIds)`** takes an optional id list that narrows the visible tickets right after the scope filter. The number of queries does not change.
- **`TicketService.PatchFields`** (`[CommandMethod]`, `PatchFieldsTicketCommand`): `LoadVisibleForBlocking` (an invisible ticket is NotFound), assignee must be an active `UserAccount` (422 `assignee_not_found`), BlockedReason trimmed and 3 to 280 characters (blank clears, sets BlockedAt / By), custom fields must exist (422 `custom_field_not_found`) and go through `WithoutUnviewableConfidentialValues` and `ApplyCustomFieldValues`; audit entry (Ticket, Update); returns `Get(id)`. `PatchTicketFieldsModel` is the allow-list; a reflection test fails if a property is added.
- **`SavedViewService.SaveGridState`** (`SaveGridStateSavedViewCommand`): owner only (`GetOwned`), values normalised by `TicketGridColumns`; `SavedViewModel` gained `GridColumns` and `GridSort`.
- `CodedUnprocessableException` lives in `Nullref.HireHub.Services.Models` (a global using here; a test project needs an explicit using).

## Chunk 59c: CSV export (2026-10-09)

- `Features/Export`: `Utilities/CsvExportWriter` (the one writer: BOM, CRLF, `Sanitize` / `Unsanitize`, `MaxRows` 50,000, `FileName`, `EnumLabel`, `Percent`), `Utilities/TicketGridCsv`, `ListCsv` (candidates, submittals; rate columns only when `rates` is passed), `AnalyticsReportTables` (`Keys` is append-only: the position makes the audit id; `ForXxx` maps a report model to a `CsvTable`), `Models/ExportModels` (`CsvFileModel`, `TicketGridExportQueryModel`, `AnalyticsExportQueryModel` with a key and JobId / StageId check), `Services/ExportService` (`IExportService`).
- `ExportService` pages through the screen services (200 a page, `ReadPages<T>`), so the screens' visibility and withholding apply; more than 50,000 rows is `CodedUnprocessableException("export_too_large")`. `Finish` writes the file first and the audit entry (`AuditSubjectTypeConstants.Report`, `AuditActionConstants.Export`, a data classification per export, purpose `RoutineRecruiting`) second. The submittals export reads rates only when `HasTenantWidePermission(ViewRates)`. `NowUtc()` is virtual so tests fix the clock.
- `Features/Analytics/Utilities/AnalyticsRanges` (`Days`, `Weeks`) holds the range rules the controller and the export share.
- `CandidateService.ImportCsv` calls `CsvExportWriter.Unsanitize` on the five imported fields so an exported file can be imported again.

## Chunk 59b: hotlists (2026-10-09)

- `Features/Hotlist`: `Services/HotlistService` (`IHotlistService`: List, Get, ListItems, Create, Update, Delete, AddItems, RemoveItems, MoveItems, EmailItems, plus the internal `ReadForExport`), `Models/HotlistModels`, `Utilities/HotlistRules` (`MaxBatch` 200, `HasExactlyOneTarget`, `KindOf`, `Clean`, `Move`).
- Ownership follows `SavedViewService`: the controller uses `HasPermissionSkipValidate` and the service decides. Another user's private list is a `KeyNotFoundException` (404), never a 403; a company-shared list is readable by everyone and changed only by its owner. A name is unique per owner, compared case-insensitively (409 `hotlist_name_taken`); a list holds at most 2,000 entries (422 `hotlist_full`).
- Visibility is applied when a list is read, not when it is written: candidates need tenant-wide ViewCandidates, jobs go through the new `TicketVisibility.ApplyToJobs` (job-scoped grants and confidential jobs, the same rules as the board), contacts are open to any signed-in staff as clients are. Counts, pages, the CSV export and the email all use the same filter, so a confidential job is never counted or leaked by name.
- Bulk calls answer per entry (`HotlistBulkResultModel`). Adding an entry already on the list counts as success ("Already on the list."). `AddItems` also takes `TicketIds` (the board grid's selection) and adds each ticket's candidate once. `MoveItems` (Top, Up, Down, Bottom) moves relative to the entries the caller can see: Up and Down jump the nearest visible neighbour that is not selected.
- `EmailItems` sends an existing template through `ITicketEmailService` to each candidate's newest visible ticket; a candidate with no address, no visible ticket or no right to it gets a per-entry failure and the others go out. Needs EditCandidates (checked in the controller).
- Export: `IExportService.GetHotlist(id)` builds the file with `ListCsv.ForHotlist`; audit subject `Hotlist`, action `Export`, the hotlist id as subject id.
- Purge: no code was added to `RetentionPurgeService`. Nothing physically deletes a candidate, job or client contact (ticket purge anonymises and leaves candidates), and the items hold only ids, so nothing dangles; deleting a list removes its items first (the FKs are Restrict).
- Postgres: the tenant text columns use the non-deterministic `hirehub_ci` collation, which cannot be used with `LIKE`/`strpos`. `ListItems` therefore loads the visible (id, name) pairs and matches the search text in memory; do the same for any new text search over those columns.

## Chunk 60a: SLA clock (2026-10-09)

- `Features/BoardSignals/Utilities/SlaClock` (pure and static, the clock a parameter): `StageDueAt(kind, targetDays, enteredAtUtc)` (Active kind and a target above zero only; capped at `MaxTargetDays` 36,500), `SubmittalDueAt(status, submittedAtUtc, feedbackHours)` (Sent or Client reviewing only; a window of zero or less means `SubmittalRules.DefaultFeedbackHours`), `State(dueAt, now)` (Late when now is after the due moment, DueSoon when less than `DueSoonWindow` (24 hours) remains, else OnTrack) and `StateOrNull`. Use it for any new place that needs "when is this due"; do not redo the arithmetic.
- `BoardDueStateConstants` (Domain.Types, OnTrack 0 / DueSoon 1 / Late 2). `BoardCardSignalsModel.DueAt` / `DueState` and `BoardSubmittalSignalModel.DueAt` / `DueState` are null together when there is no clock. `BoardSignalsService` fills them from the ticket row it already loads (stage kind and `TargetDays`) and from the newest submittal; its company query now also selects `SubmittalFeedbackHours`, so the query-count pin is unchanged.
- `BoardCardPillConstants.Due = 15` (a company layout may pick it). Anything that lists the pills must be updated with it (the Angular `PILL_ID_BY_CONSTANT` and `PILL_LABELS` are exhaustive records, so the compiler tells you).
- Grid: `TicketGridColumns.Due` (`"due"`, sortable, built in, not in the default set; `DueFirstOrder` is `"due"`). `TicketGridService.PageByDue` sorts in memory (Npgsql has no cheap `date + n days` per row) over Id, entry time, stage kind and target of the filtered tickets, then the page's ids are read in full and put back in that order; no clock is last in both directions, ties end on the id. The CSV export has the column "Due (UTC)" (`TicketGridCsv`).

## Chunk 60b: Queues (2026-10-09)

- `Features/Queue`: `QueueRules` (pure: the cutoffs, `Sort`, `OnePerTicket`, `Span`, the detail sentences, `FeedbackHours`, `MaxEntries` 5000, `MaxPageSize` 200), `QueueService` (`IQueueService.GetCounts` / `List` / `ListSavedView`; mediator names `GetCountsQueueQuery`, `ListQueueQuery`, `ListSavedViewQueueQuery`), `QueueModels`. `QueueService.Order` is the display order of the fixed queues; `NowUtc()` is virtual so tests fix the clock.
- Every queue resolves to an ordered `List<QueueEntry>`; counts are its length and a page is a slice, so counts equal list lengths by construction. Add a queue by adding a resolver, an `Order` entry and a `QueueKindConstants` value (append only; the Angular `QUEUE_ORDER` and `queueMeta` are exhaustive).
- Visibility: `TicketVisibility.Apply` (the board's, no auto-hide), gate `HasJobListPermission(ViewKanbanBoard)`, "mine" is `SubmittalQueries.MyTickets`. Credentials expiring and Ending soon need ViewCandidates tenant-wide: omitted from the counts, the list is `KeyNotFoundException` (404).
- Interpretations the data forced (also in the plan): Not contacted = no `TicketEmail`, no staff `Message` (sender party has `StaffUserId`), no person-made stage move (`FromStageId != null && ActorUserId != null && !IsAutomated`); Interviews not scheduled = Interview/Onsite milestone with no future Scheduled panel and no open unexpired slot offer; Feedback owed = the `FeedbackReminderRules` rule (there is no FeedbackReminder table); Credentials = radar items on `ActiveTicketId`, one row per ticket.
- `ITicketGridService.RowsForTickets(ids, nowUtc)` builds grid rows for known tickets (visibility applied, `BoardCardColorModeConstants.StageTime` so no colour-rule saved view is evaluated). `List` now goes through `ProjectRows` and `BuildItems`.
- `SavedViewService.SaveQueuePin` is owner-only (`GetOwned`), limit `MaxPinnedQueues` 10 (422 `queue_pin_limit`). `TicketFilterEvaluator.ParseSingle` parses date tokens as UTC (an Unspecified `DateTime` literal crashes Npgsql).

## Chunk 62a: Spread (gross profit) (2026-10-09)

- `Features/Analytics/Utilities/SpreadRules.cs` is pure: `RateOn(assignment, day)` (the first extension rate change after the day supplies its Previous rates, else the assignment's own), `SpreadIn`, `MarginShare`, `BandOf`/`BandAround`, `Build(assignments, from, to, groupBy, groupOf)`. Bands: Thin under 15% of the bill, Strong from 25% (`ThinBelow`, `StrongFrom`). `MaxRangeDays` is 366.
- `SpreadQueries.Load` fetches the assignments overlapping the range (not Cancelled, joined to the visible tickets, chunked by 1000) with facility, client, job recruiter and extension rate changes; `ClientGroup`/`FacilityGroup` group them (free-text facilities by text, case-insensitively). Both are static so no service constructor changed.
- `AnalyticsService.GetSpread` validates (unknown groupBy, from after to, range over 366 days are `RequestValidationException`), refuses a caller without ViewRates (`CodedForbiddenException("view_rates_required")`), applies the recruiter-conversion confidential-job visibility, and credits a recruiter per day through `RecruiterConversionRules.Attribute`. Groups under `AnalyticsSuppressionHelper.MinimumSampleSize` keep only their count.
- `AssignmentService.Extend` stores Previous/New rates on the extension (ViewRates required, rate period required, equal rates record nothing); `ToModels` nulls them without ViewRates. `AssignmentTimelineService.LoadMarginBands` fills `MarginBand` (ViewRates only). `DeskService.BuildSpread` fills `DeskModel.Spread` (ViewRates only; team figure needs ViewAnalytics and 5 assignments).
- `AnalyticsReportTables.Spread` / `ForSpread` and `ExportService` case `spread` serve the CSV.

## Chunk 62b: Recruiter targets (2026-10-09)

- `Features/RecruiterTarget/Utilities/RecruiterTargetRules.cs` is pure: `TargetBook` (rows grouped by person and metric, newest first) with `Resolve(userId, metric, day)` (own latest row on or before the day, else the team default's; 0 = none) and `ForRange(userId, metric, from, to)` (sum over each day of target / 7, two decimals, `RangeTarget`), `PercentOfTarget`, `Statuses`, `FromDeskMetric` / `AsDeskMetric` (the first four values equal `DeskMetricConstants`). `RecruiterTargetQueries.Load(context, upTo, includeSpread, users)` is the one read; it leaves Spread rows out unless `includeSpread`, so only a ViewRates caller's pages can carry a spread target. Static, so no service constructor changed.
- `RecruiterTargetService` (list / create / update / delete, ViewRates guard for Spread rows, 409 `target_exists`, 422 `user_not_found`, audited as `RecruiterTarget`). `DeskService` fills `Target` / `TargetIsPersonal` on the four metrics (target in force on the caller's local today) and on the spread tile. `AnalyticsService.GetRecruiterConversion` loads the book for the listed recruiters (counted steps only) and `RecruiterConversionRules.AttachTargets` fills each row's `Targets` and the report's `HasTargets`; a suppressed row keeps the target and gets no `Actual` or percent.

## Chunk 61: Calendar (2026-10-09)

- `Features/Calendar`: `CalendarService` (`[ScopedLifetime]`, ctor `IServiceConfiguration, IJobAuthorizationService, ICredentialExpiryRadarService`, virtual `NowUtc()` for tests) with `GetEvents(from, to, types, mine, timeZone)` and `GetUnscheduled(timeZone)`; `CalendarRules` (pure: `ResolveWindow` 422 `invalid_range` / `range_too_large` at 62 days, `ParseTypes` 422 `invalid_types`, titles, sort, `DayStartUtc` through `DeskRules.ResolveZone`); `CalendarEventKindConstants` in `Constants.cs`.
- Sources: `InterviewPanel` and open `InterviewSlotOffer` options and `Submittal` are timed; `Assignment` start/end and credential `ExpiresOn` (53b radar, 90 days back to 26 weeks ahead) are all-day, the date at 00:00 UTC. Every source goes through `TicketVisibility`; assignment and credential kinds need ViewCandidates tenant-wide and are dropped from `CalendarModel.Kinds` without it. Each source is capped at 2000 rows.
- `mine`: panels I sit on, offers I created, submittals I sent, and the `SubmittalQueries.MyTickets` rule for assignments and credentials.
- `QueueQueries.InterviewsNotScheduled(context, tickets, now)` is the single "interview stage with nothing booked" rule, used by `QueueService` and `CalendarService.GetUnscheduled` (200 rows plus a total).

## Chunk 63a: Cross-tab (2026-10-09)

- `AnalyticsService.GetCrossTab(from, to, groupBy)` (generated `GetCrossTabAnalyticsQuery`) and the pure `CrossTabRules` (`Features/Analytics/Utilities`): seven dimensions (specialty, state, facility, client, recruiter, stage, source), `TryParseGroupBy` ("rows,columns", default `specialty,state`, two different known keys or a 422), value helpers returning `CrossTabValue(Key, Name, IsCatchAll)` (`~none~` and `~other~` keys), `Build` (one spelling per case-insensitive key, biggest first, catch-alls last, more than `MaxHeaders` = 25 named values per side fold into "Other (n more)", cells under the minimum are `IsSuppressed` with a null `Count`, totals under it are withheld, a report under it is reduced to `TicketCount`). Models in `Analytics/Models/CrossTabModels.cs`.
- Cohort: tickets whose initial transition (else `CreatedTimestamp`) is in the range, visibility as `GetSourceYield`. Recruiter = `AssignedToUserId ?? Job.RecruiterUserId` (as they are now, no `JobRecruiterHistory`). Client = `Job.ClientFacility.Client`.
- `AnalyticsReportTables.CrossTab = "cross-tab"` is appended to `Keys` (audit id ...0011); `ForCrossTab` writes the grid as shown (withheld cells empty, a note column, an "All" row); `ExportService` reads the pair from the existing `GroupBy` parameter.

## Chunk 63b: mean age of open openings (2026-10-09)

- `OpeningsFlowWeekModel.MeanOpenAgeDays` is filled by `OpeningsFlowRules` in the same pass as the backlog: each opening adds (weekEnd or now, whichever is earlier) minus its opened date for every week it was still open at the end of; weeks before it opened are skipped and the loop stops once it closed. Null when no opening was open that week. `ForOpeningsFlow` appends "Gap" and "Mean age" columns (same `openings-flow` key).

## Chunk 63c: time-to-fill control chart (2026-10-09)

- `AnalyticsService.GetTimeToFillChart(from, to)` (generated `GetTimeToFillChartAnalyticsQuery`) and the pure `TimeToFillChartRules` (`Features/Analytics/Utilities`): `Build(hires, from, to, minimum)` takes `TimeToFillHire(TicketId, AppliedAt, SubmittedAt?, HiredAt)`, returns the points in hire order (days rounded to 2 decimals, never negative; `Basis` Submitted only when `SubmittedAt <= HiredAt`), `RollingAverage` (shared with the time-in-stage chart) and `RollingStdDev` (sample sd, null before the 10th), the Tukey outlier flag (`Fences`, `Quantile` interpolating) and the report totals; under the minimum it returns the N only. Models in `Analytics/Models/TimeToFillChartModels.cs`.
- The service finds tickets with a non-skipped Hired-kind move in the range, reads their whole history, takes the FIRST hire (a later re-hire does not count again and an earlier one drops the ticket out of the range) and the first ClientSubmitted-milestone move before it when the ticket's pipeline has such a stage. Visibility as `GetSourceYield`. `AnalyticsReportTables.TimeToFillChart = "time-to-fill-chart"` is appended to `Keys` (audit id ...0012); `ForTimeToFillChart` writes the points; `ExportService` has a case (ordinary day range, no job or stage).

## Chunk 63d: scheduled weekly digest (2026-10-09)

- `Features/ScheduledDigest/`: `ScheduledDigestRules` (pure: `CheckSchedule`, `CurrentSlotStartUtc`, `NextSlotStartUtc`, `DueSlot` with the 12-hour `CatchUpWindow`, and the e-mail/chat wording; spread never reaches `ChatMessageFor`), `ScheduledDigestModels` (day of week is 0 = Sunday), `ScheduledDigestService` (`ListMine`, `GetOptions`, `Create`, `Update`, `Delete`, `SendNow`, `SendDue()` / `SendDue(DateTime)`; `NowUtc()` is virtual for tests).
- `SendDue` claims the week slot (saves `LastSlotStartUtc`) BEFORE building and sending, runs as the digest's owner (it sets the scoped `UserContextService.UserId` and restores it in a `finally`), builds the content from `IDeskService.GetMineAt` and `IQueueService.GetCounts(mine: true)`, and releases the slot again only for a transient e-mail failure. `Apply` (save) marks the current slot as passed so a new digest does not fire for a slot that is already over.
- `IChatNotifier.PostMessage(Guid channelId, ChatMessage message)` returns null on success or a reason string (channel missing/inactive, queue refused); tests use `RecordingChatNotifier.Messages`.

## Chunk 63e: wallboard (2026-10-09)

- `Features/Wallboard/`: `WallboardService.GetAt(nowUtc, timeZone)` (generated `GetWallboardQuery`; the `Get` overload with the default zone is the `[QueryMethod]`). One grouped query per desk number (`DeskRules.StepReached` over tickets inside `TicketVisibility`, first entry per ticket, kept when inside the current local week), one for the tickets' details, one for the credited staff names, plus `IQueueService.GetCounts(mine: false)`. `WallboardRules` is pure (`CreditedTo`, `Rank`, `ShortName`). `ShowsNames` = `Company.WallboardShowsNames` AND the caller holds ViewCandidates; otherwise `CandidateName` is null on every event. No money, rate or demographic field exists on the model.
- `Company.WallboardShowsNames` (default false) is carried by `CompanyModel`, `UpdateCompanyModel` and `CompanyService` Create/Update.

## Chunk 63f: compare candidates (2026-10-09)

- **Four candidates (2026-10-11):** `TicketCompareRules.MaxTickets` is 4 (`MinTickets` 2); the query's message reads "Pick 2 to 4 different tickets to compare." The service does a fixed number of queries whatever the count. Nothing else in the service depends on the limit.
- `Features/TicketCompare/`: `TicketCompareService.GetAt(query, nowUtc)` (generated `GetTicketCompareQuery`) calls `ITicketGridService.RowsForTickets` for the board rows (count mismatch is a 404, more than one job is `compare_different_jobs`), `ISubmittalService.ListForTicket` per ticket, and reads the scorecards itself: the job's `ScorecardAttribute` rows, the tickets' `InterviewPanel` / `InterviewKit` / `InterviewPanelParticipant` and SUBMITTED `ScorecardSubmission` + `ScorecardSubmissionRating` rows (five small queries). `TicketCompareRules` is pure (`Score` = rating + 1, `Average`, `AverageText`). The scorecard gate is ViewScorecards tenant-wide plus the board tally's rule (a participant who has not submitted their own sees `HandInYoursFirstReason`). The rate presented is nulled unless every `ListForTicket` said `CanViewRates`.

## Retention, locks and kiosk (2026-10-11)

- **Client contact retention:** `RetentionPurgeService.PurgeRetiredClientContacts()` runs after `PurgeEligibleTickets()` in the same poll. Same gates and period as the ticket sweep (RetentionPurgeEnabled, current TicketApplicationRecord policy); no new RecordClass. Eligible = `!IsActive && (RetiredAt ?? ModifiedTimestamp) <= cutoff`; active contacts are never purged. `ClientService` stamps `RetiredAt` on retire and clears it on reactivation. Order per contact: `LegalHoldChecks.IsClientContactHeld` (Denied audit, skip), then in one transaction null `Submittal.ClientContactId`, remove the contact's `HotlistItem`s (the num_nonnulls check forbids nulling), remove the contact, save, renumber affected hotlists, commit, then the Success audit. All FKs are Restrict, so clear every pointer first.
- **Locks:** `IDistributedLockService.TryAcquire(name, ct)` returns a lease (`IAsyncDisposable`) or null. It is a singleton registered by hand (Hosting), never by `[ScopedLifetime]`. `InMemoryDistributedLockService` is a real in-process lock for tests.
- **Wallboard kiosk:** `WallboardKioskService` (GetStatus, Create, Delete, GetPublic). Only `WallboardKioskTokenHasher.Hash` (SHA-256 hex) is stored; compare with `Matches` (fixed time). The plaintext is returned once. A bad, empty or revoked token throws `EntityNotFoundException` (404). Create/rotate/revoke are audited (`WallboardKioskToken`, SubjectId = company id); reads are not. The kiosk board uses `WallboardService.GetForKioskAt`: no confidential jobs, names only by the company switch, `QueueService.GetKioskCounts()` (five non-clinician queues). Never add the hash to `CompanyModel`.

## Chunk 64a (2026-10-29): revenue on the books and heads on billing

- `Features/Analytics/Models/OwnerModels.cs` (`BookedGpReportModel`, `BookedGpWeekModel`, `HeadsOnBillingReportModel`, `HeadsOnBillingWeekModel`); `Utilities/BookedGpRules.cs` (horizon from the Monday of today, `InUpsideBand`, `UpsideOf`, `ExtensionRate`, `Build(..., applySmallN = true)`), `BookedGpQueries.cs` (`Load(context, tickets, today, horizonEnd)` returns `BookedGpData(Sources, Ended, Extended)`), `HeadsOnBillingRules.cs` (`Resolve` widens to Monday/Sunday; 422 for `from > to` and for more than 371 days). `SpreadSource` gained `AssignmentStatusConstants? Status` as its last member.
- `AnalyticsService.GetBookedGp(weeks)` / `GetHeadsOnBilling(from, to)` use the private `VisibleTicketsForAnalytics` helper (the older methods keep their own copy of the rule). Booked GP without ViewRates is a 200 with null money and `RatesHidden`; it is not a 403 like `GetSpread`. The service needs real dates for heads on billing; only the controller resolves the defaults.
- The upside band is `Status == null && EndDate in [today, horizonEnd]` and the newest `AssignmentRedeployOutcome` (by `CreatedTimestamp`, then `Id`) is not NotInterested / PlacedElsewhere. `Assignment` has no extension navigation: count extended assignments with an `AssignmentExtension.Where(e => endedIds.Contains(e.AssignmentId))` subquery. A live extended assignment does not count toward the extension rate.
- Suppression: booked GP under 5 rated assignments nulls money and keeps counts; heads under 5 distinct clinicians nulls the weekly `Heads` and keeps `CandidateCount`. The desk's "mine" figures use `applySmallN: false`; the team figures need ViewAnalytics and at least 5 assignments.
- CSV keys `booked-gp` (position 19, audit id `...13`) and `heads-on-billing` (20, `...14`); `ExportService.GetReport` falls through to `default` for unknown keys, so a new key needs its own `case` before `default`. `AnalyticsExportQueryModel.Weeks` (1 to 26) is for booked GP only.
- Digest: `DigestSectionConstants.BookedGp = 3`, built from `desk.BookedGp`, e-mail only, same gate as Spread (`Access.CanSpread`); the chat rule message covers both.
- Known gaps: booked GP is an estimate from guaranteed hours and the rates on record; the upside assumes a 4-week extension at the rates of the last day; one person with two candidate rows can count twice in heads on billing.
- Tests: a "newest by `CreatedTimestamp`" test needs a short delay between two saves (ties fall back to a random Guid).


## Chunk 65a (2026-10-29): client scorecards and speed to submit

- `Features/Analytics/`: `Models/ClientScorecardModels.cs`; `Utilities/ExtensionRateQueries.cs` (the 64a 12-month ended/extended count, per assignment with `ClientId`; `BookedGpQueries.Load` now calls it, one definition of the rate), `SpeedToSubmitRules/Queries.cs`, `ClientScorecardRules/Queries.cs`. `SpreadRules.TotalsIn` returns a `DayTotals` record with the unrounded spread (TotalGp equals the spread report's client row); `HoursIn` wraps it. `AnalyticsService.GetClientScorecard(clientId, from, to)` / `GetClientScorecards(from, to)` use `VisibleTicketsForAnalytics` and a new `VisibleJobsForAnalytics`.
- Ten figures (`ClientScorecardFigureConstants`, always 10 in enum order). Client of a record: Job -> Facility -> Client; Assignment -> its own `FacilityId` (a test assignment must set `FacilityId`); no facility = the "No client" row, `ClientId` null, last. `ScorecardFacts.ActiveHeads` is keyed by `Guid.Empty` for no client (a positional record cannot hold a null key). Agency values are pooled over all records including the client. Money figures without ViewRates: value null, sample size 0, not suppressed, `canViewRates` false (200, not 403). Trends only on the single-client endpoint: 13 weekly points over 28 days, null where N < 5.
- Speed to submit anchors: approved openings with `OpenedAt` in range, plus one sample per job with no opened opening (from its Created `JobEvent`, else `CreatedTimestamp`); anchors with no submittal yet count as `AwaitingFirstSubmittalCount`. Team tab attribution uses `RecruiterConversionRules.Attribute` at the first submittal; `RecruiterConversionRules.AttachSpeed` adds it to the rows and the team total.
- `SubmittalRules.RespondedAtAfter` keeps the FIRST client answer (`Sent => null, Withdrawn => current, _ => current ?? nowUtc`). No backfill, so older real data still shows "latest answer".
- Export: new keys need an explicit `case` before `default` (default is OpeningsFlow); `AnalyticsExportQueryModel.ClientId` and `NeedsClient`.
- Tests: loader tests need the stage `Milestone` set (ClientSubmitted, Interview, Hired) for `DeskRules.StepReached`. A hand-run Npgsql probe of new loaders (set `Search Path` to `t_<guid>`) catches translation problems the in-memory provider hides.
- Known gaps: submittal to start is a cohort figure (recent weeks look worse until they mature); GP is an estimate from guaranteed hours and rates on record; draft jobs show as awaiting first submittal.


## Chunk 65b (2026-10-29): GP concentration

- `Features/Analytics/Models/GpConcentrationModels.cs`, `Utilities/GpConcentrationRules.cs` (pure). `AnalyticsService.GetGpConcentration(from, to)`: money-only like `GetSpread` (stacked ViewAnalytics + ViewRates, service re-check throws `CodedForbiddenException("view_rates_required")`). GP per assignment is the unrounded `SpreadRules.TotalsIn(...).Spread`, so `TotalGp` equals `GetSpread`'s `TotalSpread` (asserted in `GpConcentrationReportTests`). Clients group by `SpreadQueries.ClientGroup`; a facility cell is named by the facility alone (no "(Client)" suffix); free-text facilities group by lower-cased text, key `text:...`.
- Folding: a client with fewer than 5 assignments (and the No-client block) becomes "Other clients" (key `other-clients`, no facilities); inside a client, facilities with fewer than 5 become "Other facilities" (key `other-facilities`); under 5 assignments in all, suppressed (counts only). Order: GP descending, Other clients next, No client last. `TopClientName/Share` and `TopThreeShare` use named clients only (shares rounded to 3 decimals).
- `SpreadModels.cs` is LF while the other Analytics files are CRLF: check each file's EOL before editing. Enums in a read-back JSON are numeric.


## Chunk 66a (2026-10-29): supply vs demand

- `Features/CandidateAvailability/Utilities/BenchRules.cs` (pure: busy spans, first free day, stale test via `AvailabilityRules.IsStale`) and `BenchEngine.cs` (5 queries: availability, candidates, assignments, licence map x2; pinned by `SupplyDemandQueryCountTests`); `Features/Analytics/Models/SupplyDemandModels.cs`, `Utilities/SupplyDemandRules.cs`; `SupplyDemandBandConstants` in `Constants.cs` (LF file). `AnalyticsService.GetSupplyDemand(horizonDays)` plus a `protected virtual DateTime NowUtc()` that tests subclass (`SupplyDemandTestBase.ClockedAnalyticsService`).
- Person = wallet owner (normalised email); the per-person candidate id is the first record by LastName, FirstName, Id; people with an availability row but no candidate record are skipped. Bench states = valid licence states (NLC expanded) intersected with `PreferredStates` entries that normalise to a state (an empty result of that filter = no restriction); no valid state = "Unknown state"; valid states with none preferred = `OutsidePreferenceCount`. A person counts once per cell and once per row/column/total. Specialty rows are 55d's demand rows plus supply-only rows; matching uses `JobMatchRules.SpecialtyMatches`; "No specialty" key `~none~`.
- Small-N: supply 1-4 withheld (`null` + `...Withheld`), zero shown, bench under 5 suppresses all supply (zeros too, no supply-only rows added, `BenchCount` null); demand never withheld. Band ratio cut at 0.5 inclusive; `GapRatio` 3 decimals. `Columns` also carries licence-only columns (supply 0, demand 0) for `LicensedSupply`.
- A nullable enum compared as `x.Status != Cancelled` drops NULL rows in SQL: write `x.Status == null || x.Status != Cancelled`. Candidate list: `CandidateListQueryModel` gained `AvailableWithinDays`, `Specialty`, `BenchState` (benchState only with availableWithinDays; `specialty` alone requires an availability row; `~none~` = a row with no specialties); `ExportService.GetCandidates` forwards them. The candidate list client is hand-written in the Website, so these never appear in generated code.
- A staff-created talent-pool candidate can own a wallet and an availability row via `AsCandidate(email)`; `Staff.Verify(candidateId, id)` works; the Party is created on demand by email.


## Chunk 66b (2026-10-29): compacts beyond the NLC, licence reach

- `Features/CandidateCredential/Utilities/`: `LicensureCompactInfo`, `LicensureCompactCatalog` (the 5 compacts, always in the order NLC, PT, OT, ASLP, COUNSELING), `NursingLicensureCompact` (40 members from 2026-10-29, MA enacted-not-implemented, `VerifiedAgainstSource = true`), `PhysicalTherapyCompact`, `OccupationalTherapyCompact`, `AudiologySpeechLanguageCompact`, `CounselingCompact`, `LicenceReachRules`; `Models/LicenceReachModels.cs`; `Services/LicenceReachService.cs`. Each compact class carries `Members` (states the site lists as enacted/member), `PrivilegeStates` (where a privilege can be held today), `EnactedNotImplemented`, `WrittenOn`, `VerifiedOn`, `SourceUrl`, and says in its comment where its list is less firm (OT: Missouri differs between the map and the newer before-you-apply page; Counseling: the home page counts one more state than the map list). Re-read the sources before changing any list; never copy a list from a spec.
- `LicenceStateRules.Resolve` calls `RecognisePrivilege` first (exact seeded type name, then each privilege compact's pattern on type name, then issuing text), then the unchanged NLC text branch. A privilege counts for its own `USStates.Normalize(IssuingState)` only, is never expanded, gives no entry (and never falls through to the NLC) when no state is recognisable, and carries `Warning` ("{ST} is not on the {Name} list written {yyyy-MM-dd}; check the privilege") when the state is not in `PrivilegeStates`. Kind order Single < Compact < CompactPrivilege. A bare "PT"/"OT"/"SLP" never matches; the generic "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)" stays Single. Regression tests in `LicenceStateFilterTests`, `AssignmentRedeploymentServiceTests`, `TicketGridServiceTests` guard the five readers.
- Licence reach buckets (`LicenceReachRules`): LicensedNow (Valid, Single), CompactPrivilege (Valid, Compact or CompactPrivilege), ExpiredRenewable (Expired, any kind), NeedsNewLicence (no entry); job state from `JobLocationState.Parse(Job.Location)` (none = message and no buckets); pool = candidates with an email whose specialty matches via availability specialties or a visible ticket's job specialty, each person once; 100 per bucket with `Truncated`; an unknown job is `EntityNotFoundException`. `USStates.NameOf` was added in `JobMatchRules.cs`.
- Four new defaults in `CredentialTypeCatalog.Defaults` change `StarterSetupServiceTests`' hard-coded type count (now 24). Any NLC member-list change flips tests that use WA or RI as "not a member": use CA, NY or OR. Reuse `SupplyDemandTestBase` for people-and-licence service tests.
- To read compact sites: curl through the agent proxy returns the raw pages where WebFetch gives thin summaries. The OT map is a Datawrapper `Asof2/<latest>/dataset.csv` (follow the redirect), ASLP-IC and Counseling are Mapplic maps with inline `&quot;`-escaped JSON (the map's own id for Maryland is "ML"). A compact's map page can lag its news and home page: cross-check dated news.

## Chunk 67a (2026-10-29): fall-offs

- Fall-off = `Cancelled` or `EndedEarly` (`AssignmentRules.IsFallOff`); rate = fall-offs / non-deleted assignments with `StartDate` in range and `<= today` (cancelled ones included, bucketed by planned start). `CountsOn` is the billing rule (P2): Cancelled never counts, ended early stops at `EndDate`; `CancelledAt` is never a billing date. The 64a SQL predicates apply it inline.
- `Assignment.CancelledAt/CancelledBy/CancellationReasonId` are set together by `Cancel` and `EndEarly` after `CancellationReasonLookup.RequireActive` (422 `reason_not_found`/`reason_inactive`); both models require who and reason. Older rows are null = "Unknown", never guessed.
- `AssignmentCancellationReasonService(IServiceConfiguration, IAuditService)`: `List(includeInactive)` calls `EnsureDefaults()` (adds the 7 `CancellationReasonCatalog` defaults only when the table is empty); Create/Update audited (subject 20), 409 `reason_name_taken`. No delete.
- `PlacementOutcomesService.GetFallOffs` (pure `FallOffRules`): recruiter via `RecruiterConversionRules.Attribute` at the start date ("Unassigned"), confidential tickets filtered like `GetSpread`, small-N per month/group/report, summary sentence built server-side. New `AnalyticsRanges.Months`. Later 67 reports go in the same service. CSV keys `fall-offs`, `fall-off-reasons` (explicit `ExportService` cases).
- Timeline: cancelled assignments are bars again (no markers, no extend, no margin band); `CandidateService` emits `AssignmentFellOff` (5) at `CancelledAt`.

## Chunk 67b-1 (2026-10-29): evaluation and Do Not Return

- `AssignmentEvaluationService(IServiceConfiguration, IJobAuthorizationService, IAuditService)` (+ `protected virtual Today()`): Save upserts the Staff row; DNR set/scope change needs tenant-wide `ManageDoNotReturn` (403 `manage_do_not_return_required`); `facility_required`, `not_started`, `no_assignment`, `clear_do_not_return_required` (Save never lifts), `not_do_not_return`; clearing needs a 3-500 char reason. Audit: Create/Update plus one extra Update when a DNR changed (subject 21).
- `DoNotReturnLookup` (static): `ForTicket` (already matched to the ticket's job facility/client), `ForCandidates` (raw hits, call `Matches` per job; includes same-e-mail rows), `Matches`, `Message`. No visibility filter on purpose. Enforcement points: `SubmittalService.Create`, `EvaluateCompanyPolicies` (before its milestone early return; ClientSubmitted/Offer/Hired), redeploy queue + `Redeploy`, `BoardSignalsService`, candidate side via `JobMatchFinder.DoNotReturnJobIds` (404, never any reason text, D9).
- `PlacementOutcomesService.GetEvaluations` (`EvaluationRules`): ratings per facility on rated evaluations, would-rehire = yes over answered, "DNR ever set" counts a cleared DNR, recruiter via the shared `RecruiterGroups`. `RetentionPurgeService` removes evaluations before assignments.

## Chunk 67c (2026-10-29): retention and lifetime GP

- `RetentionRules` (pure): `Cohorts` (cohort = month of the person's first start, PersonKey = normalized e-mail else candidate id, cancelled ignored, any day covered in month cohort+n counts, triangle stops at the current "to date" month, Size < 5 withheld), `RedeployRate` (next start in (Start, End + 30 days]; day 30 counts, day 31 does not; an extension is the same row). `ClinicianLtvRules`: GP = sum of `SpreadRules.SpreadIn` to today; only called with ViewRates; `HasUnratedAssignments` false without rates (no leak). `PlacementOutcomesService.LoadNonCancelled` is the shared loader. Errors: 422 `invalid_months`, `invalid_top`.

## Chunk 68a (2026-10-29): home location and distance

- `Features/Geography/`: `HomeLocationRules` (the one validation behind every path: malformed ZIP / unknown state / city > 100 chars = 422), `CandidateHomeLocation.Apply` (create) / `Merge` (update; an omitted field never clears), `GeoPoints` (distance wording, "same ZIP" for 0 mi), `GeographyService.GetTicketDistance` (`TicketDistanceStatusConstants`: Known, NoCandidateZip, CandidateZipUnknown, NoFacility, FacilityZipUnknown). Services use `ZipCentroids.Shared` statically (the `FacilityLookup` precedent) so hand-built services need no constructor change; `GeographyService` and `TicketCompareService` take `IZipCentroids`. Coordinates are re-derived on every ZIP write and never leave the server. `ResumeAddressMapper` never reads the street. `UpdateCompanyModel.LocalRadiusMiles` defaults to 50 when omitted (explicit null = off): code that copies company settings must copy the field.

## Chunk 68c (2026-10-29): radius search and the Local flag

- `Features/Geography/Utilities/GeoSearch.cs` (box prefilter + exact distance, one place for the whole-mile inclusive rule; `GeoPoints.Miles` rounds), `Models/NearbyCandidatesModel.cs`, `Filtering/WithinMilesValue.cs` (parses `"50"` / `"50@97201"`). `CandidateService.List` near filter (nearest first, `Order` ignored, no point = no match); `GeographyService.GetNearbyCandidates` / `GetTicketDistance` (`IsLocal` from `Company.LocalRadiusMiles`, null = off). `JobMatchRules.Evaluate(..., homePoint, facilityPoint, ...)` only ranks (+10 / -5), `JobMatchFinder.LoadJobs` includes the facility; candidate-facing callers use the newest candidate row's point. Wording rule: never "tax", "IRS", "per diem rules" or "tax home" (`GeoWordingTests` scans enum text, model attributes, messages and match reasons).

## Chunk 68d (2026-10-29): placement map

- `Features/Analytics/Utilities/PlacementMapRules.cs` (pure: heads once per candidate, ending bands 14/15/30/31, GP suppression under 5, flows at 60% home-state coverage floored, arcs under 5 withheld, same-state kept out of arcs), `PlacementMapQueries.cs`, `OpeningVisibility.cs` (shared by `AnalyticsService.VisibleOpenings`, the placement map and the wallboard: `Apply` for the caller, `NonConfidential` for the kiosk), `SpreadQueries.LoadChanges` (public). `AnalyticsService` and `WallboardService` use `ZipCentroids.Shared` statically (constructors unchanged). `WallboardPlacementMapModel` has no money, candidate, home or arc property: a reflection test pins its exact property set; keep it that way (the kiosk is anonymous).

## Chunk 64b (2026-10-29): clear to start and GP at risk

- `Features/Assignment/`: `ClearToStartModels`, `ClearToStartRules` (days 1-60, default 14, 200 rows, detail text), `ClearToStartQueries.Load` (used by the endpoint, the queue and the desk), `ClearToStartService`. `ReadinessTicket.EndsOn` (null = job start + duration; readiness tickets there are keyed by AssignmentId). `CandidateCredential/Utilities/GpAtRiskRules`; `CredentialExpiryRadarService.GetExpiring(today, days, recruiter, includeGpAtRisk = false)` - only the REST overload passes true, and it needs ViewRates. Queue kind `ClearToStart = 7` is ViewCandidates-only (never on the kiosk). Known gaps: totals ignore truncation, GP is an estimate, 3 extra queries per radar call.

## Chunk 69 (2026-10-29): source spend and board ROI

- `Features/SourceSpend/` (`SourceSpendService` List/Save, `SourceSpendRules`: whole months, 24-month grid window, upsert by (SourceKey, Month), clear deletes) and `Features/Analytics/Utilities/SourceRoiRules` + `AnalyticsService.GetSourceRoi` (12 months max; cohort from `LoadYieldCohort`; starts via `SpreadQueries.Load` from `DateOnly.MinValue`; money null without ViewRates; under 5 applications withheld). The spend key is always `SourceYieldRules.SourceKey`; never group spend by display text. `ManageSourceSpend = 50` also requires ViewRates (checked again in the service).

## Chunk 70 (2026-10-29): personnel-file completeness

- `Features/Analytics/Utilities/FileCompletenessRules` (pure: strata, small-N under 5, `Judge` per placement via `CredentialReadinessRules.Evaluate`, role gaps, unclassified types), `FileCompletenessModels`, `AnalyticsService.GetFileCompleteness(month)`. `CredentialReadinessEngine` exposes `LoadRequirementRows`/`LoadWallet`/`MergeByJob` (history needs `CreatedTimestamp`/`ReviewedAt`). `CredentialType.Role` marks the competency and background-check types; `CredentialTypeCatalog.RoleOf/Missing`. `Company.ShowHcssMeasureIds` switches the HCSS-6/7 labels on (default off). Known gaps: history is rebuilt from current rows; every placement is treated as clinical and domestic.
