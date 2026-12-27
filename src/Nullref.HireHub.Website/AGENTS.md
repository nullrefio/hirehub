

## Chunk index (reconciled 2026-09-25)

Chronological chunk log below; this table is a fast-lookup summary added while reconciling several stale "design notes only" headers against what was actually built (Task #13 of the long-running Angular-backlog session -- see `PROGRESS.md`'s matching 2026-09-25 entry for the full reconciliation record). Skim this table before grepping the full log below; each row's chunk number is grep-able there. "Implemented" here means the real Angular UI exists and was independently verified (`tsc`/`ng lint`), not merely that a design note was written.

| Chunk | What | Status |
|---|---|---|
| 6 | Public career site (`features/careers/`) | Implemented |
| 7 | Public apply flow | Implemented (early design-only pass superseded) |
| 8 | Staff-facing candidate profile page | Implemented (early design-only pass superseded) |
| 9 | Outcome reasons / rejection templates / candidate email | Implemented (early design-only pass superseded) |
| 10 | Interview scheduling | Implemented -- candidate-facing slot-picker, staff-facing panel-scheduling dialog (create/reschedule/cancel), and self-scheduling-offer builder (create/list/cancel + copyable candidate link) all built; see "Chunk 10 staff-facing follow-up" entry below |
| 11 | Scorecards (catalog editor, kit builder, submission form, review list) | Implemented (early design-only pass superseded) |
| 11B | Offer acceptance & e-signature, offer builder, approvals queue, catalog editors | Implemented -- candidate-facing accept/decline page, staff-facing offer-builder/status-timeline/approvals-queue, and offer-letter-template/decline-reason catalog editors all built; see "Chunk 11B" entries below |
| 12 | Analytics dashboard | Implemented (early design-only pass superseded; extended by Chunk 20's Cohort/Activity/Snapshot grouping and Chunk 27's offer-acceptance/interviewer-load widgets below) |
| 13 | Candidate status portal + ghosted-candidates worklist + Company toggles | Implemented (portal here; worklist + first 2 toggles via out-of-band Chunk 24 below) |
| 14 | Talent pool filter, bulk actions, CSV import, referral entry point | Implemented (Part A + Part B) |
| 16 | Pipeline transition/rule/effect editor + board move affordance | Implemented (Part A + Part B) |
| 17 | Automation rule-builder + run/audit-log view | Implemented |
| 18 | Ticket deep link | Implemented |
| 19 | Job kickoff panel | Implemented |
| 20 | Analytics Cohort/Activity/Snapshot regrouping | Implemented |
| 21 | Legal-hold/retention-policy admin + comparable-positions tool | Implemented |
| 22 | Application-integrity blocklist admin, board flag badge/filter, apply opt-out | Implemented |
| 23 | Compensation-range job-create/edit form, Company toggle copy, public display | Implemented, including a from-scratch job-create/edit form -- none existed before this chunk, see "Chunk 23 follow-up" entries |
| 24 | Ghosted-candidates worklist UI + first 2 Company toggles (out-of-band, not originally tracked in this file) | Implemented -- see `ROADMAP.md`/`PROGRESS.md`'s own "Chunk 24" entries, and the short pointer entry added below |
| 25 | Remaining 7 Company settings toggles (out-of-band, not originally tracked in this file) | Implemented -- see `ROADMAP.md`/`PROGRESS.md`'s own "Chunk 25" entries, and the short pointer entry added below |
| 26 | `Company.Address` backend wiring (out-of-band, backend-only) | Implemented -- see `ROADMAP.md`/`PROGRESS.md`'s own "Chunk 26" entries |
| 27 | Offer-acceptance / interviewer-load analytics reports (backend) + dashboard widgets (Angular) | Implemented -- backend out-of-band (`ROADMAP.md`/`PROGRESS.md`'s "Chunk 27" entries), widgets added as this session's own Task #12 |

## The board is pipeline-driven (2026-09-21)

`shared/models/ticket-status.ts` is **deleted**. Board columns come from `GET /pipelines` via
`shared/services/pipeline.service.ts` (cached with `shareReplay`), and `Ticket.status` is now
`Ticket.currentStageId` + `currentStageEnteredAt`.

Three things worth knowing before editing `features/board/board.ts`:

- **The cdkDropList id is now a stage guid**, not `String(status)`. The old
  `Number(event.container.id)` cast is gone — do not reintroduce it.
- **There is an "Unmapped" column** for tickets whose `currentStageId` is not one of the board's
  stages (a job on another pipeline, or a stage removed since). JIRA hides such cards; that is
  the wrong default here, because a hidden card is a candidate nobody is following up with.
  Dropping *into* the Unmapped lane is ignored — it is a display bucket, not a stage.
- **`STUB_TICKETS` was removed.** It was the fallback when `/tickets/board` errored, and silently
  showing four fabricated candidates in a hiring product is a bad default. The board now sets
  `loadFailed` and shows an explicit badge.

`customFieldValues` changed shape from `CustomFieldValue[]` to `Record<string, string | null>`,
matching the jsonb map on the server. The ticket detail panel also renders stage history from
`GET /tickets/{id}/history`, with skip rows tagged.

**Revised 2026-09-27 (Chunk 41):** the "Unmapped" bullet above's parenthetical — "a job on
another pipeline, or a stage removed since" — is now only half true. The board was a single
flat, tenant-wide view with no pipeline filter: its columns always came from
`PipelineService.defaultStages()` (the tenant's *default* pipeline only), so a ticket whose job
sat on a different pipeline fell into Unmapped right alongside a ticket on a stage genuinely
removed from the pipeline since — two different situations collapsed into one bucket. Per an
explicit product decision, the board now shows pipeline tabs (`board.html`'s
`board-page__pipeline-tabs`, only rendered when the tenant has more than one pipeline) and
`BoardComponent.stages`/`filteredTickets` are scoped to whichever pipeline tab is selected
(`selectedPipelineId`, defaulting to the tenant's `IsDefault` pipeline). A ticket whose job sits
on a pipeline other than the selected one is now excluded from the board entirely — it no longer
appears in Unmapped. Unmapped's meaning is narrower now: only "a stage removed from the
*currently selected* pipeline since" — the job-on-another-pipeline case simply isn't shown until
that pipeline's own tab is selected.

This relies on a new `TicketLookupService.jobPipelineId(jobId)` lookup (resolves
`Ticket.jobId -> Job.pipelineId`, since `Ticket` itself carries no pipeline id of its own — only
`Job.pipelineId` does), built the same way `jobTitle`/`candidateName` already resolve their own
foreign keys via the cached `ensureLoaded()` join.

The ticket-detail drawer (`features/board/ticket-detail/ticket-detail.ts`) had the same bug in a
different shape: it always fetched `PipelineService.defaultStages()` too, so a ticket on a
non-default pipeline showed the *default* pipeline's stage list — wrong stage names, wrong
available transitions. Since one ticket always belongs to exactly one job/pipeline, this is fixed
independently and more simply than the board's own tabs: `ngOnChanges` now resolves
`this.lookup.jobPipelineId(this.ticket.jobId)` and fetches that ticket's own pipeline's stages
directly, re-resolving correctly every time a different ticket opens. This logic moved out of the
constructor into `ngOnChanges` specifically because `this.ticket` (a required `@Input`) isn't
guaranteed set yet at construction time.

`PipelineService.defaultStages()` had no other callers once both of the above were fixed, so it
was removed as dead code (`PipelineService.list()` and its own tests are untouched). See
`PROGRESS.md`'s Chunk 41 entry for the full file list and test/build results.


## Board "Explain workflow" dialog + workflow-gated drops (2026-09-30)

- **Button**: `board.html` renders `Explain workflow` at the end of the pipeline row (after the pipeline chips), whenever a pipeline is selected -- including tenants with one pipeline, where the chips themselves stay hidden. Opens `features/board/workflow-dialog/` (`app-workflow-dialog`, inside `app-modal` size `xl`). Tour step `board-workflow` added to `board.tour.ts`.
- **Data**: `GET /pipelines/{id}/workflow` -> `WorkflowModel` (`api/models/workflow-model.ts`, `pipeline-transition-model.ts`; generated-style `api/fn/pipeline/api-v-1-pipelines-id-workflow-get.ts` + `PipelineService.apiV1PipelinesIdWorkflowGet` in `api/services`, hand-written because swagger.json is owned by the backend pass -- regenerate over it once swagger has the endpoint). The app itself calls `shared/services/pipeline.service.ts` `workflow(id)`, cached per pipeline (cleared by `SessionCache`, a failed request evicts itself so "Try again" retries). `PipelineTransitionModel.fromStageId === null` means "from any Active-kind stage".
- **Layout** (`workflow-graph.layout.ts`, pure, unit-tested): Active/OnHold stages by `ordinal` in one main column with START above; Hired/Rejected/Withdrawn in a right-hand "closed" column. Adjacent forward = straight vertical arrow; backward = elbows in LEFT lanes (shorter span nearest); skip-ahead = elbows in RIGHT lanes; main->closed and closed->main (Reopen) go through a gutter; every `fromStageId === null` transition is drawn once from a single dashed "ALL ACTIVE STAGES" box in the closed column via one shared trunk. Transitions naming stages that are not in the workflow are ignored (`ignoredCount`), self-loops appear only in the table. No graph library (none in package.json); SVG only, colours from theme tokens (`color-mix` on `--color-primary/success/danger/text-faint`), kind also shown as a text tag, terminal = pill shape. Hover/focus/click(pin) a node to highlight its arrows. The collapsible "All transitions" table is the text alternative.
- **Drop gating**: `BoardComponent` loads the selected pipeline's workflow lazily (`ensureWorkflow`, on load and `selectPipeline`) and `isMoveAllowed(from, to)` refuses drops the workflow does not allow (`kanban-column` `enterPredicate` -> `cdkDropListEnterPredicate`). Never blocks while the workflow is not loaded/failed, for Unmapped source cards, or same stage. The server stays authoritative: rejected moves still revert the card and toast `extractServerErrorMessage` (existing `performStageMove` path). Bulk "Move to stage" is NOT gated client-side.

## Chunk 6 — `features/careers/` (2026-09-21)

**New public, unauthenticated career site**: `features/careers/careers.service.ts`
(`CareersService`, calling the four `RestApi` `PublicCareerSiteController` endpoints —
`feed.xml` is not consumed client-side, it's for external job-board aggregators), with
`features/careers/job-list/` (list page, `careers/:tenantSlug`) and
`features/careers/job-detail/` (`careers/:tenantSlug/jobs/:jobId`) components. Both routes are
registered in `app.routes.ts` as top-level entries **outside** the `AppShellComponent`/
`children` block that wraps `board`/`admin` — no `canActivate` guard, no app chrome (nav, theme
toggle, etc. from the authenticated shell). This mirrors the fact that `PublicTenantResolutionMiddleware`
on the API side never expects or reads a JWT for these routes.

**Deliberately no "Apply" button or affordance anywhere on either page** — the application flow
is Chunk 7's scope, not this one's, per `TIER0-CHUNK6-SPEC.md`.

**Company branding (`PrimaryColorHex`) is applied as a page-scoped CSS custom-property override**,
not a change to the app's own `ThemeService`/`data-theme` mechanism: both components bind
`[style.--color-primary]="company()?.primaryColorHex || null"` on their root `.careers-page` div,
so a career-site visitor sees the tenant's brand color wherever a component reads
`var(--color-primary)`, while the authenticated app's own light/dark theming (`styles.scss`,
`ThemeService`) is completely untouched — these two pages just override one variable locally, the
same custom-property-driven approach the rest of the app already uses, applied at a narrower
scope. `LogoUrl` renders as a plain `<img>`; there is no file-upload subsystem, so it is always an
externally-hosted URL the tenant supplied.

Job descriptions render as plain text (`white-space: pre-wrap`), matching the backend's own
"plain text, no rich text, no HTML sanitizer" decision for `Job.Description`
(`TenantDataContext/AGENTS.md`) — do not switch this to `[innerHTML]` without adding a sanitizer
first, since the description ultimately comes from tenant-supplied input.

**Build verified — with a workaround, not on Windows.** The Linux VM this session's
`device_bash` runs in has a `node_modules` installed with Windows-platform `esbuild`/
`@angular/build` native binaries only (`@esbuild/win32-x64` present, `@esbuild/linux-x64`
missing), so `ng build` initially failed immediately with esbuild's own platform-mismatch error,
independent of anything in this chunk's code. Fixed, without touching the committed
`package.json`/lockfile, by installing the missing platform package alongside the existing one:
`npm install @esbuild/linux-x64@<matching version> --no-save` (`--no-save` since this is a
local-environment fix, not a real dependency change — the committed lockfile stays Windows-first).
After that, `node node_modules/@angular/cli/bin/ng.js build --configuration development`
(plain `ng`'s shebang points at `node.exe`, which doesn't exist on Linux — invoke the CLI's own
entry `.js` with `node` directly) succeeded cleanly: both `job-list` and `job-detail` show up as
separate lazy chunks in the output, confirming the new routes/components compile, including
Angular's own template type-checking (which a bare `tsc --noEmit` does not do). This `npm
install`, like the Linux-only `nuget.linux.config` `src/AGENTS.md` documents for the .NET side, is
a local build-environment fix that does not belong in the committed `node_modules`/lockfile — it
does not need repeating on Windows, where the correct platform package is already present.

## Chunk 7 — apply flow: implemented (2026-09-22)

Built `features/careers/apply/` (`ApplyComponent`): multi-step application form with resume file upload
(`POST .../jobs/{id}/resume`), contact details with parsed fields autofill, dynamic screener questions
from `GET .../questions` honoring `displayOrder` and `isRequired`, telemetry funnel events (`Started`,
`QuestionViewed`, `QuestionAnswered`, `Submitted`), and application submission (`POST .../jobs/{id}/apply`)
with 409 already-applied handling and clean confirmation card. Linked from `job-detail` via "Apply for this Position"
CTA button and routed at `careers/:tenantSlug/jobs/:jobId/apply`.

**Two real bugs found and fixed during the Website build-breakage remediation (2026-09-23, see
ROADMAP.md's "Website build-breakage follow-up" item and `PROGRESS.md`'s Session B entry) — not
present when this chunk originally shipped, both introduced by the later `JsonStringEnumConverter`/
`ListItemsModel<T>` migrations, same as this chunk's own analytics-widget precedent (Chunk 20
Session 2):** (1) `apply.html` compared `q.type` (a `CustomFieldTypeConstants` string enum) against
numeric literals (`1`/`2`/`3`/`4`) in all four question-type branches — fixed to compare against the
real `CustomFieldTypeConstants` members, exposed on `ApplyComponent` the same way `analytics.ts`
exposes `ReportTypeConstants`. (2) `apply.ts`'s question-load `next` handler spread the raw
`JobQuestionModelListItemsModel` response (`[...qList]`) expecting a bare array — fixed to spread
`qList.items`.

## Chunk 10 — interview self-scheduling: implemented (2026-09-22)

Built `features/scheduling/` (`SchedulingComponent`): candidate-facing slot picker reading
`GET /public/{tenantSlug}/scheduling/{token}`, rendering available time slots, expiration notice,
slot selection, and confirmation submission to `POST .../scheduling/{token}/select`, displaying confirmed
meeting times and location. Routed at `careers/:tenantSlug/scheduling/:token` and `scheduling/:tenantSlug/:token`.

## Chunk 11B — offer acceptance & e-signature: implemented (2026-09-22)

Built `features/offers/` (`OfferAcceptanceComponent`): reads `GET /public/{tenantSlug}/offers/{token}`,
renders formal employment offer letter document, e-signature modal for typed legal name acceptance
(`POST .../offers/{token}/accept`), and decline confirmation modal (`POST .../offers/{token}/decline`).
Routed at `careers/:tenantSlug/offers/:token` and `offers/:tenantSlug/:token`.

## Chunk 11B — offer letter template & decline reason catalog editors: implemented (2026-09-25)

Picked up the "Offer/template/decline-reason catalog editors" bullet from this file's own
"Chunk 11B — design notes" section below (`OfferLetterTemplateController`/
`OfferDeclineReasonController`, both already implemented and merged server-side). This piece
is scoped to just those two catalog editors -- the staff-facing offer-builder form, status
timeline, and approvals queue described in the same design-notes section remain unbuilt.

Built `features/admin/offer-letter-templates/` (`OfferLetterTemplatesComponent`) and
`features/admin/offer-decline-reasons/` (`OfferDeclineReasonsComponent`), both `ExtendOffer`-
gated at the parent `admin` route, structured identically to Chunk 9's
`EmailTemplatesComponent`/`OutcomeReasonsComponent` (signal-based list, `showForm`/`editingId`
toggling an inline create/edit form, optimistic-removal-with-rollback delete). New
`shared/models/offer-letter-template.ts` + `shared/services/offer-letter-template.service.ts`
and `shared/models/offer-decline-reason.ts` + `shared/services/offer-decline-reason.service.ts`
mirror `email-template.ts`/`.service.ts` and `outcome-reason.ts`/`.service.ts` respectively --
hand-rolled, not the generated `api/` client, per this app's established convention. The
template editor shows the server-assigned `Version` read-only in its table (never sent back in
a save payload) and surfaces the fixed six-token allow-list (`{{candidate.first_name}}`,
`{{candidate.last_name}}`, `{{job.title}}`, `{{company.name}}`, `{{offer.compensation}}`,
`{{offer.start_date}}`) as a token-hint block above the form, same treatment as
`email-templates.html`'s hint but with two extra `offer.*` tokens -- this is a separate,
larger allow-list than Chunk 9's four-token `EmailTemplate` one, not the same list reused.
The decline-reason editor is the simplest catalog shape in the app: just `{ id, name }`, no
`stageKind` or default-template picker. Both routed under `/admin` (`offer-letter-templates`,
`offer-decline-reasons`) and linked from the admin sidebar next to Email Templates.


## Chunk 11B — offer builder, status timeline & approvals queue: implemented (2026-09-25)

Picked up the remaining three bullets from this file’s own "Chunk 11B — design notes" section
below (offer-builder form, status timeline, approvals queue) — the last unbuilt piece of Chunk
11B. Ran in parallel with a second subagent building the offer-letter-template/decline-reason
catalog editors above; file lists did not overlap.

**Built:**
- New `shared/models/offer.ts` (`Offer`, `SaveOfferPayload`, `PendingApprovalOffer`,
  `OfferLetterTemplateOption`) — imports `OfferStatusConstants` straight from the generated
  `api/models/offer-status-constants.ts` (a string enum, same precedent
  `interview-slot-offer.ts` already established for its own status type) rather than
  re-declaring it. `OfferLetterTemplateOption` is a deliberately minimal `{ id, name }` picker
  shape, not the full `OfferLetterTemplate` model built in parallel elsewhere — avoids a
  cross-file dependency between the two subagents.
- `features/board/ticket.service.ts` (edited, CRLF preserved) — seven new methods
  (`getOffers`/`createOffer`/`updateOffer`/`submitOfferForApproval`/`approveOffer`/
  `rejectOffer`/`extendOffer`/`rescindOffer`) plus `getPendingApprovalOffers()` (the tenant-wide
  queue) and `getOfferLetterTemplateOptions()` (the picker list, only ever called when the
  caller holds `ExtendOffer`).
- `features/board/ticket-detail/ticket-detail.ts`/`.html`/`.scss` (edited, LF preserved) — a
  new "Offer" section, prefixed `jobOffer*` throughout (fields/methods/SCSS classes) to avoid
  colliding with the pre-existing "Interview slot offers" self-scheduling section’s own
  `offer*`-named members. Renders the ticket’s one live offer (Draft/PendingApproval/Approved/
  Extended — server enforces at most one) as a status-specific card with only the actions legal
  for that status (`Submit for approval`, `Approve`/`Reject` with an inline reason prompt,
  `Extend`, `Rescind` with an inline reason prompt), gated per-action on `ExtendOffer`/
  `ApproveOffer`; an Extended offer shows a copyable candidate-facing link
  (`/offers/{tenantSlug}/{token}`, reusing `AuthService.currentUser().tenantSlug` from Chunk 10’s
  own follow-up and the existing `copyLink()` helper). No live offer and the ticket has never had
  one shows a plain "Create offer" form (`ExtendOffer`-gated); a ticket whose only offers are all
  terminal (Rejected/Rescinded/Declined/Accepted) shows the newest one read-only instead of the
  create form. Every other offer on the ticket lists below as a compact "Offer history".
  Compensation fields render "Hidden" (`compensationDisplay()`), never `$null`/`$0`, when the
  server masks them for a caller without `ViewCompensation`. The `Extend` button disables with an
  inline note when the offer has no `offerLetterTemplateId` (Update only succeeds while Draft, so
  a template can’t be added after the fact — the note says to create a new offer instead).
- `features/approvals/` (`ApprovalsComponent`, new) — tenant-wide "Offer approvals" worklist
  reading the new `GET /tickets/pending-approval-offers`, structured like `features/ghosted/`
  (Chunk 13) but linking each row to the real `/tickets/{ticketId}` deep-link route (added since
  Chunk 18’s SLA-digest work) rather than the bare `/board` Ghosted still uses — that route exists
  now, so this uses it instead of repeating Ghosted’s now-slightly-stale pattern.
- `app.routes.ts` (edited, CRLF preserved) — new top-level `approvals` route
  (`Permission.ApproveOffer`-gated, same shape as `ghosted`); added `Permission.ExtendOffer` to
  the existing `admin` route’s permission list so a caller who holds only `ExtendOffer` (no other
  admin permission) can still reach the two catalog editors built in parallel.
- `core/layout/app-shell/app-shell.html` (edited, CRLF preserved) — new "Approvals" top-nav link
  gated on `Permission.ApproveOffer`; added the same admin-permission set (`ManageOutcomeReasons`/
  `ManagePipelines`/`ManageAutomations`/`ManageRecordRetention`/`ManageApplicationIntegrity`/
  `ExtendOffer`) to the top-nav Admin link’s `hasAnyPermission` check (**superseded 2026-09-30:** that inline list is gone; the shell, `/admin` route data and `AuthService.canAccessAdmin` all use `ADMIN_ACCESS_PERMISSIONS`, see "Admin access" at the end) — it had drifted out of sync
  with `app.routes.ts`’s own admin permission list over several prior chunks; brought back in
  sync here rather than left further behind.

**Verification:** `tsc --noEmit -p tsconfig.app.json` — zero errors. `ng lint` — all files pass.

**No open questions or contradictions.** The public decline-reason-picker gap flagged in the
design notes below (anonymous candidates can’t list decline reasons by name) is unrelated to
this piece — it affects the candidate-facing accept/decline page built in Chunk 11B’s earlier
e-signature pass, not the staff-facing work here — and was closed by Chunk 30 (2026-09-25),
which wired the picker to the already-existing `PublicOfferDeclineReasonController`.
## Chunk 12 — analytics dashboard: implemented (2026-09-22)

Built `features/analytics/` (`AnalyticsComponent`): recruiter analytics dashboard gated by
`Permission.ViewAnalytics = 43` in top nav shell. Integrates all 8 endpoints from `AnalyticsService`:
headline KPI strip (Median Time to Fill, Median Time to Hire, Median Time to First Posted), Funnel Pass-Through
(cohort size, excluded for maturity, reached count N, and pass-through rate), Current Pipeline Counts by stage,
Time in Stage & Stalled Candidates (SLA targets and queue dwell times), Source Effectiveness (applications, hires,
conversion rate), Hires Over Time (weekly hiring velocity), and Application Drop-Off (question-level telemetry).
Enforces "always show N" and small-N rate suppression ("Insufficient data").

## Chunk 13 — candidate status portal: implemented (2026-09-22)

Built `features/portal/` (`CandidatePortalComponent`): candidate status tracking page reading
`GET /public/{tenantSlug}/portal/{token}`. Renders tenant branding (logo, brand primary color), job title,
color-coded stage status badge (`Active`, `Hired`, `Rejected`, `Withdrawn`, `OnHold`), human-friendly stage label,
optional outcome reason note, and recruiting contact card. Routed at `careers/:tenantSlug/portal/:token` and
`portal/:tenantSlug/:token`.

**One real bug found and fixed during the Website build-breakage remediation (2026-09-23, see
ROADMAP.md's "Website build-breakage follow-up" item and `PROGRESS.md`'s Session B entry):**
`getStageBadgeClass` switched on a plain `number` parameter (`1`/`2`/`3`/`4`), the exact same
`StageKindConstants`-serialization-migration bug Chunk 20 Session 2 fixed for `getStageKindBadge`
in `features/analytics/analytics.ts` — fixed the same way, switching on the real
`StageKindConstants` string members.

## Chunk 20 — analytics dashboard: Cohort/Activity/Snapshot grouping, implemented (2026-09-23)

TIER0-CHUNK20-SPEC.md §6 — a real, additive change to the existing `AnalyticsComponent`
(Chunk 12's own "implemented" entry above), not design notes: the same eight report widgets now
render under three `<section>` headers — Cohort, Activity, Snapshot — sourced from the new
`GET /analytics/report-catalog` endpoint (`AnalyticsComponent.reportTypeOf()`/`isReportType()`,
with a small hardcoded fallback map used only until that call resolves, or if it ever errors, so
the dashboard never renders every section empty). No widget's own content, query params, or
internals changed — Funnel/Source Effectiveness/Application Drop-Off moved under "Cohort
Reports"; the Time-to-Fill/Time-to-Hire/Time-to-First-Posted KPI strip and Hires Over Time moved
under "Activity Reports" (the KPI strip is 100% Activity-classified, so it nests inside that
section whole, not split across sections); Pipeline Counts and Time in Stage moved under "Snapshot
Reports" — matching `FEATURES.md`'s own "labelled in the UI, never joined across" instruction and
Decision 3's classification table exactly.

**Folded into this same session, per the lead session's explicit decision (`PROGRESS.md`, "Chunk
20 Session 0: spec verification"): a real, pre-existing, independent-of-Chunk-20 bug fix for
`hires-over-time`/`pipeline-counts`.** A separate, unrelated "controller-type-consistency" effort
(commit `759a9e5`) had regenerated these two endpoints' Angular client types from bare arrays to a
wrapped `{ items, order, search }` shape, but `analytics.ts` was never updated to match — the
Pipeline Counts widget would throw at render (`@for` over a non-iterable object). Re-verified
against the real, current backend at the moment of fixing (per Amendment A6) rather than assuming
Session 0's description was still current: `Services.Core/AGENTS.md`'s Chunk 20 (a)/(b) decision
changed these two endpoints' shape *again*, on top of that — `GetHiresOverTime`/`GetPipelineCounts`
now return the new `HiresOverTimeReportModel { ReportType, Buckets }` /
`PipelineStageCountsReportModel { ReportType, Stages }` wrappers, not the bare-array-wrapping
`ListItemsModel<T>` shape Session 0 found. The generated Angular client under `src/app/api/` was
stale relative to this (the checked-in `swagger.json` predates Session 1's backend work, and this
session's Linux VM could not get a live server up to regenerate it from — `DataContextInstaller`
never registers a bare `DbContextOptions<TenantDataContext>` service, which `UserFederationMiddleware`
and `AuthService` both take directly by constructor injection, so the app 500s on every request,
including `/swagger/v1/swagger.json`, the moment a real Postgres-backed DI container is built —
a pre-existing gap, not something this session introduced or attempted to fix, out of scope here).
Given that, the two endpoints' generated files
(`api/fn/analytics/api-v-1-analytics-{hires-over-time,pipeline-counts}-get.ts`, their model files,
`api/services/analytics.service.ts`, `api/models.ts`) plus a brand-new `report-catalog` client
slice were hand-authored directly from the real, current C# model/controller source, mechanically
matching `ng-openapi-gen`'s own conventions (alphabetized properties, `[Required]` → no `?`,
enum → string-literal TS enum) rather than transcribed from a regeneration run. `analytics.ts`'s
`hiresOverTime`/`pipelineCounts` signals and the template now read `.buckets`/`.stages` off the
wrapper, and both widgets render correctly.

**A second, independently-discovered pre-existing bug in the same Pipeline Counts widget, fixed
alongside the above:** `getStageKindBadge` switched on `0`/`1`/`2`/`3`/`4` (StageKindConstants'
underlying C# ordinal values) — correct before commit `2ef12cd` (2026-09-22) added a global
`JsonStringEnumConverter` to `Program.cs`, but every enum, including `PipelineStageCountModel.kind`,
has serialized as its string name (`'Active'`, `'Hired'`, ...) ever since. The switch always fell
through to `default: 'Stage'` in practice — every badge silently showed the wrong label, though
this did not throw. Fixed to switch on the real `StageKindConstants` string values.

**A significant, broader pre-existing build-breakage found while verifying with a real
`ng build`, flagged here per Amendment A6 rather than fixed (well outside this chunk's scope) —
this is new information beyond what Session 0 could establish (Session 0 could not get `ng build`
itself to run at all on this device):** this session restored the Linux toolchain (`npm install
@angular/cli@22.1.8 --no-save` — the committed `node_modules` was missing `@angular/cli`'s own
`bin/ng.js` entirely; `npm install @esbuild/linux-x64@<version matching esbuild's own installed
version> --no-save`, mirroring Chunk 6's own esbuild-platform-package precedent above) and got a
real `ng build --configuration development` running for the first time in this chunk's history.
It does not succeed, for reasons entirely unrelated to Chunk 20: (1) **every** interface re-export
in the generated `api/models.ts` barrel (197 of ~226 lines) fails
`TS1205: Re-exporting a type when 'isolatedModules' is enabled requires using 'export type'` under
Angular's real esbuild-based builder — contradicting Session 0's own note that these were "known
false positives" specific to a raw `tsc` run; they are not, they block the real build too, for the
whole barrel file, not anything this chunk touched. (2) `features/careers/apply/apply.html` compares
`CustomFieldTypeConstants` (a string enum, same `2ef12cd` migration) against numeric literals
(`q.type === 1`, etc.) — a second instance of the same enum-serialization-migration fallout this
chunk's own Pipeline Counts bug above is one instance of, in a completely different, unrelated
feature (Chunk 7). (3) `apply.ts` also assigns a `JobQuestionModelListItemsModel` (wrapped) response
directly into a spread (`[...qList]`) expecting a bare array — the same class of wrapper-unwrapping
bug this chunk's own `hires-over-time`/`pipeline-counts` fix addresses, in Chunk 7's own code. (4)
`features/portal/candidate-portal.html` passes a `StageKindConstants` string value into a function
typed to take `number` — a third instance of the same stage-kind bug this chunk's own Pipeline
Counts fix addresses, in Chunk 13's own code. **Verified by diff that none of this is caused by, or
newly introduced by, this chunk's own changes**: stashing every file this session touched and
re-running the same build reproduces the identical set of errors in `apply.*`/`candidate-portal.html`
and the identical systemic `models.ts` pattern (195 pre-existing TS1205 instances vs. 197 after —
the +2 are this chunk's own two new, legitimate model exports following the barrel's existing,
already-broken convention); with this chunk's fixes applied, the four analytics-specific errors the
baseline run had (`analytics.html:133-134`'s stage-kind mismatch, `analytics.ts:106,112`'s
wrapper-vs-array mismatch) are gone, and no new error appears anywhere under `features/analytics/`.
**This means the Website as a whole does not currently build cleanly, for reasons spanning three
other, already-shipped chunks (7, 13) and the entire generated API client barrel, none of them
this chunk's to fix** — flagged here and in `PROGRESS.md` for a dedicated remediation session; the
fix for (1) is a `ng-openapi-gen` template/generation-config change (`export type { X }` for every
interface, or an `isolatedModules`-tolerant re-export style) affecting the whole barrel, and (2)-(4)
are per-feature fixes in Chunks 7/13's own code, both well beyond "a small, targeted addition to a
real, already-built component" (Decision 8's own framing for this chunk).

## Chunk 8 — candidate profile page: implemented (2026-09-24)

Built `features/candidates/` (`CandidateProfileComponent`, standalone, selector
`app-candidate-profile`), routed at `candidates/:id` inside the authenticated shell, gated by
`Permission.ViewCandidates` (`app.routes.ts`, same shape as the `ghosted` route). New
`features/candidates/candidate.service.ts` (`CandidateService`) wraps every
`CandidateController` route this page needs; `shared/models/candidate.ts` gained
`Candidate.tags`/`resumeFileName`, `CandidateNote`, `CandidateTimelineEvent` (+ the
`CandidateTimelineEventType` string union — confirmed the API's global
`JsonStringEnumConverter` serializes `CandidateTimelineEventTypeConstants` as its string name,
not its ordinal), `ParsedResumeFields`, `CandidateResumeUploadResult`, and
`UpdateCandidatePayload`.

Four sections on one page, per this entry's own design notes below: **header** (read-only
contact info + resume download/attach, the download done via `HttpClient`
`{ responseType: 'blob' }` and a temporary object-URL anchor since the auth interceptor
attaches the bearer token to `HttpClient` requests but not to a plain `<a href>`; a successful
upload with non-empty `parsedFields` shows a dismissible "we found these details" prompt —
confirm-before-apply, never auto-applied, same spirit as the public apply flow's own
autofill), **tags** (chip list with inline remove + an add box, 50-char hint only, no hard
client-side cap), **notes** (always-visible add box, prepended locally on success, list
reversed client-side for display since the API returns oldest-first), and **timeline**
(vertical list with a small CSS badge per `eventType`; a `ticketId` links to `/board`, using
`jobTitle` as the link text when present — this app still has no ticket deep-link route, same
gap `ghosted.ts` already documents).

**Entry point:** `ticket-detail.html`'s previously disabled, read-only "Candidate" text input
is now a link to `/candidates/{{ ticket.candidateId }}` (`ticket-detail.ts` gained a
`RouterLink` import), styled to still read as a form-field row rather than a plain inline
link.

## Chunk 9 — outcome reasons, rejection templates, in-product candidate email: implemented (2026-09-24)

Built all four Angular surfaces this chunk's own design notes below called for, plus a small
pre-existing bug fix (see this file's Chunk 20 entry) that Part B's own new code would
otherwise have inherited.

**Bug fix first:** `shared/models/pipeline.ts` had a hand-written numeric `StageKind` enum with
a doc comment claiming the RestApi has no `JsonStringEnumConverter` — false since Chunk 20 added
a global one to `Program.cs`. Never fixed before now because nothing under `features/board/`
actually read `PipelineStage.kind` at runtime. Fixed the same way `features/analytics/analytics.ts`
/ `features/portal/candidate-portal.ts` already fixed their own reads of this field: `kind` is
now typed as the generated `StageKindConstants` string enum (`api/models/stage-kind-constants.ts`),
imported directly per this app's one precedented exception to "never import from `api/`" for a
faithful string-enum mirror. `StageMilestone` (still unused anywhere) was left alone.
`ticket.service.ts`'s `list()` `stageKind` filter param (never actually called) was retyped to
match.

**Reason picker on drag-and-drop** (`features/board/board.ts`) — there was no stage-move dialog
to add a picker to; `onTicketDropped` now defers the optimistic move for a Rejected/Withdrawn
target into a new `pendingStageMove` signal, rendered in `board.html` as a new standalone
`shared/components/outcome-reason-prompt/` overlay (this app has no modal framework yet, so this
is a small purpose-built one, not a general one). Confirming performs the same optimistic-update
+ `moveStage()` this app already did for every other target kind, now passing `outcomeReasonId`;
cancelling leaves the card exactly where it was (nothing ever moved). New
`shared/services/outcome-reason.service.ts` (full CRUD, built once for both this and the admin
screen below) and `shared/models/outcome-reason.ts`.

**⚠ Permission gap, not fixed here:** `OutcomeReasonController.List` is
`[HasPermission(ManageOutcomeReasons)]` only — an admin-configuration permission, not one every
recruiter doing a kanban drag necessarily holds. The reason picker calls the real endpoint as it
exists; a recruiter without `ManageOutcomeReasons` will get a 403 fetching the reason list when
dragging into Rejected/Withdrawn. Flagged for a decision, not silently worked around (no new
endpoint invented, no data duplicated).

**Admin CRUD** (`features/admin/outcome-reasons/`, `features/admin/email-templates/`) — same
signal + inline-form shape as `CustomFieldsComponent`. New `shared/services/email-template.service.ts`
/ `shared/models/email-template.ts`. The email-template editor shows the four-token allow-list as
a static hint block; a save that hits the server's unknown-token rejection surfaces that message
via a new `shared/utils/http-error.ts` (`extractServerErrorMessage`) rather than a generic toast —
this app's existing `catchError` handlers elsewhere all assume a flat `{ message }` body, which
does not reliably match every validation-error shape this endpoint can return, so the helper tries
several known shapes before falling back to a generic message. Both screens routed into
`admin.routes.ts` and `admin-layout.html`'s nav. **Route gating:** the existing admin child routes
(`custom-fields`/`users`/`company`) have no per-child permission guard of their own — only the
parent `admin` route's combined permission list in `app.routes.ts`. Matched that pattern:
`Permission.ManageOutcomeReasons` was added to that same list, rather than inventing a per-child
guard style this app doesn't otherwise use.

**Send email + sent-email log** (`features/board/ticket-detail/ticket-detail.ts`) — a new compose
section fetches the candidate (for `firstName`/`lastName` and the no-email-on-file check),
`EmailTemplateService.list()`, and `CompanyService.get()` (for `company.name`, same cross-feature
import `ghosted.ts` already uses); a template picker or "Ad hoc" Subject/Body, with a live
client-side token-substitution preview (there is no server preview endpoint — plain string
replace, matching this chunk's own design notes below) that always matches what `sendEmail()`
actually sends. A no-email candidate disables the section with an explanation up front rather
than only surfacing the server's 4xx after submit. The "Sent emails" list under it shows
newest-first (reversed from the API's oldest-first order), threaded in near the existing stage
history section.

## Chunk 7 — apply flow: designed, not built (2026-09-21) [SUPERSEDED]

`TIER0-CHUNK7-SPEC.md` scoped Angular work to design-only this chunk (§1) — no TypeScript was
written. The backend now supports the full flow (`PublicApplicationController`:
`GET .../questions`, `POST .../resume`, `POST .../apply`, `POST .../funnel-events`), closing the
"no Apply affordance" gap Chunk 6 deliberately left on `job-detail`.

**For whoever builds `features/careers/apply/` next:** a multi-step form reachable from a real
"Apply" button on `job-detail` (replacing the "no affordance" note above once this is built) —
resume upload first (`POST .../resume`, returns a storage key + filename to carry into the rest
of the form), then progressively-disclosed screener questions honoring `DisplayOrder` and the
effective `IsRequired` flag from `GET .../questions`, submitting `POST .../funnel-events` calls
(`Started` once on load, `QuestionViewed`/`QuestionAnswered` per question, `Submitted` on success)
keyed by a `SessionId` generated once per form load and kept in memory only, ending on a plain
confirmation screen — no email is ever sent (Decision 12), so the confirmation screen itself is
the only acknowledgment a candidate gets. `POST .../apply` returns a `TicketModel`; a 409-shaped
rejection (matching `TicketId`/candidate email already having a live application) should show a
"you've already applied" message rather than a generic error, and a 404 (job closed/unposted
since page load) should route back to the job list rather than showing a broken form.

## Chunk 8 — candidate profile page: designed, not built (2026-09-21) [SUPERSEDED]

**Built 2026-09-24 — see this file's own "Chunk 8 — candidate profile page: implemented
(2026-09-24)" entry above** for what was actually shipped (`features/candidates/`, routed at
`candidates/:id`, linked from `ticket-detail.html`'s "Candidate" field). The design notes
below are kept for history, same as this file's own Chunk 7 entry above.

`TIER0-CHUNK8-SPEC.md` scoped Angular work to design-only this chunk (§1 Decision 15) — no
TypeScript was written. The backend now supports a full candidate profile view.

**For whoever builds the profile page next:** one screen per candidate (reachable from the
candidate list / a ticket's card), roughly:

- **Header** — contact info (`CandidateModel`: Name/Email/Phone/Source) + the existing resume
  download/preview affordance from Chunk 7 (`GET /candidates/{id}/resume`), plus a new "Attach
  resume" action for candidates with none yet (`POST /candidates/{id}/resume`, `IFormFile` —
  surface `ParsedFields` in a small "we found this, want to update the contact fields?" prompt
  rather than auto-applying it, same confirm-before-apply spirit as the public apply form).
- **Tags** — a chip list (`CandidateModel.Tags`) with inline add (`POST /candidates/{id}/tags`,
  a plain text input, 50-char client-side hint matching the server cap) and per-chip remove
  (`DELETE /candidates/{id}/tags/{tag}`). No autocomplete/suggestions — there's no tag catalog
  (Decision 9).
- **Notes** — a simple reverse-chronological list (`GET /candidates/{id}/notes`, oldest-first from
  the API — reverse client-side for display) with a single always-visible "add a note" textarea +
  button (`POST /candidates/{id}/notes`). No editing/deleting affordance in the UI at all — the
  API doesn't support it (Decision 11), so don't build a control that would 404.
- **Timeline** — a vertical list (`GET /candidates/{id}/timeline`, already chronologically
  ordered), one icon per `CandidateTimelineEventTypeConstants` value
  (`Created`/`SourceChanged`/`Applied`/`StageChanged`), each row showing `OccurredAt` +
  `Description` (already human-readable server-side — don't rebuild that text client-side) +, when
  present, a link to the `JobId`/`TicketId` the event is about.

None of this needs a new Angular service beyond extending whatever already calls
`CandidateController` for the existing profile fields — every new endpoint is a plain
authenticated JSON call, no special auth/anonymous handling like the public career-site/apply
surfaces need.

## Chunk 9 build notes — outcome reasons, rejection templates, in-product candidate email (2026-09-21, design-only) [SUPERSEDED]

**Built 2026-09-24 — see this file's own "Chunk 9 — outcome reasons, rejection templates, in-product candidate email: implemented (2026-09-24)" entry above** for what was actually shipped. The design notes below are kept for history, same as this file's own Chunk 7/8 entries.

No TypeScript was written this chunk (TIER0-CHUNK9-SPEC.md §0 Decision 13/§1 — Angular remains
design-only). For whoever builds this next:

- **Reason picker on the stage-move dialog** — when the target stage's `Kind` is
  Rejected-/Withdrawn-kind, show a required (Rejected) or optional (Withdrawn) dropdown sourced
  from `GET /outcome-reasons?stageKind=...`. Submitting the move without a reason on a
  Rejected-kind target gets a 4xx from `PUT /tickets/{id}/stage` (`InvalidOperationException`
  server-side) — surface that inline, don't pre-validate client-side only, since the server is the
  real source of truth for which stages are Rejected/Withdrawn-kind.
- **Template gallery + editor under tenant settings** (`ManageOutcomeReasons`-gated) — plain CRUD
  over `GET/POST/PUT/DELETE /email-templates` and `/outcome-reasons`. The editor needs a visible,
  inline reminder of the exact four allowed tokens (`{{candidate.first_name}}`,
  `{{candidate.last_name}}`, `{{job.title}}`, `{{company.name}}`) — there is no autocomplete/
  insert-token helper built server-side, but a save that uses an unrecognised token 4xxs with the
  offending token named in the error, so the UI should surface that message directly rather than
  a generic "invalid template" toast.
- **"Send email" action on a ticket** — a template picker (optional; ad hoc if left blank, in
  which case Subject/Body become required inputs) feeding `POST /tickets/{id}/emails`. Show the
  *rendered* preview before sending if the UI wants a confirm step — there is no separate
  preview-only endpoint; the render only happens as part of the actual send, so a true preview
  would need to duplicate the four-token substitution client-side (safe to do — it's plain string
  substitution, no server state) or accept that "preview" and "send" are the same call.
- **Sent-email log** — `GET /tickets/{id}/emails`, oldest-first, threads naturally into the
  ticket's existing history/timeline view alongside `GET /tickets/{id}/history`. There is no
  delivery-status concept to show (Decision 8's placeholder sender can't meaningfully fail in a
  modelled way yet) — a listed `TicketEmail` row means "queued to the outbox," not "delivered."
- A candidate with no email on file rejects the send with a clear 4xx
  (`InvalidOperationException` server-side) — the UI should disable/explain the send action
  up front when `CandidateModel.Email` is null, rather than only surfacing the server error after
  a submit.


## Chunk 10 — design notes for interview scheduling (2026-09-21, backend-only pass) [SUPERSEDED -- see "Chunk 10 staff-facing follow-up" below; panel scheduling existed since commit 3ccdc7b (undocumented here until now), reschedule + the offer builder close the rest]

TIER0-CHUNK10-SPEC.md §0 Decision 12 scoped this chunk to backend-only — no Angular code was
written. For whoever builds the frontend next:

- **A panel-scheduling dialog on a ticket** — create/reschedule an `InterviewPanel`: start/end
  time, an optional location/link, optional internal notes, and a multi-select of participants
  drawn from that job's `Interviewer`/`HiringManager` `JobRoleActor` rows only (the API rejects
  anyone else, naming the offending id — the picker should filter client-side too, so the error
  is a defense-in-depth backstop, not the primary UX).
- **A self-scheduling-offer builder** — pick participants (same filtered set as above), an
  expiry date/time (must be future), and 1–10 candidate time options; on save, show the
  resulting public link (`{careerSiteBaseUrl}/public/{tenantSlug}/scheduling/{token}`) as a
  copyable string — there is no in-product send yet (Decision 6), so the staff member pastes it
  into an ad hoc email via the existing `POST /tickets/{id}/emails` themselves.
- **The anonymous candidate-facing slot-picker page** — reads `GET
  /public/{tenantSlug}/scheduling/{token}` (job title, company name, expiry, and the list of time
  options — no interviewer identities, no token echoed back); posts the chosen option's id to
  `POST .../select`; shows the returned confirmation (time + location only, nothing else). A
  wrong/expired/cancelled/already-fulfilled token all render the same "this link isn't valid"
  state — the API deliberately gives the frontend no way to tell them apart.
- **A panel/offer list threaded into the ticket's existing history view** — alongside the stage
  history and email log already there (Chunks 1/9), list `InterviewPanel` rows (time, location,
  participants, `Scheduled`/`Cancelled`) and `InterviewSlotOffer` rows (status, expiry, and
  whether each option was selected) so a recruiter sees the full scheduling picture for a
  candidate in one place.

Time zones: every timestamp from the API is UTC (`InterviewPanel.ScheduledStart`/`ScheduledEnd`,
`InterviewSlotOption.Start`/`End`) — converting to the viewer's local time zone for display is
entirely a frontend concern this chunk does not address.


## Chunk 10 staff-facing follow-up: reschedule + self-scheduling-offer builder, chunk fully closed (2026-09-25)

Investigated while picking up the rest of Chunk 10's staff-facing surface (per the design notes
above). Two findings:

1. **The panel-scheduling dialog already existed, undocumented.** `features/board/ticket-detail/
   ticket-detail.ts`/`.html`/`.scss` already had a full "Interview panels" section — list
   existing panels, a create form (start/end, optional location/notes, a participant checkbox-list
   filtered to `JobRoleConstants.Interviewer`/`HiringManager`), client-side validation, and cancel
   — landed in commit `3ccdc7b` ("Chunk 11 (scorecards half) part 2: interview-kit builder,
   scorecard submission form/review, and panel scheduling UI"), which bundled the panel-scheduling
   piece in without ever cross-referencing this file's own Chunk 10 design-notes section. So it
   was real, working code the whole time — this file just never said so, which is why the design
   notes above still read "staff-facing panel-scheduling dialog ... unbuilt" until this pass.

2. **This piece adds what was still actually missing**: reschedule (the `PUT /tickets/{id}/
   interview-panels/{panelId}` route existed server-side but had no frontend caller —
   `ticket.service.ts`'s `updateInterviewPanel()` plus an "Edit" affordance on each panel row that
   opens the same form pre-filled, in a reschedule-vs-create mode keyed off a new
   `editingPanelId` signal), and the entire self-scheduling-offer builder (nothing existed for it
   anywhere in the frontend before this piece): `shared/models/interview-slot-offer.ts`,
   `ticket.service.ts`'s `getInterviewSlotOffers()`/`createInterviewSlotOffer()`/
   `cancelInterviewSlotOffer()`, and a new "Interview slot offers" section in `ticket-detail.ts`/
   `.html`/`.scss` — create/list/cancel, mirroring the panel section's exact idioms (signal-per-
   field state, `onXInput(event: Event)` handlers, `extractServerErrorMessage`, `app-form-field`/
   `app-button`), plus a copyable candidate-facing scheduling link
   (`{origin}/scheduling/{tenantSlug}/{token}`) shown for any `Open` offer.

With this, nothing in the original design note's staff-facing bullet list remains unbuilt — the
anonymous candidate-facing slot-picker page (already implemented, see "Chunk 10 — interview
self-scheduling: implemented" above) and the panel/offer history list (now covered by the
"Interview panels"/"Interview slot offers" sections living directly in the ticket detail panel,
rather than a separate combined list — the two sections together give the same "full scheduling
picture in one place" the design note asked for) close out the rest of the design note's scope.

Also, this piece added `TenantSlug` to `CurrentUserModel`/`GET /users/me` (backend, done by the
lead session directly, not this piece) so the offer builder's copyable link
(`{origin}/scheduling/{tenantSlug}/{token}`) has a real value to read — no staff-facing endpoint
exposed the caller's own tenant slug before (Company/GET-company is ManageCompanySettings-gated
and has no Slug field anyway; the JWT deliberately carries no TenantId/slug; Tenant.Slug lives
only in the Admin DB). Landed on `/users/me` specifically because it's already fetched
unconditionally for every authenticated session with no permission gate.


## Chunk 11 (scorecards half) — design notes for the kit-builder, submission form, and review list (2026-09-21, backend-only pass) [SUPERSEDED]

TIER0-CHUNK11-SPEC.md's scorecards half is backend-only this chunk (same posture as Chunk 10) — no
Angular code was written. For whoever builds the frontend next:

- **A per-job scorecard-catalog editor** (under a job's settings, alongside the existing
  Opening/CustomField editors) — categories (max `ScorecardService.MaxCategories` = 4) each
  holding attributes (max `ScorecardService.MaxAttributesPerCategory` = 6), each attribute a short
  label plus optional guidance text. Deleting a category or attribute that already has a real
  interviewer rating against it is rejected by the API (`InvalidOperationException`) — the UI
  should disable (not just error-toast) delete on any attribute/category once at least one
  submission references it, and explain why in a tooltip rather than only reacting to the 400.

- **An interview-kit builder on a panel** (`InterviewKitController`) — pick up to
  `SaveInterviewKitModel.MaxFocusAttributes` = 6 "focus attributes" from the job's scorecard
  catalog to spotlight for this specific panel, plus free-text custom questions (each optionally
  tagged back to one scorecard attribute, or left untagged). The picker should call `GET
  /tickets/{id}/scorecard-attribute-coverage?excludeInterviewKitId={id}` (Decision 5) and show a
  small count badge per attribute — "already covered by N other panel(s) on this ticket" — so an
  interviewer building a kit can deliberately spread coverage across the loop instead of everyone
  focusing on the same one or two attributes. `excludeInterviewKitId` should be passed when
  editing an existing kit so it doesn't count itself.

- **A scorecard submission form** (`ScorecardSubmissionController`) — `GET mine` to load/resume a
  draft, `PUT mine` to save-as-draft repeatedly (autosave-friendly — it's idempotent upsert, not
  append), `POST mine/submit` as the explicit final action. The form should visibly distinguish
  "focus attributes" (from the kit) from "other attributes" (rest of the job's scorecard, still
  ratable but not spotlighted) and let the interviewer answer any custom questions. Submit is
  disabled client-side until an overall recommendation is chosen (the API rejects submit with a
  null `OverallRecommendation` — mirror that as a disabled-button state, not just a 400). Once
  submitted, the form should go read-only — the API rejects any further `PUT mine` once
  `Status == Submitted` for that kit.

- **A submission review list** (`GET /interview-kits/{kitId}/submissions`) — this is the one place
  the frontend must reflect Decision 6's visibility gate faithfully rather than assume "if I can
  call it, I see everyone": the same endpoint returns either just the caller's own row, or every
  panelist's row, depending on server-side state (own submission already `Submitted`, or the
  caller holds the tenant-wide `ViewScorecards` permission bypass). The UI should not attempt to
  infer or pre-compute which case applies — just render whatever rows come back, and if there's
  exactly one row and it's the caller's own unsubmitted draft, show a "submit yours to unlock the
  rest of the panel's scorecards" hint rather than an empty-feeling list.

No new public/anonymous surface this chunk — every scorecard action is an authenticated staff
action behind the existing session, same as the rest of the ticket/job workspace.


## Chunk 11 (scorecards half) update — catalog editor implemented (2026-09-24)

The per-job scorecard-catalog editor bullet above is now built. **The kit-builder, submission
form, and review list bullets above are still pending** — not touched by this piece, still
exactly as described above for whoever builds them next.

This piece's own investigation found the "under a job's settings, alongside the existing
Opening/CustomField editors" framing in the original design note above to be **false**: there
was, and had never been, any staff-facing job settings/detail/edit page in this app —
`JobService` had only `list()`, and `features/careers/job-detail/` is the unrelated public
careers-site page. Building a full job-management app was out of scope, so this piece added the
minimum real scaffolding the scorecard feature needed:

- **`shared/models/scorecard.ts`** — `Scorecard`, `SaveScorecardPayload`, `ScorecardCategory`,
  `SaveScorecardCategoryPayload`, `ScorecardAttribute`, `SaveScorecardAttributePayload`, mirroring
  `ScorecardModel`/`SaveScorecardModel`/`ScorecardCategoryModel`/`SaveScorecardCategoryModel`/
  `ScorecardAttributeModel`/`SaveScorecardAttributeModel` field-for-field.
- **`shared/services/scorecard.service.ts`** (`ScorecardService`) — the full CRUD surface named
  in the original design note's endpoint list: `get`/`create`/`update` on the scorecard itself,
  `addCategory`/`updateCategory`/`deleteCategory`, `addAttribute`/`updateAttribute`/
  `deleteAttribute`. **Reuse this service unmodified** for the kit-builder and submission-form
  pieces still pending above — it is deliberately not scoped narrower than "the whole scorecard
  CRUD surface" so later screens that only read the catalog (kit-builder's focus-attribute
  picker, submission form's attribute list) don't need a second service.
- **`features/jobs/job-list/`** (`JobListComponent`, route `/jobs`, `Permission.ManageJobs`) — a
  new, deliberately minimal staff job list (title + open/closed badge) whose only job is to link
  each row to that job's scorecard. Not a job-management page: no create/edit-job-title
  affordance, no other job settings. This is new scaffolding this chunk needed to exist, not
  something the original design note anticipated.
- **`features/jobs/job-scorecard/`** (`JobScorecardComponent`, route `/jobs/:id/scorecard`,
  `Permission.ManageJobs`) — the catalog editor itself. `GET /jobs/{id}/scorecard` 404 means no
  scorecard yet (there is no separate "has scorecard" flag on `Job`) and renders a "Create
  scorecard" (name-only) form instead of the catalog. Once a scorecard exists, categories (max 4)
  and each category's attributes (max 6) render with the same inline create/edit-form shape as
  `features/admin/custom-fields/custom-fields.ts`, nested one level. The category/attribute count
  caps ARE pre-empted client-side (disabled "Add" state past the cap, since the count is already
  visible from the last fetch's array length) — but the "can't delete a category/attribute a real
  rating already references" rule from the original design note above is genuinely **not**
  pre-empted: confirmed directly that `ScorecardAttributeModel`/`ScorecardCategoryModel` carry no
  `isReferenced`/`hasSubmissions` flag or equivalent, so — unlike the original design note's
  suggestion to "disable (not just error-toast) delete" — delete is always clickable here, and a
  rejection surfaces via `extractServerErrorMessage(err, ...)` in an error toast. Whoever builds
  the kit-builder/submission-form/review-list pieces should not assume a client-side signal for
  this exists either; it doesn't, anywhere in the current model shapes.
- **`app.routes.ts`** — added the two routes above alongside the existing `ghosted`/
  `candidates/:id` entries.
- **`core/layout/app-shell/app-shell.html`** — added a `Jobs` top-nav link gated on
  `Permission.ManageJobs`, matching the existing permission-gated links.

Error handling reuses `shared/utils/http-error.ts`'s `extractServerErrorMessage` (built for
Chunk 9) for every create/update/delete error toast in this piece, per that file's own doc
comment's intent.

Build verified the same way as the Chunk 6/7 note above: `tsc --noEmit -p tsconfig.app.json` and
`ng lint` both clean; `ng build --configuration development` shows the known pre-existing
`apply.ts:188` `optOutOfIntegrityChecks` error and nothing else, and `job-list` (the new
staff-facing one) and `job-scorecard` were confirmed to compile — including Angular's own
template type-checking — as separate lazy chunks by temporarily patching `apply.ts` locally
(not committed, reverted byte-for-byte afterward) to get a full, error-free `ng build`.

## Chunk 11 (scorecards half) update — kit-builder, submission form, review list, and panel scheduling UI implemented (2026-09-24)

The kit-builder/submission-form/review-list bullets left pending by the "catalog editor
implemented" update above are now built, completing both halves of this design note (now tagged
`[SUPERSEDED]` above). This piece also built the staff-facing interview-panel scheduling UI that
Chunk 10's own design note assumed already existed but never did (confirmed directly: before this
piece, no Angular code anywhere in this app could create or list an `InterviewPanel` —
`features/scheduling/scheduling.ts` is the unrelated candidate-facing public slot-picker). The
self-scheduling-offer builder (`InterviewSlotOffer`) that Chunk 10's note also describes is still
not built — out of scope for this piece, left exactly as that note describes it for whoever
builds it next.

**New models** — `shared/models/interview-panel.ts` (`InterviewPanel`,
`SaveInterviewPanelPayload`), `shared/models/job-role-actor.ts` (`JobRoleActor`),
`shared/models/interview-kit.ts` (`InterviewKit`, `SaveInterviewKitPayload`, `CustomQuestion`,
`SaveCustomQuestion`, `ScorecardAttributeCoverage`), `shared/models/scorecard-submission.ts`
(`ScorecardSubmission`, `SaveScorecardSubmissionPayload`, `ScorecardSubmissionRating`,
`ScorecardSubmissionAnswer`) — each mirrors its `…Model`/`Save…Model` C# counterpart
field-for-field, importing the existing generated `JobRoleConstants` /
`InterviewPanelStatusConstants` / `ScorecardRatingConstants` /
`ScorecardSubmissionStatusConstants` string enums from `api/models/` directly, the same
precedented exception to "never import from `api/`" `StageKindConstants` already uses elsewhere
in this app.

**New services** — `shared/services/job-role-actor.service.ts` (`JobRoleActorService.list`),
`shared/services/interview-kit.service.ts` (`InterviewKitService.get/create/update/getCoverage`),
`shared/services/scorecard-submission.service.ts`
(`ScorecardSubmissionService.list/getMine/saveMine/submitMine`). `shared/services/scorecard.service.ts`
was reused unmodified, exactly as its own doc comment asked.

**Two flagged permission-scoping gaps**, same category as the already-documented
`TicketController` `EditCandidates`-only gap on panel scheduling itself (restated, not fixed, per
that controller's own doc comments):
1. `GET /jobs/{jobId}/actors` (the eligible-participant list for the panel-scheduling picker) is
   `[HasPermission(ManageJobs)]`, not job-scoped and not `EditCandidates` — a caller who can
   schedule a panel (`EditCandidates`) may not hold `ManageJobs` and gets a 403 fetching this
   list. Handled the same way `TicketLookupService` already handles its own permission-gated
   `/users` fetch: a failed fetch degrades the participant picker to empty (with an explanatory
   message) rather than blocking the rest of the panel form.
2. `InterviewKitController`'s `Create`/`Update` are also `[HasPermission(ManageJobs)]`, not
   `EditCandidates` and not job-scoped — a caller who scheduled the panel itself may not be able
   to build its kit. No client-side workaround is possible or attempted; a rejection surfaces via
   `extractServerErrorMessage` like any other write error.

**Route-keying correction to the plan's own loose phrasing**: `InterviewKitController`'s real
route is keyed purely by `panelId` (`interview-panels/{panelId}/kit` — it resolves
`panelId -> ticketId` internally via a server-only query with no client-reachable equivalent),
while `ScorecardSubmissionController`'s route is keyed by the `InterviewKit`'s own `id`
(`interview-kits/{kitId}/submissions/...`), not by `panelId`. Built accordingly:
- **`features/interview-kits/kit-builder/`** (`KitBuilderComponent`, route
  `tickets/:ticketId/interview-panels/:panelId/kit`, `Permission.ManageJobs`) — carries both
  `ticketId` and `panelId` in the URL (rather than router state or a query param) since
  `InterviewKitController` gives no client path from `panelId` alone to the ticket's `jobId` (for
  the job's scorecard) or to the ticket-scoped coverage-count endpoint. `GET
  /jobs/{jobId}/scorecard` 404 means the job has no scorecard yet (dead-end message + link to
  `/jobs/:id/scorecard`); `GET /interview-panels/{panelId}/kit` 404 means no kit yet (renders a
  "Create kit" form in place of "Update kit", same create-vs-edit 404 pattern
  `job-scorecard.ts` uses). Focus-attribute picker caps at `SaveInterviewKitModel.MaxFocusAttributes`
  (6), pre-empted client-side, with a per-attribute coverage-count badge from `GET
  /tickets/{ticketId}/scorecard-attribute-coverage` (`excludeInterviewKitId` passed once a kit
  exists, omitted while creating). Free-text custom questions each optionally tag one scorecard
  attribute via a dropdown sourced from the same catalog.
- **`features/interview-kits/scorecard-submission/`** (`ScorecardSubmissionFormComponent`,
  route `tickets/:ticketId/interview-panels/:panelId/kit/submission`, `Permission.SubmitScorecard`)
  — resolves the kit via `panelId` first, then uses the loaded `kit.id` for every
  `ScorecardSubmissionController` call, per the route-keying correction above. `GET mine` 404
  means start from an empty draft, not an error (same "404 means doesn't exist yet" posture).
  Focus attributes (from the kit) render in their own section, visually separated from "other
  attributes" (the rest of the job's scorecard, still ratable). Every attribute and the overall
  recommendation use the same four-point `ScorecardRatingConstants` `<select>`. "Save draft" calls
  `PUT mine` (idempotent upsert, no actual autosave-on-interval — not asked for). "Submit" is
  disabled client-side until an overall recommendation is picked, mirroring the server's own
  null-recommendation rejection as a disabled-button state; it first re-saves the draft (so
  `SubmitMine`, which acts on the already-persisted `OverallRecommendation`, sees the latest
  edits) then calls `POST mine/submit`. Once the loaded submission's `status === 'Submitted'`,
  every input is disabled — the API rejects any further `PUT mine` once submitted, so the UI
  doesn't pretend otherwise. The genuine server-side "must be an `InterviewPanelParticipant` on
  the kit's panel" rejection on `PUT mine` has no client-side pre-check (none is possible) and
  surfaces via `extractServerErrorMessage` like any other write error.
- **`features/interview-kits/submission-review/`** (`SubmissionReviewComponent`, route
  `tickets/:ticketId/interview-panels/:panelId/kit/submissions`,
  `[Permission.SubmitScorecard, Permission.ViewScorecards]`) — same panel-keyed kit resolution,
  then `GET /interview-kits/{kitId}/submissions`, rendering exactly whatever rows come back
  without inferring the visibility rule. Special case built per the original design note's own
  guidance: when the response is exactly one row and it's the caller's own unsubmitted `Draft`
  row, shows a "submit yours to unlock the rest of the panel's scorecards" hint (with a link into
  the submission form) instead of a bare one-row list.

**New interview-panel scheduling UI on the ticket detail panel** (`features/board/ticket-detail/`)
— extended the same way the Chunk 9 email section and this chunk's own history/log sections were
added before it. `ticket.service.ts` gained `getInterviewPanels`/`scheduleInterviewPanel`/
`cancelInterviewPanel` (update/`PUT` was left unbuilt — optional per the plan, and no UI need for
it surfaced building this). New "Interview panels" section lists existing panels (status,
scheduled time range, location, participant names — resolved via the new job-scoped
`eligibleParticipants` list first, falling back to `TicketLookupService.userName` for a
participant no longer an eligible actor on the job), a "Cancel" button per `Scheduled` panel, and
a "Build kit" link into the kit-builder route for every `Scheduled` panel (always shown, per the
plan's own suggested approach — the kit-builder route itself resolves create-vs-edit from its own
`GET` 404, so no extra "does a kit exist yet" call was needed here). An inline "Schedule panel"
form (collapsed behind a button, same expand shape as `job-scorecard.ts`'s create-forms) covers
start/end (`datetime-local`), optional location/notes, and a checkbox-list participant picker
built from the new job-scoped eligible-participants list (filtered client-side to
`Interviewer`/`HiringManager`, the same allow-list the server enforces — a defense-in-depth
backstop per the design note, not the primary UX).

**Line-ending check (Amendment A7):** `ticket.service.ts` and `app.routes.ts` were already CRLF
(`grep -c $'\r'` == `wc -l` before editing) and remain so; `ticket-detail.ts`/`.html`/`.scss` and
this file were already LF-only (`grep -c $'\r'` was 0 before editing) and remain so. Every new
file (`shared/models/interview-panel.ts`/`job-role-actor.ts`/`interview-kit.ts`/
`scorecard-submission.ts`, the three new `shared/services/*.ts`, and every file under the new
`features/interview-kits/` directory) was written CRLF (`grep -c $'\r'` == `wc -l` on each,
confirmed individually).

Error handling reuses `shared/utils/http-error.ts`'s `extractServerErrorMessage` for every
create/update/cancel/save/submit error toast in this piece, same as every prior chunk since
Chunk 9.

## Chunk 11B — design notes for the offer builder, approvals queue, and candidate accept/decline page (2026-09-21, backend-only pass) [PARTIALLY SUPERSEDED -- candidate-facing accept/decline page built, see "Chunk 11B -- offer acceptance & e-signature: implemented" above; the offer/template/decline-reason catalog editors below are now built too, see "Chunk 11B -- offer letter template & decline reason catalog editors: implemented" further below; the staff-facing offer-builder form, status timeline, and approvals queue below are still unbuilt]

TIER0-CHUNK11B-SPEC.md Decision 12 scoped this chunk to backend-only — no Angular code was
written. For whoever builds the frontend next:

- **An offer-builder form on a ticket** — compensation amount/currency, start date, and an
  `OfferLetterTemplate` picker, editable only while `Status == Draft` (the API rejects `PUT` once
  submitted). Compensation fields should render as "hidden — requires View Compensation" rather
  than blank/zero for a viewer without that permission — `OfferModel.CompensationAmount`/
  `CompensationCurrency` come back `null` for them, not `0`/empty string, so the UI can
  distinguish "not entered" from "not visible to you."
- **A staff-facing status timeline on the offer** mirroring the graph directly: Draft ->
  Submitted for approval -> Approved -> Extended -> Accepted/Declined, with Rescinded/Rejected as
  side-branch terminal states. Each action button (`Submit for approval`, `Approve`, `Reject`,
  `Extend`, `Rescind`) should only render when the offer's current `Status` makes that action
  legal — the API enforces this server-side regardless, but a button that's always visible and
  sometimes 400s is worse UX than one that simply isn't there yet.
**Built 2026-09-25** — same section as the offer builder above; the status timeline is shown
as the offer’s current-status card plus a compact "Offer history" list of every prior offer on
the ticket, not a literal graph widget.
- **An approvals queue** (a tenant-wide view of every `PendingApproval` offer, gated by
  `ApproveOffer`) — `Approve` can 400 with a separation-of-duties message naming the conflicting
  `UserId`; the UI should show this as a clear, specific inline error ("You can't approve this
  offer — you submitted a scorecard for this candidate") rather than a generic failure toast,
  since it's a real, expected, non-bug rejection path a recruiter will hit routinely once
  scorecards and offers are both in daily use.
**Built 2026-09-25** — see "Chunk 11B — offer builder, status timeline & approvals queue:
implemented" near the top of this file. The separation-of-duties 400 is surfaced verbatim via
extractServerErrorMessage (this app’s standard error-toast helper), not pre-checked/predicted
client-side.
- **The candidate-facing accept/decline page** — reads `GET
  /public/{tenantSlug}/offers/{token}` (just `Status`, `RenderedSubject`, `RenderedBody` — render
  the letter body as the page's main content, since it's the one place compensation is disclosed
  to the candidate at all, Decision 11). Two actions: `POST .../accept` with a typed
  `SignedByName` field (labelled plainly as "Type your full name to accept," not styled as a real
  signature pad — Decision 9 is explicit that this is not a real e-signature product), and
  `POST .../decline` with an optional `OfferDeclineReason` picker (`GET /offer-decline-reasons`
  for the list, tenant-wide, no auth needed for this specific anonymous flow — note this means the
  frontend needs its OWN anonymous way to fetch decline reasons for this page, since
  `OfferDeclineReasonController` itself is `ExtendOffer`-gated; flag this to whoever wires the
  public page, since as built today an anonymous candidate cannot actually list decline reasons
  by name — only submit `OfferDeclineReasonId` if they already have one, which in practice means
  the decline UI probably ships as free text or a fixed small set embedded client-side until a
  public read endpoint for this catalog exists). [SUPERSEDED 2026-09-25: the public endpoint
  `GET /public/{tenantSlug}/offer-decline-reasons` exists and Chunk 30 wired the picker.] A wrong/expired/already-resolved token all render
  the same "this link isn't valid" state, same discipline every other public token flow already
  established.
- **Offer/template/decline-reason catalog editors** (`OfferLetterTemplateController`/
  `OfferDeclineReasonController`, both `ExtendOffer`-gated) — same catalog-editor shape Chunk 9's
  `EmailTemplateController`/`OutcomeReasonController` editors already use. The template editor
  should show `Version` read-only and surface the fixed six-token allow-list as inline
  autocomplete/reference chips (`{{candidate.first_name}}`, `{{candidate.last_name}}`,
  `{{job.title}}`, `{{company.name}}`, `{{offer.compensation}}`, `{{offer.start_date}}`) — the API
  rejects an unrecognized token by name, but a picker prevents the round-trip entirely.
  **Built 2026-09-25** -- see "Chunk 11B -- offer letter template & decline reason catalog editors:
  implemented" near the top of this file for what actually shipped.

**A real gap surfaced while writing these notes, not present in the spec's own text:** the public
decline-reason picker problem above (`OfferDeclineReasonController` has no anonymous read) is
worth flagging back to the spec author before frontend work starts, since it may change whether
Decline needs its own tiny public list endpoint. [RESOLVED: `PublicOfferDeclineReasonController` exists; see Chunk 30.]

No new public/anonymous surface beyond `PublicOfferController` itself this chunk.


## Chunk 12 — Analytics dashboard, design notes only (2026-09-21) [SUPERSEDED]

**Superseded the same way this file's Chunk 7 entry above already is** — flagged as a real,
uncross-referenced contradiction by `TIER0-CHUNK20-SPEC.md`'s own §0 Decision 8 (the two
Chunk 12 entries in this file previously had no link between them at all). This design-notes
entry describes the dashboard's shape as planned before any Angular code existed for it; the
"analytics dashboard: implemented" entry near the top of this file (2026-09-22) describes
what was actually built, which matches this section's own design closely (eight widgets, the
same suppression/maturity-gating rules) but is the real, current source of truth. Left below
for its still-useful per-widget detail (chart shapes, suppression rules) rather than deleted,
same as Chunk 7's own superseded entry.

Angular remains design-only this chunk (`GET /analytics/*`, `ViewAnalytics`-gated, per
`RestApi/AGENTS.md`). A single "Analytics" nav destination with eight report widgets, one per
`AnalyticsController` action, plus a tenant-wide `jobId` picker (optional everywhere except
Application Drop-off, where it's required) and a `[from, to]` date range picker defaulting to
trailing 90 days when left blank, matching the API's own default (`AnalyticsService.
DefaultWindowDays`) so an empty picker and an explicitly-set 90-day range render identically.
Time-in-stage and Pipeline Counts have no date-range control at all — they're "as of now"
snapshots and a past-dated filter on them would misrepresent the current board (Decision 8).

- **Every widget that shows a rate/percentage/median displays its N (or the pair of counts it was
  computed from) directly alongside the rate, never in a tooltip or a separate drill-down** — this
  is the literal point of Decision 4's "always show N," not a nice-to-have. A percentage with no
  visible count next to it anywhere in this surface is a bug against this chunk's own contract,
  not a style choice for a later pass to add.
- **A suppressed rate (`null` on the wire, per `AnalyticsSuppressionHelper`) renders as an explicit
  "Insufficient data" label, never a blank cell and never a misleading `0%`/`—`** — the count (N)
  next to it still renders normally; only the derived rate is replaced. Applies to: Funnel's
  per-stage `PassThroughRate`, Source Effectiveness's `PassThroughToHiredRate`, Application
  Drop-off's `SubmittedRate` and each question's `AnsweredRate`.
- **Funnel** — a horizontal step/bar chart by `Ordinal`, `ReachedCount` as the bar's own label
  (always shown even when the rate beside it is suppressed), and `CohortSize`/`ExcludedForMaturity`
  surfaced as a small caption above the chart ("142 entered, 6 excluded — too recent to have
  matured") rather than hidden — the transparency Decision 7 asks for is only real if a viewer can
  see it without digging.
- **Time in Stage** — a per-stage queue count plus median historical dwell, and a separate
  "Stalled" table (`StalledTickets`) linking each row to its Ticket; a stage with no `TargetDays`
  shows its queue/median normally but never appears in the stalled table and should say why (e.g.
  a small "no SLA target set" note) rather than implying zero stalled candidates is a real finding.
- **Time to Fill/Hire, Time to First Posted** — two headline stat tiles each (median + N), no
  chart needed at this data shape; these are the three reports with no maturity gating and no
  suppression, so nothing here is ever hidden.
- **Source Effectiveness** — a table, one row per source, `ApplicationCount`/`HireCount` always
  visible, `PassThroughToHiredRate` suppressed per the rule above; `"(unspecified)"` sources sort
  normally (not pinned last or first) since it's a real, meaningful bucket, not an error state.
- **Hires Over Time** — a simple weekly bar/line chart (`GetHiresOverTime`'s own fixed weekly
  bucketing — no granularity switch exists on the API, so the frontend has none either this
  chunk).
- **Pipeline Counts** — a simple current-count-per-stage bar chart, grouped by `Kind` for visual
  color-coding (Active vs. Hired vs. Rejected vs. Withdrawn vs. OnHold) the same way the kanban
  board itself already colors columns by `PipelineStage.Kind`.
- **Application Drop-off** — a funnel-shaped visual from `StartedCount` → `SubmittedCount`
  (suppressed `SubmittedRate` per the rule above), then a per-question table in the job's own form
  order (`Questions`, already server-ordered by `JobCustomField.DisplayOrder` — the frontend
  should NOT re-sort this list) showing `ViewedCount` and the (possibly suppressed) `AnsweredRate`
  per question, so a recruiter can see exactly which screener question is losing candidates.

No new public/anonymous surface this chunk — every one of these eight reports is an authenticated,
`ViewAnalytics`-gated staff view.

## Chunk 13 — candidate status portal, ghosted worklist (design notes only, 2026-09-22) [SUPERSEDED]

Angular remains design-only for this chunk. Two surfaces to design when this is built:

- **An anonymous public status page** (`GET /api/v1/public/{tenantSlug}/portal/{token}`) —
  job title, company branding (logo/primary color, same treatment the career site already
  gives them), the stage label as its own headline (never the raw internal stage name), an
  optional "Your contact" block (name + email, only when present — never a placeholder or
  "no contact assigned" message that implies something is missing), and an optional outcome
  reason line for a Rejected/Withdrawn ticket only when the tenant opted in. No login, no
  form, nothing for the candidate to do here beyond reading their status.
- **A "Ghosted candidates" worklist view** in the recruiter-facing app (`GET
  /api/v1/tickets/ghosted`) — a simple table (candidate, job, stage, days since entering
  stage), each row linking to that ticket's board card, so a recruiter can act on it (send a
  follow-up email, move the stage) in the same place they already do that work. Empty state
  should distinguish "nothing is ghosted right now" from "this feature isn't turned on" —
  the API can't tell those apart itself (both return `[]`), so if that distinction matters the
  frontend reads `Company.GuaranteedOutcomeNotificationEnabled` (already exposed via
  `GET /api/v1/company`) to decide which empty-state message to show.
- **Two new toggles on the Company settings page**, alongside `RequireOpeningsForJobs`/
  `RequireOpeningsForHires`: "Surface ghosted candidates" (`GuaranteedOutcomeNotification
  Enabled`) and "Show rejection reason to candidates" (`ShowOutcomeReasonToCandidates`),
  both defaulting off, both plain booleans — no additional configuration surface.

## Chunk 14 — talent pool, bulk actions, referrals (design notes only, 2026-09-22) [SUPERSEDED]

Angular remains design-only for this chunk. Four surfaces to design when this is built:

- **A "Talent pool" view/filter on the existing candidate list** (`GET /api/v1/candidates?
  inTalentPoolOnly=true`) — reuses the existing candidate list/grid, not a new page; a toggle or
  saved filter, not a separate route. Every existing column/search behavior carries over
  unchanged.
- **Bulk-select-and-act affordances on the board and candidate-list views** — checkboxes per
  card/row, an action bar appearing once at least one item is selected, offering "Move stage"
  (`POST /tickets/bulk/move-stage`, with an optional "and email a template" toggle exposing the
  same template picker `TicketController.SendEmail`'s UI already has) and "Tag" (`POST
  /candidates/bulk/tag`). Both calls return a per-item result list, never a single pass/fail — the
  UI should show per-item outcomes (e.g. "18 of 20 moved; 2 failed: ..."), not collapse a partial
  success into a single toast.
- **A CSV import dialog** on the candidate list (`POST /candidates/import`, `multipart/form-data`)
  — a file picker, a note that the expected columns are `FirstName,LastName,Email,Phone,Source`
  with a header row required, and a results table after upload showing each row's outcome
  (succeeded / failed + reason), same per-item reporting shape as the bulk actions above. Imported
  candidates land in the talent pool, not any job's pipeline — the dialog should say so plainly so
  a recruiter doesn't expect them to show up on a board.
- **A "Refer a candidate" entry point reachable by ANY logged-in user**, not gated behind any
  recruiting permission (Decision 7's own UI implication) — likely a top-level nav item or a
  simple standalone form (name, email, phone, an optional note on why), visible to every signed-in
  account regardless of role. `POST /candidates/refer` needs no permission at all, so the frontend
  route guarding this page must not add one either.

## Chunk 16 — design notes only: transition/rule/effect editor, board move affordance (2026-09-22) [SUPERSEDED]

Angular remains design-only for this chunk. What this unlocks, to design when it's built: a
transition/rule/effect editor on the pipeline admin screen (`GET/POST/PUT/DELETE
/pipelines/{pipelineId}/transitions`, `.../rules`, `.../effects`) — likely a per-pipeline panel
listing each `StageTransition` (from stage → to stage, or "any stage" for a global one) with its
ordered rules (kind, phase, a plain-language rendering of its `Config`) and effects (kind,
`Config`) editable inline, since transitions can be edited live on any pipeline with no draft
mode; and an available/disabled affordance on the board's move action, informed by `GET
/tickets/{id}/available-transitions` — a reachable stage whose Condition-phase rules currently
fail should render as present-but-disabled (with the rule's message as a tooltip/reason), never
hidden outright, so a recruiter always sees the full set of stages a ticket could reach.

## Chunk 17 Angular update -- automation rule-builder + run/audit-log view implemented, Chunk 17 complete (2026-09-24)

This file's own "Chunk 17 -- design notes only" entry above is now built in full -- both halves
(the rule-builder screen and the per-rule run/audit-log view) in one piece, no Part A/B split
needed the way Chunk 16 required. **The "Enable Automations" toggle this same design-notes entry
called for was NOT built by this piece -- it turned out to already exist.** A fully-wired
`automationsEnabled`/`formControlName="automationsEnabled"` checkbox was found already present in
`features/admin/company/company.ts`/`.html`, bound through `company.service.ts`'s generic
`get()`/`update()` against the real `Company`/`CompanyModel`/`UpdateCompanyModel` shape (confirmed
field-for-field against `CompanyModel.cs` before trusting it). This design-notes entry's own
toggle bullet above was therefore stale by the time this piece started -- flagged here as a
doc-staleness correction, not silently fixed in place, since the toggle's real origin (which
earlier piece of work added it) wasn't tracked down as part of this piece.

**New files:** `shared/models/automation.ts`, `shared/services/automation.service.ts`,
`features/admin/automations/automations.ts`/`.html`/`.scss`. **Edited:** `app.routes.ts`
(`Permission.ManageAutomations` added to the `admin` route's combined permission list -- the enum
member already existed in `core/auth/auth.models.ts`, no edit needed there), `admin.routes.ts`/
`admin-layout.html` (new `automations` child route and nav link after `pipelines`, no per-child
guard, matching every other `ADMIN_ROUTES` entry).

`AutomationController.cs`/`AutomationRuleModel.cs`/`AutomationRunModel.cs` were read directly
before writing any Angular, confirming this design-notes entry's own claims still held: every
action (including `ListRuns`) stays gated on `ManageAutomations`; `AutomationRuleQueryModel`'s
real filters are `JobId?`/`TriggerKind?`/`IsActive?` plus inherited paging;
`AutomationRunQueryModel` carries no rule-specific filters at all. The generated
`api/models/automation-*.ts`/`filter-*.ts` files this chunk needed already existed and were read
directly for exact field names before writing `shared/models/automation.ts`'s hand-written mirror
interfaces, the same "generated string enum imported, generated model interface hand-mirrored"
split `workflow.ts` already established. No discrepancy found between the generated client, the
real C# source, and the implementation brief this piece was handed -- nothing to flag as a
contradiction.

**Pagination differs from `workflow.ts`'s own precedent on purpose:** `StageTransition`s are an
unpaged per-pipeline `ListItemsModel` list, but `AutomationRuleQueryModel`/`AutomationRunQueryModel`
both derive from `PagingCriteriaModel`, so `automation.service.ts` follows
`candidate.service.ts`'s real `PaginatedResult<T>` pattern instead, and `automations.ts` reuses
`candidate-list.ts`'s `page`/`totalItems`/`totalPages` signal + `prevPage()`/`nextPage()` shape
twice over -- once for the rules list, once again for the run-history table nested inside
whichever single rule is expanded (`expandedRuleId`, one at a time, same discipline as
`pipelines.ts`'s own `expandedTransitionId`).

**Condition builder is a deliberate, already-decided scope-down, not a shortcut taken here:**
`AutomationRule.Condition` reuses the same recursive `FilterNodeModel` tree `SavedView.FilterAst`
uses, but no filter-builder UI exists anywhere in this app yet (`SavedView` itself is still
Angular-design-only), so this chunk ships only a flat, implicitly-AND'ed list of `Compare` clauses
-- no `Or`/`Not`/`StageHistory`/nested `And`. A condition shape this editor can't represent is
never dropped or mangled: it's flagged with a visible notice and a "Clear condition" button, the
original `FilterNode` held untouched and sent back unchanged unless that button is clicked. Worth
a future piece's attention once `SavedView`'s own filter-builder component gets built -- this
scoped-down editor and that one are natural candidates to converge on one shared component, since
they'd both be building/reading the identical `FilterNodeModel` AST.

`NotifyReferrer` (a documented backend stub reading no config field, no staff-notification
mechanism implemented anywhere in this codebase) is excluded from the selectable `ActionKind`
picker entirely rather than offered as a working no-op option, with a one-line note under the
picker instead -- matching this design-notes entry's own stated preference above.

Build verified the same way every prior chunk's own Website work has been:
`node node_modules/typescript/lib/tsc.js --noEmit -p tsconfig.app.json` shows only the known
pre-existing `apply.ts:188` `optOutOfIntegrityChecks` error; `ng lint` shows "All files pass
linting." Line endings (Amendment A7) confirmed individually for every new file (CRLF throughout)
and both before and after for every edited file (`app.routes.ts` stayed CRLF; `admin.routes.ts`/
`admin-layout.html` stayed LF-only) -- see `PROGRESS.md`'s matching 2026-09-24 entry for the exact
counts.

## Chunk 18 Angular update -- ticket deep link implemented, Chunk 18 complete (2026-09-24)

This file's own "Chunk 18 -- design notes only" entry above is now built in full. Both of its two
surfaces are done, across two separate pieces of work: the `SlaAlertingEnabled` toggle on the
Company settings page turned out to already exist (found fully wired in
`features/admin/company/company.ts`/`.html` during Chunk 17's own research -- see that chunk's
entry above and `PROGRESS.md`'s matching 2026-09-24 finding), so this piece's whole scope was the
second surface: **a working `/tickets/{ticketId}` deep link**, the exact route shape
`StaleCandidateAlertService.BuildBody` already builds (`{AppBaseUrl}/tickets/{ticketId}`,
confirmed directly against the real C# source before writing any Angular).

**No new page.** Reuses `BoardComponent`/`TicketDetailComponent` rather than building a
single-ticket view from scratch -- `app.routes.ts` gained a `tickets/:ticketId` route, same
`authGuard`-only shape as `board` itself, lazily loading the same `BoardComponent`.
`board.ts` injects `ActivatedRoute` (nullable `paramMap.get('ticketId')`, unlike
`candidate-profile.ts`'s `!`-asserted `id` param, since `board`'s own plain route carries no such
param) and, once its existing `load()` resolves, looks the ticket up in `boardTickets()` --
confirmed this is scoped by `GetBoard()`'s own visibility rules (`TicketVisibility`, formerly the private `TicketService.ApplyVisibility`) and carries no stage-kind
or pipeline filter at all, so it holds every ticket the caller is authorized to see regardless of
which column it would render in -- and never a separate, unscoped fetch, so an unauthorized caller
learns nothing beyond a "couldn't find that ticket" toast. A `deepLinkPending` guard makes this a
one-shot lookup: a later reload (a bulk move's own refetch, for instance) can never re-trigger the
auto-open and fight a user who has since closed the panel or opened a different ticket.

**Stage-history scroll, attempted and kept.** The design-notes entry above asked, "ideally," for
the opened panel to scroll itself to the stage-history/notes area so "advance them or reject
them" is one click away. `TicketDetailComponent` gained a `scrollToHistory` `@Input` (true only
for the one panel `board.ts` auto-opens via the deep link, via a new `openedViaDeepLink` signal --
false for every ordinary card-click open) and a `viewChild('historyHeading')` signal query on a
template-ref var added to the existing "Stage history" `<h3>`, scrolled into view from a
constructor `effect()` once that heading actually renders. `@ViewChild` was not used -- no
precedent for it exists anywhere in this codebase, and the app (Angular's signal-based APIs
throughout) made `viewChild()`/`effect()` the better fit; noted here as a small, reasoned
deviation from the brief's own suggested `ElementRef`/`ViewChild` wording, not from its intent.

**Files touched:** `app.routes.ts` (new route), `features/board/board.ts` (`ActivatedRoute`,
deep-link lookup/auto-open, `openedViaDeepLink` signal), `features/board/board.html`
(`[scrollToHistory]` binding), `features/board/ticket-detail/ticket-detail.ts`/`.html` (the scroll
enhancement). No new files.

Verified the same way as every prior chunk's own Website work:
`node node_modules/typescript/lib/tsc.js --noEmit -p tsconfig.app.json` shows only the known
pre-existing `apply.ts:188` `optOutOfIntegrityChecks` error; `ng lint` shows "All files pass
linting." Line endings (Amendment A7) confirmed before and after for every edited file, all five
keeping their own pre-existing convention unchanged (`app.routes.ts` stayed CRLF; `board.ts`/
`board.html`/`ticket-detail.ts`/`ticket-detail.html` stayed LF-only) -- see `PROGRESS.md`'s
matching 2026-09-24 entry for the exact counts.

**Chunk 18 is now complete** -- the `SlaAlertingEnabled` toggle (built earlier, outside this
piece's own scope) and this ticket deep link are both done.

## Chunk 19 Angular update -- kickoff panel on the job page implemented, Chunk 19 complete (2026-09-24)

This file's own "Chunk 19 -- design notes only" entry is now built in full. A kickoff panel was
added to `features/jobs/job-scorecard/job-scorecard.ts`/`.html`/`.scss` -- the de facto job
detail page for staff -- rendering above the existing scorecard catalog as its own independent
`app-card` section, exactly where this entry's own prior text called for it ("most naturally
alongside, not replacing, the existing scorecard-catalog panel that same page already
surfaces"). It has its own `kickoffLoading`/`kickoffLoadError`/`noKickoff` signal triple
(matching the page's pre-existing `loading`/`loadError`/`noScorecard` naming convention), so a
kickoff load failure or absence never blocks the scorecard section from rendering, and vice
versa -- the two fetches run independently.

**No kickoff yet / kickoff exists** follows the same 404-means-absent shape the scorecard half of
this page already established. Both the "Create kickoff" affordance (while absent) and "Edit"
(once a kickoff exists) are gated on `auth.hasPermission(Permission.ManageJobs)` -- the
established client-side gating pattern from `core/layout/app-shell/app-shell.ts`/`.html` --
degrading to a plain "No kickoff has been created for this job yet." message with no button for a
caller who lacks it. Both forms are the same two-required-textarea (Objectives, Qualifications)
shape as the page's own "Create scorecard" inline form.

**Three sign-off slots** (Hiring Manager / Recruiter / Coordinator) render as rows reusing the
page's own existing attribute-list/row styling. A signed slot is always a read-only "Signed by
{name} on {date}" state, visible to every caller who can read the kickoff and never hidden or
re-clickable, with the approver's user id resolved via `TicketLookupService.userName(id) ?? id`
(the same fallback `ticket-detail.ts`'s own `participantName()` already uses) and the date
formatted with `| date: 'medium'`, matching `ticket-detail.html`'s own history-row convention. An
unsigned slot is a "Sign as X" button, enabled only when the caller's own `userId`
(`AuthService.currentUser()`) matches a `JobRoleActor` row for that exact role on this job
(`JobRoleActorService.list(jobId)`, fetched best-effort in the constructor exactly the way
`ticket-detail.ts`'s own `eligibleParticipants` fetch already is -- degrading to every button
disabled, never an error, for a caller who lacks the tenant-wide `ManageJobs` permission that
endpoint requires). This page's own route (`jobs/:id/scorecard`) stays `ManageJobs`-gated exactly
as it already was, unchanged by this piece. A disabled button carries a short `[title]` tooltip
("You don't hold this role on this job"); the real authorization is always the sign-* endpoint's
own server-side `JobRoleActor` check, never this client-side hint alone. `IsFullySignedOff` is
shown as a small, purely informational status line ("N of 3 signed" / "Fully signed off") and
gates nothing else anywhere in the app, per this entry's own prior instruction -- no "kickoff
required" badge, no blocked scorecard creation, no blocked job posting.

**One doc-staleness correction, same category as Chunk 17's own toggle finding elsewhere in this
file:** this entry's prior text claimed the job-scorecard page already fetched
`GET /jobs/{id}/actors` "for other purposes." Checked directly before writing any code -- it did
not; `JobRoleActorService` was not used anywhere under `features/jobs/` before this piece. The
fetch is added fresh here, in `job-scorecard.ts`'s own constructor, following
`ticket-detail.ts`'s precedent rather than reusing a call that turned out not to exist.

**New files:** `shared/models/job-kickoff.ts`, `shared/services/job-kickoff.service.ts`
(`get`/`create`/`update`/`signAsHiringManager`/`signAsRecruiter`/`signAsCoordinator`, matching
`scorecard.service.ts`'s own shape). **Edited:** `features/jobs/job-scorecard/job-scorecard.ts`/
`.html`/`.scss`. No new routes.

Build verified the same way every prior chunk's own Website work has been:
`node node_modules/typescript/lib/tsc.js --noEmit -p tsconfig.app.json` shows only the known
pre-existing `apply.ts:188` `optOutOfIntegrityChecks` error; `ng lint` shows "All files pass
linting." Line endings (Amendment A7's discipline, applied here as every prior Website chunk's
entry has) confirmed for both new files (CRLF throughout) and both before and after for every
edited file (all three stayed CRLF) -- see `PROGRESS.md`'s matching 2026-09-24 entry for the
exact counts.

**Chunk 19 is now complete** -- `JobKickoff` remains entirely informational/non-blocking, exactly
as designed; nothing else in this codebase reads or gates on it.

## Chunk 21 Angular update -- legal-hold/retention-policy admin screen + comparable-positions compliance tool implemented, Chunk 21 complete (2026-09-24)

This file's own "Chunk 21 -- design notes only" entry above is now built in full. Two separate
pieces, per that entry's own explicit split (see PROGRESS.md's matching 2026-09-24 entry for the
full detail):

- **`features/admin/record-keeping/record-keeping.ts`/`.html`/`.scss`** -- nested under the
  existing `/admin` route, gated the same two-layer way every other admin screen is
  (`Permission.ManageRecordRetention` added to `app.routes.ts`'s `admin` OR-permission list;
  write actions inside the page additionally gated client-side). A `RetentionPolicy` panel
  (current policy, a "Replace current policy" form that visibly closes-and-replaces rather than
  edits in place, and a history table) and a `LegalHold` panel (open-holds-first list, an
  open-hold form, a per-open-hold "Close" button with no confirm dialog) -- both independent
  `app-card`s that load and fail on their own.
- **`features/record-keeping/comparable-positions/comparable-positions.ts`/`.html`/`.scss`** --
  its own top-level route (`app.routes.ts`, gated `[Permission.ViewAuditLog]`), deliberately NOT
  nested under `/admin`: `/admin`'s child routes carry no permission gate of their own beyond the
  top-level `/admin` OR-list, so nesting this tool there would let anyone who can reach `/admin`
  for any unrelated reason (e.g. `ManagePipelines`) navigate to it via the shared admin sidebar --
  exactly what this entry's own prior text called out to avoid, since a compliance/legal
  `ViewAuditLog` holder may hold no `ManageRecordRetention`-gated admin permission at all, and the
  reverse is equally true. A job id + as-of-date form returning a table of every candidate on that
  job with their stage as of that date alongside their current stage (a changed stage gets a bold
  cell + small badge).

**`RecordClassConstants` ships exactly one member this chunk** (`TicketApplicationRecord`) -- no
record-class picker UI exists anywhere; both new services/components hardcode
`RecordClassConstants.TicketApplicationRecord` directly rather than offering a picker. A future
chunk adding a second member would extend the UI then, not now.

New: `shared/models/record-keeping.ts`, `shared/services/record-keeping.service.ts`,
`features/admin/record-keeping/record-keeping.ts`/`.html`/`.scss`,
`features/record-keeping/comparable-positions/comparable-positions.ts`/`.html`/`.scss`. Edited:
`app.routes.ts`, `features/admin/admin.routes.ts`, `features/admin/admin-layout/admin-layout.html`,
`core/layout/app-shell/app-shell.html`.

Build verified the same way every prior chunk's own Website work has been:
`node node_modules/typescript/lib/tsc.js --noEmit -p tsconfig.app.json` shows only the known
pre-existing `apply.ts:188` `optOutOfIntegrityChecks` error; `ng lint` shows "All files pass
linting." Line endings confirmed CRLF throughout for every new file; of the four edited files,
two (`admin.routes.ts`, `admin-layout.html`) turned out to already be LF-only in this repo and
were edited with plain LF to match rather than converted, the other two (`app.routes.ts`,
`app-shell.html`) were already CRLF and stayed CRLF -- see PROGRESS.md's matching entry for the
exact counts.

**Chunk 21 is now complete** -- `JobPostingSnapshot`/`GetPostingHistory`'s own separate,
smaller follow-up piece (a read-only "Posting history" `app-card` on
`features/jobs/job-scorecard/job-scorecard.ts`/`.html`/`.scss`, gated the same
`Permission.ManageJobs` way the rest of that page already is) is now built too -- see
PROGRESS.md's matching entry.

## Chunk 22 -- design notes only: blocklist admin screen, `IntegrityFlagged` badge/filter, candidate opt-out checkbox (2026-09-24) [RECONCILED -- all three bullets below updated in place to "now built", chunk complete]

Angular remains untouched for this chunk (`TIER0-CHUNK22-SPEC.md` §1/§13's own "Angular untouched"
requirement) -- the API is fully usable via Swagger or a direct call today
(`RestApi/AGENTS.md`'s Chunk 22 section), the same "ship the API only" call every prior
design-notes-only chunk in this file has made. What this unlocks, to design when it's built:

- **A blocklist admin screen, now built**
  (`features/admin/application-integrity/application-integrity.ts`/`.html`/`.scss`, new route
  `admin/application-integrity`) -- a flat table of `SpamBlocklistEntry` rows (type/value/notes/
  added-by; no "added-when" column, since `SpamBlocklistEntryModel` carries no timestamp field
  despite this entry's own original text above) backed by `ApplicationIntegrityController`'s
  three routes, gated by `Permission.ManageApplicationIntegrity` both at the parent `admin`
  route (`app.routes.ts`'s OR-gate) and component-locally (`record-keeping.ts`'s own two-layer
  precedent). The add form's type dropdown uses the `[Display]` labels ("Email address" /
  "Email domain" / "IP address") with a no-wildcards hint per type; a duplicate `(Type, Value)`
  409 is shown inline near the value field via `app-form-field`'s own `[error]` input, not a
  toast, matching `create-tenant.ts`'s own "branch on `err.status === 409`, show a fixed
  message" precedent (not `extractServerErrorMessage`, which does not parse this 409's bare
  `{ error: "..." }` body shape). See PROGRESS.md's matching 2026-09-24 entry for full detail.
- **An `IntegrityFlagged` badge on the kanban board card, plus a client-side "Flagged only"
  filter toggle on the board, now built** (`shared/models/ticket.ts` -- `integrityFlagged`/
  `integrityFlagReason` added, mirroring the real `TicketModel`;
  `shared/components/kanban-card/kanban-card.html` -- an amber, non-alarming pill shown only
  when flagged, `Ticket.IntegrityFlagReason` as its `[title]` tooltip;
  `features/board/board.ts`/`.html` -- a `showFlaggedOnly` signal folded into the board's
  existing client-side `filteredTickets` filter, same pattern as `searchTerm`). Deliberately
  filters the already-loaded, unpaged `/tickets/board` fetch in memory rather than wiring the
  paged `GET /tickets?integrityFlagged=true` query param into the unused `TicketService.list()`
  -- see PROGRESS.md's matching 2026-09-24 entry for the full reasoning. Informational only, as
  designed (Decision 9) -- no auto-hide, no auto-reject, no red/error styling.
- **An opt-out checkbox on the `features/careers/apply/` form, now built** -- wired to
  `SubmitApplicationModel.optOutOfIntegrityChecks` (`apply.ts`'s `optOutOfIntegrityChecks`
  signal; `apply.html`, placed just above the submit footer). This is also the fix for the known
  `apply.ts:188` `tsc` error (the required field the object literal was missing). Copy follows
  this entry's own suggested framing verbatim: "I'm applying from a shared or public network
  (e.g. a library, campus computer lab, or shared office)" -- no mention of fraud, spam,
  suspicion, or flagging anywhere the candidate sees it.
- **`Company.IdentityVerificationEnabled` currently has no real effect beyond a status field --
  flagged here by name so a future admin-facing design pass does not present it as a working
  feature (Known Gap, `TIER0-CHUNK22-SPEC.md` §1/Decision 16).** `NoopIdentityVerificationService`
  is the only implementation this chunk ships; turning this toggle on for a tenant only ever
  results in `Candidate.IdentityVerificationStatus` being set to `NotSupported` on a new
  candidate's first application -- there is no real vendor check, no candidate-facing
  verification step, and no `Pending`/`Verified`/`Failed` outcome possible yet. Any future company-
  settings screen that surfaces this toggle should either label it clearly as not-yet-functional
  or wait until a real `IIdentityVerificationService` implementation exists before shipping UI for
  it at all -- shipping a toggle that visibly does nothing real is worse than not shipping one.


## Chunk 23 -- design notes only: compensation-range fields on the job-edit form, public posting display, `RequireCompensationRangeForPosting` toggle (2026-09-24) [RECONCILED -- see "Chunk 23 follow-up" entries below, chunk complete]

Angular remains untouched for this chunk (`TIER0-CHUNK23-SPEC.md` §1/§10's own "Angular untouched"
requirement) -- the API is fully usable via Swagger or a direct call today (`RestApi/AGENTS.md`'s
Chunk 23 section), the same "ship the API only" call every prior design-notes-only chunk in this
file has made: the actual protection/feature this chunk ships (a structured, always-optional
compensation range, surfaced on the public career site the instant a job is posted) does not
depend on an admin UI existing yet. What this unlocks, to design when it's built:

- **A compensation-range field pair on the existing job-edit form** (the same form Chunk 6/7's own
  design notes already describe for `Title`/`Description`/`Location`) -- a min/max amount pair, a
  currency text field (3-character, e.g. "USD" -- no picker/autocomplete, since no ISO 4217 list
  exists anywhere in this codebase to back one, `Services.Core/AGENTS.md`'s Known Gap), and a
  `CompensationPeriodConstants` dropdown ("Annual salary" / "Hourly wage", per their own
  `[Display]` names). The form must enforce **all four fields together or all four blank** before
  submit -- mirroring `CreateJobModel`/`UpdateJobModel.Validate()`'s own server-side rule
  client-side, so a recruiter gets an inline "fill in all four, or leave them all blank" message
  rather than a raw 400 from a partial submission. `Min <= Max` (with equal values explicitly
  allowed -- a fixed, non-negotiable rate is a real, common posting shape, not an error to flag)
  should also be checked client-side for the same reason.
- **A `RequireCompensationRangeForPosting` toggle in company/tenant settings**, most naturally
  placed alongside `RequireOpeningsForJobs`/`RequireOpeningsForHires`'s own existing toggles
  (`TIER0-CHUNK4-SPEC.md`) -- same section, same visual treatment, since it is the exact same kind
  of tenant-operated process gate. **The copy here matters enough to call out by name
  (`TIER0-CHUNK23-SPEC.md` §0 Decision 3), the same way Chunk 22's own `IdentityVerificationEnabled`
  note flags a toggle's real, limited effect:** this switch is the tenant's own recruiter/admin
  judgment call about their own disclosure obligations -- it must never be presented as, or imply,
  an automated legal or jurisdictional determination. There is no jurisdiction-rules engine behind
  it anywhere in this codebase (`TenantDataContext/AGENTS.md`'s Chunk 23 section has the full
  verified finding) -- turning it on only ever blocks this tenant's own `Posted` transition when a
  job's range isn't fully filled in; it does not know, and cannot tell a recruiter, whether any
  particular job legally requires disclosure in the first place. A safe framing: "Require a
  compensation range before a job can be posted (recommended if you operate in a
  pay-transparency jurisdiction; HireHub does not determine this for you)" -- something that
  reads as a tenant-chosen guardrail, not a compliance guarantee.
- **The compensation range displayed on the public job list and detail pages**
  (`features/careers/`, Chunk 6) -- render it only when all four fields are present (never a
  partial value, since the API itself guarantees the database never holds one,
  `Services.Core/AGENTS.md`'s Chunk 23 section), formatted the same human-readable way the Indeed
  feed's own `<salary>` element already does (e.g. "$120,000 - $150,000 per year" /
  "$28.00 - $34.00 per hour" -- the currency code can be dropped from on-page display when it's
  the tenant's own obviously-implied currency, unlike the feed's own more verbose free-text
  value). If the apply-page design shows job context inline (Chunk 7's own apply flow), the same
  rendering applies there too -- no new model, just render what `PublicJobDetailModel` already
  carries (Decision 15).
- **No compensation-based filter/sort control anywhere** (career-site job list or internal job
  list) -- Decision 13 declines this outright this chunk; a future design pass should not add a
  "filter by salary" affordance without a corresponding backend query parameter existing first.

### Chunk 23 follow-up: job-create/edit form built, Piece 1 gap closed (2026-09-25)

The lead session's own scope question ("there is no staff-facing job-edit form for
compensation fields to be added to") was answered by the user: build a minimal internal
job-create/edit form. Built as `features/jobs/job-form` (`app-job-form`, standalone,
routed at `jobs/new` and `jobs/:id/edit`, both `ManageJobs`-gated) -- one component
handling both create and edit, mode decided from whether the route carries an `id`.

**Create-only vs. editable, and why:** `pipelineId` and `isConfidential` are settable only
in create mode. This is not a UI simplification -- `UpdateJobModel` (JobController.Update's
body type) has neither field at all, confirmed directly against the real C# model, so there
is no server-side way to change either after a job exists. `Title`/`Description`/`Location`
and the four compensation fields (`CompensationMin`/`Max`/`Currency`/`Period`) are on both
`CreateJobModel` and `UpdateJobModel` and are editable in both modes. The form enforces the
compensation "all four or none, Min <= Max" rule client-side exactly as this section's own
design note above called for, mirroring `CreateJobModel`/`UpdateJobModel.Validate()`.

**Deviations from the design note above:** none of substance -- the note's own "a
min/max amount pair, a currency text field ... a `CompensationPeriodConstants` dropdown"
shape was built as specified, with the plain create/edit affordance the note assumed
already existed (it didn't -- see the Piece 1 finding in `PROGRESS.md`'s Chunk 23 entries)
built alongside it rather than assumed. `job-list.ts`'s own "no create/edit-job-title
affordance" doc-comment claim, quoted verbatim by this same design note's original context,
is now out of date and was corrected in `job-list.ts` itself. Full file list and
verification in `PROGRESS.md`'s dated 2026-09-25 entry.

### Chunk 23 follow-up: public career-site compensation display built (Piece 3), Chunk 23 fully complete (2026-09-25)

The third design-note bullet above -- compensation range display on the public job list/detail
pages and the apply-page job header -- is now built. `features/careers/careers.service.ts`'s
own hand-rolled `PublicJobModel`/`PublicJobDetailModel` interfaces (not imported from the
generated `api/` models at all) were missing the four compensation fields entirely, silently
dropping data the backend was already returning -- the same client-side model drift already
flagged and fixed for `shared/models/job.ts` earlier in this chunk. Added the four fields to
both interfaces, matching the real generated `PublicJobModel`/`PublicJobDetailModel` exactly.

New shared utility `shared/utils/compensation.ts` (`formatCompensationRange`) formats the
range only when all four fields are genuinely present (checked, not assumed -- see above),
using `Intl.NumberFormat`'s currency-symbol formatting so the currency code itself can be
dropped from on-page display, per this section's own design note. Consumed by `job-list`,
`job-detail`, and `apply` (job context inline, per this design note's own last bullet) via a
plain per-item/zero-arg component method, not a pipe -- matching `job-scorecard.ts`'s existing
pattern. The internal `job-scorecard.ts` `formatCompensation()` helper was deliberately not
reused for this -- it renders raw enum/currency-code text built for degraded historical
snapshot data, the wrong register for this public-facing surface. Full file list, `Intl`
edge-case findings (a malformed currency string throws, an unrecognized-but-well-formed one
does not), and verification in `PROGRESS.md`'s dated 2026-09-25 entry.

**Chunk 23 is now fully complete -- backend (Sessions 0/1/2) and all three Angular pieces
(toggle copy, job-create/edit form, this public-display piece) are all built and verified.**
No open scope remains for this chunk.

## Chunk 24 -- ghosted-candidates worklist UI (out-of-band, 2026-09-24)

Not originally tracked as its own entry in this file -- a separate concurrent session built it and documented it in `ROADMAP.md`/`PROGRESS.md` only (both have full "Chunk 24" entries; this is a short pointer, added while reconciling this file, not a duplicate). Closed out the one remaining real gap in this file's own old Chunk 13 design note (now tagged `[SUPERSEDED]` above): `features/ghosted/` (`GhostedComponent`, route `/ghosted`, `Permission.ViewCandidates`-gated) -- a recruiter-facing worklist table (candidate/job/stage/days-ghosted) reading `GET /tickets/ghosted`, with an empty state that distinguishes "nothing ghosted right now" from "feature not turned on" by reading `Company.guaranteedOutcomeNotificationEnabled`. Also added the first 2 of the Company settings page's 9 real boolean toggles ("Surface ghosted candidates" / "Show rejection reason to candidates") -- the other 7 followed immediately in Chunk 25 below.

## Chunk 25 -- remaining Company settings toggles (out-of-band, 2026-09-24)

Same out-of-band session, direct follow-up to Chunk 24 above -- also not originally tracked as its own entry in this file; see `ROADMAP.md`/`PROGRESS.md`'s own full "Chunk 25" entries. Added the remaining 7 of 9 Company boolean toggles that already round-tripped through `GET`/`PUT /api/v1/company` but had no checkbox on `features/admin/company/`: `automationsEnabled`, `identityVerificationEnabled`, `requireCompensationRangeForPosting` (its copy was later refined by this session's own Chunk 23 piece, see above), `requireOpeningsForHires`, `requireOpeningsForJobs`, `retentionPurgeEnabled`, `slaAlertingEnabled`.

## Critical fix (2026-09-24): `Permission` enum was numeric, broke every permission check app-wide

Found while researching Chunk 14, unrelated to it — flagged to the user (severe enough to warrant
asking rather than silently patching), who chose to fix immediately before continuing the backlog.
Full writeup in the dated `PROGRESS.md` entry; short version here for anyone reading this file
first.

`core/auth/auth.models.ts`'s `Permission` enum was written as a NUMERIC enum in this app's first
commit, before the global `JsonStringEnumConverter` was registered in `RestApi/Program.cs`
(commit `2ef12cd`). Since that commit, `GET /users/me` returns `permissions` as an array of
STRING names (`"ManageJobs"`, not `5`). `AuthService.hasPermission()`'s strict `.includes()`
check between the numeric enum and the API's string values meant every permission check in the
app — every `roleGuard`-gated route, every template `hasPermission()`/`hasAnyPermission()` gate
— always evaluated false, for every user, since that commit. A runtime-only bug invisible to
`tsc`/`ng build`/`ng lint`. Fixed by retyping `Permission` to a string enum mirroring
`PermissionConstants` member-for-member (same fix shape as the `StageKind` fix in Chunk 9), and
adding the three members (`ManageAutomations`/`ManageRecordRetention`/`ManageApplicationIntegrity`)
the hand-rolled enum was missing entirely. No call sites needed changes — every usage app-wide
was already a plain equality/`.includes()` check, confirmed by grep before fixing.

**For whoever builds Chunks 17/21/22's Angular UI:** those three permissions
(`ManageAutomations`/`ManageRecordRetention`/`ManageApplicationIntegrity`) are now present on the
`Permission` enum — the "no Angular Permission enum member added yet" caveat each of those
chunks' own design-notes section above states is no longer true as of this fix.

## Chunk 14 Part A update (2026-09-24): candidate list page built; "reuse existing grid" claim was false; paging contract correction

Built: `features/candidates/candidate-list/` (`CandidateListComponent`), routed at `candidates`
(list) — confirmed, as this same file's Chunk 14 section above already conceded was possible,
that "reuses the existing candidate list/grid" was false. No such page existed; this is it now.
Search (debounced), an "In talent pool only" toggle (`GET /candidates?inTalentPoolOnly=true`), and
prev/next pagination over a plain table (name/email/phone/source/tags). Part B (bulk-select
checkboxes, an action bar for bulk move-stage/tag, the CSV import dialog, and the "Refer a
candidate" entry point) is still unbuilt — a separate, later piece, as originally scoped.

**Paging contract correction, relevant to any future Angular work against a paged list
endpoint.** `GET /candidates` (and, confirmed via the same swagger.json evidence, `GET /tickets`)
return `PaginatedResponseModel<T>` per CONVENTIONS.md Amendment A10 — `items`/`totalItems`/
`pageNumber`/`pageSize`/`totalPages`, query params `PageNumber`/`PageSize` (PascalCase,
case-insensitively bound) — not the `PagedResultModel`/`items`/`totalCount`/`page`/`pageSize`
shape this file's own Chunk 14 section (and the pre-A10 `shared/models/ticket.ts`'s
`PagedResult<T>` interface) assumed. `shared/services/candidate.service.ts` and a new
`PaginatedResult<T>` interface in `shared/models/ticket.ts` were corrected to the real shape as
part of this piece. `shared/services/ticket.service.ts`'s own paged `list()` (used by any future
paged, non-board ticket list UI — the kanban board itself uses the separate unpaged
`GET /tickets/board`) still has the old, incorrect shape — same bug, not yet fixed, flagged in
PROGRESS.md's 2026-09-24 Chunk 14 Part A entry for whoever builds that next.

## Chunk 14 Part B update (2026-09-24): bulk-select/move-stage on the board, bulk-tag + CSV
import on the candidate list, referral entry point built

Implemented by a delegated subagent, Angular-only (backend fully shipped —
TIER0-CHUNK14-SPEC.md; every endpoint used here was re-verified directly against the real
controller/model `.cs` source before building against it, not trusted from this file or the
brief alone). Scope: exactly the four Part-B surfaces the Part A entry above left unbuilt.

**1. Board: bulk-select + "Move stage" (with optional email template).**
`shared/components/kanban-card/kanban-card.ts` grew `selectable`/`selected` `@Input`s and a
`toggled` `@Output`, matching this component's existing `@Input`/`@Output` decorator style
(not converted to signals). `shared/components/kanban-column/kanban-column.ts` passes these
straight through. `features/board/board.ts`/`.html` grew a "Select tickets" toolbar toggle
(`selectionMode`), a `Set<string>` `selectedTicketIds` signal, and a bulk action bar (target
stage picker sourced from `stages()`, an optional email-template picker sourced from
`EmailTemplateService.list()` with the same `catchError(() => of([]))` degrade-to-empty pattern
`ticket-detail.ts`'s own single-ticket template picker already uses since that endpoint is
`ManageOutcomeReasons`-gated). A target stage of Rejected/Withdrawn kind reuses
`OutcomeReasonPromptComponent` as-is (its `candidateName` input is repurposed as a short
"N selected ticket(s)" description for the bulk case — a deliberate, documented reuse, not a
new component). `features/board/ticket.service.ts` grew `bulkMoveStage()` (`POST
/tickets/bulk/move-stage`), unwrapping the `ListItemsModel` and remapping each result's wire
`ticketId` field to `itemId` (see `shared/models/bulk-action.ts`'s own doc comment for why that
field is named `ticketId` on the wire even though this app never displays it as one). Per
Decision 5, the per-item results are never collapsed into a toast — a dismissible results panel
lists every ticket's own succeeded/error outcome. After a bulk move completes (regardless of
partial failure), the board simply re-fetches (`load()`) rather than patching `rawTickets`
in-place, since a bulk call can scatter successes across many columns and the response carries
no per-item `currentStageEnteredAt`.

**Drag-and-drop/checkbox coexistence decision (the one the brief deliberately left open):**
dragging is fully disabled (`[cdkDragDisabled]="selectable"`) on every card whenever selection
mode is active, rather than trying to let a checkbox click and a drag gesture coexist on the
same element. This was chosen over the "let them coexist" alternative the brief also offered
because it removes an entire class of edge case (a slow checkbox click reading as a
micro-drag, a checkbox's own `(click)` needing to out-race `cdkDrag`'s pointer-down listener)
for a real-world cost of approximately zero — nobody drags a card while mid-bulk-select. The
checkbox's own `(click)` stops propagation directly on the `<input>` (a native interactive
element, so no `@angular-eslint/template` click-key a11y handler is needed, unlike a plain
`div`/`span`), which is what actually keeps a checkbox click from also bubbling to the card's
`(click)` and opening the ticket detail panel — the drag-disable is a separate, independent
fix for the drag-gesture question, not what prevents that bubbling.

**2. Candidate list: bulk-select + "Tag".** `features/candidates/candidate-list/candidate-list.ts`/
`.html` grew a per-row checkbox column (plus a "select all on this page" checkbox in the header)
backed by a `Set<string>` `selectedIds` signal, and a bulk action bar (a tag text input + "Tag
selected") shown once 1+ rows are selected. `shared/services/candidate.service.ts` grew
`bulkTag()` (`POST /candidates/bulk/tag`), same unwrap/remap shape as `bulkMoveStage()` above
(both reuse `BulkActionResultModel`'s wire shape — confirmed directly by reading
`BulkActionResultModel.cs`, it really is one shared result type for both endpoints, not a
coincidence). Same Decision-5 per-item results panel as the board, not a toast. After a
successful bulk tag, the page re-fetches the current page (`load()`) rather than optimistically
merging the new tag into already-loaded rows — simplest correct behavior, and avoids showing a
tag on a row whose own per-item result was actually a failure.

**3. CSV import dialog.** New overlay UI on `candidate-list.html`, structurally matching
`shared/components/outcome-reason-prompt/`'s own backdrop/panel pattern exactly (`role="button"
tabindex="0"` + `(click)`/`(keydown.escape)` on the backdrop, `(mousedown)` — not `(click)` — for
the inner panel's stop-propagation guard, the same a11y-lint-clean shape the Part-A-era session's
own PROGRESS.md entry already worked out for that component) — this app's only precedent for
"modal-shaped" UI, reused rather than inventing a second pattern. A file picker (`accept=".csv"`),
a plain-text note stating imported candidates land in the talent pool only (never a job's
pipeline), and a results table after upload showing every row's own outcome (row number,
succeeded/failed, error) — never a single pass/fail summary, same Decision-5 principle.
`shared/services/candidate.service.ts` grew `importCsv(file: File)` (`POST /candidates/import`,
`multipart/form-data`, field name `"file"` — confirmed directly against
`CandidateController.Import`'s `[Required] IFormFile file` parameter, matching
`features/candidates/candidate.service.ts`'s `uploadResume()` pattern exactly, per the brief).
After a successful import with at least one succeeded row, the list re-runs its current `load()`.

**4. "Refer a candidate" entry point.** New route `refer` in `app.routes.ts`, gated by
`authGuard` ONLY — no `roleGuard`, no `data: { permissions: [...] }` at all, called out with an
explicit code comment at the route definition (and again at the new nav link) so a future reader
does not "fix" this by adding a permission check back in. This is the first route/nav-link pair
in this app with that shape. New standalone component
`features/referrals/refer-candidate/` (`ReferCandidateComponent`) — a reactive form
(`FormBuilder.nonNullable.group`, matching `login.ts`/`job-scorecard.ts`'s own convention for a
form this simple, rather than `ticket-detail.ts`'s plain-signal-per-field shape used for its
denser interview-panel-scheduling form) with firstName/lastName (required), optional
email/phone/note. `shared/services/candidate.service.ts` grew `refer()` (`POST
/candidates/refer`) — the one method on that service deliberately not gated behind
`ViewCandidates`/`EditCandidates` like every other method there, called out in its own doc
comment for the same "do not add a permission check" reason. On success, a plain confirmation
state names the referred candidate and says plainly "we'll take it from here" — no
application/pipeline exists for the referring employee to track, so the copy does not imply one.
A nav link was added to `core/layout/app-shell/app-shell.html`, placed first (right after
"Board"), with no `auth.hasPermission(...)` wrapper — the first nav link in this app with that
shape, same explicit "deliberate, not an oversight" comment as the route.

**Facts re-verified directly against the real backend source before building against them (not
trusted from the brief alone):** `TicketController.BulkMoveStage`/`CandidateController.BulkTag`/
`.Import`/`.Refer`'s exact route paths, HTTP verbs and attribute gates (`[HasPermissionSkipValidate]`
on the first two, `[HasPermission(EditCandidates)]` on `Import`, `[Authorize] +
[HasPermissionSkipValidate]` on `Refer`); `BulkMoveStageModel`/`BulkTagModel`/
`ReferCandidateModel`/`CsvImportRowResultModel`'s exact field shapes
(`Features/Ticket/Models/TicketModel.cs`, `Features/Candidate/Models/CandidateModel.cs`);
`BulkActionResultModel`'s field literally named `TicketId` even when reused for the
candidate-keyed `BulkTag` action (`BulkActionResultModel.cs`'s own doc comment says so
explicitly); `TicketService.BulkActionMaxItems`/`CandidateService.BulkActionMaxItems` (both 200)
and `CandidateService.CsvImportMaxRows` (500), pre-empted client-side in both the board's bulk
bar and the candidate list's bulk bar/import dialog, the same "count what's already visible and
disable before the request goes out" pattern `job-scorecard.ts`'s own category/attribute caps
already use (the CSV row-count pre-empt is necessarily best-effort — a plain newline count on
the client, not a byte-for-byte reproduction of the server's own CsvHelper-based parse, so a
file with an embedded newline inside a quoted field could be undercounted; the server's own
rejection is still the real backstop, called out in that method's own doc comment).

No plan/codebase contradiction requiring an unresolved stop was found in this piece — nothing
here needed a narrow correction the way Part A's pagination-shape fix did, and nothing rose to
the level of a real policy/scope question requiring a stop. The two permission-scoping gaps
this file's Chunk 11 entries already flagged (`GET /jobs/{jobId}/actors`,
`InterviewKitController`'s write actions) are unrelated to this piece and remain as documented
there. `shared/services/ticket.service.ts`'s own paged `GET /tickets` `list()` pagination-param
bug (distinct from the unpaged `GET /tickets/board` the kanban board actually uses) also remains
unfixed, as flagged by the Part A entry above and by `PROGRESS.md`'s own Chunk 14 Part A entry —
still out of scope for this piece too.

## Critical cross-cutting fix (2026-09-24): the ListItemsModel wrapper was never unwrapped in 7
hand-written services, including the kanban board's own data source

Found while starting Chunk 16's Angular work (`pipeline.service.ts` is a direct dependency of
that task). Every list-returning REST endpoint in this app wraps its array in a ListItemsModel
(`{ items: [...], search?, order? }`), confirmed directly against the real, currently-built
backend's `swagger.json` for each endpoint below -- never a bare array. Seven hand-written
services called `http.get<X[]>(url)` on one of these endpoints without unwrapping `.items`,
meaning every caller actually received the wrapper object typed (falsely, at compile time only)
as an array. `tsc`/`ng lint`/`ng build` catch none of this -- it is a runtime response-shape
mismatch, the same root-cause class as this session's earlier `Permission` enum fix.

**`features/board/ticket.service.ts`'s `getBoard()` (`GET /tickets/board`) is the single most
severe instance found in this app to date**: it fed `board.ts`'s `rawTickets` signal directly,
so the signal held `{ items, search, order }` instead of a `Ticket[]`, and every downstream
`.map()`/`.filter()` on it would throw at render time -- the kanban board itself could not have
rendered real ticket data. `shared/services/pipeline.service.ts`'s `pipelines$` (`GET
/pipelines`) compounded this: it also feeds the board's own column source
(`defaultStages()`), so even fixing `getBoard()` alone would have left the board with zero
columns.

Also fixed the same way (`.pipe(map((r) => r.items))`, the pattern `getGhosted()`/`getEmails()`
in the same file already used correctly): `ticket.service.ts`'s own `history()` (ticket detail's
transition history), `features/admin/custom-fields/custom-field.service.ts` `list()`,
`features/admin/users/role.service.ts` `list()`, `features/admin/users/user.service.ts`
`list()`, `shared/services/job.service.ts` `list()`, and `features/careers/careers.service.ts`
`listJobs()` (the public careers site).

Not touched: `ticket.service.ts`'s paged `list()` and `candidate.service.ts`'s old `list()` --
those carry a different, already-documented pagination-shape bug (stale
`PagedResultModel`/`page`/`pageSize` vs. the real Amendment A10 shape), not this one.

See `PROGRESS.md`'s matching 2026-09-24 dated entry for the full verification record (schema
confirmation, `ListItemsModel<T>.Items`'s lack of a custom `JsonConverter`, the grep confirming
no caller had a defensive workaround this fix could double up on, before/after line-ending
checks). Escalated via AskUserQuestion given severity; user chose "fix immediately, then
continue backlog" -- the same choice made for the `Permission` enum fix.

## Chunk 16 Angular update -- pipeline admin StageTransition/rule/effect editor (Part A) implemented (2026-09-24)

The transition/rule/effect editor half of this file's own "Chunk 16 -- design notes only" entry
above is now built. **The board move affordance half (an available/disabled affordance on the
board's move action, informed by `GET /tickets/{id}/available-transitions`) is still pending, not
touched by this piece** -- dispatched as separate work, exactly as the original design note above
still describes it.

**New files:** `shared/models/workflow.ts`, `shared/services/workflow.service.ts`,
`features/admin/pipelines/pipelines.ts`/`.html`/`.scss`. **Edited:** `app.routes.ts`
(`Permission.ManagePipelines` added to the `admin` route's combined permission list, same pattern
every prior admin sub-feature's own permission followed into that same array),
`admin.routes.ts`/`admin-layout.html` (new `pipelines` child route and nav link, no per-child
guard, matching every other `ADMIN_ROUTES` entry).

**Generated `api/models/` files for this chunk already existed** (`rule-kind-constants.ts`,
`rule-phase-constants.ts`, `effect-kind-constants.ts`, `not-same-actor-as-source-constants.ts`,
and the `TransitionRule`/`TransitionEffect`/`StageTransition`/`AvailableTransition` model files)
by the time this piece started -- confirmed directly against the real C# source before use, not
assumed stale. `workflow.ts` imports the four new string enums (plus the already-precedented
`JobRoleConstants`/`FilterOperatorConstants`) directly from `api/models/`, the same "generated
string enum, not generated model interface" exception `pipeline.ts`'s own `StageKindConstants`
import already established -- but still hand-writes its own
`TransitionRule`/`TransitionEffect`/`StageTransition`/config/payload interfaces, matching
`pipeline.ts`'s own `Pipeline`/`PipelineStage` precedent, since this app's hand-written services
(not the generated client) are what correctly unwrap the `ListItemsModel` wrapper (see this
file's own immediately-preceding "Critical cross-cutting fix" entry).

**A real discrepancy resolved, not improvised past:** `TransitionRuleConfigModel.cs`'s doc
comment claims its `JobRole` field feeds both `ActorHasJobRole` and `NotSameActorAs`;
`TIER0-CHUNK16-SPEC.md` SS4/SS5 instead documents `NotSameActorAs` as reading `Config.CompareTo`.
Neither is what `TransitionRuleEvaluationService.EvaluateRule` actually does: its
`NotSameActorAs` case calls `EvaluateNotSameActorAs(ticket, actorUserId)` with no `rule.Config`
argument at all (every other case in the same switch does pass `rule.Config`), and that method's
own body hardcodes "actor must not equal any `InterviewerUserId` on a `Submitted`
`ScorecardSubmission` for this ticket," reading neither `JobRole` nor `CompareTo`. So
`NotSameActorAs` takes **no** config field in the real, running code -- built accordingly:
`pipelines.ts`'s rule-config-field visibility (`RULE_KINDS_WITH_CONFIG`) groups it with the three
genuinely configless kinds (`AllInterviewsComplete`, `OpeningApproved`, `HasAttachment`), each
showing a short explanatory line instead of an empty form rather than silently picking one of the
two documented-but-wrong shapes. See `shared/models/workflow.ts`'s own doc comment and
`PROGRESS.md`'s matching 2026-09-24 entry for the full evidence trail.

**Screen shape**, following `custom-fields.ts`'s inline signal-based list + create/edit form (no
modal -- this app's one bespoke overlay stays reserved for `outcome-reason-prompt`) and
`job-scorecard.ts`'s nested category->attribute pattern for the transition->rule/effect nesting: a
pipeline picker defaulting to the tenant's `isDefault` pipeline; each `StageTransition` row shows
From/To stage names ("(Any stage)" for a null `fromStageId`, i.e. a global transition), name, and
an Active/Inactive pill; a single `expandedTransitionId` signal (not one per row, documented in
the component's own class doc comment) shows at most one transition's Rules/Effects sections at a
time, each independently addable/editable/deletable inline; each rule-kind's config sub-form
shows only the fields that kind's real evaluator reads (`ActorHasJobRole` -> job role,
`HasPassedStage` -> stage, `FieldRequired` -> custom field, `CustomFieldMatches` -> custom field +
operator + value, `MinScorecards` -> min count, `DaysInStageAtLeast` -> days), gated by the same
`form.getRawValue().<field>` live-reactivity pattern `custom-fields.html`'s own preview box
already uses; each effect kind's config sub-form does the same (`SendEmail` -> email template,
`SetCustomField` -> custom field + value, `AddNote` -> value). Plain-language renderings of each
rule's/effect's `config` (`ruleDescription()`/`effectDescription()`, one small `switch` per kind,
not a JSON dump) resolve id-shaped config fields (stage, custom field, email template) to their
display name via the already-fetched lookup lists. `CustomFieldService`
(`features/admin/custom-fields/custom-field.service.ts`) is injected directly for every
custom-field picker rather than duplicating a fetch. Every write routes its error through
`extractServerErrorMessage`, matching every other admin CRUD screen since Chunk 9.

`PipelineController.CreateTransition`'s own doc comment confirms the route's `{pipelineId}`
overwrites whatever the body sends (`model.PipelineId = pipelineId;`) -- `CreateStageTransitionPayload`
carries no `pipelineId` field for exactly that reason, and `WorkflowService.createTransition`
takes it as a separate parameter used only in the URL.

Build verified the same way every prior chunk's own Website work has been:
`node node_modules/typescript/lib/tsc.js --noEmit -p tsconfig.app.json` shows only the known
pre-existing `apply.ts:188` `optOutOfIntegrityChecks` error; `ng lint` shows "All files pass
linting." Line endings (Amendment A7) confirmed individually for every new file (CRLF throughout)
and both before and after for every edited file (`app.routes.ts` stayed CRLF, `admin.routes.ts`/
`admin-layout.html` stayed LF-only) -- see `PROGRESS.md`'s matching entry for the exact counts.

`AvailableTransition` (mirroring `AvailableTransitionModel`) is already declared in
`shared/models/workflow.ts`, unused by this piece, as the natural home for whoever builds the
still-pending board move affordance next.

## Chunk 16 Angular update -- board/ticket-detail move affordance (Part B) implemented, Chunk 16 complete (2026-09-24)

The board move affordance half of this file's own "Chunk 16 -- design notes only" entry above is
now built, closing out both halves of Chunk 16 (the pipeline admin editor from the immediately
preceding Part A entry, and this piece). No new files -- three existing ones edited:
`features/board/board.ts`, `features/board/ticket.service.ts`, and
`features/board/ticket-detail/ticket-detail.ts`/`.html`/`.scss`.

**Drag-and-drop error message fixed first, standalone.** `board.ts`'s `performStageMove` used to
show a fixed generic toast on any `moveStage()` failure, discarding the server's real message --
including a `TransitionRule`'s own failure text when a Validator-phase rule blocked the drop.
Now routes the error through `extractServerErrorMessage(err, <same generic text as fallback>)`,
the same helper every other write in this app already uses.

**`ticket.service.ts` gained `getAvailableTransitions(ticketId)`** -- `GET
/tickets/{id}/available-transitions` (`TicketController.AvailableTransitionsPath`), wrapped
server-side in a `ListItemsModel` and unwrapped with the same `.pipe(map((r) => r.items))` this
file's `history()`/`getEmails()`/`getGhosted()` already use -- confirmed against the real
controller signature, not assumed, per this file's own preceding "Critical cross-cutting fix"
entry's warning about this exact wrapper shape. Returns `Observable<AvailableTransition[]>` using
the interface Part A already left in `shared/models/workflow.ts` for exactly this purpose.

**Ticket detail panel gained a real "Move to stage" section** -- previously the only way to move a
ticket anywhere in the app was dragging its board card; the panel only ever displayed the current
stage name read-only. `ngOnChanges()` now also fetches `getAvailableTransitions()` (same
`catchError(() => of([]))` fallback pattern this component's other per-ticket fetches already
use) into a new `availableTransitions` signal, via a private `loadAvailableTransitions()` method
reused again after a successful move (the current stage just changed, so the set does too).
**Every** transition `GetAvailableTransitions` returns is rendered, never filtered -- an available
one is a plain clickable button; a blocked one (`isAvailable: false`) stays visible, `disabled`,
and shows every one of its `disabledReasons` as its own line of small text under the row (plus a
joined `title` tooltip as a belt-and-suspenders fallback) -- chosen over a title-tooltip-only
treatment because `disabledReasons` can be a list and native disabled-`<option>` tooltips are
unreliable cross-browser, per this app's own read of `TIER0-CHUNK16-SPEC.md` SS7's explicit
"frontend decision" note. Clicking an available row resolves the target stage's `kind` by
cross-referencing `stages()` (`AvailableTransition` itself carries no `kind`, only
`stageId`/`stageName`) and, for `Rejected`/`Withdrawn`, reuses `OutcomeReasonPromptComponent`
exactly as `board.html` already does for a drag -- same `[stageKind]`/`[candidateName]`/
`(confirmed)`/`(cancelled)` bindings, added to this component's own `imports` array. The move
itself is the existing, unchanged `ticketService.moveStage(...)`; success emits
`this.saved.emit(updated)` (the same event `save()` -- this component's only other write action --
already emits) and re-fetches `getAvailableTransitions()`; failure toasts via
`extractServerErrorMessage(err, "Couldn't move ticket. Please try again.")`.

**One flagged consequence, not a deviation:** `board.ts`'s `onTicketSaved` (the `(saved)` handler)
unconditionally closes the detail panel, so a successful move-to-stage closes the panel the same
way "Save changes" already does today -- built exactly as the brief for this piece instructed
(`board.ts` itself was explicitly out of scope beyond the drag-and-drop error-message fix, and
emitting `saved` on a successful write was explicitly required), not worked around. See
`PROGRESS.md`'s matching 2026-09-24 entry for the full reasoning and for why this makes the
post-move re-fetch's result practically invisible to the same session (harmless, but worth a
future piece's attention if "stay open after moving" turns out to be the desired UX).

Verified the same way as every prior chunk's own Website work:
`node node_modules/typescript/lib/tsc.js --noEmit -p tsconfig.app.json` shows only the known
pre-existing `apply.ts:188` `optOutOfIntegrityChecks` error; `ng lint` shows "All files pass
linting." Line endings (Amendment A7) confirmed before and after for every edited file, and every
file kept its own pre-existing convention unchanged (`board.ts` and the three `ticket-detail.*`
files stayed LF-only; `ticket.service.ts` stayed CRLF) -- see `PROGRESS.md`'s matching entry for
the exact counts.

**Chunk 16 is now complete** -- both the pipeline admin `StageTransition`/rule/effect editor
(Part A) and this board/ticket-detail move affordance (Part B) are built, verified, and
documented.

## Testing (Chunk 29, 2026-09-25)

`ng test` (Vitest 4 + jsdom via `@angular/build:unit-test`) runs 65 spec files / 831 tests (Chunk 29: 12/126, Chunk 30: +4, Chunk 31: +44 files/+401, Chunk 32: +2, Chunk 34: +9 files/+298):
`core/guards`, `core/http/auth.interceptor`, `core/auth/auth.service`, `features/offers/offer-acceptance`,
`features/careers/apply` + `careers.service`, `features/board/board` + `ticket.service`,
`features/approvals`, `features/scheduling`. Run non-interactively with
`CI=1 npx ng test --watch=false`. Conventions used: specs sit beside the code under test, LF line
endings, generated `api/` services mocked with `vi.fn()` returning `of(...)`/`throwError(...)`,
`HttpTestingController` only for services that wrap `HttpClient` directly (`TicketService`,
`AuthService`). `BoardComponent` is tested at class/signal level, not through its template.
Gotcha: on the device VM `node_modules/.bin/tsc` fails; run
`node node_modules/typescript/lib/_tsc.js --noEmit -p tsconfig.spec.json` instead.
Gotcha (found in Chunk 34): `fixture.componentRef.setInput(...)` alone does NOT invoke
`ngOnChanges()` -- Angular only calls it during change detection. Any test on a component
`implements OnChanges` that depends on ngOnChanges-populated state must call
`fixture.detectChanges()` right after `create()`/`setInput()`. Confirmed the hard way in
`ticket-detail.spec.ts`: 9 `create()` call sites missing that line silently never ran
`ngOnChanges()` at all, which looked at first like an Angular/TestBed internals bug --
see `PROGRESS.md`'s "Chunk 34" entry for the full root-cause writeup.
Behaviour pinned as-is (not endorsed): `OfferAcceptanceComponent.confirmDecline` posts `body: {}` when no
reason is chosen (now 24 tests / 130 total after Chunk 30); `ApplyComponent.onSubmit` returns
to step `form` with a message on non-404/409 errors.

## Chunk 30 -- candidate offer-decline reason picker: implemented (2026-09-25)

The candidate offer page's decline modal now shows an optional "Reason for declining" select, fed by
`GET /api/v1/public/{tenantSlug}/offer-decline-reasons` (`PublicOfferDeclineReasonService`, anonymous,
rate-limited; the endpoint already existed, so this was Angular-only -- the earlier "no public read
endpoint" notes were wrong). Reasons load once, lazily, when the decline dialog first opens; a failed
load leaves the list empty and never blocks declining. `confirmDecline` sends
`{ offerDeclineReasonId }` when a reason is chosen and `{}` otherwise (omitted == null server-side:
`OfferService.Decline` assigns the property directly). Files: `features/offers/offer-acceptance.ts`,
`.html`, `.spec.ts`.

Chunk 31 added specs for the candidate portal, login, create-tenant, candidates, jobs, ghosted, referrals,
analytics, comparable-positions, every `shared/services/*` file and the admin catalog editors. Not yet
covered: `board/ticket-detail`, `admin/automations`, `admin/pipelines`, `interview-kits`, admin routes/layout.
Gotchas: `ng test --include` needs `*.spec.ts` globs; one TS error in any spec fails the whole test build.
The `admin/custom-fields` `create()` swallow-all-errors bug was fixed in Chunk 32 (server message toast, form stays
open); its `update()` still uses a fixed message rather than `extractServerErrorMessage`.

Chunk 33 fixed `admin/custom-fields`' `update()`/`delete()` (now `extractServerErrorMessage`
throughout, closing the note above), `analytics.ts`'s double-fetch/early-loading-flip, and
`comparable-positions.ts`'s error-state bug -- plus a real, pre-existing template-compile bug in
`admin/automations` (`AutomationActionKindConstants` used in the template but never exposed as a
component property), only caught because Chunk 34 ran `ng test` rather than `tsc --noEmit` alone.

Chunk 34 added specs for every screen Chunk 31 listed as "not yet covered": `board/ticket-detail`,
`admin/automations`, `admin/pipelines`, `interview-kits` (kit-builder/scorecard-submission-form/
submission-review), and admin routes/admin-layout/app routes. Suite: 56 files/533 tests ->
**65 files/831 tests**. See `PROGRESS.md`'s "Chunk 33"/"Chunk 34" entries for full detail.

## Chunk 42 — Public marketing site (`features/marketing/`) (2026-09-28)

Everything a logged-out visitor sees, except the tenant-branded candidate pages, lives under
`MarketingLayoutComponent`: `/`, `/product`, `/why-hirehub`, `/who-its-for`, `/security`,
`/login`, `/create-tenant` (`/signup` redirects), plus (added 2026-09-30, see the section at the end of this chapter) `/demo`, the feature pages, company pages and DRAFT legal pages. Things to know before editing:

- **Route order matters.** The marketing layout is an empty-path parent registered before the
  `AppShellComponent` empty-path parent; the router backtracks out of it for `/board`, `/admin`,
  etc. `app.routes.spec.ts` asserts the ordering.
- **Careers/apply/portal/scheduling/offers stay outside the layout** on purpose: those pages carry
  the tenant's brand, not HireHub's.
- **Styles:** shared blocks are global, `mk-`-prefixed, in `src/styles/_marketing.scss`. In a
  component `.scss`, target dark mode with `:host-context([data-theme='dark'])`, not
  `:root[data-theme='dark'] &` — emulated encapsulation rewrites the latter.
- **Buttons are `<a class="mk-btn ...">`** — never nest `<app-button>` inside `<a>`.
- **Nav and footer links** live in `shared/marketing-links.ts` (`MAIN_NAV`, `MORE_NAV`, `FOOTER_COLUMNS`, `LEGAL_LINKS`); its spec fails if a path is not a real route. A link with `external: true` (the "Walkthrough guide" entry in More, `/help/hirehub-walkthrough.html`) is a static file: rendered as a plain `<a href target="_blank">` in the More menu, mobile nav and the footer's Get started column, and skipped by the route check.
- **No billing, pricing or trial content, on purpose.** HireHub is a demo and an internal app for other job boards. There is no pricing page, plan, trial or payment copy anywhere on the public site or in the help docs, and none should be added.
- **Copy must match shipped features.** Each page's `.ts` header lists what is deliberately NOT
  claimed (calendar sync, named job boards, AI, certifications). Keep it that way.
- Product visuals (`shared/product-preview`, the portal/funnel mocks on the home page) are static
  markup with fictional data — no API calls on public pages.

## Popup dialogs for editors (2026-09-29)

`shared/components/modal` (`app-modal`) is now the general dialog: `title`, optional `subtitle`,
`size` (`sm|md|lg|xl`), `closeOnBackdrop` (default off so typed input isn't lost), `(closed)`.
Escape and the header "x" always close it. Form buttons go in a `<div class="modal-actions">`
(global style in `styles.scss`, right-aligned; Cancel to the left of Save) *inside* the caller's
`<form>` so the submit button still submits.

- **Admin** edit forms are dialogs: custom fields, email templates, offer-letter templates,
  offer-decline reasons, outcome reasons, users (New user + Edit roles), pipelines (transition /
  rule / effect), automations (rule / action). Create and edit share one dialog per entity (the
  duplicated inline edit forms were removed). Not converted: (Company is now a popup too, see the 2026-09-29 admin menu section),
  Record keeping and Application integrity (add-to-list forms).
- **Job editor** (`/jobs/new`, `/jobs/:id/edit`) and **candidate profile** (`/candidates/:id`) are
  child routes of their list routes, rendered in the list's `<router-outlet>`, so the list shows
  behind the dialog and the URLs stay deep-linkable. The job list reloads when the dialog closes
  back to `/jobs`. The candidate profile's four cards are now tabs (Details, Tags, Notes,
  Timeline).
- `outcome-reason-prompt` is still its own bespoke overlay; it could move onto `app-modal`.

## Admin icon buttons & delete confirmation (2026-09-29)

- **Rule: every delete/remove goes through `ConfirmService`** (`shared/services/confirm.service.ts`,
  rendered by `shared/components/confirm-dialog/` mounted once in `app.html`). Never call a
  `*.delete*`/`remove*` API straight from a click handler. Pattern:
  `async remove(x): Promise<void> { if (!(await this.confirmService.confirmDelete(\`field "${x.name}"\`))) { return; } ...existing delete... }`.
  `confirmDelete(subject, detail?)` gives the standard destructive "Delete <subject>?" prompt;
  use `confirm({ title, message, confirmLabel, destructive })` for other destructive actions.
  Escape / Cancel / the close button resolve `false`; a destructive prompt focuses Cancel first.
  `ModalComponent` now only closes the topmost modal on Escape, so a confirm over an editor modal
  does not also close the editor.
- **Specs:** provide `{ provide: ConfirmService, useValue: { confirmDelete: vi.fn().mockResolvedValue(true) } }`
  and `await` the handler (`await c.remove(x)`); add a cancel case with `mockResolvedValueOnce(false)`.
- **Row actions are small icon-only buttons:** `<div class="icon-btn-group"><button type="button" class="icon-btn" aria-label="Edit" title="Edit"><app-icon name="pencil" /></button> <button ... class="icon-btn icon-btn--danger" aria-label="Delete" title="Delete"><app-icon name="trash" /></button></div>`
  (global classes in `styles.scss`; 16px glyph in a 28px hit area). Always set `aria-label` and `title`.
- **Icons:** no icon library; `shared/components/icon/icon.ts` (`<app-icon name="..." />`) holds a small
  inline-SVG set (Lucide-style outline, `currentColor`). Add a glyph by adding its markup to `ICON_MARKUP`.
- **Admin lists:** wrap the table in `.admin-card`, give it `class="data-table"`, and use
  `<th class="data-table__actions">Actions</th>` / `<td class="data-table__actions">`; type/status cells use `.badge` (`.badge--success`).
  The admin menu is now rendered in the app shell sidebar (see the admin menu swap section).
- Not converted on purpose: removing an unsaved form row (automation condition rows, offer time-slot options)
  is editing local form state, not a delete; `outcome-reason-prompt` is not a delete.

## Job list cards, ticket slide-out tabs (2026-09-29)

- `features/jobs/job-list`: cards show a muted second row (trimmed `job.location` · `formatCompensationRange(job)`), each part omitted when missing; the `·` separator is CSS-only so a lone item never dangles. The page wrapper is the global `.page` class (max-width 1120px, centered) -- the same one Ghosted and Approvals use, they have no width CSS of their own. The child-route `<router-outlet />` sits outside `.page` so the job popup isn't width-constrained.
- `features/board/ticket-detail`: the slide-out is now tabbed (Details, Stage, Emails, Interviews, Offer) with count badges. Every panel stays in the DOM (`[hidden]`) so unsaved edits and loaded state survive tab switches; opening a different ticket resets to Details; the `scrollToHistory` deep link opens Stage. Arrow keys/Home/End with roving tabindex live on each tab button (lint's `interactive-supports-focus` rejects a keydown on a non-focusable tablist). The tab bar CSS is the global `.tabs` / `.tabs__tab` / `.tabs__count` block in `styles.scss` (it was moved out of the component scss because of the component-style budget below). The candidate-profile tabs are still component-local and have no arrow-key support.
- **Build budget:** `ng build` (production) already failed at HEAD: `ticket-detail.scss` compiles to 8.27 kB against the 8 kB `anyComponentStyle` error budget (8.40 kB after this session). Not caused by the tabs; fix by splitting the component's styles or raising the budget.

## Environment quirks for this device (2026-09-29)

- `node_modules` was installed on Windows, so `npx`, `.bin/tsc`, `.bin/eslint` fail with `node.exe: not found`. Use `node node_modules/typescript/lib/tsc.js -p tsconfig.app.json --noEmit`, `node node_modules/@angular/cli/bin/ng.js lint|test|build ...`.
- `device_bash` caps at 180 s and kills background jobs when the call ends. The full `ng test --watch=false` (918 tests) takes ~47 s and `ng build` ~28 s, so both fit in one foreground call (`timeout 175`).
- Line endings are mixed on disk (`.gitattributes` says `eol=crlf`, but most .ts/.html are LF and several .scss are CRLF). Detect per file before a scripted rewrite.
- Scoped page styles (`.x-page__table th`) beat global single-class rules; `display:flex` on a `td` breaks table layout (wrap actions in a div).

## Working rules (standing, added 2026-09-29)

- **Use sub-agents.** Split multi-part work across sub-agents (one per independent area, run in parallel) to keep single-session token usage down. The lead session only scopes the work, briefs each agent (repo path, environment quirks above, files it owns, "no commits"), and verifies the combined result (`tsc`, `ng lint`, `ng test`, backend build). Sub-agents report back briefly; they do not paste file contents.
- **Create and edit forms must block double submit.** The Save/Create/Submit button is disabled from the moment it is pressed until the request settles (success or error), and the handler returns early if a save is already in flight. Use a `saving` signal/flag: `if (this.saving()) { return; } this.saving.set(true); try { ... } finally { this.saving.set(false); }` and bind `[disabled]="saving()"` on the submit button (do not add `|| form.invalid`: the click must still run so validation messages show). Keep Cancel usable. A rapid double-click must never create two records; add a spec that calls the handler twice and asserts one API call.

## Admin menu swap, unified admin grids, Company popup (2026-09-29)

- **Menu swap:** the admin menu is rendered by `core/layout/app-shell` in the same sidebar slot as the main menu, with the same `.shell__nav-link` styling (no navy rail). `AppShellComponent.inAdmin` is derived from the router URL (`/admin...`), so a direct load of an admin URL shows it and any navigation away restores the main menu. The first item is a back arrow (`<a routerLink="/board" aria-label="Back to main menu">`). Nav items live in `ADMIN_NAV_ITEMS` (app-shell.ts); add new admin sections there. `admin-layout` is now only a `<router-outlet>` host.
- **Unified grids:** every admin page uses the global `.page` wrapper (1120px, same as Candidates/Ghosted), `.page-header` (`__title`, `__subtitle`, `__actions`), `.data-table` and the card surface (`.admin-card` now matches `<app-card [flush]>`). Admin pages must not set their own `max-width`, header, or table styles. Pipelines/automations keep their card-per-row lists but use the same wrapper/header.
- **Company** (`admin/company`) is a read-only summary (name/website/address + On/Off badge table of the toggles) with an Edit button that opens the editor in `app-modal`; the toggle list is the `toggles` array in company.ts, shared by the summary and the form. Save is guarded by the `saving` flag.

## Custom field ghost text (2026-09-29)

- Custom fields have an optional **ghost text** (placeholder): `CustomField.GhostText` -> `ghostText` on `CustomFieldModel`,
  `CreateCustomFieldModel`, `UpdateCustomFieldModel` and `JobQuestionModel` (the career-site screener questions).
  Shared `CustomField` (`shared/models/custom-field.ts`) has `ghostText?: string | null` (+ `isConfidential?`) and
  `supportsGhostText(type)` -- true for Text, Multiline, Numeric; false for Date/DateTime (date pickers show no placeholder).
- Editor (`admin/custom-fields`): a "Ghost text" input (help "Shown greyed out in the empty field") only for supported types; trimmed on
  submit, blank or unsupported type -> `null`. The live preview now renders the real control for the chosen type (`previewInputType`,
  textarea for Multiline) with the ghost text as `placeholder` and an empty value; with no ghost text it falls back to the old sample value
  (`previewValueFor`, unchanged). The list has a muted "Ghost text" column.
- Used as `[attr.placeholder]="field.ghostText || null"` in `board/ticket-detail` (custom field inputs) and `careers/apply` (text, number, textarea).
- `CustomFieldService.update` now also sends `isConfidential` (passed through from the loaded field) and `ghostText`; before this the admin
  editor silently reset `isConfidential` to false on every edit because the update body omitted it.
- API client models under `src/app/api/models` and `swagger.json` were hand-edited to match ng-openapi-gen output (property added alphabetically,
  `ghostText?: string | null`); re-run `npm run generate` against a live API on Windows to confirm no diff.

## Row actions, textareas, double submit, board slide-out fixes (2026-09-29)

- **Missing Edit/Delete on email + offer-letter templates:** the markup and handlers already existed; the icons were clipped. Those two pages' scoped SCSS used `table-layout: fixed` with `th,td { overflow: hidden }`, and fixed layout honours the global `.data-table__actions { width: 1% }`, collapsing the Actions column to a few px. Fix: `th/td.data-table__actions { width: 5.5rem; overflow: visible; text-align: right }` in both page SCSS files. If a new admin table needs `table-layout: fixed`, give the actions column a real width. No offer list exists outside the ticket-detail Offer tab (offers there have workflow actions, no delete endpoint); no backend change needed for templates (both services have `delete`).
- **Textareas are never resizable:** global `textarea { resize: none; }` in `styles.scss`; the `resize: vertical` overrides in `ticket-detail.scss` and `apply.scss` were changed to `none`. Size with `rows`.
- **Vanishing board slide-out, root cause:** `ticket-detail.html`'s overlay `div` had `(click)="close()"`, and only `mousedown` was stopped on the panel, so every click inside the panel bubbled to the overlay and closed it. Now `(click)="onOverlayClick($event)"` closes only when `event.target === event.currentTarget` (X button, Cancel, Escape and a click on the dimmed board still close it). Second cause: `Board.onTicketSaved` set `selectedTicket` to null, so saving details or moving stage closed the panel; it now re-selects the refreshed card. `TicketDetailComponent.ngOnChanges` used to reset tab, history, transitions, email and offer state on every input change; it now does the full reset only when the ticket id changes (same-id refresh keeps the tab/compose state, refreshes history, and re-patches the form only if pristine; `save()` marks the form pristine).
- **Double-submit coverage (saving signal + early return + `[disabled]`):** admin custom fields, email templates, offer-letter templates, offer-decline reasons, outcome reasons, users (create + role save), pipelines (transition/rule/effect), automations (rule/action), record keeping (policy/hold), application integrity add; job scorecard (create scorecard, category, attribute, kickoff create/edit); candidate profile add note/tag (early return added); early-return guards added to job form, kit builder, scorecard draft, refer candidate, scheduling confirm, ticket-detail save/schedule panel/slot offer/job offer create+save, create tenant, login, apply. Submit buttons bind `[disabled]="saving()"` only (not `|| form.invalid`) so the validation messages still appear on click; the handlers already return on invalid. Company page left to its owner (already guarded). Specs: double-call + in-flight assertions in each admin spec, job-form, job-scorecard, candidate-profile, ticket-detail. Not guarded on purpose: sign-as (kickoff), one-click workflow buttons (approve/extend/withdraw), which have their own in-flight flags or are idempotent.

## UI conventions (added 2026-09-29)
- Overlays/backdrops use `--backdrop-bg` and `--backdrop-filter` tokens (frosted in dark mode), never raw rgba.
- Scrollable panes that should look slim use the global `.thin-scroll` class.
- File uploads always use `<app-file-dropzone>` (shared/components/file-dropzone); never a bare `<input type="file">`.
- Candidate CSV export/import columns come from `CANDIDATE_CSV_COLUMNS` (shared/utils/candidate-csv.ts); update it if the C# importer changes.
- `ng test` needs `--watch=false`; run test and lint in separate shell calls.

## Shared `app-toggle` for boolean edit-form fields (2026-09-29)

- New `shared/components/toggle` (`ToggleComponent`, selector `app-toggle`): a `ControlValueAccessor` switch that
  renders a real `<input type="checkbox" role="switch">` (so `input[type="checkbox"]` selectors in specs still match),
  with projected label text and an optional `[hint]`. Use `<app-toggle formControlName="x">Label</app-toggle>`.
- Convention: boolean fields on **edit/create forms** use `app-toggle`. Converted: Company settings (all 9 toggles),
  Automations `isActive`, Custom fields `isRequired`, Pipelines `isActive`, Job form `isConfidential`.
- Deliberately left as plain checkboxes: selection controls (board/candidate bulk-select, kanban-card select, user
  role pick-lists, kit-builder pick, ticket-detail participant/pick lists, talent-pool filter) and the candidate-facing
  apply-form consent/opt-out checkbox.

## Board assignee filter is a multi-select avatar stack (2026-09-29)

The board's "All users" + name chips are gone. `board.html` renders overlapping initials circles
(one per assignee, colour from `shared/utils/user-avatar.ts` `userAvatarColor(userId)` -- a
deterministic hash of the id, so the same colour appears on the filter and on each kanban card's
avatar). Click toggles a user; `BoardComponent.selectedAssigneeIds` is a `Set`, empty = no
filtering (unassigned tickets show), non-empty = union of the toggled users' tickets (unassigned
tickets hidden). Hover/focus lifts a circle to the front (`z-index`). More than 8 assignees
collapse into a "+N" bubble; toggled-on users beyond 8 stay visible. `selectedAssignee` /
`selectAssignee('all')` were removed -- use `toggleAssignee(id)`.
Verified: `tsc --noEmit` on app + spec configs. NOT run: `ng test`/`ng lint`/visual check (session
was interrupted before the test run; node_modules here is Windows-installed, so run
`node node_modules/typescript/lib/tsc.js` directly from a Linux shell, not `npx tsc`).

## Session caches (cleared on logout/login)

Any root-level service that caches API data (lookup maps, `shareReplay`ed requests) must register a
reset with `SessionCache` (`core/auth/session-cache.ts`): `inject(SessionCache).register(() => ...)`.
`AuthService.logout()` and a successful `login()` call `SessionCache.clearAll()`, so a new session, another
tenant or a reseeded database never sees stale data (the symptom was an empty board + "Unknown user"
chips until F5). Currently registered: `TicketLookupService` (also no longer caches a load in which any
lookup failed, and ignores a load overtaken by a reset) and `PipelineService`. Per-device state
(theme) is intentionally not registered.

## Sign-up form / password policy (2026-09-29)

`create-tenant` now collects First name + Last name and posts `{tenantName, companyName, adminFirstName, adminLastName, adminEmail, adminPassword}` (tenantName = company name) to match the server's `CreateTenantModel`. Password rules live in `shared/validators/password-policy.ts` (mirror of the server `PasswordPolicy`: 10-200 chars, a letter and a number) and are used by both sign-up and Admin > Users "New user". Keep it in sync with `Nullref.HireHub.Infrastructure/PasswordPolicy.cs`.

## In-app help: hints, page tours, Help menu (2026-09-29)

- **Hints:** `<app-hint title="..." guide="b3" placement="bottom">Short text, <strong>markup</strong> ok.</app-hint>` (`shared/components/hint`). A 16px "?" button; the popover is portaled to `<body>` (fixed, z-index 1050), flips when off-screen, one open at a time, Escape/outside click close it, `type="button"` + stops propagation. `guide` adds "Read more in the guide" -> `/help/hirehub-walkthrough.html#<anchor>` (anchors welcome, concepts, roadmap, a1-a16, b1-b9, b4b, c1-c4 = the Reference part, and Part C's `ins-*` ids; `hint-guide-anchors.spec.ts` fails if a hint's `guide` is not an `id` in the guide). Renders nothing when the user turned hints off. Content stays in the DOM, so no ids inside. Inside `app-form-field` labels a grid rule in `admin-layout.scss` keeps the "?" beside the label.
- **Tours:** `shared/tours` barrel: `PageTour`/`TourStep`, `TourService`, `HelpPreferencesService`, `usePageTour(TOUR)` (call in the page constructor; unregisters on destroy, a child-route dialog's tour replaces the list's while open). Define each tour in `<page>.tour.ts`; target elements with `data-tour="..."` -> `target: '[data-tour="..."]'`. Missing/hidden targets show centered. Step `body` is sanitized HTML. Keep tour `id`s stable (seen-state is keyed by id). Overlay: `shared/tours/tour-overlay`, mounted once in `app.html`.
- **Auto-start:** only `board` and `admin-setup` (registered on Custom Fields, because `/admin` redirects there). Auto-start fires ~600 ms after registration, once per user, and is skipped while a dialog is open (`OPEN_DIALOG_SELECTOR`). A tour is marked seen when it starts.
- **Per-user state:** localStorage `hh.help.v1.<userId>` `{ hintsOff, seenTours }`, try/catch-wrapped, reloaded via `SessionCache` on login/logout.
- **Help menu:** app-shell sidebar footer: Tour this page / Show hints / Reset tips / Open the full guide.
- **Guide:** `public/help/hirehub-walkthrough.html` + `images/` is the single copy of the end-user walkthrough (the old `documentation/walk-thru/` copy was removed 2026-09-30); edit it here, it deploys with the website. Production hosting must serve `/help/*` statically.
- **Guide screenshots 97-103 (2026-09-30):** taken from the running dev app in the Claude desktop app's built-in browser pane (light theme, 1440x900 emulated). That pane only returns screenshots up to 800x500, so they were upscaled to 1440x900 webp and are softer than 01-96. Retake them with Playwright at 1440x900 when convenient. Still without screenshots: flyer, Google for Jobs, email actions, API token dialog (the demo data has no integration client, so the token form has nothing to pick).
- **Specs:** a spec whose `AuthService` mock lacks `currentUser` must stub `HelpPreferencesService` (`{ hintsEnabled: signal(true) }`), as `record-keeping.spec.ts` does.
- **Hint wording rule:** hints must match shipped behaviour, not an older guide. Where the guide says a feature is not in the app yet, the hint says what to do meanwhile (support publishes jobs, sets hiring teams, adds stages; no email invites/password reset; no calendar invites).
- Content fixes made while writing hints: Ghosted subtitle now says "Rejected or withdrawn candidates nobody has emailed since"; candidate CSV import dialog no longer promises a "create ticket" button; job form notes the pipeline can't change after creation.
- Budgets: `ticket-detail.scss` still fails the 8 kB production budget (8.49 kB, pre-existing); no styles were added to it.
- **Guide refreshed for the six walk-through bug fixes (2026-09-29):** roles table, A4 role advice, B5 "Other attributes", C2 and troubleshooting rows now match the code (Recruiter can reject/withdraw with a reason, fill in custom fields and email with templates; Admin is only needed for scorecards, offers, analytics, admin screens). Users hints and the `admin-users` tour updated to match. The sign-up page no longer promises invites ("add everyone else from Admin → Users"). Still stale: screenshot `images/02-signup.webp` (single name field, "At least 8 characters") needs retaking. Known UI/permission mismatches (not fixed): Manager sees editable card Details and the email composer but lacks EditCandidates, so Save/Send fail with an error; Admin → Users "Couldn't create user" still hides the server reason (e.g. duplicate email).

## Permission-gated card/board actions (2026-09-29)

Roles are unchanged; the UI now hides what the user's tenant permissions don't allow (`auth.hasPermission`, never role names):
- **EditCandidates:** ticket Details edit (title, assignee, custom fields; `form.disable()` + Save hidden), Emails composer (replaced by a read-only note), interview panel create/edit/cancel, slot offers, the bulk-move email template picker. Assignee changes go through ticket Update, so AssignTickets is not what gates them.
- **MoveTicketStage:** Stage tab move buttons (note instead), kanban drag (`kanban-column [dragDisabled]`), "Select tickets" + bulk bar.
- **ManageJobs:** "Build kit" link. Offers were already gated (ExtendOffer/ApproveOffer).
- Handlers also return early without the permission. Caveat: `hasPermission` only sees tenant-wide grants; a job-scoped grant would still be hidden.
- Backend: `TicketService.BulkMoveStage` now requires EditCandidates per ticket when an email template is supplied (fails that ticket without moving it). New test `BulkMoveStage_EmailTemplateIdSupplied_WithoutEditCandidates_FailsWithoutMoving`. Uncompiled here (no dotnet).
- Admin → Users: create/edit-roles errors show `extractServerErrorMessage`; per-field validation messages; inactive users show "Inactive" (was "Invited"); success toast "Added x.".
- Marketing/sign-up copy says "add" instead of "invite" (there are no email invites).
- Walk-through screenshot `02-signup.webp` retaken from a development build (served statically in the Linux container with Playwright, 1440x900, API calls stubbed); copied to `public/help/images`. This is a reusable way to retake guide screenshots of pages that need no API data.

## Candidate hub (passwordless candidate sign-in, 2026-09-29)

Plan: `CANDIDATE-HUB-PLAN.md`. Candidate-facing, outside the marketing layout and app shell (routes in `app.routes.ts`, next to the other candidate pages):

- `careers/:tenantSlug/my` sign-in (`features/candidate-hub/sign-in`): email -> `request-link`. The confirmation ("If that email has an application with us, we've sent a sign-in link that expires in 15 minutes") is identical on success and on any API error except 429 (generic retry message), so it cannot be used to enumerate applicants. Redirects to applications if already signed in for the tenant. Shows career-site branding via the public `CareersService.getCompany` when available.
- `careers/:tenantSlug/my/verify` (`verify`): the emailed link carries the token in the URL **fragment** (`#token=...`). The page reads it, removes it from the address bar (router navigate, `replaceUrl`, no fragment) and shows **Continue**; only the click POSTs `verify` (so email scanners that prefetch the link cannot burn the single-use token). Any failure shows one generic "This link is invalid or has expired" plus a button to request a new link.
- `careers/:tenantSlug/my/applications` (`applications`), guarded by `candidateSessionGuard` (`core/guards`): header, one card per application (stage badge keyed on `StageKindConstants` string values, applied / in-stage dates, contact and outcome reason only when present) and prominent pending-action buttons that link to the existing `/scheduling/:slug/:token` and `/offers/:slug/:token` pages. Empty, loading-skeleton and error states.
- "Check my applications" link in the career-site job list and job detail.
- **(Moved to `/demo` by Chunk 47; see that section.) Demo sign-in links on `/login`** (`features/auth/login`, now `shared/demo-picker`): a separate "For candidates -- Sample" section under the recruiter card(s). It calls the anonymous `GET /api/v1/public/{tenantSlug}/candidate-auth/demo-links` per hard-coded demo tenant (`brightwater-analytics`, `cedar-grove-health`; `DEMO_TENANTS` in `login.ts`, forkJoin + per-tenant `catchError`, 404 when the backend demo flag is off -> "Sample links are unavailable on this environment."). Each sample renders `<a routerLink=['/careers', slug, 'my', 'verify'] fragment="token=...">`, i.e. exactly what the emailed link does. Tokens are single-use, so the list is re-fetched only via the "Refresh sample links" button. Client files under `api/` for this call are hand-written in generated style until `npm run generate` is re-run.
- The hub reads `candidate/me` and `candidate/applications` through the generated `CandidateHubService` (typed `CandidateHubMeModel` / `CandidateApplicationModelListItemsModel`; no tenant slug, the tenant comes from the token) and `request-link` / `verify` through `PublicCandidateAuthService`.

Session: `core/candidate/candidate-session.service.ts`, separate from `AuthService`. The token is kept in **sessionStorage** (key `hirehub-candidate-session`, `{token, expiresAtUtc, tenantSlug}`), not localStorage: it dies with the tab and is not shared across tabs. `isSignedIn(slug)` is false when expired or when the slug differs. It registers with `SessionCache`, so a staff login/logout also clears it.

Interceptors (`core/http`, shared matcher `isApiArea()` in `api-path.ts`: a path-segment match on the API base, ignoring query/fragment, so `/candidates` and `?next=/candidate/` do not match):
- `authInterceptor` does **not** attach the staff token to `${apiBaseUrl}/candidate/...` or `${apiBaseUrl}/public/...`.
- `candidateAuthInterceptor` attaches the candidate token **only** to `${apiBaseUrl}/candidate/...`; on a 401 there it clears the session, navigates to `/careers/<slug>/my` and rethrows. Registered after `authInterceptor` in `app.config.ts`.

Rule: any root service that caches API data must register a reset with `SessionCache` (see "Session caches" above); the candidate session does, and the hub API service deliberately caches nothing.

## Recruiter <-> candidate messaging (2026-09-29)

Contract: the messaging design doc; API tags `Message` (staff, `/api/v1/messages/...`) and `CandidateMessage` (`/api/v1/candidate/messages/...`). A conversation is per ticket (candidacy); starting one needs a first message body (`POST conversations {ticketId, body}`), and the server returns the existing thread if there is one.

- **Shared UI** `shared/components/messaging/`: `MessagingInboxComponent` (two-pane list + thread, 20 s visibility-gated polling, mark-read once per opened conversation, archived toggle, emits `unreadChanged`), `ConversationListComponent`, `ConversationThreadComponent`, and `messaging.ts` helpers. The components are API-agnostic: they take a `MessagingAdapter` (`list/get/send/markRead/archive`) plus `peerLink`/`ticketLink` functions. Timestamps without a zone are treated as UTC (`parseTimestamp`). Max body 3000 chars.
- **Recruiter** `features/messages`: `StaffMessagingAdapter`, `MessagesComponent` at `messages[/:conversationId]` (Permission.ViewCandidates), and `MessageUnreadService` (root; 60 s poll + refresh on `NavigationEnd`; started/stopped by the app shell on ViewCandidates; registered with `SessionCache`) driving the sidebar "Messages" badge.
- **Candidate** `features/candidate-hub`: `CandidateMessagingAdapter`, `CandidateMessagesComponent` at `careers/:tenantSlug/my/messages[/:conversationId]`, `CandidateMessageNewComponent` at `.../my/messages/new?ticketId=` (redirects to an existing thread, else first-message form), and `CandidateHubHeaderComponent` (Applications / Messages / sign out with unread badge). The tenant colour overrides `--color-primary` only.
- **Routing:** one `UrlMatcher` route per side (`shared/components/messaging/messaging-routes.ts`) so choosing a conversation does not rebuild the inbox. The literal `messages/new` candidate route must stay before the matcher route.
- **Entry points:** ticket-detail "Messages" tab (`features/board/ticket-messages`, shown only with ViewCandidates, starting a thread needs EditCandidates and a candidate email); "Message the recruiter" link on each candidate application card.
- **Client:** `MessageService` / `CandidateMessageService` and the conversation/message models in `api/` are now `ng-openapi-gen` output: the earlier hand-written client was REPLACED after `ApiSpecTest` regenerated `swagger.json` (4 files differed: `api.module.ts`, `models.ts`, `services/candidate-message.service.ts`, `services/message.service.ts`). `CandidateApplicationModel.ticketId` is a required Guid exposed by the backend. Verified: `ng test` 1185/1185 (103 files) and `ng lint` clean, run in the cloud workspace container on a copy; not verified in a real browser, at phone width or in dark mode.

## Admin -> API Tokens (2026-09-29)

Machine-to-machine tokens for future job-board integrations. Page `features/admin/api-tokens` (route `admin/api-tokens`, nav "API Tokens" with the new `key` icon), service `shared/services/api-token.service.ts`, models `shared/models/api-token.ts`. Gated by `Permission.ManageCompanySettings` (already in the admin route and Admin-link lists; no new permission): without it the page is read-only (no New token / Delete).

- **Hand-written client** (`GET/POST /api-tokens`, `DELETE /api-tokens/{id}`; list unwrapped from `{ items }`). Regenerating `src/app/api/**` from the backend swagger is a follow-up; then the service/models can move to the generated ones.
- **Create modal:** name required, description optional, expiry date defaults to today + 365 days (min tomorrow), "Never expires" disables the date and sends `neverExpires: true, expiresAt: null`. The chosen date is serialized as end of that day in UTC (`YYYY-MM-DDT23:59:59Z`, `expiryToIso`).
- **Show-once:** the plaintext token lives only in the component's `createdToken` signal, displayed in a second `app-modal` (no backdrop close). Close, Escape or "I've copied it" calls `acknowledgeToken()`, which clears it; the list keeps only `apiToken` metadata. Never put it in a service, storage, route state or a log. Copy uses `navigator.clipboard` (toast "Token copied"), falling back to selecting the field plus an error toast.
- **Delete** uses `confirmService.confirmDelete` with optimistic removal and rollback. Expired tokens show an "Expired" badge and can still be deleted.
- `extractServerErrorMessage` now also understands a bare `{ error: "..." }` body (new `http-error.spec.ts`), so 400s of that shape surface as toasts.
- Not verified in a real browser, at phone width or in dark mode.

## Admin -> Integrations and token client binding (Chunk 46b Angular half, 2026-09-30)

Page `features/admin/integrations` (route `admin/integrations`, nav "Integrations" after "API Tokens" with the new `plug` icon; `power` icon added for Activate/Deactivate), service `shared/services/integration-client.service.ts`, models `shared/models/integration-client.ts`. Same gating as API Tokens (parent admin route; `Permission.ManageCompanySettings` hides New/Edit/Activate/Deactivate, so without it the page is read-only). Hand-written client like Chunk 45: `src/app/api`, `swagger.json` and `ng-openapi-gen*` were NOT touched; the coordinator regenerates them later.

- **Contract targeted (backend built in parallel, not verified against it):** `GET /integration-clients` -> `{ items }`; `POST` (409 ProblemDetails `code: "slug_taken"`, 400/422 field errors as `{ errors: { Field: [string | { message }] } }`); `PUT /{id}` (no slug); `POST /{id}/deactivate` and `/activate` (no body) -> the updated `IntegrationClientModel` (incl. `tokens[]`, `lastSeenAt`, `defaultPipelineName`, `defaultRecruiterName`). Create body = name (<=150), slug (<=50, `^[a-z0-9]+(-[a-z0-9]+)*$`), sourceLabel (<=100), defaultPipelineId?, defaultRecruiterUserId?, description? (<=500).
- **List:** name (+description), slug, source label, Active/Inactive badge, "Last seen" (relative up to 7 days via `relativeTime`, then a date; full timestamp in the `title`; "Never" when null), tokens as chips with an "Expired" badge. Empty state "No integration clients yet."
- **Create/Edit modal:** slug is auto-suggested from the name (`slugify`) until the admin types in the slug field (`onSlugInput`); when editing the slug is `readOnly` and never sent. Default pipeline ("Tenant default" = null) comes from `PipelineService.list()` (active pipelines, plus the client's current one if it was deactivated); default recruiter ("None" = null) from `UserService.listDirectory()` (`GET /users/directory`, ViewKanbanBoard, sorted by name). Both are loaded lazily the first time the modal opens; a failed load just leaves the dropdown with its single blank option. Server field errors and the `slug_taken` 409 show inline (`serverErrors` signal, cleared when that field changes); anything else is a toast. Double submit blocked via `saving`.
- **Deactivate** confirms through `ConfirmService.confirm` (destructive; text says tokens stop working immediately and the change can take up to 1 minute to reach all servers). **Activate** has no confirm. Rows disable their action buttons while a status request is in flight (`busyId`). The returned model replaces the row.
- **API tokens page:** the create modal has a REQUIRED "Integration client" select fed by `IntegrationClientService.list()` filtered to active clients. With none, the select is replaced by a message linking to `/admin/integrations` and Create is disabled. `CreateApiTokenModel.integrationClientId` is required; `ApiTokenModel` gained `integrationClientId?`/`integrationClientName?`. The list has an "Integration client" column; tokens without a client show a "Not bound" badge with a `title` plus a visible line "Can only call /ping; recreate it with a client." (not a `app-hint`, which users can switch off).
- **Assumptions the backend may not match:** the deactivate/activate endpoints return the full client model (else the row would need a reload); ProblemDetails 409 exposes `code` at the top level (not under `extensions`); a client list failure on the tokens page is swallowed (Create then shows the "no active clients" message).
- **Verified (device, Website folder):** `ng test --watch=false` 108 files / 1259 tests passing (was 1217 at the last recorded run; other sessions may have added some), `ng lint` clean, `ng build --configuration development` OK (`tsc -p tsconfig.spec.json` clean). New specs: `integration-client.service.spec.ts`, `integrations.spec.ts`; updated `api-tokens.spec.ts`, `api-token.service.spec.ts`, `admin.routes.spec.ts` (13 lazy routes). NOT verified in a real browser, at phone width (the table sits in `.admin-card`, which scrolls horizontally, min-width 46rem) or in dark mode (only theme tokens are used).

## Chunk 47 — pick-and-click demo sign-in, `/demo`, plain login page (2026-09-30)

- **`shared/demo-picker`** (`DemoPickerComponent`, exports `DEMO_TENANTS` and `DemoCandidateGroup`, which used to live in `login.ts`). Two independently hidden
  groups. *Staff*: `PublicDemoService.apiV1PublicDemoStaffAccountsGet` -> cards grouped by tenant (persona, name, title, blurb; no email or password is
  ever in the data or the DOM); clicking a card posts `{ key }` to `staff-login`, hands the response to `AuthService.establishSession` (the same
  token-store + `GET /users/me` path `login()` now uses) and navigates to the user's start page (`landingRoute`, `/desk` unless they chose the board; Chunk 55a); the clicked card shows a spinner, the others are disabled, a
  failure shows a role=alert message. 404/any error -> the staff group is not rendered. *Candidates*: the block moved out of the login page (steps, mock
  email, per-tenant sample links, Refresh); hidden only when every tenant's call failed. If both are hidden it says the demo is not switched on.
- **`/demo`** (`features/marketing/demo`, under `MarketingLayoutComponent`): hero "Try HireHub. No sign-up." plus the picker.
- **Login page** is a plain, empty form. It probes `GET public/demo/staff-accounts` once and shows "Just looking? Try the live demo" only when that
  answers 200 (`demoAvailable`). The old pre-fill, "Demo logins" card and candidate section are gone; `grep -r test123456 src` must stay empty.
- "Explore the live demo" / "Open the live demo" / footer "Live demo" links (home hero, `cta-band.ts`, `who.html`, footer, `create-tenant.html`) go to `/demo`.
- `AuthService.establishSession(response)` is the one place a login response becomes a session.
- The earlier "Demo sign-in links on `/login`" bullet in the candidate-hub section is superseded: those links now render on `/demo`.

## Marketing plan sections 1-4: feature, company and legal pages (2026-09-30)

- **Feature pages** (`features/marketing/{candidate-experience,reporting,compliance,integrations,healthcare,ai}`): each `.ts` header lists what it maps to and what is deliberately NOT claimed. `/compliance` is separate from `/security`. Unbuilt things use `mk-card--soon` plus a "Coming soon" pill (Integration API endpoints, credential tracking, ID verification, which is only a no-op hook). Do not call EEO data encrypted or the audit log certified; cite no laws. `feature-pages.spec.ts` scans every page for forbidden claims.
- **Header:** five main links plus a "More" disclosure menu (`moreOpen`, closes on Escape, outside click, navigation). The More/legal styles are global in `_marketing.scss` because `marketing-layout.scss` is near its 4 kB component budget. Mobile menu shows both lists.
- **`site.config.ts`:** `CONTACT_EMAIL` is a PLACEHOLDER (`hello@hirehub.example`) and `mailto()` builds every contact link. `/contact` has no form and no endpoint by design.
- **Legal pages** render from `legal/legal.config.ts` through one `LegalPageComponent` (route `data: { legal: slug }`), all under a "DRAFT - not legal text" banner. There is no subprocessors page (removed 2026-10-21). Owner must replace the text.
- **Changelog:** add a line to `CHANGELOG_ENTRIES` in `changelog/changelog.config.ts`; `groupByMonth` sorts and groups. Customer language, built things only.
- **`shared/funnel-mock.ts`** is the funnel mock formerly inline in the home page; it is also used by `/reporting`.
- `/demo` is reachable from More, footer, CTA band, hero and who-its-for; no marketing page links to `/login` except Sign in.
- Verified: ng test 1328, lint clean, build only the pre-existing ticket-detail budget error, headless screenshots at 1440/390 light and dark without overflow or console errors (no backend).

## Chunk 46c Angular half — managed jobs, external jobs, postings opt-in (2026-09-30)

- **Integrations page:** a "Can read HireHub postings" checkbox on the create/edit modal (`canReadPostings`, default off, sent on create and update) and a
  "Can read postings" note in the source-label cell. `shared/models/integration-client.ts` gained `canReadPostings` (required).
- **Job form:** `shared/models/job.ts` `Job` gained `integrationClientId`, `integrationClientName`, `externalUrl`. In edit mode, when `integrationClientId` is set the
  form shows a "Managed by {name}" badge with an explanation, disables every field (`form.disable()`), hides the Save button and `save()` returns early; the server
  guard (409 `job_managed_by_integration`) is the backstop.
- **Career site:** `careers.service.ts` models gained `externalUrl` and `externalSourceLabel`. The job detail page shows "Apply on {source}" (opens the URL in a new tab,
  `rel="noopener noreferrer"`) instead of the apply link; the job list shows an "Apply on {source}" note; the apply page shows a notice card with a
  "Continue to {source}" link instead of the form (and sends no Started funnel event). Falls back to "the source site" without a label.
- Verified: `ng test` 1337 (was 1328 after the marketing work), `ng lint` clean, `ng build` only the pre-existing `ticket-detail.scss` budget error. Not seen in a browser.

- Chunk 46e: the ticket detail Details form shows a "Submitted via {client}" block (Source, Submitted, Cover letter, the client's own Q&A; `data-testid="submitted-via"`) for a ticket with
  `integrationClientId` or `externalSubmission`, else a disabled "Source" field when only `source` is set. `ticket.ts` gained the fields; the client gained `ticket-external-answer-model` and
  `ticket-external-submission-model`. `ng test` 1342. `ng build` still shows the pre-existing `ticket-detail.scss` budget error (now 8.57 kB against 8 kB; not raised). Not seen in a browser.

## Chunk 49b -- Google for Jobs markup (2026-09-30)

- `features/careers/job-posting-schema.ts`: `buildJobPosting(job, company)` is pure; `JobPostingSchemaService` owns the head: one `<script type="application/ld+json" id="hh-jobposting">`, `<title>` and `<meta name="description">`. `job-detail` calls it from an `effect` on the job and company signals (title "{Job} at {Company}", description = summary else the first 160 chars of the description); `job-list` sets "{Company} careers". Both call `clear()` in `ngOnDestroy` (removes script and description, restores the previous title).
- **Externally managed jobs (46c):** `directApply` is `false` and nothing else apply-related is emitted (no external URL), because HireHub's own apply flow refuses them (409 `apply_on_source_site`). Native jobs: `directApply: true`.
- Free text is mapped conservatively: `employmentType` by keyword (Full-time, Part-time, Per diem/PRN, Contract/Locum, Temp, Intern, Volunteer; unrecognised = omitted); a location containing "remote" = `TELECOMMUTE` (text after the word becomes the Country requirement; bare "Remote" emits no requirement); "City, ST" splits into locality/region; no company address exists in the public API so no street/country is emitted. `baseSalary` needs all four compensation fields and a 3-letter currency. `validThrough` is never set (no close date exists).
- The JSON-LD is serialised with `<` escaped as `\u003c` so job text cannot close the script tag. `description` is plain text wrapped in escaped `<p>` tags.
- **Caveat:** the markup is client-rendered. Google runs JavaScript so it is indexed, only later than server-rendered markup. If indexing is slow, prerender/SSR `careers/*` (out of scope). Not verified with Google's Rich Results Test (needs a public URL). The optional `GET public/{slug}/sitemap.xml` was not built.
- `careers.service.ts` models now include specialty, facility, summary, employmentType, startDate, durationWeeks and shift. `ng test` 1367; `ng build` still only the pre-existing `ticket-detail.scss` budget error.

## Chunk 49c -- Printable job flyer with a QR code (2026-09-30)

- `features/jobs/job-flyer` (`JobFlyerComponent`), route `jobs/:id/flyer` (ManageJobs, top-level sibling of `jobs/:id/scorecard`, inside the shell). Tenant slug comes from `AuthService.currentUser().tenantSlug`; the job and company come from the PUBLIC `CareersService` calls, so the flyer shows exactly what candidates see and a non-public job (404) gets an explanatory message instead of a QR code. The job list links to it (`canPrintFlyer`: posted, open, not confidential = the server's `PublicJobVisibility`).
- **QR:** `qr-code.service.ts` calls `qrcode`'s `create()` (error correction M) and returns one SVG `path`; the template draws it with a 4-module white quiet zone. No `innerHTML`, no canvas. `qrcode` is CommonJS, so `angular.json` has `allowedCommonJsDependencies: ["qrcode"]`. Licences: `qrcode` MIT, `@types/qrcode` MIT.
- **QR target:** `{origin}/careers/{slug}/jobs/{id}?src=flyer` for EVERY job. For an externally managed (46c) job that page shows "Apply on {source}", so a scan still ends on the client's site; the external URL is deliberately not encoded (HireHub does not control it, it can change after printing, and the page keeps the flyer's `src` attribution visible). The call-to-action is then "Scan to see the job and apply" (the "under 5 minutes" claim is only true for HireHub's own form).
- **Source tracking:** `job-detail` keeps `?src=flyer` on its Apply link (`applyQueryParams`), `apply` sends `SubmitApplicationModel.source = 'flyer'`; any other `src` value is dropped client-side and ignored server-side. Backend: only `flyer` maps to "Flyer / QR"; a returning candidate keeps their first source (only the ticket is "Flyer / QR").
- **Printing:** the component adds `flyer-printing` to `<body>` and a `<style id="flyer-page-size">` with `@page { size: A4|letter; margin: 0 }`, both removed on destroy. `styles.scss` `@media print` hides sidebar/toasts/dialogs and lifts the shell's `height`/`overflow`. The sheet is deliberately fixed black-on-white (not theme tokens) and 1 mm shorter than the paper, otherwise a blank second page appears. The default paper is US Letter. Summary is capped at 400 characters (falls back to the description).
- Tests: flyer spec (URL encoded, external job, paper toggle, cleanup, unavailable job), QR service spec, job-list link visibility, job-detail/apply `src` handling. `ng test` 1388. Checked in Chromium with a mocked API: Letter and A4 both print one page and OpenCV decodes the QR to the URL.

## Chunk 49a -- Careers widget (2026-09-30)

- `features/careers/embed` (`CareersEmbedComponent`), route `careers/:tenantSlug/embed`, top-level and outside every layout. Anonymous; uses only the public `CareersService` calls. Query options are parsed by `embed-options.ts` (`limit` 1-50 default 10, `theme` light|dark|auto, `accent` strict hex else the company `primaryColorHex`): never pass a raw query value into a style or template. Job text is interpolated only. Every job links to `{origin}/careers/{slug}/jobs/{id}` with `target="_blank" rel="noopener"`; an externally managed (46c) job shows "Apply on {source}" but its `externalUrl` is deliberately NOT linked (the career-site job page offers it).
- The component sets `data-theme` on `<html>` and a transparent body for its lifetime (restored on destroy; it does not use `ThemeService`, so nothing is written to localStorage) and posts `{ type: 'hirehub:height', height }` to `window.parent` after every render and on body resize (deduplicated; skipped when not framed).
- Loader `public/embed/hirehub-jobs.js` (plain JS, must stay under 2 KB, currently 1.9 KB): `<div data-hirehub-jobs="slug" data-limit data-theme data-accent>` plus `<script async src=".../embed/hirehub-jobs.js">`. Builds a sandboxed lazy iframe from the script's own origin, validates slug and options, resizes only on messages whose `event.origin` is the site origin AND `event.source` is one of its iframes (height clamped 40-5000). No loader unit test; it was checked in Chromium.
- Admin: `features/admin/company/embed-panel` (`EmbedJobsPanelComponent`) at the bottom of Admin > Company: limit and theme, snippet, Copy button, live preview iframe (resized from the same message, origin and source checked). Slug comes from `AuthService.currentUser().tenantSlug`.
- **Hosting note:** nothing sets `X-Frame-Options` or a CSP `frame-ancestors` today, so framing works. If production hosting ever adds them, `/careers/*/embed` (and `/embed/hirehub-jobs.js`) must be exempted and allow any ancestor (it is meant to be framed by customers' sites); keep the rest of the app on `frame-ancestors 'self'`/DENY. CORS on the API is already `AllowAnyOrigin`.
- Backend: the `public-career-site` rate limit is now per client address (60/min each). Behind a proxy, forwarded headers must supply the real address.
- Tests: embed component, options, panel specs; marketing `/integrations` lists the widget. `ng test` 1406. Checked in Chromium against a mocked API with the snippet on a page from another origin (renders, resizes, XSS text inert, new-tab link). Not verified: real CMS embedding, Safari/Firefox, admin panel in a browser.

## Chunk 48 -- first-run setup wizard (2026-09-30)

- `features/setup/setup.ts` (`SetupComponent`), route `/setup` inside the app shell (`authGuard` + `roleGuard`, `ManageCompanySettings`). Five steps from `setup-steps.ts`
  (`SETUP_STEPS`, `firstIncompleteStep`, `stepsDone`, `isSetupComplete`): company, hiring process, first job, post it, bring your team. There is no wizard state of its own:
  progress is `GET /setup/status` (`SetupService`), the wizard opens on the first step that is not done, and skipping only moves on ("Keep the default" is remembered for the
  visit only). Step 1 saves through `CompanyService.update` sending the whole loaded company back with only name/logo/colour/headline changed. Step 2 lists
  `PipelineService.templates()` as radio cards with a stage preview and `createFromTemplate({ makeDefault: true })` (which drops the cached pipeline list). Step 3 shows the
  samples of the industry picked in step 2 (or the first one) and opens the job form. Step 4 lists jobs that are not posted, not confidential and not integration-managed
  (`isPostable`), records `Opened` (if the job is not open) then `Posted` through `JobService.recordEvent`, then shows the career-site link (server `careerSiteUrl`, else
  origin + `/careers/{slug}`) with Open and Copy. Step 5 links to `/admin/users` and shows the embed snippet from Chunk 49a.
- A failed post shows a generic message (the backend answers a missing pay range with an unmapped `InvalidOperationException`, a 500); the message names the pay range only
  when `Company.requireCompensationRangeForPosting` is on.
- `features/setup/setup-card` (`SetupCardComponent`) is the board's dismissible "Getting started (n of 5)" banner. It calls `setup/status` only when the user has
  `ManageCompanySettings` and has not dismissed it; a failed call hides it. Dismissal is `HelpPreferencesService.setupCardDismissed` (same `hh.help.v1.<userId>` record;
  older records read as not dismissed; `resetTips` keeps it dismissed).
- `JobFormComponent`: `?template=<key>` (create mode) pre-fills title and description from `JobService.templates()` and sends the sample's summary/employmentType on
  create; `?from=setup` returns to `/setup` after saving or closing (instead of the scorecard / list). Unknown key: blank form.
- `create-tenant` now navigates to `/setup` after the auto-login.
- **Company branding round-trip fix:** `PUT /company` replaces every field and the Admin > Company form had no controls for `logoUrl`, `primaryColorHex`, `headline`,
  `careerSiteDescription`, so every save there nulled them. The form now has them (blank sent as null) and the `Company` model lists them. Any new caller of
  `CompanyService.update` must send back everything it loaded.
- **Flaky test found (2026-09-30):** `ticket-detail.spec.ts` "copyLink writes to the clipboard ..." failed about 1 run in 12 on the full suite. It replaces `navigator.clipboard`
  with `Object.assign`, which throws if another spec in the same environment defined the property read-only; `embed-jobs-panel.spec.ts` (49a) did exactly that. Specs that
  define `navigator.clipboard` must pass `writable: true`. Probable cause, not proven (cannot be forced).
- Tests: `setup.spec.ts`, `setup-steps.spec.ts`, `setup-card.spec.ts`, job-form, company, help-preferences, create-tenant, routes and the three services. `ng test` 1464. Checked in
  Chromium (development build, mock API server): the full path from the board card to a posted job and the team step. Not verified: dark theme, phone width, real API.
- `ng build` still fails only on `ticket-detail.scss` (8.57 kB vs the 8 kB error budget), unchanged by this chunk; `setup.scss` is inside its budget.

## Chunk 51 -- email actions for hiring managers (2026-09-30)

Public route `act/:tenantSlug` (`features/staff-action`, outside the marketing layout). Reads `#token=` and the optional `decision=` hint from the fragment and strips it from the address bar; calls resolve on load (read-only) and execute only on click, with a double-click guard; Reject asks for confirmation and an optional reason. The automations admin lists `EmailHiringManagerForReview` (no config fields).

## Chunk 50a -- reminders for overdue interview feedback (2026-09-30)

Admin > Company (`features/admin/company`): new switch "Remind interviewers about overdue interview feedback" (in the `toggles` list, so it also shows in the settings summary) and a "Feedback reminder delay (hours)" number input (1 to 168, form validators; the summary table ends with a "delay" row). `shared/models/company.ts` has the two new fields, so every `Company` literal in specs needs them (`feedbackRemindersEnabled: true`, `feedbackReminderAfterHours: 24`). The Company editor counts ten switches now (nine default Off, this one On). Generated client: only `company-model.ts` and `update-company-model.ts` changed.

## Chunk 50b -- Slack & Teams admin (2026-09-30)

`features/admin/notifications` (route `/admin/notifications`, sidebar entry "Slack & Teams"): channel list, add/edit modal, "Send test", delete. The webhook URL is write-only (password input; the list shows only `••••` plus the API hint; a blank URL on edit keeps the saved one). `shared/services/chat-channel.service.ts` wraps `/chat-channels`. The automations editor now offers `PostToChat` (channel picker from the same service plus an optional message template with `{candidate}`, `{job}`, `{stage}`). `/integrations` marketing page lists Slack and Teams alerts as available.

## Chunk 49b follow-up -- marketing sitemap.xml and robots.txt (2026-09-30)

- `public/sitemap.xml` and `public/robots.txt` are GENERATED by `scripts/generate-sitemap.mjs` (`npm run sitemap`; also runs as `prebuild`, so `npm run build` refreshes them). Both are committed so a plain `ng build` still ships them. Needs Node >= 22.18 (imports the two `.ts` files via type stripping, hence `--no-warnings`).
- **Single source of truth:** `features/marketing/sitemap.config.ts` (`SITEMAP_PATHS`, `SITEMAP_EXCLUDED_PATHS`; no imports, keep it erasable TS). Adding a marketing route means adding it to one of the two lists; `sitemap.spec.ts` fails if a marketing-layout page is in neither, or a listed path is not a route or looks private (app, careers, portal, login, create-tenant).
- **Only public marketing pages are listed** (no lastmod: there are no reliable dates). Excluded on purpose: login, create-tenant/signup, every app route, and all tenant-branded careers/apply/portal/scheduling/offer/candidate-hub pages.
- **Base URL:** env `SITE_BASE_URL`, else `SITE_BASE_URL` in `site.config.ts`, currently the PLACEHOLDER `https://hirehub.example` (owner must replace; no trailing slash). `robots.txt` is `Allow: /` plus the matching `Sitemap:` line; it is not access control.
- The per-tenant `GET public/{slug}/sitemap.xml` for careers pages is still not built.
- Verified: script output parses with `xmllint --noout`, 21 URLs. The spec logic was checked with a node script; `ng test` could not run in this Linux workspace because `qrcode` is missing from the Windows-installed `node_modules` (pre-existing: `job-flyer/qr-code.service.ts`), so run the spec on Windows.

## Marketing brand refresh (2026-09-30)

Boards: `documentation/brand-refresh/` (Hero, Loop, WhoFor were the ones adopted). Ink-dark, violet `#6252F0`, mint `#3EE0A1`, amber `#FFB547`; Bricolage Grotesque (display), Geist (body), Geist Mono (labels). `index.html` now loads all three families.

- **Scope:** the brand tokens are re-declared on `app-marketing-layout` in `styles/_marketing.scss` (light + `:root[data-theme='dark']`), so the authenticated app keeps its own palette. Fonts come from `--mk-font-display|body|mono`. Radii are 10/12/18 px inside the marketing layout.
- **Primitives (all `mk-`)**: `mk-hl` (mint tilted headline chip, at most one per page), `mk-em`, `mk-eyebrow` (mono), `mk-dotgrid`, `mk-announce` (NEW capsule; only for shipped features), `mk-avatar`, `mk-float` (tilted lifted card), `mk-stage`, `mk-chip`, `mk-btn--accent` (mint, once per view), plus restyled `mk-card/-mock/-pill/-checklist/-band/-page-hero/-steps`. Checklist ticks use a CSS mask so they follow the theme.
- **Pages redone:** layout header/footer, home (hero kanban board in `shared/product-preview`, bento highlights, step rail), who-its-for (`who-segments` tabs + `who-loop` rail as own components to stay under the 4 kB style warning), why, product, all feature pages, about, contact, changelog (timeline), demo, legal, login, create-tenant.
- **Not adopted from the boards:** "Pricing" nav item, "Start free", "now in every plan" (no billing content, see Chunk 42). The header CTA is a mint "Create workspace".
- **Copy changes for the no-billing rule:** who.ts interviewers point ("Access to just the jobs you interview for"), why principle 5 ("Access shouldn't be rationed"). Mock rows for unshipped things were dropped (healthcare "License verified", "Comment" on offer approval).
- **Budgets:** `home.scss` about 7.1 kB (warn 4, error 8) and `demo-picker.scss` 4.56 kB warn; consider splitting the home bento into its own component. `ng build` still only errors on the pre-existing `ticket-detail.scss`.
- Verified in the cloud: `ng test` 1493 passing, `ng lint` clean, headless screenshots of 19 pages at 1440 dark, and home/who/product at 390 dark+light, no horizontal overflow. No backend, so pages needing data were not seen.

## Admin access, disabled Admin link and `/users/me` cache (2026-09-30)

- **Single source of truth:** `core/auth/admin-access.ts` exports `ADMIN_ACCESS_PERMISSIONS` (any-of) and `ADMIN_DENIED_MESSAGE` (`You don't have admin privileges.`). Used by the `/admin` route `data.permissions` (`app.routes.ts`), `AuthService.canAccessAdmin` (a `computed`) and the shell link. Add a new admin-area permission in that one file. Authorization stays permission-based; there is still no role-name gate.
- **Shell:** the Admin link is always rendered. Without `canAccessAdmin()` it is a `<span role="link" aria-disabled="true" tabindex="0" class="shell__nav-link is-disabled" title="...">` (not a disabled `<button>`, which swallows hover), with an `aria-describedby` sr-only copy of the text; click/Enter/Space show an info toast (touch fallback; there is no tooltip directive in the app, `app-hint` is a "?" popover and was not reused). Styled only with existing CSS variables.
- **`AuthService.hasRole(name)`** now exists: case-insensitive match on the `roles[].name` that `GET /users/me` returns. Display/UX only, never authorization (roles are per-tenant and renameable). `CurrentUser.roles` is optional because an older localStorage copy lacks it until the start-up refresh replaces it. (Corrects the old doc comment that said there was no `hasRole`.)
- **Cache lifecycle:** `refreshSession()` (called from an `provideAppInitializer` in `app.config.ts`, fire-and-forget, not awaited) re-fetches `/users/me` when a token is stored; no token = no request, so it does not double-fetch around login. A result arriving after the token changed is dropped; a 401 clears the session; other errors keep the cached copy. `logout()` clears the token + user signals, both localStorage keys (`hirehub-token`, `hirehub-user`) and `SessionCache`.
- **Gap, not fixed:** the staff `authInterceptor` has no 401 handling (only the candidate interceptor does), so an expired token mid-session is not cleared centrally; only the start-up refresh clears on 401. `roleGuard` sends a non-admin who types `/admin` to `/board` (unchanged).
- **Generated client:** `CurrentUserRoleModel` and `CurrentUserModel.roles` were hand-added to `swagger.json` and `src/app/api/models` in generated style; running `ApiSpecTest` / `npm run generate` should reproduce them (not run: no .NET in the VM).
- **Verified 2026-09-30 (device VM):** `tsc --noEmit` clean for `tsconfig.app.json` and `tsconfig.spec.json`. NOT verified: `ng test`, `ng lint`, `ng build` (the VM's `node_modules` are Windows-installed and partial: no eslint/ngc/rollup), so the new specs (app-shell, auth.service, role.guard) have not been executed.

## Chunk 52a: generated client for the board signals (2026-09-30)

`swagger.json` gained `GET /api/v1/tickets/board/signals`, and `src/app/api` was regenerated (ng-openapi-gen 0.53, the version in `package.json`, run from a scratch install because this Website's `node_modules` is not in the Linux working copy; the generator reproduced every existing file byte for byte apart from line endings, so only these changed): new `fn/ticket/api-v-1-tickets-board-signals-get.ts`, `models/board-card-signals-model.ts`, `models/board-card-signals-model-list-items-model.ts`, `models/board-stage-time-state-constants.ts` (`NoTarget|Within|AtTarget|Over`), and additions to `models.ts` and `services/ticket.service.ts`. The board's handwritten `features/board/ticket.service.ts` (the convention for board calls) has `getBoardSignals()` since Chunk 52b (below). Note the nullable fields (`nextInterviewStart`, `scorecardYesCount`, ...) and that a `null` tally means "not allowed or nothing submitted".

## Chunk 52b -- board card UI: stage-time bar, pills, footer icons, density (2026-09-30)

The kanban card now shows the 52a signals. Everything is opt-in on data: a card with no `signals` renders exactly as before (the signals call is allowed to fail).

- **Data.** `TicketService.getBoardSignals()` (handwritten, unwraps `{ items }`) -> `BoardCardSignals` (`shared/models/board-signals.ts`, hand mirror of the generated `BoardCardSignalsModel` plus `isBlocked` and `blockedReason` (52c)). `BoardComponent.load()` adds it to the same `forkJoin` with its own `catchError` (logs with `console.error`, yields `[]`), so a signals failure never sets `loadFailed`. `boardTickets` joins it by `ticket.id` into `KanbanCardTicket.signals`. `refreshSignals()` re-fetches (never patches) after a successful drag-drop move and keeps the old signals if that refresh fails; a bulk move already calls `load()`, which re-fetches everything, signals included.
- **Stage-time bar.** `.kanban-card::before`, 4px, colour from `--card-bar`, set by `kanban-card--stage-within|at-target|over|none` (success / warning / danger / `--color-border-strong`). 52b hard-coded this to stage time; 52d made it configurable (see "Chunk 52d" below). The legend (`app-stage-time-legend` in 52b, now `app-card-colour-legend`; its own component, because `board.scss` is near the 4 kB style budget) sits above the columns and spells each colour out in words.
- **Dots.** `shared/components/kanban-card/stage-time.ts`: five dots, filled = `min(5, ceil(5 * days / targetDays))`, tinted by the bar colour; no target = no dots, only the text ("3d"). The days text and a `title` ("6 days in Phone screen (target 3)") are always there, and the `aria-label` adds the state in words ("Over target."). Colour is never the only signal. The stage name comes from the column title (`kanban-column` passes `[stageName]="title"`), so a card in Unmapped says "in Unmapped".
- **Pills.** `card-pills.ts`: `pickCardPills(signals, layout, now = new Date())` (pure; `compact` returns none) returns every applicable pill in the plan's 14-item priority order; `splitCardPills` takes the first 3 and describes the `+n` chip (its tooltip lists the rest, one per line). Blocked is slot 1 and reads `signals.blockedReason` (the server sends it from 52c on; see "Chunk 52c" below). Wording decisions: interview = "Today 2:30 PM" / "Tomorrow 9:00 AM" / weekday + time within 6 days / "Oct 20"; slot pick = "Slot pick expires in 5h"; candidate's move = "Candidate to pick a time" / "Candidate to answer offer"; feedback = "Feedback 2/3"; tally = "2 yes / 1 no"; other jobs = "In 3 jobs" (this card plus the others); start date = "Starts Oct 12" (offer date wins over job date, within 30 days); shift shows the job's shift text (moon icon if it looks like nights, else sun); missing fields = "2 fields missing"; tags = one pill, first tag plus `+k`. Timestamps without a zone are read as UTC. Tones use the `-soft` tokens only.
- **Footer.** Resume (paperclip), notes (`message-square` + count), unread (an accent dot plus the count, no glyph), confidential job (lock), legal hold (shield); referral is a star next to the name. Each is a `role="img"` span with matching `title` and `aria-label`; the SVGs stay `aria-hidden`.
- **Icons.** Added to `ICON_MARKUP`: calendar, hourglass, clipboard, thumbs-up, paperclip, lock, layers, star, shield, user-arrow, moon, sun, rocket, alert-triangle. Not added because they already existed: flag, file-text, zap; the plan's `message` is served by the existing `message-square`.
- **Density.** "Compact" / "Detailed" chips in the board toolbar (`aria-pressed`), stored in `localStorage` key `hirehub.board.density` inside try/catch (blocked storage falls back to Detailed and the choice still applies for the page view). Compact keeps name (role and name in its tooltip), bar, dots + days text and avatar; it drops the role line, key, pills and footer icons. The integrity badge (unchanged) and confidential-name masking (unchanged, still whatever `TicketLookupService` returns) show in both.
- **No demographic data** reaches a card: 52a's service has no dependency on the demographic context, and no pill or icon reads anything of the kind.
- **Stale note corrected.** `BoardComponent.daysInStage()` (client-side days from `currentStageEnteredAt`) is still unused by any template, and is now superseded by `signals.daysInStage`, which is server-computed and the value the card shows. It is kept (tested) rather than removed.
- **Tests.** New `kanban-card.spec.ts`, `card-pills.spec.ts`, `stage-time.spec.ts`; `board.spec.ts` and `ticket.service.spec.ts` extended (signals join, failure tolerated, refetch after move and bulk move, density). While there, the stale `explain workflow` button-list assertion in `board.spec.ts` was fixed to ignore the pipeline hint's `?` button.
- **Local build environment.** The device VM's `node_modules` were Windows-installed; `ng test` / `ng build` on Linux needed the Linux native packages copied in (`@esbuild/linux-x64`, `@rolldown/binding-linux-x64-gnu` at the top level and under `vite/node_modules`, `lightningcss-linux-x64-gnu`, `@parcel/watcher-linux-x64-glibc`, `@oxc-parser/binding-linux-x64-gnu`, `@napi-rs/nice-linux-x64-gnu`, `@lmdb/lmdb-linux-x64`, `@msgpackr-extract/msgpackr-extract-linux-x64`, each fetched with `npm pack` at the version of its win32 sibling). `npm install --no-save` fails on that tree (arborist error). `node_modules` is git-ignored, so nothing here is committed.
- **Known, not from this chunk.** `ng lint` reports one error at the base commit: `shared/demo-picker/demo-picker.html:2` (`interactive-supports-focus` on the tablist `div`). `ng build` warns on several `*.scss` style budgets (`ticket-detail.scss` and others).

## Chunk 52c -- blocked cards, column limits, auto-hide setting (2026-09-30)

- **Generated client.** `swagger.json` regenerated by the RestApi's `ApiSpecTest`; `src/app/api` regenerated with ng-openapi-gen 0.53 (new `fn/ticket/api-v-1-tickets-id-block-{post,delete}.ts` and `models/block-ticket-model.ts`; changed: board-card-signals-model, candidate-timeline-event-type-constants, company-model, create/update/pipeline-stage-model, ticket-model, update-company-model, `models.ts`, `services/ticket.service.ts`). The handwritten mirrors gained the same fields: `Ticket.blockedReason|blockedAt|blockedByUserId`, `PipelineStage.minTickets|maxTickets`, `Company.boardHideClosedAfterDays`, `BoardCardSignals.isBlocked` (required) and `blockedReason`. `features/board/ticket.service.ts` has `block(id, reason)` (POST) and `unblock(id)` (DELETE); `shared/services/pipeline.service.ts` has `updateStage(stage, {minTickets, maxTickets})` (PUT `pipelines/stages/{id}`, echoes the rest of the stage because the endpoint replaces every field, drops the cached pipeline list).
- **Blocked look.** New `--color-flag` / `--color-flag-soft` tokens in `styles.scss` (light `#854d0e` on `#fff7c2`, dark `#fde047` on a 13% yellow), separate from danger and warning. A blocked card gets `kanban-card--blocked` (a soft yellow wash) and, in the pill row, a `flag`-tone pill `Blocked: {reason}` with a flag icon and the reason as its tooltip. It is a pill, not the neutral grey integrity badge, and the two can show together. A compact card, or a card whose signals have not loaded, shows a labelled flag icon (`aria-label` "Blocked: {reason}") instead, so blocked is never colour alone. The 52b pill's tone changed from danger to `flag`.
- **Card menu.** `kanban-card/card-menu.ts` (`app-card-menu`) is rendered once by the board at viewport coordinates (a card and a column both clip overflow, so a menu inside either would be cut off). Opened by the card's `...` button (`aria-haspopup=menu`, label "Actions for {name}"; its click/Enter/Space do not open the ticket) or by right-click (browser menu suppressed). Items: "Mark as blocked..." or, on a blocked card, "Clear blocked" and "Change blocked reason...". Closes on Escape, an outside press, scroll and resize; focuses its first item. Only with `EditCandidates` (`BoardComponent.canBlock()`); not in bulk-select mode. The server checks the permission again.
- **Block dialog.** `features/board/block-dialog` (`app-block-dialog`, on `app-modal` and `app-form-field`): textarea with counter, "Enter a reason of 3 to 280 characters." after the first touch, trimmed reason emitted, double submit blocked while saving. `BoardComponent.confirmBlock` saves, merges the returned ticket (`onTicketSaved`), re-fetches the signals and toasts; on failure the dialog stays open with the server message. `clearBlocked` is one call, no dialog.
- **Ticket is the source of truth.** `boardTickets` runs every card's signals through `withBlocked`, so `isBlocked`/`blockedReason` always agree with the ticket's own `blockedReason` (which a block or clear updates the moment the request returns); the signals catch up on their next refresh. A stage move leaves the reason alone.
- **"Blocked only".** A toolbar checkbox beside "Flagged only", folded into `filteredTickets` (intersection with the other filters).
- **Column limits.** `kanban-column/stage-limit.ts` (`stageLimitView`, pure): no limit = the shown count as before; with a max the header reads `count / max`; over the max the header gets an amber inset underline (`is-over`), the count chip gets an alert-triangle icon and the words "Over limit"; under the min a quiet "Below minimum". Tooltip and `aria-label`: "4 in Interview, limit 3" (plus " (over the limit)" / " (below the minimum)", and ", minimum N" when set). Counts come from `BoardComponent.stageTotal(stageId)`, taken from ALL the board's own tickets BEFORE search, assignee, flagged and blocked-only filters, so a filter cannot make a full column look fine; a column with no limit still shows the filtered count. A stage limit of 0 is real. Limits are soft: dragging into a full column still works.
- **Limits editor.** Admin > Pipeline Workflow gets a "Stage limits" card above Transitions (one row per stage of the selected pipeline: Min and Max text boxes, a Save button). Whole numbers of 0 or more, empty = no limit, `Min <= Max` (same rule as the server, which stays the authority); Save is disabled while unchanged or invalid; success merges the limits locally and toasts, failure toasts the server message and keeps the draft. It is the only stage editing in the app, so the pipeline hint now says other stage edits are still by support.
- **Company page.** Admin > Company has "Hide finished cards after (days)" (1 to 365) and a "Never hide finished cards" checkbox (sends `null`; ticking it disables the number so it stays out of validation); the summary table shows "After 14 days" / "Never hidden". A company loaded without the field is shown as 14, matching the server's default. The page's PUT payload already round-trips every field, and `setup.ts` `saveCompany` spreads the loaded company, so the field survives the setup wizard.
- **Icons.** `more-horizontal` added to `ICON_MARKUP`; `flag` and `alert-triangle` already existed.
- **Tests.** New `stage-limit.spec.ts`, `kanban-column.spec.ts`, `card-menu.spec.ts`, `block-dialog.spec.ts`; extended `kanban-card.spec.ts`, `card-pills.spec.ts`, `board.spec.ts` (permissions, Blocked only, counts before filters, block and clear flows, source of truth), `ticket.service.spec.ts`, `pipeline.service.spec.ts`, `pipelines.spec.ts` (limits editor), `company.spec.ts`. `ng test` 1683 (was 1598, +85).
- **Style budget.** `kanban-card.scss` is now about 4.66 kB against the 4 kB component-style budget (a warning, not an error; 52b had kept it under). The card menu already has its own file; splitting the blocked and menu-button rules out is the way to clear it.
- **Not checked in a browser:** light and dark theme contrast of the flag tokens, the menu position near screen edges, the amber underline against the column header, phone width.

## Chunk 52d -- colour by, card layout, palette (2026-09-30)

- **Palette.** `shared/utils/board-palette.ts` is the one place: `BOARD_PALETTE` (eight keys, the same as `BoardColorPalette` on the server; a spec pins them), `paletteVar(key)` = `var(--board-color-<key>)`, `NEUTRAL_COLOUR`, `specialtyPaletteKey` (FNV-1a of the trimmed, lower-cased specialty, so the same text gets the same colour everywhere). The light and dark values are `--board-color-*` tokens in `styles.scss`, in both theme blocks; no component holds a hex. `shared/components/palette-picker` is the swatch picker (buttons with `aria-pressed`, a tick on the chosen one, `aria-label` "<group>: <colour>", optional None), used by the job form and the rules list.
- **Colour logic** is pure, in `shared/components/kanban-card/card-colour.ts`: `cardColour(subject, ctx)` returns `{ key, css, label }` or null (StageTime keeps the 52b bar) and `legendItems(ctx, colours)`; the board resolves one colour per card and the legend is built from the same values. Source: an integration client wins over a referral; Referral is amber, Direct is slate; clients are dealt from the palette without amber and slate, in the order of the SORTED client ids (so a client keeps its colour whatever order the cards arrive in), wrapping if there are more clients than colours. Specialty: the job's own colour (`signals.jobColor`) first, else derived from `jobSpecialty`, else neutral "No specialty". Recruiter: the ticket's `assigneeColor` (the avatar colour), else neutral "Unassigned". Rules: the rule matching `signals.colorRuleId`, else neutral "No rule matches". None: no bar.
- **Card.** `KanbanCardTicket` gets `colour` and `pillLayout` (set by the board, so `kanban-column` needed no change). `.kanban-card` now has `--card-stage` (the stage-time state colour, used by the dots always) and `--card-bar` (the bar; an inline style in a colour mode). In any mode but StageTime the `::before` is hidden and a real `.kanban-card__bar` (`role="img"`, `title` and `aria-label` "Colour: <meaning>") is drawn; None hides the bar. So the bar is never colour alone.
- **Pills.** `pickCardPills(signals, layout, now, companyPills?)`: with a company layout only those pills show, in that order, and Blocked is ALWAYS shown first (a blocked card must never hide it) and counts towards the visible 3. `PILL_ID_BY_CONSTANT` maps the API's `BoardCardPillConstants` to the card's ids.
- **Board.** `TicketService.getBoardColourSettings()` (`GET board/color-settings`, own `catchError`: logged, defaults to StageTime, no pills, no rules) loads in the same `forkJoin` as the signals; `getBoardSignals(colorMode?)` sends `?colorMode=` when the viewer has an override. The per-viewer override is `localStorage` key `hirehub.board.colour-mode` (try/catch on every access; an unknown stored value is ignored); choosing the company's own mode clears it. "Colour by" chips (`aria-pressed`) sit next to the density toggle; the Rules chip shows only when the company has rules (or Rules is the mode in effect); "Use company default" clears the override. Switching to Rules re-reads the signals with the mode. The legend is `app-card-colour-legend` (`git mv` of `stage-time-legend`, inputs `title` and `items`): StageTime = the four stage colours, Source / Specialty / Recruiter = what is on the board (max 10, neutral last), Rules = every rule in priority order plus "No rule matches", None = hidden.
- **Admin > Company > "Board cards"** (`features/admin/company/board-settings`, `app-board-settings`, inputs `[company]`, output `(saved)`): colour-mode select; pill picker (add up to 3 from a select, never Blocked, up/down/remove buttons, "Use the standard priority"); Save sends the WHOLE company back through `CompanyService.update` with only the two fields changed. Rules apply as soon as they change, through `BoardColourService` (list, create, update colour, delete after `confirmDelete`, reorder): each row has a drag handle (cdk) AND up/down buttons, the saved-view select lists only company-shared views that have no rule yet, the add row disappears at 10 rules, and a failed call toasts the server's message (a failed reorder puts the old order back). `company.ts` gained `boardCardColorMode` and `boardCardPills` in its form so the profile PUT round-trips them (otherwise saving the profile would reset the mode and pills), and `onBoardSettingsSaved` adopts what the board settings saved.
- **Job form** has a "Card colour" picker (`color` control, '' = none; sent as null when empty on create and update; a stored value that is not a palette key loads as none). Managed jobs disable it with the rest of the form.
- **Tests.** New `board-palette.spec`, `card-colour.spec`, `palette-picker.spec`, `card-colour-legend.spec`, `board-colour.service.spec` (with `SavedViewService`), `board-settings.spec`; extended `board.spec` (modes, override, storage failure, Rules re-read, legend, settings failure), `kanban-card.spec`, `card-pills.spec`, `company.spec`, `job-form.spec`, `ticket.service.spec`. `ng test` 1787 (was 1683, +104).
- **Style budget.** `kanban-card.scss` is now 4.87 kB (52c: 4.66); the bar and the stage/bar variables added the rest. Splitting the blocked and menu-button rules into their own file is still the way to clear the warning.
- **Not checked in a browser:** the bar in light and dark theme (contrast of each palette colour on the card surface), phone width of the "Colour by" row and of the rules list, the feel of drag reordering, and how the source colours look with many clients.

## Chunk 52e -- quick-filter chips, swimlanes, keyboard triage (2026-09-30)

All in `features/board`. New pure modules with specs: `board-quick-filters.ts`, `board-lanes.ts`, `board-shortcuts.ts`; new dialogs `assign-dialog`, `note-dialog`, `shortcuts-dialog` (each on `app-modal`, like `block-dialog`). `TicketService.getBoard(savedViewId?)` and `getBoardSignals(colorMode?, savedViewId?)` (handwritten) send `savedViewId` only when set; the generated `api/fn` files carry the param too.

- **Chips** (above the filter row, `role="group"`). "All", then four built-in chips, then the viewer's saved views (`SavedViewService.listBoardViews()`, own first then company-shared, each by name; a failing call just means no view chips). The plan's "up to 6" applies to the saved-view chips (`MAX_VIEW_CHIPS`); the rest sit under "More". The built-in chips are worked out in the browser over the loaded tickets and signals, not saved views (the filter AST cannot say "me" or a per-stage target, see `Services.Core/AGENTS.md`): **My tickets** (assigned to the signed-in user), **Past target** (stage-time state AtTarget or Over, i.e. reached or passed the target), **Waiting on me** (unread candidate messages, which the server computes for the current user only), **Feedback due** (feedback overdue, or fewer scorecards submitted than expected). One quick filter is on at a time; clicking the active chip goes back to All. Choosing a saved view reloads board AND signals with `savedViewId` (latest request wins; a view that 404s falls back to All, drops the chip and toasts); the signals refresh after a move, block or note keeps the view. Active chips show a tick as well as the fill and `aria-pressed`. The selection is not remembered across visits (the group-by and lane state are).
- **Swimlanes.** "Group by" select (None, Job, Recruiter / assignee, Source, Needs attention), remembered in `localStorage` (`hirehub.board.group-by`). `buildLanes()` partitions the filtered tickets: the "Needs attention" lane (Over target, Blocked, Feedback overdue, Automation failed; the header says which and how many in words) is ALWAYS first when it has cards, in every grouping, and takes every ticket with a reason, so a ticket is in exactly one lane; the rest are grouped by the choice (for "Needs attention" they are one "Everything else" lane). Blocked is read off the ticket, as elsewhere. Lanes only exist when they have cards; the "no value" lane (Unassigned / No source) is last. Each lane header is an `h3` button with name, count, summary, `aria-expanded` and `aria-controls`; collapsed keys go to `hirehub.board.collapsed-lanes` (all `localStorage` access in try/catch). Each lane is its own row of every stage column (so cards line up) with its own `cdkDropListGroup` and `[connectedTo]="[]"`: a card can move between columns inside a lane and cannot be dragged between lanes. Drop-list ids inside a lane are `board-lane-N--<stageId>` (`KanbanColumnComponent.listId`; ids must be unique), and `stageIdFromListId()` recovers the stage in `onTicketDropped`. Every lane repeats the stage-wide count/limit chip on its column header (the counts are board-wide, not per lane). Not grouping renders the old markup untouched.
- **Keyboard triage.** One `@HostListener('document:keydown')` in `BoardComponent`. J/K next/previous card in the column (stop at the ends), N/P next/previous column with cards (carries into the next lane, keeps the row where it can), Enter opens the card, A assign, I assign to me, M note, B block or clear, `?` the shortcuts dialog (also a "Keyboard shortcuts" button). A/I/M/B need `EditCandidates` (same gate as the card menu) and otherwise say so. Ignored while an input, textarea, select, contenteditable or `role=textbox/combobox` has focus, with Ctrl/Cmd/Alt held, while any dialog is open (`isDialogOpen` reuses the tour's `OPEN_DIALOG_SELECTOR`; the help hints keep a HIDDEN `role="dialog"` in the DOM, so a bare role test is always true), while loading, and Enter is left to a focused button, link or card (the card already opens itself on Enter, so no double open). Navigation puts real DOM focus on the card (cards already had `role=button tabindex=0`; they now carry `data-ticket-id`), which draws the new `:focus-visible` ring (2px accent outline); `focusin` on the board keeps the position in step with clicks and Tab. A polite `role="status"` region announces where focus went and what an action did (column, lane, "card 2 of 5"). Roving tabindex was not needed.
- **Reused mechanisms.** There was no assign popover and no note box on the board. Assign is the ticket panel's own `PUT /tickets/{id}` (title + `assignedToUserId`, custom fields omitted so the server leaves them; `TicketLookupService.userOptions()` fills the select, empty without permission to list users); "I" does the same with the signed-in user's id and no dialog. The note dialog posts `CandidateService.addNote` (the candidate profile's Notes tab endpoint; a note belongs to the candidate) and re-reads the signals for the note count. B reuses 52c's block dialog and `clearBlockedFor()` (the card menu's "Clear blocked" now delegates to it).
- **Style budget.** `board.scss` is 6.17 kB against the 4 kB component-style warning (9 kB is the error); it was already near 4 kB. Moving the lane and chip rules into their own component would bring it back.
- **Tests.** `board.spec` (new "quick filters, swimlanes and keyboard triage" block: chips All/limit 6/More/own-first/failure, reload with `savedViewId`, 404 fallback, built-in chips, grouping, one lane per ticket, attention first, collapse persistence incl. blocked storage, drop id inside a lane, each shortcut, permission, typing/dialog/modifier ignore), `board-lanes.spec`, `board-quick-filters.spec`, `board-shortcuts.spec`, the three dialog specs, `ticket.service.spec` (+2). `ng test` 1852 (was 1787, +65). The existing `board.spec` harness now also provides `SavedViewService`, `CandidateService`, `TicketService.update` and a user id.
- **Not checked in a browser:** the chips row and More popover at phone width, the lane layout and header look in light and dark, a real drag between columns inside a lane and the refusal between lanes (CDK group behaviour is by construction, not exercised), real focus and scroll-into-view behaviour and screen-reader output of the live region, and the shortcuts with a real keyboard layout (`?` needs Shift on most).


## Chunk 52f -- Flow and Stage time tabs on the analytics page (2026-09-30)

`features/analytics` gained a tab bar (Reports / Flow / Stage time, plus Source yield from Chunk 55c, Team from Chunk 55b and Demand from Chunk 55d, six tabs in all; `role=tablist`, arrow keys, only the selected tab in the tab order). **Reports** is the unchanged dashboard (its filter bar shows only there); the two new tabs are components under `features/analytics/flow/` that load their own data: `FlowReportComponent` (`GET analytics/stage-flow`) and `StageTimeReportComponent` (`GET analytics/stage-durations`). Both take the page's job list as an input, default to the first job and the trailing 90 days, and re-request on any change; a range over 180 days is refused in the UI with a sentence (`date-range.ts`, the API says 422). Stage time takes its stage list from `PipelineService.list()` (the job's pipeline, by ordinal).

- **No chart library on the page, so none was added:** the charts are inline SVG. All the data mapping is pure and tested in `flow/flow-chart.ts` (`buildFlowChart`, `buildDurationChart`, `niceScale`, paths, ticks, nearest day / nearest point); the components only lay it out.
- **Flow:** a stacked area chart, one band per stage in pipeline order (first stage at the bottom), a 2px surface-coloured edge between bands, a crosshair with a tooltip (pointer, or the arrow keys / Home / End on the focused chart, Escape clears), a legend that names every band with its position number and its latest count, and a "Show data table" toggle (day by stage). More than 8 stages: the 8th band folds the rest into "Other stages (n)" (never a ninth colour).
- **Stage time:** a scatter of stays (x = day the ticket left the stage, y = days in stage) with a solid average line, a heavier rolling-average line (only drawn once a 10-stay value exists, otherwise a note says so) and the stage's `targetDays` as a dashed line, each labelled or keyed in text. A stay over the target is a diamond, not only another colour. Nearest-dot selection (the pointer only has to be close), arrow keys step through the stays, the selected stay shows its date and days and a link `/tickets/:id`. A data table lists every stay with "Over target / Within target" in words and an "Open ticket" link. The payload has no candidate names and none is rendered (specs assert no "candidate" text).
- **Colour never alone:** legend text and position numbers, direct line labels, marker shape, a table view and an `aria` `<title>` + `<desc>` sentence on every chart. Empty and small-N states explain themselves in text ("Too few tickets to chart: 3 tickets were in this job ... needs at least 5", "No ticket left this stage between these dates"). While a refetch runs the previous chart stays at reduced opacity.
- **Tokens:** `--chart-series-1..8` were added to `styles.scss` (light and dark). The palette is the dataviz reference set; run through the validator: adjacent-pair colour-vision separation and normal-vision floors pass in both modes, and the light-mode contrast warning for three slots (aqua, yellow, magenta) is why every chart also has direct labels, a legend and a table. Texture fills (the opt-in print / forced-colors backup) were not built.
- **Tour and style budget:** the analytics page tour gained a step for the tabs. `analytics.scss` and `flow/flow-shared.scss` are over the 4 kB component-style warning (4.85 kB, 4.37 kB); no error.
- **Tests:** `flow-chart.spec` (mapping: stacking, order, slots, folding, suppressed, paths, ticks, nearest day and point, durations, date helpers), `flow-report.spec`, `stage-time-report.spec` (defaults, requests, 180-day refusal, bands, legend, over-target diamonds, target line only with a target, keyboard, tables, suppressed and empty states, errors, no names), `analytics.spec` (+4 tab tests; its harness now provides a router, `PipelineService` and the two new API methods). `ng test` 1902 (was 1852, +50).
- **Not checked in a browser:** how the two charts look (band and dot rendering, label collisions between the average and target labels when the two values are close, the tooltip position at the right edge), phone width, dark theme, pointer versus touch selection, screen-reader output of the SVG description and the tab pattern, and printing.

## Ticket slide-out: tabs replaced by a collapsible section stack (2026-09-30)

`features/board/ticket-detail` no longer has a horizontal tab strip (it scrolled sideways). Each section (Details, Stage, Emails, Messages, Interviews, Offer) is now a full-width header button with an icon, label, optional count badge and chevron, stacked vertically; one section is open at a time and clicking the open header collapses it (`activeTab` is now `TicketDetailTab | null`; `toggleTab()` added, `selectTab()` still opens one). Headers are `<button aria-expanded aria-controls>` inside an `<h3>`; panels are `role="region"` and, as before, stay in the DOM with `[hidden]` so unsaved edits survive collapsing. Keyboard: Enter/Space toggle (native button), Up/Down/Home/End move focus between headers. Header markup is one `#sectionHeader` template rendered through `NgTemplateOutlet`. Icons come from `shared/components/icon` (added `chevron-down`, `id-card`, `stages`, `briefcase`). Styles are `.accordion__*` in `ticket-detail.scss`; the global `.tabs*` rules in `styles.scss` are left alone because `marketing/who/who-segments` still uses `.tabs`.

- **Not built:** the mock-up screenshot also showed Notes and Activity sections; those do not exist on the ticket (notes live on the candidate profile) so they were not added.
- **Verified:** `tsc`, `ng lint` on the touched files, and `ticket-detail.spec.ts` (100 tests, the old tab tests rewritten for the accordion). **Not checked in a browser:** look in dark/light theme, phone width, long Interviews/Offer panels inside the indent.
- **Environment gotcha:** `node_modules` in the repo is the Windows install, so `ng test`/`tsc` cannot run from the Linux shell (esbuild binary mismatch). Copy the site (without `node_modules`) to a scratch folder, `npm ci`, and run there.

## Setup wizard is full-window, with its own step menu (2026-09-30)

- The `setup` route is **top-level, outside `AppShellComponent`**, so the main left menu is hidden while a workspace is being set up. `SetupComponent` draws its own rail (brand, "n of 9 done / About N min left" progress bar, steps grouped **Workspace** / **Go live**, Dark/Light mode button, "Skip setup, I'll finish later"), the step in the middle, and a fixed footer (Back / Skip this step / one main button). Finishing or skipping navigates to `/board`, inside the shell, so the normal menu returns. `app.routes.spec.ts` asserts the route stays outside the shell.
- Nine steps now: Your company, **Company policies** (split out of the company step), Roles, Hiring pipelines, Included defaults, Review and apply | Your first job, Post it, Bring your team. Each step has a `group` in `setup-steps.ts`; `stepGroups()` and `timeLeftLabel()` feed the rail.
- The footer's main button is `SetupComponent.primary` / `continueStep()`: Continue (saves the company on step 1), "Set up my workspace" / "Try again" on review, Continue after apply, "Post to career site" on Post it, "Finish" on the last step. It is hidden on the first-job step until a job exists. `busy()` (saving/applying/posting) disables Back, Skip and the rail.
- The job form (`/jobs/new?from=setup`) is still inside the shell, so the normal menu shows there until the person returns to `/setup`.
- Pre-existing: `ng build` (production) fails the `ticket-detail.scss` budget (9.18 kB vs 9 kB); unrelated to setup.
- The repo's `node_modules` is Windows-installed and will not run in a Linux shell; to verify there, copy the Website project to a scratch folder and `npm ci`.

## Sidebar "Edit profile" (2026-09-30)

The ellipsis beside the user label in the app shell footer opens an "Edit profile" modal (first/last name). Save calls `AuthService.updateProfile` -> `PUT /users/me` (new `UserAccountController.UpdateMe`, `IUserAccountService.UpdateCurrent`, `UpdateCurrentUserModel`; `[HasPermissionSkipValidate]` like `GET /users/me`, name and, since Chunk 55a, the start page only, so it cannot escalate roles) and replaces the cached user with the response. Not yet verified: the .NET side was not built/run (no dotnet in the device shell), and `api/` has no generated client for the new route (hand-rolled like the rest of the app). `users.spec.ts` already fails `tsc -p tsconfig.spec.json` (invite `role` / `toggleInviteRole`), unrelated to this change.


## Page help popups (2026-10-01)

- `<app-page-help key="..." />` (`shared/components/page-help`) is a "Help" button that opens a popup: what the screen is, what you can do, how to, good to know, and a guide link. Text lives in `shared/help/content/{admin,work,setup}-help.ts`, merged by `shared/help/page-help-registry.ts` (`PAGE_HELP`, keyed by the `key` attribute). Plain text only (no HTML, no em dashes); `page-help-registry.spec.ts` fails if a template uses a key with no entry.
- Put it first in the page header's `.page-header__actions` (always visible, not hidden by "Show hints"). Inside dialogs, drawers and the setup wizard use `[page]="false"` so it does not register as the current page. Pages that register feed the sidebar Help menu's "About this page" (`PageHelpService`).
- Covered: all Admin screens (+ their create/edit dialogs), board, ticket detail (+ interviews, offer), candidates (+ import), jobs, job form, flyer, scorecard, interview kits, approvals, ghosted, messages, refer, analytics, every setup step and the Getting-started card. Not covered on purpose: public candidate pages (tenant-branded) and the marketing site. Admin home has no header of its own (redirects to Custom fields).
- When a new screen or dialog is added, add its entry and button, and keep the text accurate when behaviour changes.
- Inside an `<app-modal>`, `<app-page-help>` moves itself into the dialog header, left of the close x (`ModalComponent.headerActions`); write it anywhere in the dialog body and any wrapper that only held it is hidden. The drawer (ticket detail) and the CSV import panel are not `app-modal`, so their buttons stay where they are written.

## M12: mobile app privacy page (2026-10-01)

`/privacy-app` is a sixth DRAFT legal page ("Privacy policy: HireHub mobile app", slug `privacy-app` in `features/marketing/legal/legal.config.ts`, route in `app.routes.ts`, entry in `sitemap.config.ts`, `public/sitemap.xml` regenerated with `SITE_BASE_URL=https://hirehub.cc`). It is the privacy-policy URL for the Play and App Store listings; it is linked from the other legal pages' "Related" row but not from the footer legal row (that row stays the five original links). Keep its text in step with what the Flutter app actually stores and sends (`src/Nullref.HireHub.Mobile/store/play/data-safety.md`). On the Linux VM `ng test` / `ng build` cannot run (Windows esbuild in node_modules); `ng lint` (via `node node_modules/@angular/cli/bin/ng.js lint`) and `tsc -p tsconfig.spec.json --noEmit` do.

## M13b: candidate documents (credential wallet), staff side

The candidate profile popup has a fifth tab, **Documents** (`features/candidates/candidate-credentials`, `CandidateCredentialService` hand-written over `candidates/{id}/credentials`, models are the generated `api/models/candidate-credential-model.ts`): the wallet with a status chip (Verified, Submitted, Rejected, Expiring, Expired; an expiry problem outranks the review status, see `credentialChip`), View file (blob fetch, opened from an object URL, never a link; the server audits it), Verify and Reject with a required reason (both need `Permission.EditCandidates`; the reason is shown to the candidate). The starter wizard's apply steps are now ten (`credentials` after `fields`, `shared/models/starter.ts`, specs updated); the setup status/menu steps are unchanged. `src/app/api` and `swagger.json` were regenerated (swagger by `ApiSpecTest`; the client by the repo's own `node_modules/ng-openapi-gen` 0.53 run to a scratch folder and copied over with CRLF, only differing files; it also picked up the M10 data-deletion-requests endpoint that was missing). Verified here: `tsc -p tsconfig.spec.json` and eslint clean. NOT run: `ng build`, `ng test` (Windows node_modules), so the new specs (`candidate-credentials.spec.ts`, `candidate-credential.service.spec.ts`, profile and setup spec changes) are unrun.

## M14 (availability panel, job credential requirements)

The candidate profile popup has a sixth tab, **Availability** (`features/candidates/candidate-availability`, `CandidateAvailabilityService` hand-written over `candidates/{id}/availability`): read-only dates, preferred states, shift, assignment length, minimum pay, specialties, travel and notes, with "Last confirmed <date> (N days ago)" and a "Needs a refresh" tag when stale; an empty state when the candidate never filled it in (only the candidate edits it, in the app). The job form (`jobs/job-form`) has a **Credentials** section: every active credential type (`JobCredentialRequirementService.types()` over `GET credential-types`) with a Not needed / Required / Nice to have select; the picks are saved with `PUT jobs/{id}/credential-requirements` right after the job saves (create and edit; a new job with nothing picked makes no call; if only that call fails the job is kept and a toast says so). Required ones count towards the candidate's "N of M done", nice-to-have ones are listed only. `src/app/api` and `swagger.json` regenerated the M13 way (repo `node_modules/ng-openapi-gen` 0.53 via `lib/index.js`, scratch folder, only differing files copied with CRLF; no orphans). Verified: `tsc -p tsconfig.spec.json` and eslint clean. NOT run: `ng build`, `ng test` (Windows node_modules), so `candidate-availability.spec.ts`, the credential-requirements specs in `job-form.spec.ts` and the tab list in `candidate-profile.spec.ts` are unrun.

## Chunk 53a: credential readiness on the board (2026-10-03)

- **Pill.** `BoardCardSignals.readiness` (hand mirror of the generated `BoardCardSignalsModel.readiness`); `pickCardPills` adds `readiness` right after `offer` ("4/6 ready", `shield-check`/`success` when all are ready, `alert-triangle`/`warning` otherwise; no pill when `readiness` is null or `required` is 0). `CardPill.ariaLabel` is new: when set, `kanban-card.html` renders it with `role="img"`. `describeMissingCredentials(readiness)` ("BLS (missing), TB test (expired)") is exported from `card-pills.ts` and reused by the board. `PILL_ID_BY_CONSTANT`/`PILL_LABELS` have `Readiness`, so Admin > Company > Board settings can pick it.
- **Move warning.** `board.ts` `credentialWarning(targetStageId, tickets)`: when the target stage's `milestone` is `StageMilestone.Offer` and any ticket's readiness is incomplete, `onTicketDropped` and `onBulkMoveClick` ask through `ConfirmService` ("Move anyway") before moving; the card stays put until the answer. If the company blocks such moves the server answers 422 and the move reverts with its message. `confirm-dialog.scss` now has `white-space: pre-line` so the message can list lines.
- **Drawer.** `TicketService.getCredentialReadiness(id)` (handwritten); `ticket-detail` Stage tab shows "Credentials for this job" (`data-testid="credential-checklist"`), hidden when the job has no requirements or the call fails. The `ticket-detail.spec` mock must provide `getCredentialReadiness`.
- **Setting.** Admin > Company has the toggle "Block moving a candidate to the offer stage while required credentials are missing" (`blockSubmitWhenCredentialsMissing`, in the `toggles` list, so 11 switches, 13 summary rows, 12 checkboxes in the editor). `Company` and the generated `CompanyModel`/`UpdateCompanyModel` carry it; any spec building a `Company` needs the field.
- **Generated files** (hand-edited, CRLF): `credential-readiness-{reason-constants,missing-model,model,item-model}.ts`, `ticket-credential-checklist-model.ts`, `BoardCardPillConstants.Readiness`; `swagger.json` updated (new schemas, the path, `readiness`, the company field).
- **Verified:** `tsc -p tsconfig.spec.json --noEmit`, `ngc -p tsconfig.app.json --noEmit` (templates) and eslint on the touched folders are clean. `ng test`/`ng build` could NOT run: the repo's `node_modules` has the Windows esbuild binary and the device shell is Linux, so run them on Windows.

## Chunk 53b: credential expiry radar (2026-10-03)

- **Page.** `features/credentials/expiry-radar/` (`ExpiryRadarComponent`, route `/credential-expiries`, `ViewCandidates`; sidebar link "Credential expiries" right under Candidates in the Recruiting group; the sidebar has no sub-menus, so "Candidates > Credential expiries" is a sibling link). Look-ahead select (30/60/90/180 days) and "only candidates I am assigned to or recruit for" (sends `recruiterUserId` = the signed-in user). Stacked bar chart over a sortable table; clicking a bar filters the table (chip "Showing Week of 12 Oct to 18 Oct (2)" + "Show all"); "Send renewal reminder" per row only with `EditCandidates`, disabled for 24 hours after any reminder (`cooldownHoursAgo`, mirrors the server) and shows the server's refusal in words. Hint "Why this matters" (`app-hint guide="ins-radar"`, added by Chunk 56). The on-assignment column and the red-diamond marker are hidden while `onAssignmentAvailable` is false (Chunk 54a).
- **Pure model.** `expiry-radar-model.ts`: `buildRadarChart` (an "Expired" bar with a dashed divider, then one bar per week; the current week marked), `rowsForSelection` (week ends inclusive, ISO strings compared), `selectionLabel`, `describeRadar` (the one-sentence summary), `sortRows` (empty last-reminder / no live application always last), `cooldownHoursAgo`, `expiryText`, `reminderErrorMessage` (picks a sentence by the server code found anywhere in the error body). `credential-radar.service.ts` is hand-written (like the board's `TicketService`).
- **Shared chart pieces** (`shared/components/charts/`): `chart-scale.ts` (`niceScale` and `shortDate`, moved from `analytics/flow/flow-chart.ts`, which re-exports them; new `niceCountScale` with whole-number steps), `stacked-bar-model.ts` (pure model, layout, `barAriaLabel`) and `stacked-bar-chart/` (`<app-stacked-bar-chart [model] chartTitle [summary] noun [selectedKey] (barSelect)>`). Rules kept: a series is told apart by colour (`--chart-series-N`), a fill pattern (solid/stripes/dots/cross) and a legend label with its total; every segment prints its count when 14 viewBox units tall and every bar its total; each bar is a `role="button"` with `aria-pressed` and a full `aria-label`; Left/Right/Home/End move between bars, Enter/Space select; a visible one-sentence summary doubles as the SVG `desc`; a toggled data table lists the same numbers; counts only so no small-N rule applies. On a phone the SVG scrolls inside its own box (min-width 34rem) rather than shrinking the text.
- **Generated files** (hand-written, CRLF): `credential-expiry-{counts,week,radar}-model.ts`, `expiring-credential-model.ts`, `renewal-reminder-result-model.ts`, `credential-radar-group-constants.ts`, exported from `api/models.ts`; `swagger.json` has the two paths (tag `CredentialExpiry`) and the schemas.
- **Stale test fixed:** `company-pages.spec.ts` "renders every entry" expected the newest changelog month to be September 2026; Chunk 53a's changelog entry (2026-10-03) already made it October 2026.
- **Verified:** `tsc -p tsconfig.spec.json --noEmit`, `ngc -p tsconfig.app.json --noEmit` and eslint on the touched folders are clean. The three pure-function specs (`chart-scale`, `stacked-bar-model`, `expiry-radar-model`, 40 cases) were run through a throwaway Node shim, not vitest. `ng test`/`ng build` could NOT run (Windows esbuild in `node_modules`, Linux device shell): run them on Windows. Not checked in a browser (chart look, phone width, dark theme, keyboard focus ring, screen reader).

## Chunk 54a: assignments (2026-10-03)

- `features/assignments/`: `AssignmentService` (hand-written over `tickets/{id}/assignment[...]` and `candidates/{id}/assignments`), `assignment-view.ts` (pure helpers: status word + icon + hint, which actions fit which status, date arithmetic in UTC, durations, money), `AssignmentPanelComponent` (`app-assignment-panel`, in the ticket drawer's Stage tab above the credential checklist; reloads when `stageId` changes so a card moved to Hired shows its new assignment), `ExtendAssignmentDialogComponent`, `EndAssignmentDialogComponent` (`mode` end-early or cancel; its output is `finished`, because `ended` is a native media event name and eslint refuses it), `AssignmentFormDialogComponent` (record or edit; rate fields exist only with `Permission.ViewRates` and are not sent otherwise), `CandidateAssignmentsComponent` (the "Assignments" tab on the candidate profile, read-only). Status is always words plus an icon, never colour alone; everything has aria-labels. No new npm dependency.
- Generated models under `api/models` (assignment-*, ticket-assignment-model, create/update/extend/end-early/cancel) and the enum additions (`CreateAssignment`, `ViewRates`, `Assignment` audit subject) were written by hand and `swagger.json` was edited by text insertion. Regenerate with the real generator when possible. The admin pipelines page describes the new effect kind ("records the placement (assignment) from the job dates").
- The credential radar page already handled `onAssignmentAvailable`; it now shows the column because the server sets the flag.
- Verified: `tsc -p tsconfig.spec.json --noEmit`, `ngc -p tsconfig.app.json --noEmit` and eslint on the touched folders were clean (run with `node node_modules/.../bin` because the `.bin` shims are Windows). `ng test` was NOT run: the new specs (`features/assignments/*.spec.ts`, the `ticket-detail` and `pipelines` additions) are unrun.

Follow-up (2026-10-03): `AssignmentModel.plannedEndDate` (hand-added to the model and `swagger.json`) is shown as "Planned end" in the panel and on the candidate's Assignments tab for an assignment ended early, beside the last day worked; the end-early toast mentions it. `tsc`, `ngc` and eslint were clean; specs unrun.

## Chunk 54b: assignment timeline (2026-10-03)

- **Page.** `features/assignments/timeline/` (`AssignmentTimelineComponent`, route `/assignments/timeline`, `ViewCandidates`; sidebar link "Assignment timeline" right under Credential expiries, a sibling like the radar's). Controls: window (6/9/12/18 months from one month before today; the server allows 18), zoom Month / Quarter (8 or 3 px per day, the SVG scrolls inside its own box), group by none / facility / recruiter (client-side swimlanes; a clinician appears in each lane they have a bar in), colour by facility or status, facility and recruiter filters (server-side, the lists come from the answer), Chart / Table view. `AssignmentService.timeline()` is the hand-written client.
- **Pure layout.** `timeline-layout.ts` (`buildTimelineLayout`, `navigateBars`, `draggedEndDate`, `describeTimeline`, `buildTableRows`, wording helpers, day arithmetic on UTC day numbers) has no Angular or DOM; the component only draws it. Geometry: a day starts at `x(date)`, a bar ends at `x(end + 1)`, clipped to the window with `clippedStart/End`; overlapping bars of one clinician get separate tracks. Extension = lighter `tail` after `originalEndDate`; early end = dashed `planned` outline; credential diamond on the bottom edge of the bar, job-start triangle on the top edge. Facility colours use slots 1 to 7 (slot 8, red, belongs to the diamonds); a fill pattern always means the status (Scheduled stripes + dashed outline, Active solid, Completed dots, Ended early cross) and the label, aria-label, tooltip and table say it in words, so colour is never alone.
- **Drag.** The only drag is the right end of a bar (`EditCandidates` + `canExtend`, end not clipped). Pointer down / move / up on the handle; the drop calls `draggedEndDate` (whole days, held to the window; null for a click, a drag back or under half a day) and **opens `ExtendAssignmentDialogComponent` with `proposedEndDate`; it never calls the API**. `ExtendAssignmentDialogComponent.assignment` is now the `ExtendTarget` pick (ticketId, candidateName, jobTitle, endDate) so a bar can open it without the full model. Keyboard equivalent: focus a bar and press E.
- **Keyboard.** One tab stop (roving `tabindex`); Left/Right along the row, Up/Down between rows (nearest in time), Home/End, Enter or click opens `/tickets/:id`. The focused or hovered bar shows a tip (`aria-hidden`; the same words are the bar's `aria-label`).
- **Tests.** `timeline-layout.spec.ts` (44 cases, **run through a throwaway Node shim, all passed**), `assignment-timeline.spec.ts` (component: window request, summary, names, tail / plan / today, diamonds and job-start text, legend words, tooltip, zoom, grouping, filters, table toggle, empty / truncated / error, keyboard, Enter, E, no handle without EditCandidates, drag opens the dialog pre-filled and `extend` is NOT called, click / back-drag opens nothing, reload after save, no money text) and additions to `extend-assignment-dialog.spec.ts` and `app.routes.spec.ts` are **unrun** (`ng test` cannot run here). `tsc -p tsconfig.spec.json`, `ngc -p tsconfig.app.json` and eslint were clean.
- **Generated files** written by hand like 53b/54a (CRLF): `assignment-timeline-{model,row-model,bar-model,marker-model,recruiter-model}.ts`, `assignment-marker-kind-constants.ts`, exported from `api/models.ts`; `swagger.json` has the path (tag `Assignment`) and the schemas by text insertion.
- **Not checked in a browser:** how the Gantt looks (label contrast over the lighter fills, tail and plan outlines, diamond size, lane headers, the sticky name column against the scrolling SVG alignment), dark theme, phone width, pointer-capture drag behaviour on touch, screen-reader output, printing.

## Chunk 54c: ending-soon queue (2026-10-03)

- **Page.** `features/assignments/ending-soon/` (`EndingSoonComponent`, route `/assignments/ending-soon`, `ViewCandidates`; sidebar link "Ending soon" right under Assignment timeline). One card per assignment (soonest first): candidate (link), job and facility, "N days left" with a written urgency tag ("This week", "Next two weeks", "Later"; the pill also changes border style, so never colour alone), last outcome, and the top three open jobs with their reasons joined as one line and an "Add to pipeline" button (aria-label names the person and job). A look-ahead select (14/28/60/90, default 28), a "hide the ones I have logged" checkbox, a link to the assignment timeline and an empty state. "What came of it?" opens an inline form (radio: Not interested / Extending / Placed elsewhere, note up to 500 characters); **Extending** logs the outcome and then opens the existing `ExtendAssignmentDialogComponent` (nothing is extended until the person confirms there; the queue reloads after). Buttons need `EditCandidates`; the server checks both permissions. No rate or personal attribute is shown. The mobile Today screen is untouched and can call the same endpoint later.
- **Pure model:** `ending-soon-view.ts` (days-left and urgency words, reason line, add label, last-outcome sentence, handled filter, queue summary, note limit); `ending-soon-fixtures.ts` for the specs.
- **Service:** `AssignmentService.endingSoon(days)`, `redeploy(assignmentId, jobId)`, `recordOutcome(assignmentId, {outcome, note})`.
- **Automations admin:** the new trigger "Assignment ending in N days" (`AutomationTriggerKindConstants.AssignmentEndingInDays`) in the trigger select, with a "Days left on the assignment" field; payload sends `triggerDays` for it and for "days in stage" (58b adds `SubmittalAwaitingFeedback`, which sends `triggerDays: null`).
- **Generated files** written by hand (CRLF): `ending-soon-model`, `ending-soon-assignment-model`, `redeploy-match-model`, `redeploy-outcome-model`, `redeploy-model`, `redeploy-result-model`, `record-redeploy-outcome-model`, `redeploy-outcome-constants` (+ the new enum value), exported from `api/models.ts`; `swagger.json` has the three paths, the schemas and the enum value by text insertion.
- **Checks:** `tsc -p tsconfig.spec.json`, `ngc -p tsconfig.app.json` and eslint were clean; `ending-soon-view.spec.ts` ran in a throwaway Node shim (8 passed); `ending-soon.spec.ts`, the automations spec additions and `app.routes.spec.ts` are **unrun** (`ng test` cannot run here).
- **Not checked in a browser:** card layout, the urgency pill contrast, focus order after the form closes, the extend dialog hand-off, dark theme, phone width, screen-reader output.

## Chunk 55a: My Desk (2026-10-03, hand-written, NOT compiled by a full build)

- **Page.** `features/desk/` (`DeskComponent`, route `/desk`, `authGuard` only; first item "My Desk" of the Recruiting nav group). Four `app-kpi-tile`s (Submittals, Interviews, Offers, Starts: number, "this week", a trend arrow written in words, last week in full, a 12-week sparkline), an Expiring credentials tile only when the server sends `credentials`, a toggle for the 12-week table (the text alternative of the sparklines), a "How these are counted" panel (the mapping is stated on the page, including that "Submitted" is not a stage milestone), and the to-do groups. A group the server did not send is not drawn; an empty group says so in words. Counts only.
- **Pure model:** `desk-view.ts` (tile and credentials words, week summary, to-do headline and lines with their router links, "N days ago", week table); `desk-fixtures.ts` for the specs. `DeskService.get(timeZone?)` is hand-written (`GET desk/me`); the browser zone comes from `Intl` in a try/catch.
- **Shared charts** in `shared/components/charts/`: `sparkline-model.ts` + `sparkline/` (hand-rolled SVG, `<title>`/`<desc>`, a ring on the current week and a square on an earlier busiest week, scale starts at zero) and `kpi-tile-model.ts` + `kpi-tile/` (label, number, caption, trend, note, optional sparkline, optional link; one aria-label that reads it all). No chart library.
- **Landing page.** `core/auth/landing.ts` `landingRoute(user)` returns `/board` only when `user.landingPage === 'Board'`, else `/desk`; used by `LoginComponent` and the demo picker. `CurrentUser.landingPage?` (optional, an older cached user gets the desk). Edit profile gains a "Start page" select; `AuthService.updateProfile(first, last, landingPage?)` sends it only when it changed.
- **Generated files** written by hand (CRLF): `desk-model`, `desk-metric-model`, `desk-week-count-model`, `desk-credentials-model`, `desk-todo-group-model`, `desk-todo-item-model`, `desk-metric-constants`, `desk-todo-kind-constants`, `desk-trend-constants`, `staff-landing-page-constants`, plus `landingPage` on `current-user-model` and `update-current-user-model`; `models.ts` barrel; `swagger.json` edited by hand (not regenerated; the new path includes a 404 response).
- **Checks:** `tsc -p tsconfig.spec.json`, `ngc -p tsconfig.app.json` (clean), eslint on the touched folders and the pure specs (`sparkline-model`, `kpi-tile-model`, `desk-view`, `landing`: 24 passed) in a throwaway Node shim (deleted). The component specs (`desk`, `sparkline`, `kpi-tile`, `desk.service`, app-shell start page, login, demo picker, auth service) were NOT run.
- **Not checked in a browser:** tile layout and wrapping, sparkline look in dark theme, focus order of the toggles, phone width, screen-reader output.

## Chunk 55c: Source yield tab and Sankey (built 2026-10-03, NOT run in a browser)

- `features/analytics` now has a fourth tab, **Source yield** (`app-source-yield-report`, `features/analytics/yield/`), after Reports / Flow / Stage time. It extends the Source Effectiveness card: a link in that card's header opens the tab, and the tab's `openSourceEffectiveness` output goes back to Reports.
- **`shared/components/charts/sankey-model.ts`** is the pure layout (`layoutSankey`, `ribbonPath`, `formatShare`, `ribbonAriaLabel`, `truncateLabel`); `sankey-chart/` is `app-sankey-chart` (inputs `data`, `chartTitle`, `summary`, `noun`, `emptyText`). Two columns, stacked node bars, cubic ribbons ordered by the other end to avoid crossings, minimum ribbon thickness 3. One tab stop with roving tabindex on ribbons (arrows, Home, End, Escape), tooltip on hover and focus, patterns plus `aria-label` per ribbon so colour is never the only cue. No chart library.
- **Report:** from/to/specialty and 30/90/180/365 presets (366-day limit checked client-side), Diagram/Table toggle (`aria-pressed`), a one-sentence summary, a side table of placements and rate, a note naming suppressed sources (below 5 tickets, N only), and a "How the stages are counted" details block.
- **API files** (`api/models/source-yield-*.ts`, `api/fn/analytics/api-v-1-analytics-source-yield-get.ts`, `analytics.service.ts`, `models.ts`, `swagger.json`) were edited BY HAND in the generated style; regenerate with ng-openapi-gen and expect only cosmetic diffs.
- **Checks:** `tsc -p tsconfig.spec.json`, `ngc -p tsconfig.app.json` and eslint on the touched folders, and the pure specs (`sankey-model`, `source-yield-model`) in a throwaway Node shim (deleted). vitest itself could not start here (missing rolldown native binding), so the component specs (`sankey-chart`, `source-yield-report`, `analytics`) are written but NOT run.

## Chunk 55b: Team tab and funnel bars (built 2026-10-03, NOT run in a browser)

- `features/analytics` now has a fifth tab, **Team** (`app-team-report`, `features/analytics/team/`): "Who converts submittals to interviews, and who needs help?" One group of four thin horizontal bars per recruiter (submittals, interviews, offers, starts) on one shared count scale, the submit-to-interview ratio printed at the end of the row, rows in the server's order (placements first), a 30 / 90 day toggle (`aria-pressed`, default 90, no free dates), a Diagram/Table toggle, a one-sentence summary, a "not a ranking" aside saying what the chart does not measure (job difficulty, specialty mix, tenure, candidate quality) and a "How the steps are counted" block. A recruiter under five submittals draws no bars, only "N submittals: too few to compare" and "withheld"; an Unassigned row is last.
- **`shared/components/charts/funnel-bars-model.ts`** is the pure layout (`layoutFunnelBars`, `groupHeight`; `FunnelStep`, `FunnelRowInput`) and `funnel-bars-chart/` is `app-funnel-bars-chart` (inputs `steps`, `rows`, `chartTitle`, `summary`, `emptyText`, and from 62c `goalKey`; a row may carry `goals`, see Chunk 62c). Each step has its own colour slot AND fill pattern (solid, stripes, dots, cross), every bar prints its count, each row is a `role="img"` group with a full `aria-label` and a native tooltip, one tab stop for the chart with roving tabindex (arrows, Home, End). No chart library. The wording (aria-labels, end text, summary) is built in `team/team-conversion-model.ts`, not in the chart.
- **API files** (`api/models/recruiter-conversion-*.ts`, `api/fn/analytics/api-v-1-analytics-recruiter-conversion-get.ts`, `analytics.service.ts`, `models.ts`, `swagger.json`) were edited BY HAND in the generated style; regenerate with ng-openapi-gen and expect only cosmetic diffs.
- **Checks:** `tsc -p tsconfig.spec.json`, `ngc -p tsconfig.app.json` (clean) and eslint on `features/analytics` and `shared/components/charts`; the two pure specs (`funnel-bars-model`, `team-conversion-model`: 25 tests) passed in a throwaway Node shim (deleted). vitest could not start here, so the component specs (`funnel-bars-chart`, `team-report`, `analytics`) are written but NOT run. Nothing was viewed in a browser.

## Chunk 55d: Demand tab, heat grid and openings flow (built 2026-10-03, NOT run in a browser)

- `features/analytics` has a sixth tab, **Demand** (`app-demand-report`, `features/analytics/demand/`): a specialty-by-state heat grid (`shared/components/charts/heat-grid`, layout in `heat-grid-model.ts`: shade plus printed number, five levels, roving tabindex arrow keys, zero cells disabled, "Unknown state" column kept, table toggle) and a hand-rolled SVG two-line chart (`openings-flow-chart`, layout in `openings-flow-chart-model.ts`) of openings opened vs filled over 26 weeks (13/26/52 presets) with the gap shaded, backlog on a second axis, dash patterns and marker shapes besides colour, direct labels, a data table and a one-sentence summary. No new npm dependency. Pure view maths lives in `demand/demand-model.ts`.
- **Map:** done in Chunk 53c (see that section): `DEMAND_MAP_TOGGLE_AVAILABLE = true`, a third "US map" view (grid stays the default), fed by `buildDemandMap()` over `stateTotals()`.
- **Cell click** navigates to `/jobs?specialty=...&state=...` (sentinels `~none~` and `unknown`). The job list had no filter at all, so it now reads those query params (`shared/utils/job-filter.ts`, client-side, with a clear-filter banner and an empty message). It cannot tell which of a job's openings are still open, so a job appears once. `parseJobLocationState` in the same file is a port of the C# `JobLocationState`; keep them in step. `Job.specialty` was added to `shared/models/job.ts`.
- `swagger.json` and the generated `api/models`, `api/fn/analytics` and `api/services/analytics.service.ts` entries for `demand` and `openings-flow` were hand-edited (not regenerated). tsc (spec config), ngc and eslint were run clean; the pure specs were run under a Node shim only. The vitest component specs were NOT run.

## Chunk 53c: licence map and licence-state filter (2026-10-03, NOT run in a browser)

- **`shared/components/us-state-map/` is a TILE-GRID map, not a geographic one.** One equal square per state and DC (51 tiles, 12 x 8 grid) in the common NPR / Statebins arrangement. No public-domain US outline data (SVG, topojson, us-atlas, an @svg-maps package, d3-geo) exists in the repo or in `node_modules` and the build environment could not download one, and hand-drawn outlines would be fake geography, so none were drawn. **The tile positions were typed from memory of that layout and have not been checked by eye**; fix a tile's `col`/`row` in `US_TILE_GRID` if one looks wrong (the spec guards 51 distinct cells covering the same codes as `US_STATE_CODES`). A vetted outline set can later replace only the drawing; the model, labels, legend and table stay. The file header of `us-state-map-model.ts` says the same.
- **Never colour alone.** Licensed = solid fill + letter L, compact = diagonal hatch + C, expired = dashed outline + E, none = plain; count maps shade five levels and print the number. Each tile has an aria-label sentence, the legend names every pattern in words, a focus readout shows the focused state, and a `details` table lists the same facts as text. One tab stop (roving tabindex), arrows / Home / End, Enter or Space on an actionable tile; `role="img"` for read-only tiles, `role="button"` for tiles with a count on the demand map. The hatch pattern id is unique per instance. Not checked in a browser (look, dark theme, phone width, screen reader, contrast of the label over the hatch).
- **Files.** `us-state-map-model.ts` (pure: `buildLicenceMap`, `buildCountMap`, `moveMapFocus`, `describeLicenceMap`, `formatMapDate`), `us-state-map.{ts,html,scss}` (`app-us-state-map`: inputs `map`, `mapLabel`, `emptyText`, `detailsLabel`; output `stateSelected`), `features/candidates/candidate-licence-map/` (`app-candidate-licence-map`: loads `CandidateCredentialService.licenceStates`, shows a note while the server says the compact member list is unverified; embedded at the top of `app-candidate-credentials`, the profile's Documents tab, and reloaded after a verify or reject).
- **Candidate list.** A "Licensed in" select (every state and DC by name, "Any state" first) sends `licensedIn` (one code); the page also starts from `?licensedIn=XX`. It is part of the CSV export's filter. `CandidateService.list(..., licensedIn?)` and `listAllMatching(..., pageSize, licensedIn?)` only pass the extra argument when set, so existing call assertions are unchanged.
- **Job list.** Each job whose location ends in a US state (55d's `parseJobLocationState`) gets a "Licensed in XX" link to `/candidates?licensedIn=XX`; "Remote - US", spelled-out states and blank locations get none.
- **Demand tab.** Third view "US map" (grid stays the default); a tile with openings opens `/jobs?open=1&state=XX`. Jobs with no US state are not on the map (the hint under it says they are in the Unknown state column of the grid and table).
- **Automation conditions.** The automation condition editor lists `Object.values(FilterFieldConstants)` with a free-text value, so "LicensedIn" now appears there too (value = a state code; the server validates it on save). Not otherwise tested here.
- **Generated client hand-edited, not regenerated:** `swagger.json` (the `LicensedIn` enum value and query parameter, the `licence-states` path, four schemas) and `api/` (`models/licence-*`, `candidate-licence-states-model`, `fn/candidate-licence-state/`, `services/candidate-licence-state.service.ts`, `filter-field-constants`, `fn/candidate/api-v-1-candidates-get.ts`, `models.ts`, `services.ts`, `api.module.ts`). While doing that two identical duplicate `/api/v1/analytics/recruiter-conversion` blocks (left by Chunk 55d) were removed from `swagger.json`; regenerate with ng-openapi-gen on a machine that can run the API to confirm the hand edits match.
- **Verified:** `tsc -p tsconfig.spec.json --noEmit`, `ngc -p tsconfig.app.json --noEmit` and eslint on the touched folders are clean. `us-state-map-model.spec.ts` (17 cases) and `demand-model.spec.ts` (21 of 22; the 22nd uses `toBeLessThanOrEqual`, which the shim lacks) were run through a throwaway Node shim, not vitest. The component specs (`us-state-map`, `candidate-licence-map`, candidate list / service, credentials, job list, demand report) are written but NOT run: run `ng test` and `ng build` on Windows.

## Chunk 56: justify it in the docs and the demo (2026-10-03, nothing run in a browser)

- **Guide, Part C "Placements and insights"** in `public/help/hirehub-walkthrough.html` (the single copy; `documentation/walk-thru/` no longer exists): intro, a "how submittals/interviews/offers/starts are counted" table (no Submitted milestone), then C1 My Desk, C2 Credential readiness, C3 Expiry radar, C4 Licensed-in map, C5 Assignment record, C6 Assignment timeline, C7 Ending-soon, C8 Team conversion, C9 Job-board yield, C10 Demand and openings flow, C11 the screenshot checklist. Section ids are `ins-desk`, `ins-readiness`, `ins-radar`, `ins-licence`, `ins-assignments`, `ins-timeline`, `ins-ending`, `ins-team`, `ins-yield`, `ins-demand`, `ins-shots`. **The old Part C "Reference" is now Part D; its ids `c1` to `c4` were kept** because hints and links already use them. Each section has a `dl.qa` block (question, action, where), what it shows, how it is calculated.
- **No screenshots exist for Part C.** Each has a `figure.shot-todo` placeholder (dashed box with the target file name `images/cNN-*.webp`, what to capture, and the caption "Screenshot to be added from the Cedar Grove demo tenant, light theme, 1280 px"). The class is deliberately not `.shot`, so the lightbox script ignores it. To finish: take the twelve shots from the checklist in C11, then swap each placeholder for the usual `.shot` figure.
- **Hints.** Every new page/tab now has an `app-hint` with "Question: ... Action: ..." and a `guide` link: My Desk (title is now "Why this matters"), expiry radar, timeline, ending soon, and new ones on the Team, Source yield and Demand cards, the licence map, and the assignment panel; the ticket drawer's credentials hint now links to `ins-readiness`. Components that gained a hint import `HintComponent`; specs that render them stub `HelpPreferencesService` (`{ hintsEnabled: signal(true) }`): desk, ending-soon, assignment-timeline, assignment-panel, team-report, source-yield-report, demand-report, candidate-licence-map, candidate-credentials, analytics. (desk, ending-soon and timeline specs lacked it before and would have failed on `currentUser`.)
- **`shared/components/hint/hint-guide-anchors.spec.ts`** reads the sources and the guide as text and checks every `guide` anchor, in-page link and duplicate id, the ten `ins-` links, and that the twelve placeholders are still placeholders. Run through a Node shim only (4 passed); vitest not run.
- **Marketing.** `/healthcare`: the "Coming soon" card is replaced by four "Available" cards (Credential readiness, Credential expiry radar, Licensed-in map, Assignments) plus a note that HireHub does not verify licences with issuers; NPI is not mentioned. `/reporting`: a "Charts for staffing agencies" gallery (`gallery` array, `figure.gal`): nine labelled placeholder frames each captioned with its recruiter question; no images. `feature-pages.spec.ts` asserts the removed "Coming soon", the four cards, no NPI/pricing words and the nine captions; `company-pages.spec.ts` asserts a changelog entry exists for every placement/insight feature.
- **Checks.** `tsc -p tsconfig.spec.json --noEmit`, `ngc -p tsconfig.app.json --noEmit` and eslint on the touched folders were clean. `ng test` / `ng build` were not run.

## Chunk 57a: Clients and the facility picker (2026-10-08)

- **Page.** `features/clients/` (`ClientListComponent`, route `/clients`, `authGuard` only: reading needs a sign-in, the add / edit buttons need `Permission.ManageClients`; sidebar link "Clients" in the Recruiting group after Candidates, no permission check). Table: client, kind, facilities, open jobs, active placements (numbers, not links yet), search (debounced) and a "Show retired clients" switch, `app-paginator`. The client name opens `ClientDetailComponent` (a dialog: facilities and contacts, retired ones last and marked in words). `ClientFormDialogComponent`, `FacilityFormDialogComponent`, `ContactFormDialogComponent` are one dialog each; a new client opens straight on its facilities. `client-labels.ts` holds the words for kinds and roles.
- **Service.** `shared/services/client.service.ts` (hand-written over `clients`; the generated `api/services/client.service.ts` exists but is not used, like the other features).
- **Picker.** `shared/components/facility-picker/` (`FacilityPickerComponent`, `groupFacilities` pure): an ARIA combobox (the input keeps focus, `aria-activedescendant`, arrow keys / Enter / Escape; Escape does not close the host dialog while the list is open), options grouped by client, "No facility" to clear, and "+ New facility" for `ManageClients` holders (existing client or a new client name plus a facility name). Controlled by the host: `value` (facility id), `legacyName`, `(facilityChange)` with the whole record. An older text-only facility is shown with a note until one is picked. It cannot sit inside `app-form-field` (that is a `<label>`: a click on an option would refocus the input and reopen the list), so it draws its own label (`showLabel`). The three eslint a11y rules about clickable non-focusable elements are disabled in its template with the reason.
- **Forms.** Job form: `facilityId` / `facilityName` signals; create sends `facilityId` only when picked; edit sends `facilityId` only when changed to another, `clearFacility: true` when a linked facility is removed, and nothing for a job with only the text. Assignment form: the free-text box is gone; it sends `facility` (the name) and `facilityId` together (full replace). The assignment panel shows "facility · client".
- **Generated client.** Regenerated with `node node_modules/ng-openapi-gen/lib/index.js -c ng-openapi-gen.config-ci.json` (reads `swagger.json`); because the repo mount refused to rewrite some existing files, it was generated into a scratch folder and only changed files were copied. `Permission.ManageClients` added by hand to `auth.models.ts`.
- **Checks.** `ng test` 2627 total / 6 failed (the same 6 as at HEAD, none in files this chunk touched), `ng build` and `ng lint` clean, all run in a Linux container from a fresh `npm ci` (see "Backend build recipe" step 7 in `src/AGENTS.md`). Not opened in a browser.

## Chunk 58a: Submitted to client (2026-10-08)

- **`features/submittals/`.** `SubmittalService` (hand-written, `providedIn: 'root'`; `get(ticketId)`, `create`, `updateStatus`; generated models), `submittal-view.ts` (status label / icon / hint, `STATUS_OPTIONS`, `isAwaitingClient`, `contactLabel`, `money`, `parseRate`), `SubmitToClientDialogComponent` (`app-submit-to-client-dialog`: loads the ticket's submittals answer for the facility, client, `canViewRates` and `suggestedContactId`, then `ClientService.contacts(clientId)` filtered to active contacts at that facility or client-wide, facility ones first; note; rates only when `canViewRates`; emits `confirmed(SubmittalDetailsModel)`, collects only, the caller saves or moves), `SubmittalStatusDialogComponent` ("Client response": status select plus note), `SubmittalPanelComponent` (`app-submittal-panel`, the drawer's "Submittals" section: history newest first, "Record submittal", "Record response" per row; hidden when empty unless `showWhenEmpty`).
- **Board.** `board.ts`: a drop on a stage whose milestone is `ClientSubmitted` is held in `pendingSubmittal` (after the 53a credentials confirm, which now also fires for this milestone) until the dialog confirms, then `performStageMove(..., submittal)` calls `moveStage(id, stageId, undefined, outcomeReasonId, submittal)`; cancelling leaves the card put. `moveStage` passes the fifth argument ONLY when there is one, so every other call keeps its old shape (specs assert `toHaveBeenCalledWith('1','x',undefined,undefined)`). The ticket drawer's "Move to stage" does the same (`pendingSubmittalStageId`) and shows the panel with `showWhenEmpty` while the card sits in such a stage. Bulk move has no dialog: the server falls back to the facility's primary contact.
- **Card.** `shared/components/kanban-card/submittal-line.ts` (`submittalLine(latest, now)`, `shortName`, `daysSince`) and a line under the role: "Sent to J. Ortiz · 3d" while the client has not answered, the answer in words after (detailed layout only; it is a line, not a pill, so the company pill layout and the server's pill list are untouched). `BoardCardSignals.latestSubmittal`.
- **`StageMilestone` is now a STRING enum** (`'Offer'`, ..., `'ClientSubmitted'`). The API writes the name (global string enum converter), while this enum held the C# integers, so `board.ts`'s 53a check `milestone !== StageMilestone.Offer` was never true for a stage loaded from the server and the "Credentials not ready" confirm never appeared on the real board (specs passed because they used the enum on both sides). Specs that wrote a literal number for a milestone were changed to the enum.
- Admin > Pipelines: `CreateSubmittal` effect description and hint; My Desk and Team report texts describe the new Submittals rule; the walkthrough's "how submittals ... are counted" table and the "no separate client record" tip were updated; changelog entry added.
- **Dev note:** the container has Node 22.22.0 but the CLI wants 22.22.3. Download the official `node-v22.22.3-linux-x64.tar.xz` from nodejs.org (check it against `SHASUMS256.txt`), put its `bin` first on `PATH` and run `node node_modules/@angular/cli/bin/ng.js test --no-watch` (also `lint`, `build`). A preload that fakes `process.versions.node` worked in earlier sessions but the sandbox's permission check now refuses it.
- **Not viewed in a browser:** the dialog (keyboard, focus, dark theme, phone width), the card line's truncation and the drawer section have only unit tests.

## Chunk 57b: Client page and Summary (2026-10-08)

- **Page.** `features/clients/client-page.ts` (`ClientPageComponent`, route `/clients/:id`, `authGuard` only) replaces `client-detail.*`. Tabs Summary / Facilities / Contacts / Jobs / Placements (`CLIENT_TABS`, `readClientTab`), the tab in `?tab=` (Summary is the bare address), ARIA tab pattern with arrow / Home / End keys on the tablist. One `forkJoin` of `get`, `facilities`, `contacts` and `summary`; the Jobs and Placements tabs only read `summary().jobs` / `.placements`. Facility and contact dialogs are unchanged; each facility row links to `/jobs?clientId=&facilityId=&clientName=`. The list links its names to the page, and a new client opens on `?tab=facilities`.
- **Summary cards.** `shared/components/summary-cards/` (`SummaryCardsComponent`, pure `summary-model.ts`: `buildSummaryCards`, `stageDonutInputs`, `stageSentence`, `milestoneLabel`). The view model decides which card is a link and where (client scope: jobs, board, timeline, ending soon; job scope: the scorecard). `KpiTileComponent` gained `linkParams` because a `?` inside `link` is escaped by the router. The job list opens `features/jobs/job-summary/job-summary-dialog` from a "Summary" button (no job page exists to hold a tab).
- **Donut.** `shared/components/charts/donut-model.ts` (pure: `buildDonut`, `ringSlice`, `donutSummary`, `MIN_SHARE_TOTAL = 5`) and `donut-chart/`. Same rules as the stacked bar: colour plus fill pattern plus legend row, a one-sentence summary shown and used as the SVG description, a data table toggle, and shares only for a total of 5 or more.
- **Scope.** `shared/utils/client-scope.ts` (`readClientScope`, `clientScopeParams`, `describeClientScope`; query keys `clientId`, `facilityId`, `clientName`) and `shared/components/scope-banner` (`role="status"`, "Show everything" button). Board, assignment timeline and ending-soon read the scope, pass the ids to the server (`BoardScope` on `TicketService`, `clientId` on `AssignmentService`), and clear it by navigating to the bare path and reloading. The job list filters in the browser through `job-filter.ts` (`clientId`, `facilityId`, `clientName`). Specs that asserted old call shapes (`getBoard`, `getBoardSignals`, `endingSoon`) now include the scope argument.
- **Generated client.** `swagger.json` came from `ApiSpecTest`; `src/app/api` was regenerated with ng-openapi-gen (new `Summary*` models, two `summary` operations, `clientId` / `facilityId` params).
- **Checks.** `ng test` 2713 total / 6 failed (the same 6 as at HEAD), `ng build` and `ng lint` clean. Not opened in a browser.

## Chunk 58b: Submittals list (2026-10-09)

- **`features/submittals/`.** `SubmittalService.list(SubmittalListQuery)` (PascalCase query params: Mine, Awaiting, NoReply, Status, ClientId, From, To, Search, PageNumber, PageSize), `submittal-list-view.ts` (pure: `ListFilters`, `NO_FILTERS`, `readFilters`, `filterParams`, `weekRange` Monday-based in local time, `buildQuery`, `noReplyText` "No reply 3d" or "No reply 20h", `waitedText`, `describeResult`, `emptyText`), `SubmittalListComponent` (`app-submittal-list`; inputs `clientId` and `initialFilters`, output `filtersChange`; chips Mine / Awaiting / No reply / This week with `aria-pressed`, status select, debounced search, paginator; the No reply badge is an alert-triangle icon plus words and the status chip has an icon; "Update" needs MoveTicketStage and reopens the 58a `SubmittalStatusDialogComponent`), and `SubmittalsPageComponent` (route `/submittals`, `authGuard` only like the other lists; filters and `clientId` / `clientName` live in the address; scope banner with "Show everything").
- **Client page.** A sixth tab "Submittals" hosts `<app-submittal-list [clientId]>`; the tab list and the End key were updated.
- **Summary.** The submittals card links to `/submittals?awaiting=1` plus the client scope (client scope only; a job's summary stays a number); `noReplyText(hours)` is exported from `summary-model.ts`.
- **Desk.** `GROUP_TEXT` has an `AwaitingClient` entry whose "See all" link carries `queryParams` (`mine=1&noReply=1`); `desk.html` passes them on.
- **Admin.** Company page: field "Client reply window for submittals (hours)" (1 to 720) and a summary row; `shared/models/company.ts` has `submittalFeedbackHours`. Automations page: trigger text, hint and help for `SubmittalAwaitingFeedback` (no days field; the payload sends `triggerDays: null`). Changelog entry 2026-10-09.
- **Spec traps.** `TestBed.createComponent` never runs `ngOnChanges` for properties set on the instance, so a spec of an `ngOnChanges` reaction calls it itself with a `SimpleChange`. A page spec that renders `app-hint` needs `currentUser: () => null` on its `AuthService` stub (`HelpPreferencesService` reads it).
- **Checks.** `ng test` 2756 total / 6 failed (the same 6 as at HEAD), `ng build` and `ng lint` clean. Not opened in a browser.

## Chunk 57c: client credential requirements (2026-10-09)

- `shared/components/credential-requirement-picker` (`app-credential-requirement-picker`; inputs `types`, `value`, `disabled`, `idPrefix`; output `changed`; helpers `applyRequirementChoice`, `requirementInputs`, `requirementChoices`) is the one editor: the job form, the facility dialog and the client page all use it.
- `features/clients/client-credentials` is the new Credentials tab (client-wide picker with Save, read-only list for people without `ManageClients`, facility rows table). `client-page` has seven tabs now and a `refreshSummary()`. `facility-form-dialog` saves the facility first, then `replaceCredentialRequirements`; if that fails it toasts and still emits `saved`, and it never replaces a set it could not read.
- `job-form` shows "Also asked by {client}" (read-only, `loadClientRequirements`); `ticket-detail` shows "from the client" or "from the facility" next to a credential (`data-testid="credential-source"`, nothing for Job). `summary-model` caption is "type(s) asked for" with a note on what is counted.
- `shared/services/client.service`: `credentialRequirements(clientId)`, `replaceCredentialRequirements(clientId, facilityId|null, items)`. Regenerated `swagger.json` and the ApiClient (new `fn/client` pair and five models).
- Spec trap: a page spec that renders `app-hint` needs `currentUser: () => null` on its `AuthService` stub. `ng test` 2778 total / 6 failed (the same 6), `ng build`, `ng lint` clean. Not opened in a browser. Changelog entry 2026-10-09 "What a client requires".

## Chunk 58c: duplicate warning (2026-10-09)

- `features/submittals/submittal-duplicate-warning` (signal inputs `check`, `excludeThisTicket`): the server's sentence per match, an `alert-triangle` icon and "Check before you submit" (`role="status"`), or a `lock` icon, a double border and "Blocked: already submitted to this client" (`role="alert"`) when `isBlocked`. Used by `submit-to-client-dialog` (above the form; the confirm button is disabled only when blocked, a failed check just shows nothing) and `submittal-panel` (excludes the card's own rows; the section now also shows for a never-submitted card when `hasOtherDuplicates()`).
- `SubmittalService.duplicates(ticketId)`. Every spec that mocks `SubmittalService` for the dialog or the panel must now provide `duplicates` (see `makeDuplicate` / `makeDuplicateCheck` in `submittal-fixtures`).
- Company page: `submittalOwnershipDays` (1 to 365) and a `blockDuplicateSubmittals` toggle in the list, plus a summary row; `Company` has both fields (required, like the other settings). The company spec counts summary rows (16) and checkboxes (13).
- `ng test` 2795 total / 6 failed (the same 6), `ng build`, `ng lint` clean. Not opened in a browser. Changelog entry 2026-10-09 "Double-submission warning".

## Chunk 59a: pipeline grid (2026-10-09)

- **`shared/components/data-grid`** (generic `DataGridComponent<T>` on `@angular/cdk/table`; dynamic column defs inside `@for` work). `data-grid.model.ts` has the pure rules (sort cycle, `resolveColumns`, `toggleColumn`, `moveColumn`, `moveActive`) and is tested without a DOM. Inputs: `columns`, `rows`, `rowId`, `visibleKeys`, `defaultKeys`, `sort`, `selectable`, `selectedIds`, `rowAccent`, `loading`, `caption`, `emptyText`; outputs: `sortChange`, `selectionChange`, `selectAllChange`, `visibleKeysChange`, `cellEdit`, `rowActivate`. Custom cells are `<ng-template appGridCell="key" let-row>`. It owns no data: the host updates rows after `cellEdit`. A select editor's draft is the shown label and its emitted value is the option value, so `cellEdit` always fires for a select change. Keys: arrows, Home, End, Ctrl+Home / End, Enter or F2 (edit, or `rowActivate` on a read-only cell), Esc, Space (tick the row).
- **`features/board/pipeline-grid`**: `PipelineGridComponent` (inputs `filters`, `refresh`, `view`, `currentUserId`, `canEdit`, `canMoveStage`, `colour`, `selectedIds`, `stageOptionsFor`), `grid-columns.ts` (pure: column definitions, `cf:` keys, sort text, chip mapping, row accent, localStorage prefs `hirehub.board.grid.<view id | all>`). Column keys repeat the server's (`TicketGridColumns.cs`): change both. A stage pick only emits `stageMoveRequested`; the board runs its normal checks and then bumps `gridRefresh`.
- **Board.** `viewMode` (`hirehub.board.view-mode`, `?view=grid|board`), `gridFilters` (the board's filters in the server's terms; the search is debounced 300 ms into `gridSearch`), `requestStageMove` (extracted from `onTicketDropped`, shared with the grid), `gridRefresh` (bumped after a move, a bulk move, a drawer save). The card shortcuts are off in grid mode. The `board.spec.ts` TicketService mock needs `getGrid` and a `CustomFieldService` provider.
- `TicketService.getGrid` sends PascalCase query names; `patchFields` is the inline edit; `SavedViewService.saveGridState` writes the owner's view.
- The Website tree in the container (`/work/src/Nullref.HireHub.Website`) has its own `node_modules`: `ng build`, `ng lint` and the whole `ng test` ran there; `/work/web` was an older copy without the 57b scope code.

## Chunk 59c: CSV export (2026-10-09)

- `shared/components/export-csv-button` (`<app-export-csv-button path fileBase subject [params] [disabled]>`; `params` is an object or a function read at the click) over `shared/services/csv-export.service` (blob with the viewer's token; saves under the `Content-Disposition` name or a dated fallback; an error body is read back out of the blob so `extractServerErrorMessage` works). Pure rules in `shared/utils/csv-export.ts` (`toHttpParams` leaves out blank, null and false; `filenameFromDisposition` accepts only a plain `.csv` name; `readBlobError`). The button looks up `CsvExportService` through the `Injector` when pressed, so pages that only show it need no HTTP client in their specs.
- Placed on `pipeline-grid` (`Columns` = the visible keys in order), `candidate-list` (the old browser-side export and `listAllMatching` use are gone), `submittal-list`, and every analytics table (`analytics.ts` `exportParams(report)`, and `exportParams()` on flow, stage-time, source-yield and team; demand has `demandExportParams` and `flowExportParams`). Query names are PascalCase (`Report`, `JobId`, `From`).
- `shared/utils/candidate-csv.ts` keeps only the importer's header constant; `file-download.ts` only `downloadBlob`.
- A spec that looks for the chart with `querySelector('svg')` finds the button's icon first: use `svg.flow-svg`.

## Chunk 59b: hotlists (2026-10-09)

- `features/hotlists`: `hotlist.service` (hand-written over the generated models), `hotlist-view` (kind words and icons, links, counts, result sentences: pure), `hotlist-list` (the `/hotlists` page), `hotlist-detail` (`/hotlists/:id`), `hotlist-form-dialog` (create / edit) and `add-to-hotlist-dialog` (pick one of your own lists or start one, then add).
- The detail page is the shared `app-data-grid` from 59a (selection, no sort: the order is the owner's), with a Type filter, a search, the paginator and a bulk bar: Move to top / up / down / bottom and Remove (owner only), and Email a template (EditCandidates; the template picker degrades to empty without ManageOutcomeReasons). A bulk call lists each failed entry under the result. Export CSV is `app-export-csv-button` on `/hotlists/{id}/export`. Every kind is a word plus an icon, never colour alone.
- "Add to hotlist" is on the board bulk bar (it sends the ticket ids; the server adds each candidate once), the candidate list bulk bar and each contact on the client page. `app-add-to-hotlist-dialog` takes `candidateIds`, `jobIds`, `clientContactIds` and `ticketIds`.
- Routes `hotlists` and `hotlists/:id` are `authGuard` only (add them to the `plain` list in `app.routes.spec.ts`); the nav link follows Submittals (`app-shell.spec.ts` checks the order).

## Chunk 60a: SLA clock (2026-10-09)

- `shared/components/kanban-card/sla-clock.ts` (pure, the clock a parameter) is the one place the words come from: `slaClock(dueAt, now, subject)` gives `{ state, text, title, tone, icon }` ("Due in 40m" under an hour, "Due in 6h" up to six hours, "Due today" / "Due tomorrow" later within 24 hours by the viewer's calendar day, "Due in 3d" when on track, "Late 2d" / "Late 5h" / "Late 20m"; `subject: 'reply'` prefixes "Reply" for a submittal). `dueStateAt` repeats the server's boundaries (late only after the due moment, due soon below 24 hours). The state is worked out again from `dueAt` and the viewer's clock instead of using `dueState`, so an open board keeps counting down; `isUrgentClock` is "due within 24 hours or late".
- Card: pill id `due` in `card-pills.ts` (after the slot pick; only urgent clocks), `BoardCardPillConstants.Due` mapped in `card-colour.ts`; the submittal line adds " · Reply due in 4h" / " · Reply late 1d" when the reply clock is urgent. Ticket panel: `stageClock()` / `replyClock()` and the "Due" / "Client reply" rows (`data-testid` `ticket-stage-clock`, `ticket-reply-clock`); they read `ticket.signals`.
- Grid: column `due` (`dueText`), a `appGridCell="due"` template with the icon, and the "Due first" button (`toggleDueFirst`: shows the Due column if hidden, sorts `due:asc`, pressed again returns to the default order). An owner's view keeps its saved sort until the board hands the saved view back, so a spec that clears the sort asserts the PUT body rather than the next query.

## Chunk 60b: Queues (2026-10-09)

- `features/queues`: `QueuesPageComponent` (`/queues`, auth guard only), `QueueService` (hand-written over the generated models), pure `queue-view.ts` (`QUEUE_ORDER`, `queueMeta`, `parseSelection` / `selectionKey` (`?queue=PastTarget` or `view:<id>`), `readQueueParams`, `queueQueryParams`, `deskQueueLink`, `dueClock`, `dueText`, `summaryText`), `queue-fixtures.ts` for specs.
- The rail shows only the queues the server sent counts for. Switching queue, Mine and the client banner write the address (`replaceUrl`); counts are re-read every `COUNTS_REFRESH_MS` (60 s). A count is words and a number (`railLabel`), the selected queue has `aria-current`, the chips `aria-pressed`, and the Due cell is `slaClock` text with an icon.
- My Desk's seeAll links go through `deskQueueLink` (`desk-view.ts` `queueLink`): Stalled -> PastTarget, ScorecardOwed -> FeedbackOwed, EndingSoon -> EndingSoon, AwaitingClient -> AwaitingClient, all `mine=1`; UnreadMessage stays `/messages`.
- Specs: `queue-view.spec`, `queue.service.spec`, `queues-page.spec` (spy on `Router.navigate` BEFORE `createComponent`: the page writes the address in its constructor's first load). The suite is 3006 tests with the same 6 failures.

## Chunk 62a: Spread (2026-10-09)

- `features/analytics/spread/` (model, component, specs): Analytics "Spread" tab, shown only when `AuthService.hasPermission(Permission.ViewRates)` (the `tabs` list is a computed). Stacked bar (`app-stacked-bar-chart`, series Thin/Healthy/Strong with different patterns, whole dollars), a legend in words, a data table, group-by and 30/90/180 day toggles, small-N notes, `app-export-csv-button` (`Report: 'spread'`).
- My Desk: `spreadTile` in `desk-view.ts` and a `desk-tile-spread` KPI tile when the model carries `spread`.
- Extend dialog: pay/bill rate fields with ViewRates; keys are sent only when typed. Assignment panel: `assignment-history-rates` lists each extension's rate change.
- Gantt: `TimelineColour` gains `'margin'`; offered only when a bar has `marginBand` (`hasMargin`). The band is printed in the label (`Thin: Cedar Grove`), tooltip, aria label and the table's Margin column; the legend has an extra "No rates" entry.

## Chunk 62b: Targets (2026-10-09)

- `features/admin/targets/` (`targets.ts` / `.html` / `.scss`, hand-written `targets.service.ts`, pure `targets-view.ts`, specs): Admin > Targets at `/admin/targets` (`ADMIN_NAV_ITEMS` entry with the new `target` icon; the admin child routes have no guards by design, the API answers 403 and the page says Manage Users is needed). The modal uses `(change)` / `[selected]` instead of `[ngModel]` so `disabled` on Who and Number is synchronous while editing; Spread is offered only with `Permission.ViewRates`.
- `shared/components/charts/kpi-tile-model.ts`: `progressView(actual, target, personal, format?)` returns `KpiProgress` (`figures` "7 / 10", `percent`, `met`, `text` "70% of your weekly target", clamped `fraction`) or null without a target; `KpiTileComponent` takes `progress` and draws the words plus a bar (aria-hidden; a met bar is striped). `desk-view.ts` `TileView.progress` / `SpreadTileView.progress`.
- Team tab: `buildTargetRows` in `team-conversion-model.ts` and an "Against target" table in `team-report.html` (shown in both views only when the report says `hasTargets`). Specs: `kpi-tile-model.spec`, `kpi-tile.spec`, `desk-view.spec`, `desk.spec`, `team-conversion-model.spec`, `team-report.spec`, `targets-view.spec`, `targets.spec`, `admin.routes.spec` (15 lazy routes). The suite is 3072 tests with the same 6 failures.

## Chunk 61: Calendar (2026-10-09)

- `features/calendar`: `CalendarPageComponent` (`/calendar`, auth guard only; nav item after Queues), pure `calendar-view.ts` (grids, ranges, `groupByDay`, kind meta and icons, `moveFocusedDay`, prefs key `hirehub.calendar.prefs`), hand-written `CalendarDataService` over the generated models (the generated `CalendarService` also exists). Month or week, grid or list, Everyone's / Mine, a toggle per kind (icon + word), roving-tabindex grid with arrow, Home, End, PageUp and PageDown, "+N more" opens the week.
- Unscheduled aside: `cdkDrag` cards onto `cdkDropList` days; after each drop `dragEpoch` is bumped and the card is re-keyed in `@for` because CDK leaves the dropped element in the target list. Each card has a Schedule button (keyboard route). A drop opens an `app-modal` choice (date, "Send times for them to pick", "Book a time"), then navigates to `/tickets/:id?schedule=panel|offer&date=`.
- `shared/utils/schedule-request.ts`: `readScheduleRequest`, `scheduleQueryParams`, default 09:00-10:00. `BoardComponent.scheduleRequest` reads it, clears it on close/open, and passes it to `ticket-detail` (`@Input() scheduleRequest`), whose `applyScheduleRequest()` opens the Interviews tab with `startSchedulePanel` or `startCreateOffer` when `canEditCandidates()`.
- Icons used: users, hourglass, send, rocket, flag, id-card.

## Chunk 62c: Goal lines (2026-10-09)

- `shared/components/charts/goal-line-model.ts` is the pure layout of a dashed reference line with a label (`horizontalGoalLine` for a y-axis value, `verticalGoalLine` for an x-axis value; `isGoalValue` = finite and above 0, so 0/null/NaN mean "no goal"; `scaleMaxWithGoal`; a value outside the plot is pinned to the edge and the label gains " (off the scale)"). `goal-line/` is the SVG component, attribute selector `g[appGoalLine]` (inputs `goal`, `compact`, `testId`; the component selector rule is disabled on that one line because an SVG child must be a real `<g>`). Use it as `<g appGoalLine [goal]="model.goal" />` inside an `<svg>`; the label has `data-testid="<testId>-label"`.
- Users: `DurationChartModel.targetGoal` (Time in stage, label "Target 3 d", `side: 'below'`); `buildSparkline(values, labels, noun, goal?)` with `SparkGoal {value, label}` (the scale holds the goal; `goalText` is the caption "Dashed line: ..."; the summary says how many weeks reached it) via `app-sparkline [goal]` / `app-kpi-tile [seriesGoal]`; `FunnelRowInput.goals` (one `FunnelGoal | null` per step) giving `FunnelBarLayout.goal` and `labelText` ("20, target 42.86"), `FunnelLayout.hasGoals` and `GOAL_HEADROOM` (1.3).
- `desk-view.ts`: `weeklyGoal(target, personal)` and `weekTargets(model)` (the "Weekly target" tfoot row, empty without targets). `team-conversion-model.ts`: `stepTarget`, `rowGoals`, targets in `rowAriaLabel`, a summary sentence when `hasTargets`.
- Specs: `goal-line-model`, `goal-line`, `sparkline-model`, `sparkline`, `kpi-tile`, `funnel-bars-model`, `funnel-bars-chart`, `team-conversion-model`, `team-report`, `flow-chart`, `stage-time-report`, `desk`. The suite is 3177 tests with the same 6 failures.

## Chunk 63a: Cross-tab tab (2026-10-09)

- `features/analytics/cross-tab/`: `cross-tab-model.ts` (pure: dimensions, presets, `changeDimension` keeps the pair two different dimensions by swapping, `buildCrossTabGrid`, `buildCrossTabTable`, `describeCrossTab`, `crossTabNotes`), `cross-tab-report` (signals for rows, columns, range, view; reloads on every change; stale-response guard; CSV via `Report: 'cross-tab'`). `analytics.ts` has a seventh base tab `cross-tab` (Spread stays last, only with ViewRates).
- `HeatGridComponent` (shared): `HeatCellInput.withheld`, `HeatRowInput/HeatColumnInput.totalWithheld`, `HeatGridInput.withheldBelow` and `grandTotal`; a withheld cell/total prints `<5`, has a dashed border and a legend entry; `interactive` input (default true) renders `span role="img"` cells instead of buttons for a grid that only shows counts. Layout now exposes `rowTotals`, `columnTotals`, `hasWithheld`, `withheldText`.
- The `app-hint` has no `guide` (the id list is checked against the walk-through, which has no cross-tab section). `swagger.json` and the generated entries were produced by a script (regenerated swagger matched structurally).

## Chunk 63b: mean-age panel on the openings flow chart (2026-10-09)

- `layoutOpenAge` (in `openings-flow-chart-model.ts`) lays out a second, shorter SVG panel from the same `FlowPointInput[]` (`meanAge` optional); `OpeningsFlowChartComponent` draws it only when some week has a value. Its line is dash-dot, markers are triangles, series colour `--chart-series-4`, and it shares the cursor with the main panel. `weekReadout` now says the gap in words and the mean age. Table rows (`buildFlowTable`) carry `gap` and `meanAge`; in a component test read table cells one by one, because `textContent` of a row has no spaces between cells.

## Chunk 63c: Time to fill tab (2026-10-09)

- `features/analytics/time-to-fill/`: `time-to-fill-model.ts` (pure: `buildTimeToFillChart(report, showOutliers)` lays out the dots by hire day and days, recomputes the rolling mean and sample sd over the points on show (`rollingStats`, `sampleSd`; same definition as the server), builds the line and the hatched band (lower edge clamped at 0), `nearestTtfIndex`, `describeTimeToFill`, `describeTtfPoint`, `buildTtfTable`, `ttfValidateRange` with the 366-day limit) and `time-to-fill-report` (signals for dates, report, outlier switch, table toggle, selected index; click on a dot or Enter on the selected one calls `Router.navigate(['/tickets', id])`; arrow keys, Home/End, Escape on the one tab stop). `analytics.ts` has an eighth base tab `time-to-fill` (Spread stays last).
- Marker rules: circle = counted from the application, square = from the submittal to the client, hollow heavy ring = outlier; the line is solid and the band hatched, so colour is never the only cue. The flow `date-range.ts` helpers are reused, but its 180-day `validateRange` is not (this chart allows 366).

## Chunk 63d: weekly digest panel (2026-10-09)

- `features/desk/digest/`: `digest.service.ts` (hand-written wrapper over the generated `ScheduledDigestService`), `digest-view.ts` (pure helpers), `digest-settings` (collapsible panel on My Desk; loads only when opened; add/edit modal; send now; remove). `desk.spec.ts` provides a `DigestService` mock whose `options` and `list` never emit. `ng test --include` needs a `*.spec.ts` glob.

## Chunk 63e: wallboard (2026-10-09)

- `features/wallboard/`: `wallboard.service.ts` (hand-written), `wallboard-view.ts` (pure: screens, captions, totals, leaders, event lines, freshness), `WallboardComponent` (OnPush; signals; three `setInterval`s cleared in `DestroyRef.onDestroy`; `@HostListener('document:keydown')` for the arrow keys). The route sits at the top level of `app.routes.ts`, outside `AppShellComponent`, with `authGuard` only. Specs use `vi.useFakeTimers()`; reset the TestBed between two `create()` calls in one test.

## Chunk 63f: compare candidates (2026-10-09)

- **Four candidates and the printable form (2026-10-11):** `MAX_COMPARE` is 4 (hint "Compare needs 2 to 4 cards."). The table scrolls sideways (`min-width` from the column count) with a sticky label column. The dialog's Print button calls `window.print()`; the component listens to the window's `beforeprint`/`afterprint` (so Ctrl+P works too): it puts `compare-printing` on `<body>` and writes a landscape `@page` style tag (`#compare-print-page-style`), and removes both afterwards and on destroy. The global `@media print` rules for `body.compare-printing` are in `styles.scss` (hide everything but `.compare-print-area`, lift it out of the modal and scroll containers). Print-only markup (`.compare__print-only`: title, date, an empty Decision row, ruled notes lines) is `display: none` on screen. Black borders, wrapped text, no buttons on paper. Rates appear only if the server sent them (ViewRates). Not checked in a real browser or print preview.
- `features/board/compare-dialog/`: `compare-view.ts` (pure rows and words, `compareCheck` for the button), `CompareDialogComponent` (inline template; one `TicketService.compare` call). `board.ts` has `compareCheck` / `compareOpen`; the Compare button and its hint are in the bulk bar in `board.html`.

## Wallboard kiosk (2026-10-11)

- Public route `wallboard/:tenantSlug` (unguarded, same `WallboardComponent`). The token is read from the URL fragment (`features/wallboard/kiosk-link.ts`, key `k`), so it is never sent to a server and survives a TV reload; it goes out as the `X-Kiosk-Token` header. A 404 or missing token shows the revoked alert and stops polling; the Back to My Desk link is hidden.
- `features/admin/company/kiosk-panel/` (`app-kiosk-panel`): Generate, Regenerate and Revoke; confirm only on Regenerate and Revoke; the link is shown once with Copy.

## Chunk 64a (2026-10-29): Owner tab

- `AnalyticsTab` has `'owner'` (label "Owner", after Time to fill; Spread stays last). `?tab=` is read once in the constructor (ignored if the tab is not offered, such as `spread` without ViewRates) and written back with `replaceUrl` and `queryParamsHandling: 'merge'`; the Reports tab writes `tab: null`. Any spec that lists every Analytics tab (aria-selected, tabindex, button index) needs a column for Owner; with ViewRates Spread moved from index 8 to 9.
- `features/analytics/owner/`: `owner-model.ts` (pure: chart layouts, summary sentences, notes, tables, week readouts; reuses `dollars` from the spread model), `booked-gp-chart/` (stacked areas: Contracted solid, Upside hatched, dashed Expected line that breaks where a week has no figure) and `heads-chart/` (past solid with filled markers, ahead dashed with hollow markers, Today marker via `<g appGoalLine>`), `owner-tab` (card 1 only with ViewRates; 13/26 week toggle; stale-response guard per card; CSV: `booked-gp` with `Weeks`, `heads-on-billing` with `From`/`To` taken from the returned report). Charts are one tab stop with arrows/Home/End/Escape and an aria-live readout. When heads are suppressed the chart is replaced by the count and the reason.
- Desk: `bookedGpTile` ("GP booked, next N weeks", `data-testid="desk-tile-booked-gp"`). kpi-tile's `link` input takes a path only; use `linkParams` for the query string (`/analytics?tab=owner`). Digest settings: `BookedGp` behaves like Spread through `isMoneySection()`.
- Test notes: `<g appGoalLine>` needs `GoalLineComponent` in the host's `imports`; to test `?tab=` provide an `ActivatedRoute` stub and spy on the real `Router.navigate` (a mocked Router breaks RouterLink in children); `ExportParams` values may be numbers and undefined values are dropped.
- Needs a visual check: hatch contrast and `--chart-series-3/4` in light and dark, Today label position, x-axis density at 26 and 39 weeks, phone scrolling of the wide chart.


## Chunk 65a (2026-10-29): client scorecards

- `features/clients/client-scorecard/` (`app-client-scorecard`: tile strip above the Summary cards, sparklines, "All figures" table, CSV) with a pure `client-scorecard-model.ts` and a shared `client-scorecard-fixtures.ts` (a plain module used by three specs); `features/clients/client-scorecards/` (the list's Scorecards table: header sort, agency `tfoot` row, "N 12" under each value, 13 columns scroll inside a focusable region). The client list loads scorecards through `Injector.get(AnalyticsService)` on first use so existing list specs never need the analytics client; the toggle and the 30/90/180 chips show only with ViewAnalytics. `ClientService.scorecard(id, from?, to?)`.
- Without ViewRates the money figures are dropped from tiles, table and list columns (never shown as "<5"). Sparkline text: pass a plural noun and week-START labels (`describeSparkline` always says "number of <noun>" and "week of <label>"); share trends are scaled to whole percents. The generated `trend` type is `Array<number>` but the server sends nulls; the model accepts `(number | null)[]`.
- Team tab: "Speed to submit" column after Submit to interview; a suppressed row's colspan is steps + 1; "1.4 days", "<5" or "—". Adding the required `speedToSubmitCount` to the generated type broke inline row literals in two specs.
- Specs for components that inject `AnalyticsService` lazily provide `{ provide: AnalyticsService, useValue: { apiV1AnalyticsClientScorecardsGet } }`. `@let` works in templates.
- Needs a visual check: strip layout and long captions, sparklines, dark theme, the Scorecards table scroll and focus rings, the Team column, both CSV buttons.


## Chunk 65b (2026-10-29): quadrant and treemap on the Owner tab

- Shared charts: `shared/components/charts/quadrant-model.ts` + `quadrant-chart/` and `treemap-model.ts` + `treemap/` (pure layout models, deterministic squarified layout in server order). Owner sections: `owner/client-quadrant/` (reads the 65a `analytics/client-scorecards` list; x = SubmittalsPerStart, y = GpPerStart, or StartCount in volume mode when the viewer lacks ViewRates or the server says `canViewRates` false; bubble = activeHeads; dividers at the median of the PLOTTED clients; a value equal to the median counts as HIGH on that axis, stated in the summary and the SVG `<desc>`; the No-client row is listed as left out but not counted in the "plots N of M" denominator; quadrant marks differ in shape) and `owner/gp-treemap/` (`analytics/gp-concentration`, ViewRates only and not even requested without it; folded "Other" nodes hatched; labels only when they fit; nodes with GP <= 0 cannot be drawn: counted in a note, kept in the table).
- `OwnerTabComponent` owns both loads (request-id stale guards) and a shared 30/90/180-day range (`SCORECARD_PRESETS`); the section components are presentational. Any spec that mounts it (`analytics.spec.ts`, `owner-tab.spec.ts`) needs `apiV1AnalyticsClientScorecardsGet` and `apiV1AnalyticsGpConcentrationGet` in its `AnalyticsService` mock.
- Gotchas: a CSS class `fill` overrides the SVG `fill` attribute, so hatch fills must not also be set by a class; a transparent hit rect on top of the chart swallows pointer events: hit-test by coordinates; `TestBed.configureTestingModule` cannot be called twice in one test. Valid hint guide ids for these cards: `ins-clients`, `ins-spread`.
- Needs a visual check: bubble label overlap, treemap label fit, hatch contrast and series colours in dark mode, 36rem minimum width scrolling on a phone, focus rings; after a re-seed that the three Cedar Grove clients land in three quadrants.


## Chunk 66a (2026-10-29): supply vs demand on the Demand tab

- `features/analytics/demand/supply-demand-report.ts/.html/.scss` (`app-supply-demand-report`, the third card of `demand-report`), `supply-demand-model.ts` (pure mapping), `supply-demand-fixtures.ts`. Anything that embeds it (via `demand-report`: `analytics.spec.ts`, `demand-report.spec.ts`) needs an `AuthService` stub and `apiV1AnalyticsSupplyDemandGet` on the `AnalyticsService` stub.
- Heat grid is extended additively (`scale: 'diverging'`, `grandTotalText`, `legendOverride`; cell `tone`, `text`, `ariaLabel`, `selectable`; row/column `totalText`): `HeatCell.selectable` decides clicks and `aria-disabled` (no longer derived from `value`, default `value > 0`). Surplus = blue + diagonal lines, unmet = orange + dots, strong = denser, balanced = heavy border, catch-all (`NotCompared`) plain. Cells print the gap (`+7`, `-3`, `0`, `<5`); totals print `people / openings`. The grid hides columns with no supply and no demand (licence-only columns); the bench-coverage map uses `licensedSupply` for them (`buildGapMap` and withheld support in `buildCountMap`, tile marks S / U / = / `<5`, withheld states drawn dashed and not clickable).
- Candidate list: `CandidateService.list/listAllMatching` take a trailing `bench` options object; the page reads `availableWithinDays`, `specialty`, `benchState` ONCE at construction (an out-of-range day count drops the whole filter, a bad state only itself, specialty cut to 80) and shows a banner in words with "Show all candidates", which also strips the params (reset the signal AND navigate with the params set to null, `replaceUrl`). The export forwards them.
- Needs a visual check: pattern contrast and focus ring in light/dark, gap-map marks, grid column widths with "people / openings" totals, the detail line and its links, the candidate-list banner.


## Chunk 66b (2026-10-29): licence reach and privilege compacts

- `features/jobs/licence-reach/` (`app-licence-reach`: mounted under the cards of `JobSummaryDialogComponent` only with `ViewCandidates`; no request without it) with `licence-reach-model.ts`, `licence-reach-fixtures.ts`; `JobService.licenceReach(id)` is a hand-written GET like `summary`. The bar is a small dedicated CSS layout (not `stacked-bar-model`, which is vertical); four segments differ by pattern, letter and slot (solid/L, grid/P, stripes/E, dots/N), the bar is `aria-hidden`, the visible sentence is `aria-live="polite"` and drops zero parts; each segment is a real `<button>` with `aria-expanded`/`aria-controls`, disabled at 0; names link to `/candidates/:id` with the reason text and an "In this job's pipeline" chip; a capped list says "Showing the first N of M"; a table sits in a `<details>` with the compacts' provenance. Hint guide id `ins-licence`.
- Licence map: `LicenceMapState` has `compactKey` and `warning` and a new tile style `'privilege'` (cross-hatch, mark `P`, `P!` with a warning, tile label "compact privilege (PT)"); only the privilege's own state is painted; rank single, then compact, then privilege, expired after valid; the legend has 5 lines. `describeCompact(c)` in `us-state-map-model.ts` builds one provenance line per compact (name, kind, "list written on ...", "checked against its source on ..." or "not yet checked against its source", URL); the candidate licence map lists only the compacts behind one of the person's states and falls back to the old NLC-only sentence when an older server sends no `compacts`.
- Any spec that fixtures `CandidateLicenceStatesModel` needs `compacts: []` (licence-map, credentials; candidate-profile's fixture is untyped). `.visually-hidden` is defined per feature scss, not globally. In a spec `textContent` of a `<th>` followed by a `<td>` has no whitespace: assert on cells.
- Needs a visual check: bar patterns (grid, stripes, dots) in light/dark and a narrow segment with a small count; expand/collapse by keyboard; name links navigating and closing the dialog; the privilege tile and provenance list; the `P!` tile, label and table row.

## Chunk 67a (2026-10-29)

- Owner tab: `features/analytics/owner/fall-offs/` (`fall-offs-model.ts` pure mapper, self-loading `<app-fall-offs-report>` after the client cards, own trailing-12-month range). Shared `sparkline` accepts `null` gaps plus `period`/`summary`; `kpi-tile` has `seriesPeriod`/`seriesSummary`.
- End/cancel dialog: required "Who called it off?" fieldset and reason select; panel shows "Called off by". Timeline: `TimelinePattern = BarPattern | 'hollow'`, "Show cancelled" via `filterCancelled()`. Admin: `features/admin/cancellation-reasons/` (nav item next to Offer decline reasons).
- Browser checks still to do: radios/select layout and required errors, hollow dashed bars and legend in light/dark, Show cancelled, sparkline gaps, group select, bar-press filter, both CSV downloads, admin add/rename/retire.

## Chunk 67b-1 (2026-10-29)

- `features/assignments/assignment-evaluation/` (inline card on the assignment panel for Active/Completed; DNR fieldset only with `Permission.ManageDoNotReturn`, otherwise a read-only line; a save re-sends the stored DNR unchanged). Board pill `'do-not-return'` (danger, always first, outside the company's pill selection, label parsed from the server message). Candidate profile rating line + DNR chips; ending-soon notes; Owner-tab `evaluations/` after Fall-offs.
- Browser checks still to do: see PROGRESS.md "Chunk 67b-1".

## Chunk 67c (2026-10-29)

- Owner tab: `features/analytics/owner/retention/` (cohort triangle in `app-heat-grid` non-interactive; `HeatGridInput.blankMissing` leaves absent cells blank, `noTotals` hides totals; Table/Grid toggle only sets `[hidden]`; redeploy tile + by-recruiter/by-specialty table; top clinicians table with candidate links). CSV buttons send only the report key (server defaults).
- Browser checks still to do: see PROGRESS.md "Chunk 67c".

## Chunk 68a (2026-10-29)

- `shared/utils/home-distance.ts` (wording for "about N mi", "same ZIP", ticket line statuses). Candidate profile "Home location" block (EditCandidates edits; 422 shown inline), resume prompt row, facility ZIP hint (`hasPoint`), company "Local radius (miles)" (Off = null), ticket header line, compare rows. Browser checks still to do: see PROGRESS.md "Chunk 68a".

## Chunk 68b (2026-10-29)

- `shared/components/us-map/` (`us-map-model.ts`, `us-atlas.service.ts`, `us-map.ts/html/scss`, `us-map.testing.ts` with `provideUsAtlasStub()` for specs that render it). The outline is `public/geo/states-albers-10m.json` (us-atlas 3.0.1), fetched at runtime and cached; the service returns precomputed path strings. Optional `dots`, `rings`, `arcs`, `focus`, `showGridToggle`, `dotSelected` are for 68c/68d. `us-state-map` stays (the Grid view and the fallback). Specs that render a caller of `app-us-map` must add `provideUsAtlasStub()`. d3-geo and topojson-client are only imported by the lazy map code: check `ng build` after any change that imports them elsewhere (initial total was 502.22 kB).
- Browser checks still to do: see PROGRESS.md "Chunk 68b".

## Chunk 68c (2026-10-29)

- `shared/utils/within-miles-filter.ts` (value grammar, operator labels, `describeWithinMiles`, `FILTER_FIELD_LABELS: Record<FilterFieldConstants, string>`), `shared/utils/home-distance.ts` (`localChipText`, nearby wording, `nearSearchErrorMessage`), `features/jobs/nearby-candidates/` (job Summary section; `facilityId` input from the job list), candidate list "Near" fieldset (URL `nearFacilityId`/`nearZip` + `withinMiles`), Local chip in the ticket header and the offer. New UI strings must stay free of tax wording (spec-scanned). Browser checks still to do: see PROGRESS.md "Chunk 68c".

## Chunk 68d (2026-10-29)

- `features/analytics/owner/placement-map/` (pure `placement-map-model.ts` reused by the wallboard, self-loading `placement-map-report`, `placement-legend`), wallboard `map` screen (`SCREENS` now 5: `mapDots`, `mapLayout`, `mapLines`, `mapUnmappedText`, `mapHeadlines`, `mapSpoken` in `wallboard-view.ts`). The wallboard map must never show money (spec'd). Browser checks still to do: see PROGRESS.md "Chunk 68d".

## Chunk 64b (2026-10-29)

- Queue "Not clear to start" (`queue-view.ts`), desk tile `clearToStartTile`, Owner card "Starts not clear" (`owner/clear-to-start.service.ts`, table only), radar `gpAtRiskLine`/GP column. `READINESS_REASON_TEXT` in `card-pills.ts` is exported and reused. Browser checks still to do: see PROGRESS.md "Chunk 64b".

## Chunk 69 (2026-10-29)

- `features/analytics/yield/source-roi-*` (card, bars, model), `features/admin/source-spend/` (page; `SourceSpendAdminService` wraps the generated service), `GridColumn.editValue` in the data grid (seeds the editor with a plain number when `value` is formatted). A spec rendering the Yield tab needs `AuthService` and `provideRouter([])` and an `apiV1AnalyticsSourceRoiGet` stub. Browser checks still to do: see PROGRESS.md "Chunk 69".

## Chunk 70 (2026-10-29)

- `features/analytics/owner/file-completeness/` (model, trend chart, card, role setup panel); company switch `showHcssMeasureIds` in `admin/company`. Rates are fractions: show whole percents, `<5` for withheld, a dash for none. Browser checks still to do: see PROGRESS.md "Chunk 70".
