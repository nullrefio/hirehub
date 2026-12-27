

## Converted properties need `[Required]`, not fluent `.IsRequired()` (2026-09-21)

`Ticket.CustomFieldValues` is a `Dictionary<Guid, string?>` mapped to a jsonb column through
`HasConversion`. `ContextBase` validates that CLR nullability matches column nullability and
throws at context construction:

```
Nullref.EFCore.Extensions.ContextConfigurationException :
  The field Ticket.CustomFieldValues is a non-nullable type but nullable in the database.
```

**Fluent `.IsRequired()` does not satisfy this guard** — not before `HasConversion`, not after it.
The guard reads the **`[Required]` data annotation on the entity property**. Verified by
experiment: adding `[Required]` to `Ticket.CustomFieldValues` took the suite from 4/43 to 42/43.
Also verified that removing `HasColumnType("jsonb")` changes nothing, so the jsonb annotation is
not implicated.

So: any property with a value converter gets `[Required]` on the entity if the CLR type is
non-nullable. Keep the fluent `.IsRequired()` too — it is what actually drives the column
definition in the generated migration.

## New in this chunk (2026-09-21)

- `Pipeline` / `PipelineStage` — the board's columns as rows. `PipelineStage.Kind`
  (`StageKindConstants`) is the machine-readable lifecycle category; **every query branches on
  Kind, never on Name**, because a tenant can rename any stage. `Milestone` is the canonical
  bucket for normalised reporting. `(PipelineId, Ordinal)` is uniquely indexed, and a filtered
  unique index enforces at most one `IsDefault` pipeline per tenant.
- `TicketStageTransition` — **append-only**. Never update or delete a row. Two indexes, both
  load-bearing: `(TicketId, OccurredAt)` serves a ticket timeline, `(ToStageId, OccurredAt)`
  serves the cohort question every funnel report asks. FKs to stages are `Restrict`, not
  `Cascade`: deleting a stage must never silently destroy history.
- `JobEvent` — append-only job lifecycle. Time-to-fill is measured from the `Approved` event.
- `Ticket.CurrentStageId` / `CurrentStageEnteredAt` are a **denormalised cache** of the newest
  transition row, written in the same `SaveChanges` as that row. The transition log is the source
  of truth; if the two ever disagree, the log wins.
- `CustomFieldValue` (the EAV table) is **gone**. Values are a jsonb map on `Ticket`, keyed by
  `CustomField.Id`. This is the solution's first real jsonb column — `Role.Permissions` and
  `UserAccount.RoleList` remain Postgres arrays (see "Array vs jsonb" above).

## Chunk 2 — JobRoleActor, IsConfidential (2026-09-21)

`JobRoleActor` — one row = one person holding one role on one specific `Job` (TIER0-CHUNK2-SPEC.md,
FEATURES.md §3.6). `[Job, User]` many-to-many via a role, not a join table of a fixed shape:
`JobRole` is a `JobRoleConstants` value, `UserId` a bare `Guid` (no `UserAccount` navigation —
mirrors how `TicketStageTransition.ActorUserId` is bare). FK to `Job` only, `OnDelete(Cascade)` —
deleting a job takes its actor grants with it. A unique index on `(JobId, JobRole, UserId)` is
what makes `JobService.CreateActor` idempotent on a duplicate grant; separate indexes on `JobId`
and `UserId` back `IJobAuthorizationService`'s per-job and per-user lookups. Scoped to `Job` only
this chunk — not `Ticket` — because a grant needs to outlive any one ticket on the req.

`Job.IsConfidential` / `CustomField.IsConfidential` — plain `bool`, default `false`
(default-deny: **existing** confidentiality only appears when a caller explicitly sets it, no
backfill migration needed). `Job.IsConfidential` hides the whole job and every ticket on it
behind `PermissionConstants.ViewConfidentialJobs` or a `JobRoleActor` grant (any role) on that
job; `CustomField.IsConfidential` hides just that field's values inside `Ticket.CustomFieldValues`
behind `ViewConfidentialFields`, tenant-wide only — there is no job-scoped fallback for field
visibility this chunk. Known gap, not yet closed: an applicant who is also a company employee
isn't hidden from their own hiring manager — see `Services.Core/AGENTS.md`.

**The `JobRoleConstants` → `PermissionConstants[]` map lives in code
(`JobAuthorizationService.ImpliedPermissions`), not in a `Role`-style database row, and that's
deliberate.** `Role.Permissions` is genuinely tenant-editable — a tenant can build a bespoke role.
A job's `Interviewer` implying `ViewCandidates`/`ViewKanbanBoard` is a structural fact about what
that role on a job *means* everywhere, not a per-tenant configuration choice; tenants would be
able to make an `Interviewer` who can't view candidates, silently breaking the confidentiality
model this chunk relies on ("holding any role at all on a confidential job is what unlocks it").
Chunk 11 differentiates the currently-identical Interviewer/Approver/Observer sets (scorecards);
until then they resolve to the same read-only permissions on purpose.

## Chunk 3 — `AuditEntry`, and a second case of the `[Required]` nullability guard (2026-09-21)

**New `AuditEntry`** (TIER0-CHUNK3-SPEC.md) — append-only, hash-chained audit log, one table in
the tenant schema (no `TenantId` column: the schema itself already encodes tenant). `SequenceNumber`
(`long`, Postgres `GENERATED ALWAYS AS IDENTITY` via `UseIdentityAlwaysColumn()`) is the true
chain order — not `Id` (a `Guid`, no order) and not `OccurredAt` (can collide under concurrent
requests). Writes are serialized per-tenant via
`SELECT pg_advisory_xact_lock(hashtext(current_schema()));` inside a transaction — see
`Services.Core/AGENTS.md` for `IAuditService.Log`'s two-phase write.

**Two more entities hit the `[Required]`-nullability-guard gotcha this file already documented
above** (`ContextBase.CreateMappings` reads the `[Required]` data annotation directly, not the
fluent config, not CLR nullability alone) — both caught by real tests running for the first time
this chunk (Services.Core.Tests went from 4/78 to 78/78 once fixed):

- **`AuditEntry.SequenceNumber`** — a `long` (already CLR non-nullable) still needs `[Required]`
  explicitly, because the guard apparently treats a store-generated (`ValueGenerated.OnAdd`,
  here via `UseIdentityAlwaysColumn()`) non-key column as nullable by default regardless of its
  CLR type, unless overridden. Without it: `ContextConfigurationException: The field
  AuditEntry.SequenceNumber is a non-nullable type but nullable in the database` at context
  construction — every context, not just ones that use AuditEntry, since it's thrown from
  `OnModelCreating`.
- **`AuditEntry.Hash`** — needs `[Required(AllowEmptyStrings = true)]`, not plain `[Required]`.
  `IAuditService.Log` inserts with `Hash = string.Empty` as a placeholder (the real SHA-256 can't
  be computed until `SequenceNumber` is known, which only happens after the first
  `SaveChangesAsync`) — `ContextBase.SetupSave()` runs DataAnnotations validation before every
  `SaveChangesAsync`, so plain `[Required]` rejected the empty placeholder and made every
  `Log()` call throw `ValidationException`, with no build-time signal at all (this only surfaces
  once something actually calls `SaveChangesAsync` on a row with the empty placeholder still
  set — i.e. only when a real test exercises the write path, not from a build).

Also new: `CandidateDemographic.ResponsesJson` (in the sibling `DemographicDataContext` project,
not here) needed `[MaxLengthUnbounded]` — a third instance of the general rule "every string
property needs a length attribute or `ContextBase.CreateMappings` throws", already documented
above for `Ticket.CustomFieldValues`'s different (nullability) failure mode of the same
validator. See `DemographicDataContext/AGENTS.md`.

**Takeaway for whoever adds the next entity with a data-annotation-relevant property:** don't
trust "it built" — `ContextBase`'s validator only runs when a `DbContext` is actually
constructed (first real query/`SaveChanges`, or `EnsureCreated`/`EnsureDeleted` in tests), which
a plain `dotnet build` never does. Only a test that actually opens the context proves these are
right. This is the second chunk in a row this has bitten (see the `Ticket.CustomFieldValues`
entry above from the previous chunk) — worth writing a `TestBase`-level smoke test that just
opens every `DbContext` type with zero rows, so a future missing annotation fails fast instead of
waiting for whichever test happens to touch that entity first.

## Chunk 4 — `Opening`, Job vs Opening, and the two effective-dated history tables (2026-09-21)

**New `Opening`** (TIER0-CHUNK4-SPEC.md) — a single authorised headcount slot on a `Job`. One
`Job` can have many `Opening`s (the evergreen-role case), each independently approved, opened,
and filled — `FilledByTicketId` is set only by `TicketService.MoveStage`, only on a Hired-kind
transition, only when the caller names the Opening explicitly. `Ticket` never gets an `OpeningId`
column — a ticket is attributed to a specific Opening only at hire time, not during the pipeline.

`OpeningCode` is service-generated (`"OPN-{n}"`) and has a unique index, but — unlike
`AuditEntry.SequenceNumber` — **no advisory-lock serialization**. A duplicate under a rare
concurrent-create race is a retryable unique-constraint violation, not a broken evidentiary chain,
so Chunk 3's heavier locking machinery isn't justified here. Don't "fix" this by adding a lock;
that would be solving a problem this table doesn't have.

`Job.IsOpen` and `JobEventTypeConstants` (`Approved`/`Opened`/`Closed`/`Filled`) are **untouched**
by this chunk and still describe the requisition record's own container-level lifecycle. `Opening`
carries its own independent `ApprovedAt`/`OpenedAt`/`ClosedAt` for per-headcount time-to-fill —
there is no shared or migrated state between the two. `JobService.ApproveOpening` sets both
`ApprovedAt` and `OpenedAt` together (no separate "open" step this chunk — approval is what makes
an Opening available; the Job's own Posted/Opened lifecycle is what actually exposes it
externally).

**Two new effective-dated history tables** — `JobRecruiterHistory` (backing the new
`Job.RecruiterUserId`) and `CandidateSourceHistory` (backing the pre-existing `Candidate.Source`).
Both follow the same shape: `ValidFrom`/`ValidTo`, `ValidTo == null` means "the current row," and
a filtered unique index (`HasFilter("valid_to IS NULL")`, copied from `PipelineConfiguration`'s
existing "at most one `IsDefault` pipeline" pattern) enforces at most one current row per owning
entity. This is deliberately **two small typed tables, not one generic
`EffectiveDatedValue<T>`/discriminator table** — see `Services.Core/AGENTS.md` for why, and
revisit only if a third dimension makes the duplication genuinely painful.

`Job.Department` and effective-dating "the pipeline definition itself" — the other two examples
`FEATURES.md` §3.5 names — are **not** built this chunk. `Job` has no department concept at all
yet, and deciding its shape is a real product decision, not a side effect of building the
effective-dating mechanism; pipeline-definition versioning is materially bigger (versioning a
structure with many rows, not a scalar) and overlaps with the configurable-workflow-engine work in
`FEATURES.md` §5.3.

## Chunk 5 — `SavedView` (2026-09-21)

**New `SavedView`** (TIER0-CHUNK5-SPEC.md §5) — `AuditableEntityBase`,
`[PrimaryKeyExtended(clustered: false)] Guid Id`, `Name` (`[MaxLength(200)]`), `OwnerUserId`
(bare `Guid`, no FK — same reasoning as `TicketStageTransition.ActorUserId`), `ShareScope`/
`Subject` (`SavedViewShareScopeConstants`/`SavedViewSubjectConstants`, both `Infrastructure`
grouping enums), `FilterAst` (`FilterNode`, non-null — a `SavedView` with no filter is
meaningless, so unlike `Ticket.CustomFieldValues`'s "empty dict is valid," the entity's own
`Validate()` requires a non-null root node on create/update).

**`SavedViewConfiguration`** maps `FilterAst` to `jsonb` via `HasConversion`/`ValueComparer`,
copying `TicketConfiguration.CustomFieldValues`'s exact pattern (serialize/deserialize with
default `JsonSerializerOptions`, comparer by serialized-string equality, `IsRequired()` called
after `HasConversion` per that configuration's own ordering note) — still the only two `jsonb`
columns in the tenant schema. Indexes: `(OwnerUserId)` and `(Subject, ShareScope)`, matching
`SavedViewService.List`'s access pattern ("my views" + "tenant-shared views for this subject").

Migration generated and verified on Windows: `saved_view` table present, `filter_ast` is
`jsonb` (not `text`), both indexes present.


## Chunk 6 — `Job.IsPosted`/`PostedAt`/`Description`/`Location`, `Company` branding fields (2026-09-21)

**`Job` gains `IsPosted` (`[Required] bool`, indexed) and `PostedAt` (`DateTime?`)** — a
denormalised visibility cache, same pattern as the pre-existing `IsOpen` cache:
`JobService.RecordEvent` sets `IsPosted = true`/`PostedAt = DateTime.UtcNow` on the
`JobEventTypeConstants.Posted` event (a value that already existed before this chunk but nothing
previously read back), and clears `IsPosted` on `Closed`/`Cancelled`/`Filled`. **Deliberately a
separate `if`/`else if`, not folded into the existing `IsOpen` switch** — the two case lists
overlap on take-down (`Closed`/`Cancelled`/`Filled` clear both) but not on stand-up (`Opened` sets
`IsOpen` but does **not** imply `IsPosted` — a Job can be open internally without being publicly
listed yet, and posting is its own explicit act). A Job is publicly visible on the career site
iff `IsPosted && IsOpen && !IsConfidential`, checked by `PublicCareerSiteService`
(`Services.Core/AGENTS.md`) — no exceptions, since an anonymous visitor has no permission grant
to carve one out for.

**Revised 2026-09-27 (Chunk 38):** the paragraph above described this chunk's original scope
accurately, but `TIER0-CHUNK6-SPEC.md` §5's explicit statement that "OnHold/Reopened touch neither
flag" turned out to have an undesirable real-world consequence once `PipelineStage.Kind`'s
`OnHold` category and the `JobEventTypeConstants.OnHold` job event actually got used in practice —
a Job put on hold stayed fully visible on the public career site the entire time, which is not
what any tenant putting a job on hold actually wants. Confirmed as a genuine product-decision
change (not a spec contradiction to silently work around) via an explicit user decision, then
fixed in `JobService.RecordEvent`: `OnHold` now also clears `IsPosted` (added to the same
`Closed`/`Cancelled`/`Filled` branch), and a new `Reopened` branch restores `IsPosted` only if the
Job's most recent `{Posted, Closed, Cancelled, Filled}`-type `JobEvent` was `Posted` — so a job
that was never posted, or was `Cancelled`/`Closed`/`Filled` at some point after its last `Posted`,
stays unposted through a `Reopened` call, consistent with `Opened`/`Reopened` never unconditionally
implying `Posted` elsewhere in this same method. `IsOpen` handling is completely unaffected — see
`PROGRESS.md`'s "Chunk 38" entry for the full writeup. `TIER0-CHUNK6-SPEC.md` itself is left
unedited as a historical/frozen record of the original decision; this AGENTS.md file (and
`Job.cs`'s own doc comment) are the currently-authoritative description of the real behavior.

**`Job` also gains plain-text `Description` (`[MaxLengthUnbounded] string?`) and `Location`
(`[MaxLength(200)] string?`)** — no rich text, no HTML sanitizer, no normalized `Location` entity,
restating `TIER0-CHUNK4-SPEC.md`'s `Job.Department` deferral for the same "no mechanism with no
real caller yet" reasoning. Settable at `Create` and via the new `JobService.Update`
(`UpdateJobModel`: `Title`/`Description`/`Location` only — does not touch `IsOpen`/`IsPosted`/
`RecruiterUserId`/anything event-driven).

**`Company` gains four optional branding fields**: `LogoUrl` (`[MaxLength(500)]`),
`PrimaryColorHex` (`[MaxLength(7)]`, validated as `^#[0-9a-fA-F]{6}$` in
`UpdateCompanyModel.Validate` — see `Services.Core/AGENTS.md`), `Headline`
(`[MaxLength(200)]`), `CareerSiteDescription` (`[MaxLengthUnbounded]`). No file-upload subsystem —
`LogoUrl` is just a string the tenant points at an externally-hosted image.

New index: `JobConfiguration` adds `builder.HasIndex(x => x.IsPosted);` — the career site's
job-list query filters on it directly.

Migration for all of the above (new `job`/`company` columns, the `IsPosted` index) has not yet
been generated — see `ROADMAP.md`'s Chunk 6 log entry and `src/AGENTS.md`'s "Building from a
Linux box" section for why that step has to happen on Windows.

## Chunk 7 — `JobCustomField`, `ApplicationFunnelEvent`, `Candidate.ResumeFileName`, and the anonymous-write question resolved (2026-09-21)

**New `JobCustomField`** (TIER0-CHUNK7-SPEC.md §0 Decision 1/§4) — a small typed join entity over
the tenant-wide `CustomField`, scoped to `Job`, the same shape decision Chunk 2 made for
`JobRoleActor`. Unique index `(JobId, CustomFieldId)` makes `JobQuestionService.Add` idempotent on
a duplicate; unique index `(JobId, DisplayOrder)` needs the same two-pass-negative-offset reorder
technique `PipelineService.ReorderStages`/`PipelineStage`'s `(PipelineId, Ordinal)` already
established. FK to `Job` is `Cascade` (deleting a job takes its question config with it); FK to
`CustomField` is `Restrict` (a tenant-wide field still referenced as a job's screener question
must not vanish silently — `CustomFieldService.Delete` doesn't yet have the check this implies;
it will throw a raw FK-violation today rather than a friendly rejection, a real but small gap for
whoever next touches `CustomFieldService.Delete`). `IsRequiredOverride: bool?` — null inherits
`CustomField.IsRequired`; enforced only by `AnonymousApplicationService.Submit`, never
retroactively on `TicketService.Create`/`Update` (Decision 6 — `CustomField.IsRequired` stays an
unenforced flag on every other path, exactly as it always has been).

**New `ApplicationFunnelEvent`** (Decision 9/§4) — append-only, same discipline
`TicketStageTransition`/`AuditEntry`/`JobEvent` already established: never updated, never deleted.
Index `(JobId, SessionId)` matches the query shape a future funnel report needs. FK to `Job` is
`Cascade`. **Deliberately no FK to `CustomField`** — not an oversight, a documented deferral tied
to the anonymous-write question below: this chunk's very first anonymous-write test ran before
any of this entity's shape was finalized, and adding a real FK here speculatively (before knowing
whether an anonymous write could even touch a FK-constrained table cleanly) would have been
guessing ahead of the answer. Now that the answer is confirmed harmless (below), a real FK could
be added in a later pass if a caller actually needs referential integrity here — `CustomFieldId`
today is a bare, unconstrained `Guid?`, the same pattern `TicketStageTransition.ActorUserId`/
`JobRoleActor.UserId`/`Opening.FilledByTicketId` already use for "intentionally not a hard FK."

**`Candidate.ResumeFileName`** (`[MaxLength(300)] string?`) — the original uploaded filename, for
display; `Candidate.ResumeUrl` (existing since Chunk 1, previously never populated by anything
real) is now finalized as the opaque resume storage key `IResumeStorageService.Store` returns,
never a client-facing URL (Decision 7).

### The anonymous-write question (TIER0-CHUNK7-SPEC.md §2's single biggest flagged risk) — CONFIRMED HARMLESS

Before writing any of `AnonymousApplicationService`, a throwaway test
(`AnonymousWriteRiskTests.cs`, since deleted per its own doc comment once the real tests below
existed) constructed a `TenantDataContext` with `IUserContextService.UserId` left at its default
(`Guid.Empty`) and called `SaveChangesAsync()` on a plain `Candidate` insert — the exact shape of
every write this chunk's anonymous public-application path performs.

**Result: it does NOT throw.** `AuditableEntityBase.CreatedBy`/`ModifiedBy` simply stamp as
`string.Empty` — there is no `[Required]`-nullability-guard failure the way `AuditEntry.Hash`/
`SequenceNumber` had in Chunk 3 (those needed explicit `[Required(AllowEmptyStrings = true)]`/
`[Required]` annotations because a *store-generated* or *placeholder-then-backfilled* column
tripped the guard differently — `CreatedBy`/`ModifiedBy` are plain, always-set-at-insert string
columns with no such special case). This resolves `src/AGENTS.md`'s "Open design decisions" item
1 with an additional, confirmed fact: `CreatedBy`/`ModifiedBy` stamping tolerates an anonymous
(no-`UserId`) `SaveChangesAsync` cleanly, producing `CreatedBy = ""`/`ModifiedBy = ""` rather than
throwing or writing a sentinel value. `Candidate`/`Ticket`/`JobCustomField`/`ApplicationFunnelEvent`
rows written by `AnonymousApplicationService` therefore carry an empty-string `CreatedBy`, which
is a legitimate, distinguishable value (not `null`, not a fabricated "SYSTEM" string) that a
future report could use to identify system/anonymous-originated rows if that's ever useful.
`IAuditService.Log`'s anonymous-actor handling (confirmed separately, `Services.Core/AGENTS.md`'s
Chunk 3 section) already treats `UserContextService.UserId == Guid.Empty` as `ActorUserId = null`
on the `AuditEntry` itself, which is the more semantically correct anonymous marker of the two —
`CreatedBy`/`ModifiedBy`'s empty string is simply what the pre-existing, unmodified
`AuditableEntityBase` mechanism does, not something this chunk changed or worked around.

## Chunk 8 — `CandidateNote`, `Candidate.Tags` (2026-09-21)

**New `CandidateNote`** (TIER0-CHUNK8-SPEC.md §0 Decision 11) — small, append-only, same
discipline `TicketStageTransition`/`JobEvent`/`AuditEntry` already established: never updated,
never deleted. `CandidateId`/`AuthorUserId` (bare `Guid`, no FK — same reasoning
`TicketStageTransition.ActorUserId`/`JobRoleActor.UserId` already use)/`Body`
(`[MaxLengthUnbounded]`). `CreatedTimestamp` (inherited from `AuditableEntityBase`) doubles as the
note's own timestamp. Index `(CandidateId, CreatedTimestamp)` serves
`CandidateService.GetNotes`' "every note for this candidate, in order" query. FK to `Candidate` is
`Cascade` — deleting a candidate takes their notes with them, same precedent
`JobCustomField`'s FK-to-owner-`Cascade` established (TIER0-CHUNK7-SPEC.md §4). Attaches to the
`Candidate`, not to a `Ticket` (Decision 12) — a candidate can be on multiple tickets, and a note
is almost always about the person, not the requisition.

**`Candidate` gains `Tags` (`List<string>`, Decision 9)** — a native Postgres array column
(CONVENTIONS.md Amendment A2), **confirmed this chunk that the array-column path does NOT need
the converted-property `[Required]` treatment** `Ticket.CustomFieldValues`/`SavedView.FilterAst`
need (this file's own "Converted properties need `[Required]`, not fluent `.IsRequired()`" note
above) — `Role.Permissions`/`UserAccount.RoleList` are the pre-existing precedent for this: neither
has any special fluent or data-annotation handling beyond a plain `[Required]` (verified by
reading `RoleConfiguration`/`UserAccountConfiguration` directly — no `HasConversion`, no jsonb, no
extra guard), and `Candidate.Tags` is configured identically. `[Required]` is present only because
the CLR type (`List<string>`, defaulted to `[]`) is non-nullable, same reason those two existing
array columns carry it. No per-element length or per-candidate-count constraint at the database
level — the 50-character/20-tag caps (Decision 9) are enforced in `CandidateService.AddTag`, the
same "cap enforced in the service, not the schema" style `JobQuestionService.Add`'s 25-per-job cap
already uses.

Both migrations (`candidate_note` table, `candidate.tags` column) have not yet been generated —
see `src/AGENTS.md`'s "`dotnet ef` does NOT work from the Cowork VM" section; same outstanding
step every prior chunk's new schema has left for a Windows session.

## Chunk 9 — `OutcomeReason`, `EmailTemplate`, `TicketEmail`, `TicketStageTransition.OutcomeReasonId`, and three different FK delete behaviours (2026-09-21)

**`OutcomeReason`** (TIER0-CHUNK9-SPEC.md §0 Decision 1/2) — a validator-enforced reason for a
ticket exiting the pipeline, recorded on `TicketStageTransition`, not on `Ticket`/`Candidate`
(the transition row already is "what happened, when, and why," and a candidate can be rejected
from one Ticket and, later, again from a new one — the reason belongs to that exit event, not to
the person). `StageKind` is the full `StageKindConstants` column, restricted to `Rejected`/
`Withdrawn` only at the service layer (`OutcomeReasonService`), not by a schema constraint or a
narrower new enum. Index on `(StageKind)` serves "every valid reason for entering this stage
kind." `DefaultEmailTemplateId` is an optional convenience link (Decision 6).

**`EmailTemplate`** (Decision 4/5) — a general-purpose, tenant-configurable catalog, NOT
rejection-only. Plain unbounded text (`Subject`/`Body`), no rich text/HTML sanitiser, same "no
mechanism with no real caller" restraint `Job.Description` already established. Unique index on
`Name` — `EmailTemplateService.Create`/`Update` reject a duplicate with a clear error before this
index would ever be hit. The fixed, validated token allow-list (`{{candidate.first_name}}`,
`{{candidate.last_name}}`, `{{job.title}}`, `{{company.name}}`) is enforced entirely at the
service layer (`SaveEmailTemplateModel.Validate()`), not by anything in this entity/configuration.

**`TicketEmail`** (Decision 7-9) — append-only, same discipline `TicketStageTransition`/
`JobEvent`/`AuditEntry`/`CandidateNote` already established: never updated, never deleted. This
row, not `IEmailSender`'s return value, is the source of truth for "was this actually sent."
`SentByUserId` is a bare `Guid`, no FK — same reasoning `TicketStageTransition.ActorUserId`/
`CandidateNote.AuthorUserId` already use. Index `(TicketId, SentAt)` serves
`TicketEmailService.List`'s "every email on this ticket, in order" query.

**`TicketStageTransition.OutcomeReasonId`** (nullable FK) — set only when the transition targets
a Rejected- or Withdrawn-kind stage; mandatory-enforced (Rejected) or optional (Withdrawn) by
`TicketService.MoveStage`, not by a database constraint, the same "cap enforced in the service"
style `TIER0-CHUNK7-SPEC.md`'s 25-question cap already uses.

**Three different FK-delete-behaviour choices this chunk, deliberately not all the same, and
worth understanding together:**

1. **`OutcomeReason.DefaultEmailTemplateId` → `EmailTemplate`, `OnDelete(SetNull)`.** This link is
   a convenience default only — selecting a reason on a stage move does not itself send anything,
   and the template it defaults to is just a UI pre-fill suggestion. Deleting the template must
   not block the delete or cascade-delete the reason; it should just clear the link.
2. **`TicketEmail.EmailTemplateId` → `EmailTemplate`, `OnDelete(SetNull)`.** Also SetNull, but for
   a different reason than #1: this link is historical record, not a convenience default —
   deleting a template must not erase the fact that an email referencing it was once sent, so the
   `TicketEmail` row survives with `EmailTemplateId = null` rather than being blocked or
   cascade-deleted. Two SetNull FKs, two different justifications; don't conflate them.
3. **`TicketStageTransition.OutcomeReasonId` → `OutcomeReason`, `OnDelete(Restrict)`.** Different
   from both of the above: this protects an actual historical fact (a real hire's exit was
   attributed to this reason), not a mere default or a nice-to-have record. Deleting a reason
   that's referenced by real rejection/withdrawal history must not silently erase or null out
   compliance-relevant data — `OutcomeReasonService.Delete` checks for this explicitly (a real,
   Restrict-backed rejection) rather than relying only on the database to enforce it, the same
   shape `JobCustomField`'s FK-to-`CustomField` `Restrict` already implied for
   `CustomFieldService.Delete` (TIER0-CHUNK7-SPEC.md §4).

`EmailTemplateService.Delete` deliberately has **no** manual reference check at all — both FKs
pointing at `EmailTemplate` (#1 and #2 above) are `SetNull`, so the database relationship already
does the right thing on its own for both referencing tables. This is stated plainly in that
service's own doc comment so a future reader doesn't add an unnecessary guard.

The four new migrations (`outcome_reason`, `email_template`, `ticket_email`,
`ticket_stage_transition.outcome_reason_id`) have not yet been generated — see `src/AGENTS.md`'s
"`dotnet ef` does NOT work from the Cowork VM" section; same outstanding step every prior chunk's
new schema has left for a Windows session.


## Chunk 10 — `InterviewPanel`, `InterviewPanelParticipant`, `InterviewSlotOffer`, `InterviewSlotOption` (2026-09-21)

Four new entities (TIER0-CHUNK10-SPEC.md §0 Decisions 1/3/4/5/10):

- **`InterviewPanel`** — one row per confirmed interview time block (Lever's Panel-as-object
  model, per `FEATURES.md`'s own instruction) — mutable, unlike most historical rows in this
  codebase: a reschedule is an `Update` on the same row, never a new row. FK to `Ticket`,
  `OnDelete(Cascade)` (deleting a ticket takes its scheduling history with it, same precedent
  every other ticket-scoped child row uses). FK to `InterviewSlotOffer`, `OnDelete(SetNull)` —
  protect the confirmed fact, not the convenience link: if the historical offer that produced this
  panel were ever removed, the confirmed panel must not be blocked or cascade-deleted along with
  it (same reasoning `TicketEmail.EmailTemplateId`'s `SetNull` used in Chunk 9).
- **`InterviewPanelParticipant`** — a real, deletable child row of `InterviewPanel`, not
  append-only (same reasoning `JobRoleActor`'s own doc comment already gives for itself). Unique
  index `(InterviewPanelId, UserId)` — the same person can't be double-booked onto their own
  panel. FK to `InterviewPanel`, `OnDelete(Cascade)`.
- **`InterviewSlotOffer`** — a self-scheduling invitation, a separate object from
  `InterviewPanel`, never a special panel state. `Token` is a unique, indexed 256-bit random
  URL-safe base64 string generated once at Create, never rotated — it's the only way the public
  controller looks an offer up, so it must resolve in one query. `ParticipantUserIds` is a
  **Postgres array** column (`uuid[]`, configured explicitly via `HasColumnType`) per
  CONVENTIONS.md A2 — a scalar list of ids, not an object payload, so an array rather than jsonb,
  the same shape `Candidate.Tags` already uses (though `Candidate.Tags` itself needed no explicit
  configuration — Npgsql maps `List<T>`/`T[]` of primitives to a Postgres array by convention;
  this column is configured explicitly anyway, self-documenting the choice per the spec's own
  instruction). FK to `Ticket`, `OnDelete(Cascade)`.
- **`InterviewSlotOption`** — a real child row of `InterviewSlotOffer`, cascades with it.
  `WasSelected` stays `false` on every option except the one the candidate picked — preserved as
  a record of what was offered but not chosen, never deleted.

The four new migrations (`interview_panel`, `interview_panel_participant`, `interview_slot_offer`,
`interview_slot_option`) have not yet been generated — see `src/AGENTS.md`'s "`dotnet ef` does NOT
work from the Cowork VM" section; same outstanding step every prior chunk's new schema has left
for a Windows session.

## Chunk 11 (scorecards half) — nine new entities (2026-09-21)

`Scorecard`/`ScorecardCategory`/`ScorecardAttribute`/`InterviewKit`/`InterviewKitFocusAttribute`/
`CustomQuestion`/`ScorecardSubmission`/`ScorecardSubmissionRating`/`ScorecardSubmissionAnswer`
(TIER0-CHUNK11-SPEC.md §4):

- **`Scorecard`** — one per `Job` (Decision 1), **unique** index `(JobId)` — schema-enforced, not
  only a service check. FK to `Job`, `OnDelete(Cascade)`.
- **`ScorecardCategory`**/**`ScorecardAttribute`** — plain children of `Scorecard`/
  `ScorecardCategory` respectively, capped at 4/6 rows in the service, not the schema (Decision
  4). Both FK `OnDelete(Cascade)`.
- **`InterviewKit`** — 1:1 with an `InterviewPanel` (Decision 3), **unique** index
  `(InterviewPanelId)` — schema-enforced. FK to `InterviewPanel`, `OnDelete(Cascade)` (this
  codebase never hard-deletes a panel, only cancels it — Chunk 10 Decision 2 — so this only ever
  matters if that changes).
- **`InterviewKitFocusAttribute`** (join, capped at 6 per kit, service-enforced) — a real,
  deletable row, not append-only (picking/un-picking a focus attribute is exactly that). Both FKs
  `OnDelete(Cascade)`: nothing about "this kit once focused on a now-deleted attribute" needs
  preserving, unlike a real rating.
- **`CustomQuestion`** — `ScorecardAttributeId` optional (Decision 10, a purely free-form
  question is real and common). FK to `InterviewKit`, `OnDelete(Cascade)`; FK to
  `ScorecardAttribute`, `OnDelete(SetNull)` — protects the convenience link, not a historical
  fact: deleting the linked attribute just makes the question free-form, same reasoning Chunk
  9/10's own `SetNull` choices already used.
- **`ScorecardSubmission`** — one per `(InterviewKit, InterviewerUserId)`, **unique** index —
  schema-enforced (Decision 6). `InterviewerUserId` is a bare `Guid`, no FK, same reasoning
  `TicketEmail.SentByUserId`/`TicketStageTransition.ActorUserId` already use. FK to
  `InterviewKit`, `OnDelete(Cascade)`.
- **`ScorecardSubmissionRating`** — one per `(ScorecardSubmission, ScorecardAttribute)`, unique
  index. FK to `ScorecardSubmission`, `OnDelete(Cascade)`; FK to `ScorecardAttribute`,
  **`OnDelete(Restrict)`** — a real historical fact (someone's actual judgment against this
  attribute), not a convenience link. `ScorecardService.DeleteAttribute`/`DeleteCategory` check
  for any referencing rating and reject the delete if found, the same shape
  `OutcomeReasonService.Delete` already established for its own `Restrict` FK.
- **`ScorecardSubmissionAnswer`** — one per `(ScorecardSubmission, CustomQuestion)`, unique
  index. FK to `ScorecardSubmission`, `OnDelete(Cascade)`; FK to `CustomQuestion`,
  **`OnDelete(Restrict)`** — same historical-fact reasoning as the rating FK above; a question
  with real answers cannot be deleted.

**Three different FK-delete-behaviour reasons in one chunk, worth keeping straight (same
discipline Chunk 9's own section here already modeled):** (1) `Cascade` for a pure catalog child
whose parent owns its whole lifecycle (`ScorecardCategory`/`ScorecardAttribute`/`InterviewKit`);
(2) `Cascade` for a real, freely-repickable join row with no historical weight of its own
(`InterviewKitFocusAttribute`); (3) `SetNull` for a convenience link whose loss changes nothing
about what already happened (`CustomQuestion.ScorecardAttributeId`); (4) `Restrict` for an actual
historical fact that must never be silently erased or nulled
(`ScorecardSubmissionRating`/`Answer`'s FKs) — four different reasons producing three different
`DeleteBehavior` values, none of them defaulted arbitrarily.

`TenantDataContext` gained nine new `DbSet<T>` properties, doc-commented with which service writes
each one. The nine new migrations
(`scorecard`/`scorecard_category`/`scorecard_attribute`/`interview_kit`/
`interview_kit_focus_attribute`/`custom_question`/`scorecard_submission`/
`scorecard_submission_rating`/`scorecard_submission_answer`) have not yet been generated — see
`src/AGENTS.md`'s "`dotnet ef` does NOT work from the Cowork VM" section; same outstanding step
every prior chunk's new schema has left for a Windows session.


## Chunk 11B — `Offer`, `OfferLetterTemplate`, `OfferDeclineReason` (2026-09-21)

Three new entities (TIER0-CHUNK11B-SPEC.md §4):

- **`OfferLetterTemplate`** — Name/Subject/Body/Version, unique index on `Name` (same
  duplicate-name-is-a-mistake reasoning `EmailTemplate` already established in Chunk 9).
  `Version` is a plain `int` starting at 1, incremented on every `Update` by
  `OfferLetterTemplateService`, never decremented (Decision 7) — enough to answer "which version
  was this offer extended from" without real content-diffing/version-history browsing.
- **`OfferDeclineReason`** — a plain tenant catalog (Name, unique index) with no `StageKind`
  restriction the way Chunk 9's `OutcomeReason` has one, since a decline reason's domain is
  offers, not pipeline stages.
- **`Offer`** — the big one. `TicketId` FK, `OnDelete(Cascade)` (a real event — deleting the
  ticket takes its offers with it, same precedent every other ticket-scoped child row already
  uses). `OfferLetterTemplateId`/`OfferDeclineReasonId` FKs are both `OnDelete(SetNull)` — the
  same "protect the confirmed fact, not the convenience link" reasoning Chunks 9/10 both already
  used: `Offer.RenderedSubject`/`RenderedBody` already preserve the letter's actual content
  independent of the template row, and `Offer.DeclinedAt` already preserves the fact of the
  decline independent of the reason row.

  **`Token` gets a unique, PARTIAL index — `HasFilter("token IS NOT NULL")`** — not a plain unique
  index. Most `Offer` rows never reach `Extended` and therefore have a null `Token`; a plain
  unique index across a mostly-null column is still correct in Postgres (NULLs are never
  considered equal to each other by a unique index), but the filter is stated explicitly in
  `OfferConfiguration` so a future reader doesn't second-guess it or "fix" it into something else.
  Mirrors `InterviewSlotOffer.Token`'s uniqueness, adapted for a column that's usually null rather
  than always set.

**One implementation-time deviation from the spec's literal entity code, found and fixed during
implementation, not a spec/codebase contradiction requiring escalation:** the spec's §4 sketch for
`Offer.RenderedSubject`/`RenderedBody` has no `[MaxLength]`/`[MaxLengthUnbounded]` attribute, but
`Nullref.EFCore.Extensions.ContextBase.CreateMappings` throws
`ContextConfigurationException` at `OnModelCreating` time for any string property missing one —
confirmed by an actual failing test run before this was caught. Fixed by adding
`[MaxLengthUnbounded]` to both, the same "a rendered letter is arbitrary-length text" reasoning
`OfferLetterTemplate.Body` already uses. Every other field in the spec's `Offer` sketch already
carried the required attribute.

`TenantDataContext` gained three new `DbSet<T>` properties, doc-commented with which service
writes each one. The three new migrations (`offer`/`offer_letter_template`/`offer_decline_reason`)
have not yet been generated — see `src/AGENTS.md`'s "`dotnet ef` does NOT work from the Cowork VM"
section; same outstanding step every prior chunk's new schema has left for a Windows session.

## Chunk 13 — `Ticket.PortalToken`, two new `Company` booleans (2026-09-22)

**`Ticket.PortalToken`** (`[Required]`, `[MaxLength(64)]`, unique index via
`TicketConfiguration`) — the anonymous public status portal's lookup key
(TIER0-CHUNK13-SPEC.md §0 Decisions 2/4), same no-candidate-auth opaque-token pattern as
`InterviewSlotOffer.Token`/`Offer.Token`, generated once via `OpaqueTokenGenerator` (moved to
`Infrastructure` this chunk — see that project's `AGENTS.md`) at every Ticket-creation call
site: `TicketService.Create` (staff-created) and `AnonymousApplicationService.Submit`
(candidate-applied) — there are exactly two, confirmed by grepping for
`new TenantDataContext.Entity.Ticket` project-wide, not assumed from the spec's own §2 list
(which named only `TicketService.Create`; `AnonymousApplicationService.Submit`'s own direct
Ticket construction was found the hard way, via a `[Required]`-field `ValidationException`
on the full test run, not flagged by the spec itself — fixed the same way, not escalated,
since it's a mechanical consequence of adding a required column, not a decision to make).
**Known gap, explicitly flagged (Decision 4):** no backfill for `Ticket` rows that predate
this migration — this project has no production tenants yet. A tenant with pre-existing dev/
seed data will need those rows reseeded or backfilled with a one-off script before the portal
works for them.

**`Company.GuaranteedOutcomeNotificationEnabled`, `Company.ShowOutcomeReasonToCandidates`**
(both `[Required] bool`, default false) — same additive, opt-in, zero-behaviour-change-until-
set style `RequireOpeningsForJobs`/`RequireOpeningsForHires` (Chunk 4) already established,
confirmed by reading `Company.cs` in full before adding these (spec §2). The first gates
whether `GET /api/v1/tickets/ghosted` returns anything at all (off = always `[]`, zero query
cost); the second gates whether the public portal exposes `OutcomeReason.Name` for a
Rejected/Withdrawn ticket. See `Services.Core/AGENTS.md` for the exact ghosted definition.

The two new migrations for these three columns/index have not yet been generated — see
`src/AGENTS.md`'s "`dotnet ef` does NOT work from the Cowork VM" section; same outstanding
step every prior chunk's new schema has left for a Windows session. Unlike Chunk 12, this
chunk does have a schema change.

## Chunk 14 — `Candidate.ReferredByUserId` (2026-09-22)

**`Candidate.ReferredByUserId`** (`Guid?`, no FK, no `[Required]`) — set only by
`CandidateService.Refer` (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9), the referral endpoint's own
write. Null for every candidate not created via referral, including every existing row before
this migration. Bare `Guid?` with no relational integrity enforced at the schema level — same
established style as `TicketStageTransition.ActorUserId`, `Job.RecruiterUserId`,
`CandidateNote.AuthorUserId`, confirmed by re-reading `Candidate.cs` in full before adding this
column (spec §2).

**The migration for this column has not yet been generated** — see `src/AGENTS.md`'s "`dotnet ef`
does NOT work from the Cowork VM" section; same outstanding step every prior schema-changing
chunk has left for a Windows session (most recently Chunk 13). This chunk's application code was
written and tested against the EF Core InMemory provider, which needs no real migration to
exercise the new column — the migration itself is the only remaining step, on Windows.

## Chunk 16 — `StageTransition`, `TransitionRule`, `TransitionEffect` (2026-09-22)

Three new entities (TIER0-CHUNK16-SPEC.md §4), the storage half of the configurable workflow
engine — a config layer on top of Chunk 1's `Pipeline`/`PipelineStage`/`TicketStageTransition`,
not a replacement for it.

**`StageTransition`** — `PipelineId`, `FromStageId` (`Guid?`, null means "global": applies
regardless of the ticket's current stage), `ToStageId`, `Name`, `IsActive`. Configured via
`StageTransitionConfiguration.cs`:

- **Two filtered unique indexes, not one** — Postgres treats NULL as distinct in a plain unique
  index, so a single index on `(PipelineId, FromStageId, ToStageId)` would silently allow
  duplicate GLOBAL transitions (`FromStageId` null) into the same `ToStageId`, since Postgres
  never treats two NULLs as equal for uniqueness. `(PipelineId, FromStageId, ToStageId) WHERE
  from_stage_id IS NOT NULL` covers specific transitions; `(PipelineId, ToStageId) WHERE
  from_stage_id IS NULL` separately covers the global case. `WorkflowService.EnsureUnique`
  re-checks both rules in the service layer too, so a violation surfaces as a clean
  `ArgumentException` rather than a raw Postgres constraint error.
- A non-unique index on `ToStageId` (`MoveStage`/`GetAvailableTransitions` both filter on it).
- `Restrict` FKs on `FromStageId`/`ToStageId` (matches `TicketStageTransition`'s/`PipelineStage`'s
  own precedent — belt-and-suspenders, since stage deletion is already out of scope per
  `TIER0-CHUNK1-SPEC.md` §7), `Cascade` on `Pipeline`.

**`TransitionRule`** (`StageTransitionId`, `RuleKind`, `Phase`, `Config`, `Ordinal`, `Message`)
and **`TransitionEffect`** (`StageTransitionId`, `EffectKind`, `Config`, `Ordinal`) both
`Cascade`-delete off their parent `StageTransition` — deleting a transition, or any of its rules
or effects, never touches or requires touching a `TicketStageTransition` history row; the two are
unrelated tables.

**jsonb `Config` converter pattern** — `TransitionRule.Config`/`TransitionEffect.Config` are
mapped via `HasColumnType("jsonb")` + a `System.Text.Json` serialize/deserialize `HasConversion`
+ a `ValueComparer`, copying `SavedViewConfiguration`'s `FilterAst`/`FilterNode`
converter-and-comparer shape verbatim — still the only precedent for a converted-custom-model
jsonb column in this project (`TicketConfiguration.CustomFieldValues` converts a raw
`Dictionary<Guid, string?>`, not a converted model type, so it's a different case).

**Gotcha worth recording for a future chunk adding its own converted-model jsonb column:** a
plain reference-typed jsonb-payload model (`IModel`, not an entity) must be explicitly excluded
with `modelBuilder.Ignore<T>()` in `OnModelCreating`, the same way `FilterNode` already is — EF
Core otherwise tries to treat it as an entity type reachable via a navigation and throws
`Nullref.EFCore.Extensions.ContextConfigurationException` ("...is not declared on the context")
the moment any `TenantDataContext` is constructed. Session 1 added the entities, configurations
and converters for `TransitionRuleConfigModel`/`TransitionEffectConfigModel` but missed the two
`Ignore<T>()` calls; this broke **412 of 473** baseline tests (every test that constructs a
`TenantDataContext` at all, not just workflow ones) before a single line of Chunk 16 service code
ran. Fixed in Session 2 by adding `modelBuilder.Ignore<TransitionRuleConfigModel>()` /
`modelBuilder.Ignore<TransitionEffectConfigModel>()` immediately after the existing
`Ignore<FilterNode>()` line. **Any future chunk introducing its own converted-model jsonb config
class must add its own `Ignore<T>()` here too, or the whole test suite goes red on an error that
gives no hint the actual cause is a missing `Ignore<T>()`.**

## Chunk 17 — `AutomationRule`, `AutomationAction`, `AutomationRun`, `Company.AutomationsEnabled` (2026-09-23)

Three new entities (TIER0-CHUNK17-SPEC.md §4) — the storage half of "automation with curated
recipes" (`FEATURES.md` §5.4): a tenant-configured "when X happens, do Y" policy, evaluated
against the single ticket/candidate a trigger fired for.

**`AutomationRule`** — `Name` (150, `[IncludeFullTextSearch]` so `AutomationService.List`'s paged
search has something to match, added in Session 3 after Session 1 first wrote the entity),
`JobId` (`Guid?`, null = tenant-wide across every job/pipeline — the same "null = global"
convention `StageTransition.FromStageId` already established), `TriggerKind`
(`AutomationTriggerKindConstants`), `TriggerStageId` (`Guid?`, `TicketEnteredStage` only — null
means "any stage," ignored by every other trigger kind), `TriggerDays` (`int?`,
`DaysInStageAtLeast` (days in stage) and `AssignmentEndingInDays` (days left on the assignment, Chunk 54c) only; `SubmittalAwaitingFeedback` = 6 ignores it, Chunk 58b), `Condition` (`FilterNode?`, nullable), `IsActive`. `TriggerStageId`/
`TriggerDays` are plain nullable columns directly on the entity, not a shared jsonb config like
`TransitionRuleConfig` — there are only two trigger-specific scalars across six trigger kinds, so
a shared all-nullable jsonb blob would be one indirection with nothing to show for it. Neither is
a foreign key (same bare-`Guid` reasoning `SavedView.OwnerUserId` documents). Composite index
`(TriggerKind, TriggerStageId)`; a plain index on `JobId`.

**`Condition` reuses `TenantDataContext.Entity.FilterNode` exactly as `SavedView.FilterAst`
does** (CONVENTIONS.md A11) — the same Chunk 5 filter AST, evaluated against the one ticket the
trigger fired for. Unlike `SavedView.FilterAst`, "no condition configured" is a real, valid state
here (null = unconditional, every matching-trigger ticket fires), so unlike `SavedView.FilterAst`
this column is genuinely nullable, mapped via `builder.PropertyJson(x => x.Condition)`
(CONVENTIONS.md A12) rather than `PropertyJsonNeverNull`.

**`AutomationAction`** — ordered child of `AutomationRule` (`AutomationRuleId`, `ActionKind`
(`AutomationActionKindConstants`), `Config` (`AutomationActionConfig`, jsonb, required, via
`PropertyJsonNeverNull`), `Ordinal`). An action has no meaning without its parent rule and is
never independently referenced, so it `Cascade`-deletes with it — the same "config of config,
never independently referenced" reasoning `TransitionRule`/`TransitionEffect` already established
(Chunk 16). Index on `AutomationRuleId`.

**`AutomationRun`** — the per-execution audit/dedupe log (`FEATURES.md` §5.4 names this a
structural requirement: "why did this candidate get this email/move must be answerable").
`AutomationRuleId`, `TicketId` (`Guid?`, null only for a `CandidateCreated`/`TagApplied` firing —
those fire on `Candidate`, not `Ticket`), `CandidateId` (`Guid?`), `TriggerKind`, `TriggeredAt`
(also the `DaysInStageAtLeast` dedupe key — a firing is skipped when a run already exists for
`(AutomationRuleId, TicketId)` with `TriggeredAt >= Ticket.CurrentStageEnteredAt`),
`ConditionPassed`, `ActionResults` (`List<AutomationRunActionResult>`, jsonb, required, empty-list
default, via `PropertyJsonNeverNull`), `Error` (`MaxLength` 500, nullable — the batch-cap
rejection message or an unexpected pre-action-loop failure). `TriggeredAt` carries a bare
`[Indexed]` plus participates in the composite `(AutomationRuleId, TicketId, TriggeredAt)` index.
An `AutomationRun` has no independent meaning once its parent `AutomationRule` is gone — unlike
`TicketStageTransition` history, nothing outside this feature reads `AutomationRun` rows — so it
`Cascade`-deletes with its rule too.

**`AutomationActionConfig` / `AutomationRunActionResult` — the worked CONVENTIONS.md A11 example
this chunk adds.** Both are plain, `[ModelIgnore]`-attributed POCOs declared directly in this
project's own `Entity/` folder (`Entity/AutomationActionConfig.cs`,
`Entity/AutomationRunActionResult.cs`) — no base class, no validation — following `FilterNode.cs`/
`TransitionEffectConfig.cs`'s exact shape. `[ModelIgnore]` means `ApplyIgnoreConfigurations`
(already called in `OnModelCreating`) excludes them from entity discovery automatically; per A15,
no manual `modelBuilder.Ignore<T>()` call was needed for either (unlike the hand-rolled-converter
era documented in the Chunk 16 section above, both of this chunk's jsonb payload types were
written straight against the current `PropertyJson`/`PropertyJsonNeverNull` + `[ModelIgnore]`
helpers, so there was no gotcha to rediscover here). Their wire-facing counterparts —
`Nullref.HireHub.Infrastructure.AutomationActionConfigModel` and `Services.Core`'s
`AutomationRunActionResultModel` — are `*Model`-suffixed types living outside this project
entirely (Infrastructure and a feature's own `Models/` folder, respectively), never referenced
from an entity property; `AutomationService`'s own `Utilities/Extensions.cs`
`ToModel()`/`ToEntity()` pair converts between the two families at the service boundary, in
memory, never inside an `IQueryable` projection EF would have to translate. `AutomationActionConfig`
is one shared, all-nullable-fields class covering every field any of the six
`AutomationActionKindConstants` members read (`EmailTemplateId`, `CustomFieldId`, `Value`,
`TargetStageId`) — not a discriminated union per action kind.

**`Company.AutomationsEnabled`** — one new `bool` column (default `false`), the tenant-wide
automation kill switch (§0 Decision 15b): every existing/newly-provisioned tenant sees zero
automation behavior — no rule ever fires, the polling background service skips the tenant
entirely — until it explicitly opts in. Inserted after `ShowOutcomeReasonToCandidates`, the same
opt-in-boolean shape as this entity's other flags.

**FK delete behaviors, as configured in the three `Configuration/Automation*Configuration.cs`
files:** `AutomationRule.Job` → `Restrict` (Job deletion is not forbidden the way `PipelineStage`
deletion is, so this forces whoever deletes a Job to explicitly decide what happens to a rule
scoped to it, rather than silently orphaning or silently tenant-widening the rule);
`AutomationRule → AutomationAction` and `AutomationRun → AutomationRule` → `Cascade`;
`AutomationRun.Ticket`/`AutomationRun.Candidate` → `Restrict`. **As generated in the real EF
migration (Session 6, `AddAutomation`), every one of these FKs comes out `ReferentialAction.Restrict`
regardless of the fluent `Cascade` config above** — the same pre-existing, repo-wide
`TenantContextBase<Guid>.OnModelCreating`-base-call issue first documented in `PROGRESS.md`'s
"Chunk 16 follow-up" entry (2026-09-22), out of this chunk's scope to fix, and not specific to
this chunk's own entity configuration.

**Migration:** `AddAutomation` (2026-09-23) — generated successfully from this Cowork VM per
Decision 16's recipe (`dotnet restore --configfile ~/hhbuild/nuget.linux.config` in the
Migrations project cleared a stale Windows-path `obj/project.assets.json`, then `dotnet ef
migrations add AddAutomation -p . -s . --context TenantMigrationContext` succeeded on the first
try) — creates `automation_rule`/`automation_action`/`automation_run` and adds
`company.automations_enabled boolean not null default false`, confirmed directly in the generated
`Up()`. See `PROGRESS.md`'s Session 6 entry for the full command transcript.

## Chunk 18 — `Company.SlaAlertingEnabled` (2026-09-23)

One new column (TIER0-CHUNK18-SPEC.md §3, §0 Decision 15/19): `SlaAlertingEnabled` (`bool`,
`[Required]`, default `false`), inserted immediately after `AutomationsEnabled` in `Company.cs`.
Migration `AddSlaAlerting` (`20260923110448`) adds `company.sla_alerting_enabled boolean not null
default false` — confirmed directly in the generated `Up()`, no new tables, no other column
touched.

**Deliberately independent of `Company.AutomationsEnabled` — not a reuse of that flag, and not a
second condition layered on top of it.** Both are tenant-wide opt-in kill switches living on the
same entity, added one chunk apart, and it would be easy for a future session to assume they
should collapse into one "automation stuff" toggle or that one gates the other. They don't, and
must not: `AutomationsEnabled` (Chunk 17) gates an engine that can take real, candidate-facing
actions at scale — auto-send an email, auto-move a stage, auto-reject — the "highest-risk feature
in the product" per `FEATURES.md`, which is exactly why it got its own `ManageAutomations`
permission rather than reusing an existing one. `SlaAlertingEnabled` (this chunk) can only ever
email internal staff a read-only status digest; it never writes a `Ticket`, a `Candidate`, or a
`TicketEmail` row, and needs no new permission at all (`PermissionConstants`'s highest value stays
`44`, per Decision 17). Bundling the two switches would force a tenant who wants only the
lower-risk nightly nudge to also opt into the higher-risk action engine, or vice versa — a real
product regression, not a simplification. `StaleCandidateAlertService`
(`Services.Core/AGENTS.md`) checks `SlaAlertingEnabled` on its own, as its first line, and
`AutomationPollingBackgroundService`'s SLA loop (`RestApi/AGENTS.md`) never touches
`AutomationsEnabled` at all.

**Unlike `AutomationsEnabled` itself, `SlaAlertingEnabled` is actually toggleable end-to-end from
the moment it ships** — wired through `CompanyModel`/`UpdateCompanyModel`/`CompanyService.Create`/
`Update` in the same commit that added the column (`Services.Core/AGENTS.md`), not left exposed
only on the entity. `Company.AutomationsEnabled` (Chunk 17) shipped with no such wiring — a real,
already-flagged gap in Chunk 17's own implementation (Decision 15's finding) that remains open;
this chunk does not fix that gap, only avoids repeating it for its own new flag.

## Chunk 19 — `JobKickoff` (2026-09-23)

One new entity (TIER0-CHUNK19-SPEC.md §3): the "objectives + qualifications, agreed by HM +
recruiter + coordinator" artifact `FEATURES.md` §5.1's structured-hiring-chain diagram nests
everything else under — the one piece Chunk 11 deliberately left unbuilt (its own §0 Decision 2),
closed here as its own narrow, additive chunk. Nothing else in this codebase reads it or depends
on it existing or being signed off (Decision 2 — non-blocking, see `Services.Core/AGENTS.md`).

**`JobKickoff`** — `JobId` (`[Required]`, **`[Indexed(isUnique: true)]` directly on the property**,
per Amendment A14, the same 1:1-with-`Job` shape `Scorecard.cs`'s own `(JobId)` unique index
already establishes — schema-enforcing at most one `JobKickoff` per `Job`, Decision 1);
`Objectives`/`Qualifications` (`[Required][MaxLengthUnbounded]`, matching `Job.Description`'s own
unbounded-text shape — deliberately two new, separate fields, not a reuse of `Job.Description`,
which is a different, candidate-facing artifact with its own edit path, Decision 8); and three
fixed, named nullable column-pairs — `HiringManagerApprovedAt`/`HiringManagerApprovedByUserId`,
`RecruiterApprovedAt`/`RecruiterApprovedByUserId`, `CoordinatorApprovedAt`/
`CoordinatorApprovedByUserId` — a closed, system-wide-fixed set of exactly three parties
(Decision 3), not a child table: `FEATURES.md` names exactly HM/recruiter/coordinator by name, a
set that will never grow without `FEATURES.md` itself changing, so a `JobKickoffApproval` child
table was considered and rejected as pure ceremony for a set with no "list of approvals" query
anyone needs. The three `...ApprovedByUserId` fields are bare `Guid?`, no FK — the same
denormalized-actor-reference shape `Opening.ApprovedByUserId`/`TicketStageTransition.ActorUserId`/
`ScorecardSubmission.InterviewerUserId` already use throughout this codebase. `IsFullySignedOff`
(all three `...ApprovedAt` non-null) is computed on the `Services.Core` model, not stored here — no
`Status` enum, since there's no transition side-effect beyond setting the field itself.

**`JobKickoffConfiguration`** — no `ToTable(...)` call (A13, snake_case already yields
`job_kickoff`); `HasOne(x => x.Job).WithMany().HasForeignKey(x => x.JobId)
.OnDelete(DeleteBehavior.Cascade)`, matching `ScorecardConfiguration`'s own FK style exactly
(confirmed by reading it directly before writing this, per the spec's own instruction) — a `Job`
is never hard-deleted anywhere in this codebase (every prior chunk's own "closed/cancelled, not
deleted" pattern), so this is a **defensive default, not a live concern**: nothing in the current
system will ever actually trigger this cascade.

**FK came out `Restrict`, not the configured `Cascade`, in the generated migration — reported
plainly, not re-investigated.** As generated in the real `AddJobKickoff` migration's `Up()`:
`table.ForeignKey(name: "fk_job_kickoff_job_job_id", ..., onDelete: ReferentialAction.Restrict);`,
despite `JobKickoffConfiguration.Configure()` calling `.OnDelete(DeleteBehavior.Cascade)`
explicitly. This is the same pre-existing, repo-wide `TenantContextBase<Guid>.OnModelCreating`
-base-call issue first documented in `PROGRESS.md`'s "Chunk 16 follow-up" entry (2026-09-22) and
already reconfirmed for `AutomationRule`/`AutomationRun` (Chunk 17, see this file's own Chunk 17
section above) and every migration since — Session 1 found it here too, factually, and did not
investigate or attempt to work around it, per this chunk's own instruction. Since `Job` is never
hard-deleted in practice (see above), the discrepancy between the configured `Cascade` and the
actual `Restrict` behavior has no live consequence today — a defensive default whose actual
enforced behavior happens to be stricter than intended, not looser.

**Unique `(job_id)` index confirmed directly in the generated migration**, not just the C#
attribute: `migrationBuilder.CreateIndex(name: "ix_job_kickoff_job_id", table: "job_kickoff",
column: "job_id", unique: true);` — exactly the schema-enforced 1:1 Decision 1 calls for.

**Migration:** `AddJobKickoff` (`20260923142618`) — generated successfully from the Cowork Linux VM
on the first attempt after registering the new `DbSet<JobKickoff>` on `TenantDataContext` (not
explicitly called out in the spec's own §3 code sketch, which only quoted the entity class, but
required — the first `dotnet ef migrations add` attempt failed outright, "the entity type ...
JobKickoff is not declared on the context," until this was added, the same registration every
other entity in this file already needs).

## Chunk 21 — `LegalHold`, `RetentionPolicy`, `JobPostingSnapshot`, `Ticket` tombstone (2026-09-23/24)

`TIER0-CHUNK21-SPEC.md` §3–§5 — record-keeping, holds, and retention (`FEATURES.md` §8.2):

- **`Ticket`** — three new columns, `IsDeleted`/`DeletedAt`/`DeletedByUserId`, plus this
  codebase's first `HasQueryFilter(x => !x.IsDeleted)`. Replaces what used to be a real,
  cascading hard delete (`TicketService.Delete`, rewritten in Session 2 — see
  `Services.Core/AGENTS.md`'s Chunk 21 section for the full "why" and the two real defects found
  along the way). `IsDeleted` also carries `[Indexed]` (CONVENTIONS.md A14) since the purge
  worker's own eligibility query filters on it directly.
- **`LegalHold`** (new entity) — `Scope` (`LegalHoldScopeConstants{Ticket=0,Job=1}`), `ScopeId`,
  `OpenedAt`/`OpenedByUserId`, `MatterRef`, `ClosedAt?`/`ClosedByUserId?`. Deliberately no FK on
  `ScopeId` — polymorphic by design, same pattern `AuditEntry.SubjectType`/`SubjectId` already
  uses in this codebase, confirmed before reuse rather than assumed.
- **`RetentionPolicy`** (new entity) — reuses `JobRecruiterHistory`'s effective-dated
  `ValidFrom`/`ValidTo` shape verbatim (Session 0 confirmed this was still the real, current
  shape before Session 1 copied it), keyed on a new `RecordClassConstants{TicketApplicationRecord=0}`
  grouping enum, with the same `HasIndex(x => x.RecordClass).IsUnique().HasFilter("valid_to IS NULL")`
  filtered-index CONVENTIONS.md A14 exception `JobRecruiterHistory`/`CandidateSourceHistory`
  already use — now a third documented instance of that exception, not a new one.
- **`JobPostingSnapshot`** (new entity) — `JobId`, `Title`, `Description`, `Location`,
  `CapturedAt`. FK to `Job` is `Restrict` — a defensive default, not a live concern: `Job` is
  never hard-deleted anywhere in this codebase (every prior chunk's own "closed/cancelled, not
  deleted" pattern), same reasoning `JobKickoff`'s own FK above already documents.
- **`Company.RetentionPurgeEnabled`** — new boolean kill switch, default `false`, independent of
  every other `Company` flag (`AutomationsEnabled`/`SlaAlertingEnabled`/etc.), exposed
  end-to-end through `CompanyModel`/`UpdateCompanyModel` from the start.
- **`PermissionConstants.ManageRecordRetention = 45`** and **`AuditSubjectTypeConstants.LegalHold
  = 5`/`RetentionPolicy = 6`** — declared in `DataStorage.Domain.Types/Constants.cs`, this file's
  established doc-home for that project's enums regardless of where they're physically declared
  (see the Chunk 17 location-correction note elsewhere in this file).

**Migration:** `AddRecordKeeping` — generated cleanly on the first attempt from the Cowork Linux
VM. No FK-Restrict-vs-configured-Cascade discrepancy on any of this chunk's own new tables (none
of the three new entities has an FK the base-class override would touch other than
`JobPostingSnapshot`'s own already-`Restrict`-by-design one above) — the FK-override bug's much
larger, newly-confirmed *runtime* scope this chunk uncovered is entirely about pre-existing FKs
onto `Ticket` (`Offer`/`TicketEmail`/`InterviewPanel`/`InterviewSlotOffer`/`AutomationRun`/etc.),
not anything this migration itself adds — see `Services.Core/AGENTS.md`'s Chunk 21 section for
the full account of that finding and its fix.


## Chunk 22 — `SpamBlocklistEntry`, `AuditEntry.IpAddress` index, `Ticket`/`Candidate`/`Company` application-integrity columns (2026-09-24)

`TIER0-CHUNK22-SPEC.md` §3–§5 (`FEATURES.md` §5.10) — the schema half of application integrity:
duplicate detection, velocity/IP/email-domain signals, an admin spam blocklist, and a
data-model-only slot for optional third-party ID verification.

**Two real, verified findings that supplied this chunk's entire velocity/IP data source and
uncovered a pre-existing bug, both confirmed against the real source before any code was written
(Decisions 2/3):**
1. `IUserContextService.IpAddress` is already captured on every request, including every
   anonymous one (`UserContextMiddleware.cs`'s `userContext.IpAddress =
   context.Connection.RemoteIpAddress?.ToString();` runs unconditionally, before `_next(context)`),
   and `AuditService.Log` already stamps `entry.IpAddress` off it on every entry it writes. Because
   `AnonymousApplicationService.Submit` already called `IAuditService.Log` for both the `Candidate`
   and `Ticket` creates on every successful public application, **every public application ever
   submitted already had its submitting IP sitting in `AuditEntry`, with zero new capture code** —
   this chunk's IP-velocity signal (`Services.Core/AGENTS.md`) is a new *query* against
   already-flowing data, not a new capture mechanism.
2. This codebase's existing "409-shaped" duplicate-application rejection was not actually a 409 —
   `AnonymousApplicationService.Submit` threw a plain `InvalidOperationException` for a live-ticket
   match, and no exception-handling middleware exists anywhere in `RestApi` to turn that into
   anything but an unhandled-exception 500. See `RestApi/AGENTS.md`'s Chunk 22 section for the
   fix and its correction to `TIER0-CHUNK7-SPEC.md`'s own documented behavior — recorded there
   since it's a REST-layer/HTTP-status finding, not a schema one.

**`AuditEntry.IpAddress`** — gained a plain `[Indexed]` (CONVENTIONS.md A14), no other change to
this entity. `IpAddress` carried no index before this chunk (only `SequenceNumber`,
`(SubjectType, SubjectId)`, and `OccurredAt` did) — warranted because
`ApplicationIntegrityService.EvaluateHeuristics`' IP-velocity check (`Services.Core/AGENTS.md`) is
the first consumer that needs "every row with this exact IP, recently" to be fast.

**`Ticket`** — two new columns, alongside the Chunk 21 tombstone columns: `IntegrityFlagged`
(`bool`, `[Required]`, default `false`) and `IntegrityFlagReason` (`string?`, `[MaxLength(500)]`).
Set exactly once, only by `AnonymousApplicationService.Submit`, never touched again afterward —
the same one-time-set-at-creation discipline `Ticket.PortalToken` already established. Never set
by `TicketService.Create`/`Update` (the internal, staff-facing path) — blocklist/heuristic
enforcement lives only in the anonymous public-application path, never the internal one
(Decision 10). Purely informational: nothing in this codebase reads it except a recruiter looking
at the board/list (`TicketListQueryModel.IntegrityFlagged`, `Services.Core/AGENTS.md`).

**`Candidate.IdentityVerificationStatus`** — one new nullable column,
`IdentityVerificationStatusConstants?` (value enum, `Infrastructure/AGENTS.md`). `null` means
"never requested" — every existing `Candidate`, and every new one created while
`Company.IdentityVerificationEnabled` is `false`. Set only by `AnonymousApplicationService.Submit`,
only for a newly-created `Candidate`, only when the tenant has opted in — a returning candidate's
later application never re-evaluates this field (identity doesn't change per application).

**`Company.IdentityVerificationEnabled`** — one new boolean, `[Required]`, default `false`,
following the exact doc-comment style of the other kill-switch booleans
(`AutomationsEnabled`/`SlaAlertingEnabled`/`RetentionPurgeEnabled`) — independent of all of them,
its own dedicated toggle (Decision 16), not folded into the "no kill switch needed" reasoning
below. Exposed through `CompanyModel`/`UpdateCompanyModel`/`CompanyService.Create`/`Update` from
the start (`Services.Core/AGENTS.md`), following `TIER0-CHUNK18/21-SPEC.md`'s own corrective —
never repeating `AutomationsEnabled`'s original ship-without-exposure mistake.

**Deliberately no new `Company` kill switch for the blocklist or the heuristics** (Decision 7) —
reasoned explicitly, not an oversight: the admin blocklist starts empty on every tenant (the same
"empty catalog is the off state" shape `OutcomeReason`/`EmailTemplate` already use) and does
nothing until an admin populates it; the velocity/duplicate heuristics never block anything, only
set an informational flag (Decision 9), so there is no consequential blast radius a tenant needs
to consent to. `IdentityVerificationEnabled` is the one mechanism here shaped like a real,
consequential external call once a real vendor is wired in, which is why it alone gets a toggle.

**`SpamBlocklistEntry`** (new entity) — `Type` (`SpamBlocklistEntryTypeConstants{Email,
EmailDomain, IpAddress}`, value enum, `Infrastructure/AGENTS.md`), `Value` (`[MaxLength(300)]`,
normalized to lowercase at write time by `ApplicationIntegrityService.AddBlocklistEntry`), `Notes`
(`[MaxLength(500)]`, optional free-text context for whoever added the entry), `AddedByUserId`.
Mirrors `OutcomeReason`'s own catalog shape exactly (confirmed by reading `OutcomeReason.cs`
directly first): `AuditableEntityBase`, `[PrimaryKeyExtended(clustered: false)]` Guid `Id`, a
composite index on `(Type, Value)` via two `[Indexed(name: "SpamBlocklistEntryTypeValue",
columnIndex: 0/1, isUnique: true)]` attributes. No `IEntityTypeConfiguration<T>` file needed — no
FK, unlike `OutcomeReason`'s `DefaultEmailTemplate` link.

**The `(Type, Value)` composite index came out non-unique in the generated migration/model
snapshot, despite `isUnique: true` on both `[Indexed]` attributes — the same pre-existing
`Nullref.EFCore.Extensions` composite-index limitation already documented for `JobCustomField`'s
own `(JobId, CustomFieldId)`/`(JobId, DisplayOrder)` indexes (the "Chunk 16 follow-up"
`PROGRESS.md` entry) — reported factually, not re-investigated or worked around, per that same
precedent.** Uniqueness is enforced instead at the service write path
(`ApplicationIntegrityService.AddBlocklistEntry`, `DuplicateSpamBlocklistEntryException`,
`Services.Core/AGENTS.md`), which is standard practice regardless of the DB-level gap, and which
also has to hold for the EF Core InMemory provider this test suite runs on, which does not enforce
a unique index at all.

**`PermissionConstants.ManageApplicationIntegrity = 46`** — see `Infrastructure/AGENTS.md`.
**`AuditSubjectTypeConstants.ApplicationIntegrityBlock = 7`** — additive, no existing member
renumbered; see `Services.Core/AGENTS.md`'s Chunk 22 section for how it's used
(`IAuditService.Log` on a blocklist/duplicate rejection, `SubjectId = Guid.Empty`).

**Migrations:** two, additive — `AddApplicationIntegrity` (Session 1: `spam_blocklist_entry`
table, `company.identity_verification_enabled`, `candidate.identity_verification_status`) and
`AddApplicationIntegrityAudit` (Session 2: `ticket.integrity_flagged`/`integrity_flag_reason`,
`ix_audit_entry_ip_address`) — two small migrations rather than one combined one, since Session 1
had already run and committed its own before the lead session folded the remaining three schema
items into Session 2's scope (`PROGRESS.md`'s "Lead session: resolving Chunk 22 Session 1's
scope-deviation question" entry). Both generated cleanly from the Cowork Linux VM on the first
attempt (`TIER0-CHUNK17-SPEC.md` Decision 16's fix). No existing table's shape changed beyond
these additive columns/index; no data migration needed.

**Known Gap, recorded here per `TIER0-CHUNK22-SPEC.md` §1:** no fuzzy/approximate name matching
exists in this schema or anywhere in this solution (Decision 4/19) — duplicate detection is
exact-match-on-(candidate,job) plus phone reuse only, never a name-similarity heuristic.


## Chunk 23 — `Job`/`JobPostingSnapshot` `CompensationRange` columns, `Company.RequireCompensationRangeForPosting` (2026-09-24)

`TIER0-CHUNK23-SPEC.md` §4 (`FEATURES.md` §8.5) — pay transparency: a structured, always-optional
compensation range on a job posting, plus one tenant-operated opt-in enforcement mechanism. No
jurisdiction rules engine of any kind is built this chunk — see this chunk's own verified finding
below, load-bearing for every design call it makes.

**This chunk's own verified finding (Decisions 1–3): this schema has no structured
location/jurisdiction concept anywhere, on any entity.** A fresh grep across every `.cs` file in
`src/` for `Country`/`State`/`Region`/`CountryCode`/`StateCode`/`Jurisdiction` turned up nothing
beyond unrelated English words ("state machine"), doc-comment references to a future, unbuilt
concept, and the one existing `RetentionPolicy.Jurisdiction` (`TIER0-CHUNK21-SPEC.md`) — a plain,
captured-but-unmatched string with its own doc comment already stating "no jurisdiction rules
engine exists in this codebase." `Job.Location` is, and has always been, free text
(`TIER0-CHUNK6-SPEC.md`'s own "no normalized Location entity" decision); `Company`/`Candidate`
carry no location field at all. With nothing real to key an automated mandatory-vs-optional
disclosure determination off, `FEATURES.md` §8.5's own "jurisdiction engine deciding when it's
mandatory" is declined outright, not narrowed or half-built — the same "captured, not matched"
restraint `RetentionPolicy.Jurisdiction` already established, taken one step further here since
this chunk doesn't even add a second free-text field with nothing to eventually match it against.

**`Job`** — four new nullable columns, alongside `Description`/`Location`: `CompensationMin`/
`CompensationMax` (`decimal?`), `CompensationCurrency` (`string?`, new
`MaxLengthValues.CompensationCurrency = 3`), `CompensationPeriod`
(`CompensationPeriodConstants?`, `Infrastructure/AGENTS.md`). All four are set together or left
null together — enforced at the model layer
(`CreateJobModel`/`UpdateJobModel.Validate()`, `Services.Core/AGENTS.md`), never partially
persisted. No `[Indexed]` — this chunk adds no compensation-based search/filter anywhere
(Decision 13). No `JobConfiguration.cs` change needed — a plain scalar column has nothing to
configure (no FK, no jsonb, no index).

**`JobPostingSnapshot`** (`TIER0-CHUNK21-SPEC.md`'s "job posting as it appeared" artifact) — the
same four columns, mirrored verbatim, captured on every `Posted` `JobEvent` alongside the existing
`Title`/`Description`/`Location` capture (`JobService.RecordEvent`, `Services.Core/AGENTS.md`).
`FEATURES.md` §8.2's own "the job posting as it appeared" would be incomplete evidence of a
compliance-relevant fact once a posted salary range exists — a future pay-equity charge asking
"what range did this posting actually advertise on this date" needs exactly this snapshot to
answer. No change to this entity's own append-only, never-updated discipline.

**`Company.RequireCompensationRangeForPosting`** — one new boolean, `[Required]`, default
`false`, added immediately after `RequireOpeningsForHires`, following its and
`RequireOpeningsForJobs`'s exact doc-comment style and shape (`TIER0-CHUNK4-SPEC.md`). The one
enforcement mechanism this chunk provides: when `true`, `JobService.RecordEvent` rejects a
`Posted` event on a `Job` whose four compensation fields aren't all set. Exposed through
`CompanyModel`/`UpdateCompanyModel`/`CompanyService.Create`/`Update`/`ToModel()` from the start —
per every prior chunk's own corrective, never repeating `AutomationsEnabled`'s original
ship-without-exposure mistake.

**Deliberately no `ViewCompensation`-style permission gate on `Job`'s own compensation
fields** (Decision 9) — an explicit, reasoned contrast with `Offer.CompensationAmount`/
`CompensationCurrency`'s existing `ViewCompensation` gate (`TIER0-CHUNK11B-SPEC.md`).
`Offer.CompensationAmount` is one specific candidate's negotiated, not-yet-public pay; `Job`'s
compensation range is the categorical opposite by design — it is shown to every anonymous visitor
of the public career site the instant the job is posted (`Services.Core/AGENTS.md`'s
`PublicCareerSiteService`), so gating its internal visibility would make it *more* restricted
internally than it already is externally to the entire public internet. Any staff member who can
already see a `Job` sees its compensation range too, with no additional check.

**No EF owned-type/value-object `CompensationRange` type** (Decision 5) — four flat columns,
matching `Offer.CompensationAmount`/`CompensationCurrency`'s own established shape, the closest
real precedent for "structured money data on an entity" anywhere in this solution. Re-grepped for
`OwnsOne`/`ComplexProperty` across the whole solution before choosing this shape: zero matches
anywhere to reuse instead.

**No ISO 4217 currency-code validation** (Decision 14, Known Gap) — `CompensationCurrency` is
validated only by shape (exactly 3 characters), matching `Offer.CompensationCurrency`'s own
pre-existing, equally permissive bar (`SaveOfferModel.Validate` checks only non-empty, no length
check at all). No currency-list package exists anywhere in this solution's local feed to validate
against more strictly.

**Migration:** `AddCompensationRange` — generated cleanly on the first attempt from the Cowork
Linux VM (`TIER0-CHUNK17-SPEC.md` Decision 16's fix). Nine additive columns total:
`job.compensation_min`/`compensation_max`/`compensation_currency`/`compensation_period`,
`job_posting_snapshot.compensation_min`/`compensation_max`/`compensation_currency`/
`compensation_period` (all nullable), and `company.require_compensation_range_for_posting`
(`boolean NOT NULL DEFAULT false`). No existing table's shape changes beyond these; no data
migration needed.

**Known Gaps, recorded here per `TIER0-CHUNK23-SPEC.md` §1 (not silently dropped):** no
jurisdiction engine exists anywhere, and this chunk deliberately declines to build one (see this
chunk's own verified finding above) — a tenant with postings across multiple real-world
jurisdictions with different disclosure mandates has no automated help distinguishing which of its
own postings must carry a range; `Company.RequireCompensationRangeForPosting` is tenant-wide,
all-or-nothing, the same scope limitation `TIER0-CHUNK21-SPEC.md`'s own tenant-wide
`RetentionPolicy` duration already accepted for the identical reason. No ISO 4217 currency-code
validation (above). No compensation-based search/filter/sort anywhere (Decision 13).
`RequireCompensationRangeForPosting` only ever blocks a future `Posted` transition, never
retroactively requires or backfills a range on any `Job` already posted before a tenant opts in.

See `Services.Core/AGENTS.md` for `JobService`'s enforcement/snapshot-capture logic and the
`CreateJobModel`/`UpdateJobModel.Validate()` all-four-or-none rule, `RestApi/AGENTS.md` for the
(nonexistent) route changes and the Indeed feed's new `<salary>` element, `Infrastructure/AGENTS.md`
for `CompensationPeriodConstants`, and `Website/AGENTS.md` for the design notes.

## Chunk 26 — `Company.Address` (2026-09-24)

One new column: `Address` (`string?`, `[MaxLengthUnbounded]`, no `MaxLengthValues` entry — same
shape and reasoning as `CareerSiteDescription`), inserted immediately after `Website` in
`Company.cs`. Unbounded rather than a fixed `[MaxLength]` because the Angular Company-settings
form binds it to a multi-line `<textarea rows="3">`, not a short single-line input — the same
"textarea, not a text box" precedent `CareerSiteDescription` already established, not a fresh
design call. No `CompanyConfiguration.cs` change — confirmed still an empty `Configure()` method
before assuming so, consistent with every other optional string column on `Company`
(`Website`/`LogoUrl`/`PrimaryColorHex`/`Headline`/`CareerSiteDescription`), none of which need
explicit Fluent configuration either.

**Closes a real, previously-flagged frontend/backend gap, not new functionality.** Chunk 24 and
Chunk 25's own `PROGRESS.md` entries (2026-09-24) both found and explicitly declined to fix,
as out of their own scope, that the Angular form's Address field
(`shared/models/company.ts`'s `address?: string`) had no matching backend property anywhere —
whatever a user typed into it was silently dropped on save and never returned by `GET`. This
chunk is that fix, wired end-to-end: entity → `CompanyModel`/`UpdateCompanyModel` → `CompanyService
.Create`/`Update` (both, not just one — see `Services.Core/AGENTS.md` for why that distinction
matters here) → `Extensions.ToModel()`.

**Migration:** `AddCompanyAddress` — generated cleanly from the Cowork Linux VM
(`TIER0-CHUNK17-SPEC.md` Decision 16's fix). One additive column:
`company.address text NULL, collation hirehub_ci` — confirmed directly in the generated `Up()`,
same shape as `career_site_description`'s own column (no `maxLength` argument, matching its
unbounded type), no other table or column touched.

## 2026-09-26 — `AuditEntry.SequenceNumber` needs `[DatabaseGenerated(Identity)]`

Found by running the new MockData seeder against a real Postgres. `ContextBase.CreateMappings`
(Nullref.EFCore.Extensions, still true in 2026.926.1935) calls `ValueGeneratedNever()` on every
non-key property that lacks `[DatabaseGenerated(DatabaseGeneratedOption.Identity)]`, which silently
overrode the fluent `UseIdentityAlwaysColumn()`. EF then inserted `SequenceNumber = 0` into a
`GENERATED ALWAYS` column and Postgres rejected it (42804/428C9). **Every audited write failed on a
real database** (candidate create, ticket delete, e-mail send, offer approve, ...). The InMemory
provider never noticed. The attribute fixes it without a model/migration change
(`has-pending-model-changes`: none). Rule: any store-generated non-key column needs that attribute,
not just fluent configuration.

## Messaging entities

`Party` (exclusive arc: `StaffUserId` xor `CandidateEmail`, unique filtered indexes), `Conversation`
(`TicketId` bare Guid, denormalised `LastMessageTimestamp`/`LastMessagePreview`),
`ConversationParticipant` (per-participant `LastReadTimestamp`, `IsArchived`, `LastNotifiedTimestamp`;
unique (ConversationId, PartyId)), `Message` (soft delete; index (ConversationId, SentTimestamp)).
All FKs Restrict. Migration `20260929160000_AddMessaging` and the snapshot were hand-written
(not generated); `dotnet ef migrations has-pending-model-changes` reports none, and the migration
was applied to a scratch Postgres 16 (tables and indexes exist; a hand-created DB needs
`create collation hirehub_ci (provider=icu, locale='und-u-ks-level2', deterministic=false)` first).

## Job: copied job-board fields (2026-09-29)

`Job` carries a small, all-optional set of fields for jobs copied one-way from the child boards
(northwindtherapy, harborsidenursing, locumbridge, summit-physicians): `ExternalId` (the board's job key, free
text; since 46c unique per (client, external id), see below), `Specialty` and `Facility`
(plain strings; since Chunk 57a `Facility` is the display text of the `FacilityId` record when one is set, see the end of this file), `Summary`, `EmploymentType` (string), `StartDate`, `DurationWeeks`,
`Shift`. Pay reuses the existing `CompensationMin/Max/Currency/Period`; `CompensationPeriodConstants`
gained `Weekly = 2` and `Daily = 3`. These fields are settable on `CreateJobModel` only. `UpdateJobModel`
deliberately omits them because `JobService.Update` is a full replace and the job form would wipe them.
Migration `20260929195523_ExpandJobForBoardData` was generated with dotnet-ef and reformatted.

## `IntegrationClient` (Chunk 46b, 2026-09-30)

New `IntegrationClient : AuditableEntityBase` (`Entity/IntegrationClient.cs`, `DbSet<IntegrationClient> IntegrationClient`,
`Configuration/IntegrationClientConfiguration.cs`): an outside system (job board, partner) that talks to the tenant through the IntegrationApi.
Columns: `Name` (150, required), `Slug` (50, required, **unique** through a fluent index because `[Indexed(isUnique)]` is unreliable here),
`SourceLabel` (100, required), `IsActive` (the kill switch, default true), `DefaultPipelineId` (Guid?, FK `Pipeline`, `Restrict`),
`DefaultRecruiterUserId` (Guid?, deliberately no FK, like `Job.RecruiterUserId`), `Description` (500). The slug never changes after
creation (enforced by `IntegrationClientService`, not by the database). The client's tokens are in the ADMIN database
(`ApiToken.IntegrationClientId`, no FK), so nothing here references them. Nothing deletes a client (deactivate instead); if a delete is ever
added it must also decide what happens to tokens bound to it. Migration `20260930100000_AddIntegrationClient` (see the Migrations project).
`CanReadPostings` (bool, default false, added in 46c) is the per-client opt-in for `/postings`. `Job.IntegrationClientId` (46c) and later `Ticket`/`ExternalReference` columns (46d-e) are FKs to this table.

## Job: integration ownership (Chunk 46c, 2026-09-30)

`Job.IntegrationClientId` (Guid?, FK `IntegrationClient`, `Restrict`, navigation `IntegrationClient`): null means HireHub created the job, non-null means the
client owns it (its content, status and posting come from `PUT /jobs`). `Job.SourceUpdatedAt` (DateTime?, the client's own timestamp, used to ignore stale
pushes) and `Job.ExternalUrl` (2000, where candidates apply when the job is applied for off HireHub). `ExternalId` is now `UseCollation("C")`
(case-sensitive; a custom collation cannot be set on an index, so it is on the column) and its unique index is `(IntegrationClientId, ExternalId)`
`AreNullsDistinct(false)` filtered `external_id IS NOT NULL`, so native jobs keep one job per external id and two clients may reuse an id. New index on
`ModifiedTimestamp` for the change feeds. `IntegrationClient.CanReadPostings`. Migration `20260930110000_AddJobIntegrationOwnership`.

## Chunk 46d — `ExternalReference` and `AuditEntry` actor columns (2026-09-30)

`ExternalReference` (`Entity/ExternalReference.cs`, `Configuration/ExternalReferenceConfiguration.cs`): `IntegrationClientId` (FK `Restrict`), `EntityType`
(`ExternalEntityTypeConstants`: Candidate=0, Application=1), `ExternalId` (100, `UseCollation("C")`, case-sensitive), `LocalId` (no FK, points at a different table per type),
`SourceUpdatedAt`, and `ClientProfile` (jsonb POCO `ExternalReferenceProfile`, `PropertyJson` because an Application reference has none; ASSIGN a new object to change it, in-place
edits are not detected). Unique index `(IntegrationClientId, EntityType, ExternalId)` is fluent and named explicitly (the default name is cut at 63 characters); `(EntityType, LocalId)`
is the `[Indexed]` pair. Write only through `IIntegrationCandidateService`. `AuditEntry` gained `ActorApiTokenId` and `ActorIntegrationClientId` (Guid?, no FK: an audit row must
outlive anything). They are part of the hash input ONLY when set (see `AuditEntryHasher` in Services.Core); adding another column to the hash must follow the same append-only rule.

## Chunk 46e — `Ticket` integration columns (2026-09-30)

`Ticket.IntegrationClientId` (FK to `IntegrationClient`, `Restrict`, the ownership key of an application), `Source` (100, "Career Site" or the client's label) and
`ExternalSubmission` (jsonb via `PropertyJson`: `CoverLetter`, `SupplementalAnswers [{Question, Answer}]`, `SubmittedAt`). Indexes on `integration_client_id` and `modified_timestamp`.

## Chunk 51 -- email actions for hiring managers (2026-09-30)

`StaffActionToken` (`staff_action_token`): `TokenHash` (64, unique), `Purpose`, `UserId`, `SubjectId` (offer or ticket id, bare Guid), `StageId?`/`TargetStageId?` (advance links), `CreatedAt`, `ExpiresAt`, `ConsumedAt?`, `ConsumedIp?`. Migration `20260930140000_AddStaffActionToken`; applied to a scratch Postgres 16 together with all earlier migrations (needs the `hirehub_ci` collation first).

## Chunk 50a -- reminders for overdue interview feedback (2026-09-30)

New entity `FeedbackReminder` (idempotency record: `InterviewPanelId`, `UserId`, `ReminderNumber` 1 or 2, `SentAt`; unique index declared in `FeedbackReminderConfiguration`; FK to `InterviewPanel`). `Company` gained `FeedbackRemindersEnabled` (entity default true) and `FeedbackReminderAfterHours` (default 24). Write the table only through `IFeedbackReminderService`.

## Chunk 50b -- ChatChannel (2026-09-30)

`ChatChannel` (table `chat_channel`): Name(100), Provider, `WebhookUrlProtected` (encrypted, max 4000), `WebhookUrlHint` (last 6 characters), `Events` (`List<ChatEventKindConstants>` stored as integer[]), IncludeCandidateNames (default true), IsActive (default true), LastDeliveredAt, LastError(300). Index on IsActive. `AutomationActionConfig.ChatChannelId` (jsonb, no schema change). New enums in Domain.Types: `ChatProviderConstants`, `ChatEventKindConstants`, and `AutomationActionKindConstants.PostToChat = 6`.

## StageTransition is the pipeline workflow (2026-09-30)

No schema change. `StageTransition` rows are now the allowed moves of a pipeline, enforced by `TicketService.MoveStage`: `FromStageId` null = "from any Active-kind stage"; a pipeline with no rows uses defaults derived on the fly, one with any row uses only its active rows. Populated from `PipelineTransitionDefaults` (see `Services.Core/AGENTS.md`, "Enforced pipeline workflow"). The two filtered unique indexes (specific from-to, and global pipeline-to) are what stop a second row for a default pair, so code that adds a row for a pair must adopt the existing one.

## Chunk 52c -- blocked flag, stage limits, hide setting (2026-09-30)

`Ticket.BlockedReason` (`[MaxLength]` 280, `MaxLengthValues.BlockedReason`; non-null = blocked), `Ticket.BlockedAt`, `Ticket.BlockedByUserId`; `PipelineStage.MinTickets`, `MaxTickets` (int?, advisory limits); `Company.BoardHideClosedAfterDays` (int?, C# default 14, null = never hide). All nullable, all additive. There is deliberately no database default on the company column: an EF `HasDefaultValue(14)` would turn an explicit null into 14 on insert, so the C# initializer supplies 14 for new rows and the migration back-fills existing rows with SQL. No index: nothing filters on the new ticket columns except in memory after the tenant's board tickets are loaded.

## Chunk 52d -- board colour settings (2026-09-30)

`Company.BoardCardColorMode` (`[Required]`, C# default StageTime = 0, stored as an integer) and `Company.BoardCardPills` (`List<BoardCardPillConstants>?`, jsonb through `builder.PropertyJson(x => x.BoardCardPills)` in `CompanyConfiguration`, the same helper the other jsonb lists use; null = the 52b priority). `Job.Color` (`MaxLengthValues.Color` = 20, nullable; a palette key). New entity `BoardColorRule` (`Id`, `SavedViewId`, `virtual SavedView`, `ColorKey` max 20, `Ordinal`) with `BoardColorRuleConfiguration`: a fluent UNIQUE index on `Ordinal` (so two rules can never share a position; reordering has to park values first) and an FK to `SavedView` with `DeleteBehavior.Restrict`, so deleting a used view is refused by the database as well as by `SavedViewService`. The navigation must be `virtual` (lazy-loading proxies are on; the first migration attempt failed without it). `TenantDataContext` has `DbSet<BoardColorRule>`.

## M2

Entities `MobileSession` (refresh sessions, unique hash) and `DeviceRegistration` (unique party+device, push token), both FK to `Party`. Enums `MobileSessionKindConstants`, `MobilePlatformConstants`.


## M13

`CredentialType` (tenant lookup: name unique, category, `RequiresExpiry/RequiresNumber/RequiresIssuingState`, `ReminderDays` integer[], sort order, active) and `CandidateCredential` (`PartyId`, type, number, issuing state, issued/expires dates, `Status` Submitted/Verified/Rejected + reason + reviewer, `DocumentId` of the stored object, file name/content type/size, `UploadedVia`, `LastReminderDays/At`). Migration `20261001170000_AddCredentialTypeAndCandidateCredential`.

## M14 (CandidateAvailability, JobCredentialRequirement)

`CandidateAvailability` (one row per Party, unique index `CandidateAvailabilityPartyId`): `Windows` jsonb list of `AvailabilityWindow` (`DateOnly From/To`, a `[ModelIgnore]` POCO, `PropertyJsonNeverNull`), `PreferredStates` and `Specialties` text[], `Shift` (`CandidateShiftPreferenceConstants` Day/Night/Rotating), `MinWeeks/MaxWeeks`, `MinRate` + `RatePeriod` (reuses `CompensationPeriodConstants`), `TravelPreference` (`CandidateTravelPreferenceConstants` Local/Travel/Both), `Notes` (1000), `ConfirmedAt` (indexed) and `StaleReminderSentAt` (one reminder per confirmation). `JobCredentialRequirement` (`JobId`, `CredentialTypeId`, `IsRequired`; unique per job and type; FKs Restrict). Migration `20261002100000_AddCandidateAvailabilityAndJobCredentialRequirement` (hand-written plus a hand-patched snapshot, `dotnet ef` does not run on the VM).

## Chunk 53a (2026-10-03)

`Company.BlockSubmitWhenCredentialsMissing` (`[Required]` bool, default false, column `block_submit_when_credentials_missing`). Migration `20261003090000_AddBlockSubmitWhenCredentialsMissing`; the snapshot was patched by hand (before `BoardCardColorMode`). Not compiled, not run against Postgres.

## Chunk 54a: Assignment and AssignmentExtension (2026-10-03, not compiled)

- `Assignment` (`assignments`): `TicketId` (UNIQUE index, one assignment per application), `CandidateId`, `JobId`, `Facility` (text; since 57a also `FacilityId`, see the end of this file), `Shift`, `StartDate`, `EndDate` (`DateOnly`), `Status` (nullable enum column: stored ONLY for `EndedEarly` and `Cancelled`; null means derive from dates on read), `EndReason`, `PlannedEndDate` (nullable `DateOnly`, set only by End early to the end date the assignment had before it was cut short, so the plan is not lost), `GuaranteedHoursPerWeek`, `PayRate`, `BillRate`, `RatePeriod`, plus `AuditableEntityBase` timestamps. `AssignmentExtension` (`assignment_extensions`): `AssignmentId` (cascade), `PreviousEndDate`, `NewEndDate`, `CreatedByUserId`, `Note`.
- Registered in `TenantDataContext` (`Assignments`, `AssignmentExtensions`); configurations follow the other entities (snake_case, `hirehub_ci`). `RetentionPurgeService` must purge extensions before assignments.
- Migration `AddAssignments` (see the Migrations AGENTS.md). Not compiled or run.

## Chunk 54c: AssignmentRedeployOutcome (2026-10-03, not compiled)

- `AssignmentRedeployOutcome` (`assignment_redeploy_outcome`): `AssignmentId` (FK to `assignment`, Restrict), `Outcome` (`RedeployOutcomeConstants`: NotInterested 0, Extending 1, PlacedElsewhere 2; stored as a number), `Note` (500, nullable), `RecordedByUserId`, plus `AuditableEntityBase` timestamps. Append-only: the newest row (by `CreatedTimestamp`) is the current answer. Index on (`AssignmentId`, `CreatedTimestamp`).
- Registered in `TenantDataContext` (`AssignmentRedeployOutcome`). `RetentionPurgeService` removes the outcomes before the assignment. `AutomationTriggerKindConstants.AssignmentEndingInDays = 5` is a new value of an existing numeric enum column (no schema change).
- Migration `AddAssignmentRedeployOutcome` (see the Migrations AGENTS.md). Not compiled or run.

## Chunk 55a: `UserAccount.LandingPage` (2026-10-03)

`UserAccount.LandingPage` (`StaffLandingPageConstants`, `[Required]`, default `Desk`) is where the staff sign-in lands. Column `landing_page` (int, not null, default 0). Migration `AddUserLandingPage` is in `...TenantDataContext.Migrations`. Not compiled or run.

## Chunk 57a: Client, Facility, ClientContact (2026-10-08)

- `Client` (`client`): `Name` (200, unique case-insensitively in the service, index `ix_client_name`), `Kind` (`ClientKindConstants`: HealthSystem 0, Hospital 1, Clinic 2, Msp 3, Other 4), `Website` (300), `Phone` (50), `Notes` (2000), `IsActive`, `ExternalId` (100), `IntegrationClientId?` (FK to `IntegrationClient`, set when the Integration API auto-created it).
- `Facility` (`facility`): `ClientId` (FK), `Name` (250, same length as `Job.Facility`), `AddressLine1` (200), `City` (100), `State` (2), `PostalCode` (20), `Phone` (50), `IsActive`, `ExternalId` (100). **Unique `(ClientId, Name)` declared fluently** in `FacilityConfiguration`.
- `ClientContact` (`client_contact`): `ClientId` (FK), `FacilityId?` (FK), `FirstName` / `LastName` (100), `Title` (150), `Email` (254), `Phone` (50), `Role` (`ClientContactRoleConstants`: HiringManager 0, NurseManager 1, MedicalDirector 2, Credentialing 3, Billing 4, MspCoordinator 5, Other 6), `IsPrimary` (one per client-or-facility scope, enforced by the service), `IsActive`, `Notes` (1000). Business contacts: not candidates, never in candidate search or purges.
- `Job.FacilityId?` and `Assignment.FacilityId?` (FK, Restrict, indexed) with navigation `ClientFacility` (the old string column `Facility` keeps its name, so the navigation could not). The text stays for the mobile / Integration contracts and as the fallback for records without a facility; new writes set both.
- `PermissionConstants.ManageClients = 48`; `AuditSubjectTypeConstants.Client = 11`, `Facility = 12`, `ClientContact = 13`. Migration `AddClientsAndFacilities`, see the Migrations project.
- Not added to `RetentionPurgeService`: none of the three is a child of a Ticket or Candidate.

## Chunk 58a: Submittal (2026-10-08)

- `Submittal` (`submittal`): `TicketId` (FK, Restrict), `ClientContactId?` (FK, Restrict), `SubmittedAt`, `SubmittedByUserId` (a plain Guid, like `Assignment.CreatedByUserId`, no FK), `Note` (1000), `BillRatePresented?` / `PayRatePresented?` (decimal; written and returned only with `ViewRates`), `Status` (`SubmittalStatusConstants`: Sent 0, ClientReviewing 1, InterviewRequested 2, Declined 3, Withdrawn 4, Accepted 5), `ClientRespondedAt?`, `ClientResponseNote` (1000). A ticket may have several (a resubmission); there is no unique index on the ticket. Indexes `(TicketId, SubmittedAt)` and `ClientContactId`, declared fluently in `SubmittalConfiguration`.
- `StageMilestoneConstants.ClientSubmitted = 10` ("Submitted to client"). **The integer 10 is not its position in the funnel** (it sits between Assessment and Interview). Never compare milestone integers with `<` or `>=`; use `StageMilestoneOrder` in Services.Core (the one place that did, `PipelineTransitionDefaults`, now does).
- `EffectKindConstants.CreateSubmittal = 4`; `AuditSubjectTypeConstants.Submittal = 14`. Migration `AddSubmittals`, see the Migrations project.
- Added to `RetentionPurgeService` (a ticket's submittals go before the ticket). The contact is a parent, so a purge leaves it alone.

## Chunk 58b: Company.SubmittalFeedbackHours (2026-10-09)

- `Company.SubmittalFeedbackHours` (`submittal_feedback_hours`, int, required, default 48): how long a client has to answer a submittal before it counts as "no reply". `AutomationTriggerKindConstants.SubmittalAwaitingFeedback = 6` and `DeskTodoKindConstants.AwaitingClient = 4` are new values of existing numeric columns (no schema change). Migration `AddCompanySubmittalFeedbackHours`, see the Migrations project.

## Chunk 57c: ClientCredentialRequirement (2026-10-09)

- `Entity/ClientCredentialRequirement` (Id, ClientId, FacilityId? where null means the whole client, CredentialTypeId, IsRequired) and `Configuration/ClientCredentialRequirementConfiguration`. The unique index `(ClientId, FacilityId, CredentialTypeId)` is fluent with `.IsUnique().AreNullsDistinct(false)` (Postgres NULLS NOT DISTINCT), so a client-wide type cannot repeat. FKs Restrict (client, facility, credential type), plus single-column indexes on FacilityId and CredentialTypeId. `TenantDataContext.ClientCredentialRequirement` DbSet. Not in `RetentionPurgeService` (configuration, never purged).

## Chunk 58c: Company.SubmittalOwnershipDays and BlockDuplicateSubmittals (2026-10-09)

Two columns on `Company`: `SubmittalOwnershipDays` (int, default 90; the Angular form and `UpdateCompanyModel` limit it to 1 to 365) and `BlockDuplicateSubmittals` (bool, default false). Read by `SubmittalDuplicates` and `TransitionRuleEvaluationService`. No new table, nothing in `RetentionPurgeService`. Migration `AddCompanySubmittalOwnership`.

## Chunk 59a: SavedView.GridColumns and GridSort (2026-10-09)

`SavedView.GridColumns` (`List<string>?`, `text[]`, nullable) and `GridSort` (`string?`, `MaxLengthValues.GridSort = 60`, nullable): the pipeline grid's chosen columns (built-in keys and `cf:<custom field id>`) and sort (`column` or `column:asc|desc`). Null = the default. Written only through `SavedViewService.SaveGridState`.

## Chunk 59b: Hotlist and HotlistItem (2026-10-09)

- `Hotlist` (Name 120, Description? 1000, OwnerUserId, ShareScope = `SavedViewShareScopeConstants`, Items) and `HotlistItem` (HotlistId, exactly one of CandidateId / JobId / ClientContactId, AddedByUserId, AddedAt, Ordinal). A hotlist is static membership: it differs from a saved view, which is a stored filter.
- "Exactly one target" is a check constraint, `ck_hotlist_item_exactly_one_target` (`num_nonnulls(candidate_id, job_id, client_contact_id) = 1`) in `HotlistItemConfiguration`. The in-memory provider ignores check constraints, so `HotlistRules.HasExactlyOneTarget` enforces the same rule in code; read the constraint in a test through `context.GetService<IDesignTimeModel>().Model` (the runtime model has no check constraints).
- Unique `(OwnerUserId, Name)` on the list, unique `(HotlistId, CandidateId)`, `(HotlistId, JobId)`, `(HotlistId, ClientContactId)` on the items (a null never collides), a non-unique `(HotlistId, Ordinal)`. Every FK is Restrict: delete the items before the list.
- `AuditSubjectTypeConstants.Hotlist = 16` (int column, no migration) and the new enum `HotlistItemKindConstants` live in `Domain.Types/Constants.cs`.

## Chunk 60b: SavedView.QueuePinned (2026-10-09)

- `SavedView.QueuePinned` (bool, required, default false): the owner pinned this board view into the Queues rail. Not part of the view's filter; saving a view does not change it. Max 10 per owner (service rule, not a constraint).

## Chunk 62a: AssignmentExtension rates (2026-10-09)

- `AssignmentExtension` gains nullable decimals `PreviousPayRate`, `PreviousBillRate`, `NewPayRate`, `NewBillRate` (numeric). They are set only when an extension changes a rate; a null pair means the extension changed no rate. No backfill.

## Chunk 62b: RecruiterTarget (2026-10-09)

- `RecruiterTarget` (`UserId?` null = team default, `Metric` `RecruiterTargetMetricConstants`, `PerWeek` decimal, `EffectiveFrom` `DateOnly`): a weekly target, effective-dated; 0 means "no target from that date". Unique `(UserId, Metric, EffectiveFrom)` with `AreNullsDistinct(false)` in `RecruiterTargetConfiguration`. A bare user Guid, no foreign key, so nothing in `RetentionPurgeService`. Write only through `IRecruiterTargetService`.

## Chunk 63d: ScheduledDigest (2026-10-09)

- `ScheduledDigest` (table `scheduled_digest`): `UserId` is a bare Guid (no FK, as `RecruiterTarget`), `Sections` is a `List<DigestSectionConstants>` stored as an integer array, `Channel` is `DigestChannelConstants`. Migration `20261009170000_AddScheduledDigest`.

## Chunk 63e: Company.WallboardShowsNames (2026-10-09)

- `Company.WallboardShowsNames` (bool, default false, column `wallboard_shows_names`). Migration `20261009180000_AddCompanyWallboardShowsNames` is schema-only (one `AddColumn`).

## Chunk 67a (2026-10-29)

- New table `AssignmentCancellationReason` (`Name` unique, `DefaultCancelledBy?`, `IsActive`, `SortOrder`); `Assignment` gains `CancelledAt`, `CancelledBy`, `CancellationReasonId` (FK Restrict, indexed). Write the table only through `IAssignmentCancellationReasonService`.

## Chunk 67b-1 (2026-10-29)

- New table `AssignmentEvaluation` (unique on AssignmentId + Source, declared fluently because `[Indexed(isUnique)]` alone gives a non-unique index; FK to Assignment Restrict). Write it only through `IAssignmentEvaluationService`.

## Chunk 68a (2026-10-29)

- `Candidate.HomeCity/HomeState/HomePostalCode/HomeLatitude/HomeLongitude`, `Facility.Latitude/Longitude`, `Company.LocalRadiusMiles` (all nullable). No street address is ever stored. `ExternalReferenceProfile` (jsonb) carries the three Integration API home fields.

## Chunk 69 (2026-10-29)

- `SourceSpend` entity (`source_spend`), unique (SourceKey, Month), nullable `IntegrationClientId`. Migration `20261029130000_AddSourceSpend`.

## Chunk 70 (2026-10-29)

- `CredentialType.Role` (nullable) and `Company.ShowHcssMeasureIds`. Migration `20261029140000_AddFileCompletenessSettings`.
