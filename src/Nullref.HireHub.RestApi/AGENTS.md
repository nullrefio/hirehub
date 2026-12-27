

## Pipeline endpoints and the stage-move rename (2026-09-21)

**New `PipelineController`** — reads gated on `ViewKanbanBoard` (the board cannot render columns
without them), writes on the new `ManagePipelines`, which only the Admin role is seeded with.

**Breaking change:** `PATCH /api/v1/tickets/{id}/status` with `{ status }` is now
`PATCH /api/v1/tickets/{id}/stage` with `{ stageId, note }`. Renamed rather than kept as an alias
because the old body carried an enum that no longer exists, and because every stage change must
go through the one path that writes history.

**New:** `GET /tickets/{id}/history` (`ViewCandidates`), `GET /jobs/{id}` and
`POST /jobs/{id}/events` + `GET /jobs/{id}/history` (`ManageJobs` / `ViewKanbanBoard`).

The existing deliberate exceptions are untouched: `HasPermissionSkipValidateAttribute` on
`AuthController.Login`, and the intentionally ungated `GET /api/v1/users/me`.

## Chunk 2 — `[HasJobPermission]`, `[HasJobListPermission]`, `/jobs/{jobId}/actors` (2026-09-21)

**Two new filter attributes alongside `[HasPermission]`** (`Attributes/HasPermissionAttribute.cs`),
both falling back to `IJobAuthorizationService` instead of forbidding outright when the caller
lacks the tenant-wide permission:

- **`[HasJobPermission(permission, resource, routeParam = "id")]`** — for a single-resource
  action with a route id naming a `Job` or a `Ticket` (`resource: JobResourceKind.Job` /
  `.Ticket`). Used on `JobController.Get`/`GetHistory` and `TicketController.Get`/`MoveStage`/
  `GetHistory`.
- **`[HasJobListPermission(permission)]`** — for a list-shaped action with no single resource id
  (`GetBoard`, `List`). Only decides whether the caller may reach the endpoint at all (tenant-wide
  permission, or at least one job-scoped grant implying it somewhere); the actual per-job
  filtering of returned rows happens in `TicketVisibility` (`Services.Core/Features/Ticket/Utilities`, called by `TicketService.ApplyVisibility`; it was a private method of `TicketService` before Chunk 52a), not here. Used on
  `TicketController.GetBoard`/`GetBoardSignals`/`List`.

Plain `[HasPermission]` stays on everything else, including `JobController.List` (confidentiality
narrowing happens inside `JobService.List` itself, not at the controller) and
`TicketController.Create`/`Update`/`Delete` (see the known gap in `Services.Core/AGENTS.md` — no
route `{id}` exists yet to resolve a job scope before the body binds).

**New endpoints on `JobController`, all `[HasPermission(ManageJobs)]`:**
`GET /jobs/{id}/actors`, `POST /jobs/{id}/actors`, `DELETE /jobs/{id}/actors/{actorId}` —
list/grant/revoke a `JobRoleActor` row. `POST` is idempotent: granting the same
`(jobId, jobRole, userId)` twice returns the existing row rather than erroring.

## Chunk 3 — `[HasAudited]`, `DemographicController`, `AuditController` (2026-09-21)

**New `Attributes/HasAuditedAttribute.cs`** (`[HasAudited]` / `AuditActionFilter`) — writes one
`AuditEntry` row for a controller action **after** it runs, only on success
(TIER0-CHUNK3-SPEC.md §7). It does not gate access itself: **always place
`[HasPermission]`/`[HasJobPermission]` before `[HasAudited]`** on an action (ASP.NET Core runs
same-`Order` action filters in attribute declaration order) so a rejected request short-circuits
before this filter's body ever runs — the filter's own doc comment says this explicitly, and it's
load-bearing, not stylistic: getting the order backwards would mean a denied request still
writes an audit row claiming success. `subjectId` resolves from the route (`routeParam`, default
`"id"`) for a single-resource action; pass `routeParam: null` for a list/collection action and
the entry is written with `SubjectId = Guid.Empty`, recording "a list search happened" once, not
once per returned row. Used on `CandidateController.List` (`routeParam: null`) and `.Get`.

**New `Controllers/DemographicController.cs`** — `POST /demographics/{candidateId}/submit`,
`POST /demographics/{candidateId}/decline`, `GET /demographics/aggregates`. `Submit`/`Decline`
are gated `[HasPermission(EditCandidates)]` — **an explicit placeholder, not a real decision**:
there is no candidate-facing authentication in this codebase yet (that's a later chunk per
FEATURES.md's candidate-portal scope), so there is currently no "is this the candidate
themselves" check to gate on. `Aggregates` is gated `[HasPermission(ViewDemographicAggregates)]`.
None of the three actions carry `[HasAudited]` — `DemographicDataService` itself logs every call
(see `Services.Core/AGENTS.md`), so adding the filter too would double-audit.

**New `Controllers/AuditController.cs`** — single `GET /audit` search action, gated
`[HasPermission(ViewAuditLog)]`, calling `IAuditService.Search`. Deliberately not itself audited
(auditing who searched the audit log is a real, reasonable future requirement, but
TIER0-CHUNK3-SPEC.md scoped audit coverage to Candidate/CandidateDemographic only this chunk —
see that spec's §0).

**`Middleware/UserContextMiddleware.cs`** now also sets `userContext.RequestId =
context.TraceIdentifier` and `userContext.IpAddress =
context.Connection.RemoteIpAddress?.ToString()`, unconditionally (regardless of auth state) —
these exist purely so `Services.Core`'s `AuditService` can read them off
`IUserContextService` without this project's ASP.NET Core dependency leaking into that one (see
`Infrastructure/AGENTS.md`).

**`Nullref.HireHub.Hosting/DataContexts/DataContextRegistration.cs`** now also registers
`DbContextOptions<DemographicDataContextType>` — as a **singleton**, deliberately unlike
`AdminDataContextType`'s scoped registration, because `DemographicDataService` builds its own
context instance per call from these options rather than taking an injected context (see
`Services.Core/AGENTS.md`).

**Known gap, not closed this chunk:** there is no test project for this layer at all (no
`WebsiteApi.Tests`-equivalent — `src/AGENTS.md`'s "Known gaps" section already named this before
Chunk 3), so `[HasAudited]`'s filter ordering, `HasPermission`-then-`HasAudited` interaction, and
every controller's actual HTTP behavior are unverified beyond a build check. This chunk made the
gap more consequential than before (a filter-ordering mistake here would silently mis-audit
requests), so a minimal controller/integration test harness is worth prioritizing before this
pattern is applied to more controllers.

## Chunk 4 — Opening/recruiter/source routes on `JobController`/`CandidateController` (2026-09-21)

**New `JobController` routes, all nested under the existing job-scoped `/jobs/{id}/...` shape**
(same pattern `TIER0-CHUNK2-SPEC.md`'s `/jobs/{id}/actors` set): `GET/POST /jobs/{id}/openings`,
`POST /jobs/{id}/openings/{openingId}/approve`, `.../reject`, `.../close`,
`GET /jobs/{id}/recruiter-history`, `PUT /jobs/{id}/recruiter`. `ListOpenings` uses plain
`[HasPermission(ManageJobs)]`, **not** `[HasJobListPermission]` — matching the existing
`ListActors` precedent on the same controller (a list with no single-resource id, gated by a
permission that has no job-scoped-grant fallback concept in the first place; `JobRoleActor`
grants only ever unlock `ViewCandidates`-style permissions, never `ManageJobs`). `Approve`/
`RejectOpening` are gated by the new `ApproveOpenings` permission; every other Opening action
stays on `ManageJobs`.

**New `CandidateController` routes:** `GET /candidates/{id}/source-history`
(`ViewCandidates`), `PUT /candidates/{id}/source` (`EditCandidates`). Neither carries
`[HasAudited]` — audit coverage this repo has stays scoped to `Candidate`/`CandidateDemographic`
reads and writes per `TIER0-CHUNK3-SPEC.md` §0, and these routes don't touch either in a new way
(`SetSource` mutates the same `Candidate` row `Update` already does, unaudited-by-filter the same
way).

**`CompanyController` gets no new routes** — its existing `GET`/`PUT /company` now carries the
two new `RequireOpeningsForJobs`/`RequireOpeningsForHires` fields via the extended
`CompanyModel`/`UpdateCompanyModel`, still behind the pre-existing `ManageCompanySettings` gate.

**Known gap, not closed this chunk:** same underlying gap `src/AGENTS.md`'s "Known gaps" section
already names — no `WebsiteApi.Tests`-equivalent controller/integration test project, so every
new route above is verified only at the service layer (`Services.Core.Tests`), not through actual
HTTP routing/model-binding.

## Chunk 5 — `SavedViewController` (2026-09-21)

**New `SavedViewController`** (`/saved-views`, TIER0-CHUNK5-SPEC.md §9) — every action carries
`[HasPermissionSkipValidate]`, not `[HasPermission(...)]`, and that's a deliberate choice, not an
oversight: a `SavedView` isn't gated by `PermissionConstants` at all (spec §0 Decision 7 — every
authenticated user may create/list/apply their own and any tenant-shared view; ownership inside
`SavedViewService` is the whole access-control story for `Update`/`Delete`).
`[HasPermissionSkipValidate]` exists specifically so an action can opt out of the repo-wide
"every controller action must carry `[HasPermission]`" validation (CONVENTIONS.md §9) without
silently failing that check — same precedent as `UserAccountController.Me`. Relies entirely on
`UserFederationMiddleware`/`UserContextMiddleware` populating `UserContextService.UserId` for
every authenticated request, permission or not.

`TicketController`'s existing list action needed no route change — `FilterAst`/`SavedViewId` are
just new optional members of the `TicketListQueryModel` it already binds.


## Chunk 6 — `PublicTenantResolutionMiddleware`, `PublicCareerSiteController`, real rate limiting (2026-09-21)

**New `Middleware/PublicTenantResolutionMiddleware.cs`** — the anonymous-request equivalent of
what `UserFederationMiddleware`/`TenantIdContextMiddleware` do for an authenticated one. Scoped
only to requests under `/api/v1/public` (`RoutePrefix` constant): takes the first path segment
after that prefix as a tenant `Slug`, looks it up in the Admin DB (`AsNoTracking`, `IsCreated`
tenants only), and sets `IUserContextService.TenantId` from it — nothing else. A slug that
doesn't resolve to a real, created tenant 404s immediately, before the request ever reaches a
controller. Placed between `app.UseTenantIdContext()` and `app.UseUserContext()` in `Program.cs`
(same relative position the JWT path's tenant-resolution step occupies) — this is exactly the
mechanism that makes `PublicCareerSiteService` (`Services.Core/AGENTS.md`) work with plain
`ServiceBase`/`TenantContext` access and no special-cased explicit-`tenantId` parameters.

**New `Controllers/PublicCareerSiteController.cs`** (`/api/v1/public/{tenantSlug}/...`) — four
actions: `GET jobs`, `GET jobs/{jobId}`, `GET company`, `GET feed.xml` (returned as
`application/xml`). Carries **both** `[AllowAnonymous]` and `[HasPermissionSkipValidate]`
together, for two different reasons, not redundantly: `[AllowAnonymous]` is what actually lets
the request through ASP.NET Core's auth pipeline with no JWT at all; `[HasPermissionSkipValidate]`
is what lets it opt out of CONVENTIONS.md §9's repo-wide "every controller action must carry
`[HasPermission]`" build-time check, the same precedent `UserAccountController.Me` and
`SavedViewController` already established. Also carries
`[EnableRateLimiting("public-career-site")]` at the controller level.

**`GetJob` has a local `try/catch (EntityNotFoundException) → NotFound()`** around
`publicCareerSiteService.GetJob(jobId)` — a scoped workaround, not a fix, for the systemic gap
`src/AGENTS.md`'s Known Gaps section now documents: this project has **no global exception-to-
HTTP-status mapping at all**, so `ThrowIfNotFound()`'s exception would otherwise surface as an
unhandled-exception 500 here exactly like it would on every other controller that relies on the
same pattern (`JobController`, `TicketController`, `SavedViewController`, …). **The first draft of
this catch caught the wrong type** (`KeyNotFoundException`, the plausible-looking BCL type) —
`ThrowIfNotFound()` (`Nullref.Common.ModelBases`) actually throws `Nullref.Common.ModelBases.
Exceptions.EntityNotFoundException`, which a real `dotnet test` run caught this chunk (the
original catch silently never fired, so `GetJob` would have 500'd on every not-found case). Fixed
in both the controller and `PublicCareerSiteServiceTests`. Don't copy this local catch onto new
actions as if it were the established convention — it's a stopgap for one new anonymous endpoint,
and the real fix (exception-handling middleware or a `ProblemDetails`-mapping filter) is a
cross-cutting change out of this chunk's scope.

**Real rate limiting was built, correcting the spec's Decision 12** (which claimed no
rate-limiting package existed in this repo and flagged the concern rather than building it) — a
new `"public-career-site"` fixed-window policy (`PermitLimit: 60`, `Window: 1 minute`,
`QueueLimit: 0`; **since Chunk 49a partitioned per client IP** via `AddPolicy`/`RateLimitPartition`, because the careers widget puts these reads on customers' pages and one global window would let one busy page lock out every career site) added inside the existing `AddRateLimiter` call in `Program.cs`, alongside the
pre-existing `"tenant-creation"` policy this repo already had before this chunk.
`appsettings.json` gained `"PublicSiteBaseUrl": ""` for `PublicCareerSiteService.GetFeedXml` to
build absolute job URLs from.

**No routes were added for the "Apply" flow** — `TIER0-CHUNK6-SPEC.md` scoped this chunk to
read-only publishing plus the feed; the application flow is Chunk 7.

**Known gap, not closed this chunk:** same underlying issue as the exception-handling gap above,
generalized — this project still has no `WebsiteApi.Tests`-equivalent controller/integration test
project, so every new route above (and `PublicTenantResolutionMiddleware`'s 404-on-unknown-slug
behavior) is verified only at the service layer (`Services.Core.Tests`), not through actual HTTP
routing/middleware ordering.

## Chunk 7 — `PublicApplicationController`, `"public-application"` rate limiting, this codebase's first file upload (2026-09-21)

**New `PublicApplicationController.cs`** (`/api/v1/public/{tenantSlug}/jobs/{jobId:guid}`) —
`GET questions`, `POST resume`, `POST apply`, `POST funnel-events`. Same combined-attribute
pattern `PublicCareerSiteController` established in Chunk 6: `[AllowAnonymous]` (no JWT at all)
+ `[HasPermissionSkipValidate]` (opts out of CONVENTIONS.md §9's repo-wide "every action needs
`[HasPermission]`" check, deliberately, not silently) + `[EnableRateLimiting("public-application")]`
at the controller level. `GetQuestions`/`Apply` each carry the same local
`try/catch (EntityNotFoundException) → NotFound()` workaround `PublicCareerSiteController.GetJob`
already uses — the systemic "no global exception-to-HTTP mapping" gap (`src/AGENTS.md` Known
Gaps) is still open, not fixed by this chunk.

**This chunk's resume upload is this codebase's first file upload, full stop** — confirmed by
grepping the whole solution for `IFormFile`/`multipart` before writing any of this (TIER0-CHUNK7-
SPEC.md §2): there was no existing convention for size limits, content-type allow-lists, or
`[RequestSizeLimit]`/Kestrel body-size configuration to follow. The 10 MB cap and the
`application/pdf`/`application/msword`/
`application/vnd.openxmlformats-officedocument.wordprocessingml.document` allow-list
(`PublicApplicationController.AllowedResumeContentTypes`) are this chunk's **own new precedent**,
not inherited from anywhere — a future controller adding its own file upload should not assume
these numbers carry more history than they actually do. `UploadResume` validates length and
content type itself (belt-and-suspenders alongside `[RequestSizeLimit(10_485_760)]`, which only
caps the request body, not the specific field) before ever calling
`IResumeStorageService.Store`, returning a `UploadResumeResponse { ResumeStorageKey, ResumeFileName }`
the Angular form is expected to carry into its later `POST apply` call
(`SubmitApplicationModel.ResumeStorageKey`/`ResumeFileName`).

**New `JobController` actions**, all `[HasPermission(ManageJobs)]`, nested under the existing
`/jobs/{id}/...` shape (`/actors`/`/openings` precedent from Chunks 2/4): `GET`, `POST`,
`DELETE .../{jobCustomFieldId}`, `PUT .../reorder` under `/jobs/{id}/questions`. Plain
`[HasPermission]`, not `[HasJobPermission]` — same reasoning `ListActors`/`ListOpenings` already
established: `ManageJobs` has no job-scoped-grant fallback concept (`JobRoleActor` grants only
ever unlock `ViewCandidates`-style permissions).

**New `CandidateController.GetResume`** (`[HasPermission(ViewCandidates)]`) — the only
authenticated path that ever calls `IResumeStorageService.Read`; there is no public resume-read
path anywhere (Decision 7). 404s cleanly, not a 500, both when `Candidate.ResumeUrl` is null/empty
and when `IResumeStorageService.Read` itself returns `null` (an unresolvable/missing-on-disk key)
— placeholder storage per Decision 7 means a future migration to real cloud storage only touches
`LocalDiskResumeStorageService`'s implementation, never this action's shape.

**New `"public-application"` rate-limit policy in `Program.cs`**, confirmed to match this repo's
existing partitioning style before being added: both `"tenant-creation"` and
`"public-career-site"` use `AddFixedWindowLimiter` with no `PartitionedRateLimiter` anywhere in
the solution — i.e. the global default partition, not per-IP. `"public-application"` matches that
exact shape (`PermitLimit: 10`, `Window: 1 minute`, `QueueLimit: 0`) rather than introducing a
third partitioning strategy — tighter than Chunk 6's 60/minute read-only `"public-career-site"`
policy because this surface *writes* (`Submit`, resume upload, funnel events) on a fully anonymous
route, a materially different abuse target than a read-only feed. This is still not real bot/
CAPTCHA protection — see `src/AGENTS.md`'s Known Gaps.

**New `appsettings.json` key `"ResumeStoragePath"`** — read by
`LocalDiskResumeStorageService`'s constructor (`Services.Core`, not a `RestApi` ServiceInstaller),
which fails fast with `InvalidOperationException` on an empty/missing value at first use of the
service (per-request, scoped — not literally at process startup, since nothing in `RestApi`
constructs this service eagerly). This is new precedent, not copied convention: the closest
existing "fail fast on missing required config" example in this repo is
`AddHireHubDataContexts`'s `?? throw` on a missing `ConnectionString`, which does run at startup
because context registration is eager — `ResumeStoragePath`'s check is the first one of this
general shape that isn't.

**Known gap, not closed this chunk:** same underlying issue as Chunk 6's — no
`WebsiteApi.Tests`-equivalent controller/integration test project, so `PublicApplicationController`'s
actual HTTP routing/model-binding (including `IFormFile` binding, which has no precedent to have
gotten wrong or right anywhere else in this repo) is verified only at the service layer
(`Services.Core.Tests`), not through a real HTTP request.

## Chunk 8 — `CandidateController` timeline/notes/tags/resume, `PublicApplicationController` autofill (2026-09-21)

**New `CandidateController` actions, all under the existing `/candidates/{id}/...` shape**:
`GET .../timeline` (`ViewCandidates`), `GET .../notes` (`ViewCandidates`), `POST .../notes`
(`EditCandidates`), `POST .../tags` (`EditCandidates`), `DELETE .../tags/{tag}`
(`EditCandidates`), `POST .../resume` (`EditCandidates`, `[RequestSizeLimit
(ResumeUploadConstraints.MaxBytes)]`, `IFormFile`). No new `PermissionConstants` (Decision 13) —
every action reuses the existing `ViewCandidates`/`EditCandidates` pair. None carry `[HasAudited]`
— `CandidateService` itself is the audit boundary here (only `UploadResume` calls
`IAuditService.Log`, per `Services.Core/AGENTS.md`'s Chunk 8 section), same split
`TIER0-CHUNK3-SPEC.md` established for `Create`/`Update`.

**`UploadResume` validates length/content-type itself before calling the service** (belt-and-
suspenders alongside `[RequestSizeLimit]`, which only caps the request body), reusing
`ResumeUploadConstraints.AllowedContentTypes`/`.MaxBytes` — the exact same shared static
`PublicApplicationController`'s own upload action now also uses, so the two allow-lists/size caps
can never drift apart (TIER0-CHUNK8-SPEC.md §2's own verify-first item: grepped
`PublicApplicationController` first, found the values inlined as `private static` members there,
extracted them to `Services.Core/Features/Application/Utilities/ResumeUploadConstraints.cs` rather
than duplicating).

**`PublicApplicationController`'s existing `POST .../resume` action** (TIER0-CHUNK7-SPEC.md §9)
now also constructor-injects `IResumeParsingService` and calls `Parse` right after `Store`
succeeds, adding `ParsedFields` to its existing `UploadResumeResponse` — additive only, no
route/method/existing-field change (Decision 5). Also switched to
`ResumeUploadConstraints.AllowedContentTypes`/`.MaxBytes` in place of its own former
`private static` copies of the same values.

**`Program.cs` gains one new call, `builder.Services.AddDocuparse()`**, alongside the existing
`InstallServicesAllAssemblies` call — registers `Nullref.Docuparse.Parsing.IResumeDocumentParser`
for `ResumeParsingService`'s constructor injection. Confirmed by a real DI-container resolution
test during this chunk's pre-flight (not just a build check) that `AddDocuparse()` actually
registers `IResumeDocumentParser`, not some other shape.

**Known gap, not closed this chunk:** same underlying issue every prior chunk's Known Gaps
section already names — no `WebsiteApi.Tests`-equivalent controller/integration test project, so
every new route above (and the `PublicApplicationController` response change) is verified only at
the service layer (`Services.Core.Tests`), not through a real HTTP request/`IFormFile` binding.

## Chunk 9 — `OutcomeReasonController`, `EmailTemplateController`, `TicketController` email actions (2026-09-21)

**New `OutcomeReasonController`** (`/outcome-reasons`) and **`EmailTemplateController`**
(`/email-templates`) — full CRUD, every action `[HasPermission(ManageOutcomeReasons)]`, the same
plain-`[HasPermission]`-only shape `CustomFieldController` already established (no job-scoping
concept applies to either — these are tenant-wide configuration catalogs, not job-scoped
resources).

**`TicketController` gains two actions**, both nested under the existing `/tickets/{id}/...`
shape: `GET /tickets/{id}/emails` (`[HasJobPermission(ViewCandidates, JobResourceKind.Ticket)]`,
same job-scoped read gate `GetHistory` already uses) and `POST /tickets/{id}/emails`
(`[HasPermission(EditCandidates)]`, plain, not job-scoped — TIER0-CHUNK9-SPEC.md Decision 10
reuses the existing tenant-wide `EditCandidates` for sending rather than adding a third
permission). The controller's constructor grew a second dependency, `ITicketEmailService`,
alongside the existing `ITicketService`.

**Restated, not new, known gap:** the send action's plain `[HasPermission(EditCandidates)]` means
a caller with only a job-scoped `JobRoleActor` grant and no tenant-wide `EditCandidates` cannot
send an email on their own job's tickets yet — the same category of gap this file's Chunk 2
section already documents for `TicketController.Create`/`Update` (no model-binding-time hook to
resolve a job id from before those bodies bind; this chunk's send action does have a route `{id}`,
but Decision 10 explicitly chose to reuse the existing tenant-wide gate rather than build a new
job-scoped path for one action, so the gap persists here by the same spec decision, not by
oversight).

**New `appsettings.json` key `"EmailOutboxPath"`** — read by `LoggingEmailSender`'s constructor
(`Services.Core`, not a `RestApi` ServiceInstaller), same fail-fast-at-first-use posture
`"ResumeStoragePath"` already established in Chunk 7.

No new rate-limit policy — every new action here is an authenticated staff action, same category
as the rest of `TicketController`/`JobController`.


## Chunk 10 — `TicketController`'s interview-scheduling actions, `PublicSchedulingController` (2026-09-21)

`TicketController` gained six actions (TIER0-CHUNK10-SPEC.md §7): `GET`/`POST
/tickets/{id}/interview-panels`, `PUT`/`POST .../interview-panels/{panelId}` (update/cancel), and
the matching `GET`/`POST`/cancel trio for `/tickets/{id}/interview-slot-offers`. The two reads use
`[HasJobPermission(ViewCandidates, JobResourceKind.Ticket)]`, same as `GetHistory`/`GetEmails`;
every write is **plain** `[HasPermission(EditCandidates)]`, restating — not duplicating as a new
gap — the exact known gap `SendEmail`'s own doc comment already states (a caller with only a
job-scoped grant and no tenant-wide `EditCandidates` cannot yet schedule/cancel an interview on
their own job's tickets).

**New `PublicSchedulingController`**
(`/api/v{version}/public/{tenantSlug}/scheduling/{token}`) — copied
`PublicApplicationController`'s exact class-level shape: `[AllowAnonymous]` +
`[HasPermissionSkipValidate]` + `[EnableRateLimiting("public-application")]`, reusing that
existing policy rather than inventing a new one (another anonymous candidate-facing write, same
risk class as resume upload). `GET` returns `PublicInterviewSlotOfferModel`; `POST /select` takes
`SelectInterviewSlotModel` and returns `PublicInterviewConfirmationModel`. Both actions catch
`EntityNotFoundException` and return `404` — the same local workaround
`PublicApplicationController.GetQuestions` already uses, since no global exception-to-HTTP-status
mapping exists anywhere in this project (see this file's own Known Gaps).

No new rate-limit policy, no new `appsettings.json` key this chunk — `NoopCalendarSyncService`
needs no configuration (Decision 7).


## Chunk 11 (scorecards half) — `JobController` scorecard-catalog nesting, `InterviewKitController`, `ScorecardSubmissionController` (2026-09-21)

TIER0-CHUNK11-SPEC.md's scorecards half (offers/e-signature is TIER0-CHUNK11B-SPEC.md, out of
scope here). Three controllers touched/added, split along the same catalog-vs-instance line the
service layer uses (see `Services.Core/AGENTS.md`'s Chunk 11 section for the full service-side
writeup).

**`JobController`** gained nested scorecard-catalog actions under `/jobs/{id}/scorecard/...`:
`GET`/`POST`/`PUT` on the scorecard itself, plus add/update/delete for categories and attributes
(`.../scorecard/categories`, `.../scorecard/categories/{categoryId}/attributes`, etc.), mirroring
the existing `Opening`/`CustomField` nested-action style already in this controller. All of these
are plain `[HasPermission(ManageJobs)]` — scorecard catalog design is a hiring-manager/admin
authoring action, same permission class as the rest of a job's structural setup, not a
candidate-pipeline permission. Note: this file's baseline on disk was LF-encoded before this
chunk (a pre-existing drift from CONVENTIONS.md A7, unrelated to Chunk 11); editing it correctly
normalized the whole file to CRLF per A7, which is why its diff is large (~346 lines) relative to
the actual new code added.

**New `InterviewKitController`** (`/interview-panels/{panelId}/kit`) — `Create`/`Update` are
`[HasPermission(ManageJobs)]` (same authoring-permission class as the scorecard catalog above:
building a kit is job/panel setup, not a per-ticket candidate action). `Get` is the one
interesting case: the natural gate would be `[HasJobPermission(ViewCandidates,
JobResourceKind.Ticket)]` like `TicketController`'s ticket-scoped reads, but `JobResourceKind`
only has `Job`/`Ticket` cases — there is no `Panel` case, and the action only has a `panelId` in
its route, not a `ticketId`. Rather than add a `Panel` case to `JobResourceKind` (a change with a
wider blast radius, touching `IJobAuthorizationService` and every existing `[HasJobPermission]`
call site, that felt out of proportion to one read action), this chunk added
`IInterviewKitService.GetTicketIdForPanel(Guid panelId)` and does the permission check manually
inside the action: resolve the panel's ticket id, then call
`jobAuthorizationService.HasResourcePermission(callerId, ticketId, JobResourceKind.Ticket,
ViewCandidates)` and `Forbid()` on failure. This is documented on the controller's class doc
comment as a deliberate workaround, in the same spirit as the spec's own explicit allowance (see
below) for a manual in-action check when the attribute-based gate can't express what's needed —
not a spec/codebase contradiction requiring escalation.

**New `ScorecardSubmissionController`** (`/interview-kits/{kitId}/submissions`) — `GetMine`,
`CreateOrUpdateMine` (`PUT mine`), `SubmitMine` (`POST mine/submit`) are all plain
`[HasPermission(SubmitScorecard)]` (a caller submits only their own scorecard; the service layer's
`CreateOrUpdateMine` separately verifies panel participation via `InterviewPanelParticipant` —
permission and participation are two different checks by design). `List` is the one action the
spec (§7) flagged as possibly needing a manual OR-check between `SubmitScorecard` (participant
can always see their own row) and `ViewScorecards` (tenant-wide bypass, Decision 6). That turned
out not to be necessary: reading `HasPermissionAttribute`'s actual source shows its constructor
already takes `params PermissionConstants[] permissions`, and `CheckPermissionFilter`'s filter
logic is `_permissions.Any(effectivePermissions.Contains)` — i.e. the attribute already implements
OR-across-multiple-permissions natively. So `List` is simply
`[HasPermission(PermissionConstants.SubmitScorecard, PermissionConstants.ViewScorecards)]`, and
the actual own-row-vs-everyone visibility split (Decision 6's gate) is enforced inside
`ScorecardSubmissionService.List`, not in the attribute — the attribute only gates "is this caller
any kind of scorecard participant at all," which is exactly what's needed since a caller with
neither permission has no legitimate reason to call this endpoint. This is documented on the
controller's class doc comment so a future chunk doesn't re-litigate whether `[HasPermission]`
supports OR (it does).

No new `appsettings.json` keys, no new rate-limit policies this chunk — every new action here is
an authenticated staff action, same category as the rest of `TicketController`/`JobController`.


## Chunk 11B — offer actions, two new catalog controllers, `PublicOfferController` (2026-09-21)

`TicketController` gained eight offer actions (TIER0-CHUNK11B-SPEC.md §7):
`GET/POST /tickets/{id}/offers`, `GET/PUT /tickets/{id}/offers/{offerId}`,
`POST .../submit|approve|reject|extend|rescind`. Unlike Chunk 9/10's ticket actions (which had no
dedicated permission and fell back to `EditCandidates`), this surface uses the two new dedicated
permissions directly, per the spec's own instruction: `GetOffers`/`GetOffer` stay
`[HasJobPermission(ViewCandidates, JobResourceKind.Ticket)]` (same job-scoped read gate every
other ticket sub-resource list/get uses); `Create`/`Update`/`SubmitForApproval`/`Extend`/`Rescind`
are `[HasPermission(ExtendOffer)]`; `Approve`/`Reject` are `[HasPermission(ApproveOffer)]` —
plain tenant-wide checks, not job-scoped, matching how `CreateInterviewPanel` etc. already do it
on this same controller (a job-scoped `JobRoleActor` grant for either new permission is a known,
restated gap, not a new one).

New `OfferLetterTemplateController` (`/offer-letter-templates`) and `OfferDeclineReasonController`
(`/offer-decline-reasons`) — full CRUD, both `[HasPermission(ExtendOffer)]` on every action, same
shape Chunk 9's `EmailTemplateController`/`OutcomeReasonController` already established (Decision
11 — the person trusted to extend real offers is trusted to manage the templates/reasons used
when doing so).

New `PublicOfferController` (`/api/v{version}/public/{tenantSlug}/offers/{token}`) — copied
`PublicSchedulingController`'s exact class-level shape after re-reading it directly per the
spec's own §2 instruction: `[AllowAnonymous]` + `[HasPermissionSkipValidate]` +
`[EnableRateLimiting("public-application")]`, reusing the existing policy rather than inventing a
new one (another anonymous candidate-facing write, same risk class as self-scheduling). `GET`,
`POST accept`, `POST decline` each wrap their `IOfferService` call in the same local
`catch (EntityNotFoundException) => NotFound()` workaround every prior public controller uses (no
global exception-to-HTTP-status mapping exists anywhere in this project — src/AGENTS.md Known
Gaps) — a wrong token, a not-yet-`Extended` offer, and an already-resolved offer all render as a
plain 404 with no distinguishing detail.

No new `appsettings.json` keys, no new rate-limit policy this chunk — `PublicOfferController`
reuses `"public-application"` exactly as `PublicSchedulingController` already does.


## Chunk 12 — `AnalyticsController` (2026-09-21)

New `AnalyticsController` (`/analytics`) — eight `GET` actions, one per fixed report
(`funnel`/`time-in-stage`/`time-to-fill-hire`/`source-effectiveness`/`hires-over-time`/
`pipeline-counts`/`application-drop-off`/`time-to-first-posted`), every one
`[HasPermission(PermissionConstants.ViewAnalytics)]` — one capability gates the whole surface
(Decision 3), the same shape `DemographicController`'s `Aggregates` action and
`OfferLetterTemplateController`/`OfferDeclineReasonController`'s full CRUD already use.

**Deviation from the spec's own §6 code sketch, found the hard way on the first build attempt:**
the spec's sketch put `[HasPermission(ViewAnalytics)]` once, at the CLASS level. That doesn't
compile — `HasPermissionAttribute` (`Attributes/HasPermissionAttribute.cs`) is declared
`[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]`, method-only, and a class-level
placement fails with `CS0592`. This matches how every other single-permission-per-surface
controller in this codebase already does it — `DemographicController`, `OfferLetterTemplateController`,
`OfferDeclineReasonController` all repeat the same attribute on each action rather than once on
the class — so `AnalyticsController` was built the same way: `[HasPermission(ViewAnalytics)]`
repeated identically on all eight actions. This is a mechanical difference from the spec's sketch,
not a different decision: the caller still needs exactly one permission for the entire surface
either way, and the controller's own class doc comment records why for a future chunk that might
otherwise try the class-level form again.

No new `appsettings.json` keys, no new rate-limit policy — every action here is an authenticated,
read-only staff report, same category as `DemographicController.Aggregates`.

**Permission-gating test note:** this project has no `RestApi.Tests` project (no
`WebApplicationFactory`-based integration test host exists anywhere in this repo), so the
"controller-level integration test" `TIER0-CHUNK12-SPEC.md §7` asks for is a reflection-based
assertion in `Services.Core.Tests` (`AnalyticsServiceTests.AnalyticsController_
EveryActionRequiresViewAnalytics`) confirming every `[HttpGet]` action on `AnalyticsController`
carries `[HasPermission(ViewAnalytics)]`, alongside the existing generic `CheckPermissionFilterTests`
coverage of the filter's own forbid/allow behavior. If a `RestApi.Tests` project is ever added, a
real HTTP 403 test for this surface would be a natural first case to port over.

## Chunk 13 — `PublicPortalController`, `TicketController.Ghosted` (2026-09-22)

New `PublicPortalController` (`/api/v{version}/public/{tenantSlug}/portal/{token}`) —
copied `PublicOfferController`'s exact class-level shape (`[AllowAnonymous]` +
`[HasPermissionSkipValidate]` + `[EnableRateLimiting("public-application")]`, reusing the
existing policy rather than inventing a new one) after re-reading it directly per the spec's
own §2 instruction. One `GET` action, same local `catch (EntityNotFoundException) =>
NotFound()` workaround every prior public controller uses (no global exception-to-HTTP-status
mapping exists anywhere in this project — Known Gaps below) — a wrong token renders as a
plain 404 with no distinguishing detail.

**`TicketController` gained one new action, `GET /api/v1/tickets/ghosted`**
(`[HasPermission(ViewCandidates)]`, no new permission — Decision 10) — placed alongside
`GetBoard`, not as a new controller: this project appends actions to an existing resource
controller rather than spinning up a one-action controller for a read over data the
controller already owns (confirmed by reading `TicketController`'s existing action list
first, spec §2; `DemographicController`/`AnalyticsController` are the documented exception,
for genuinely separate resources, not the rule).

No new `appsettings.json` keys, no new rate-limit policy this chunk — `PublicPortalController`
reuses `"public-application"` exactly as `PublicOfferController`/`PublicSchedulingController`
already do.

## Chunk 14 — `TicketController.BulkMoveStage`, `CandidateController.BulkTag`/`Import`/`Refer` (2026-09-22)

Four new actions, no new controllers — each appended to the resource controller that already
owns the underlying entity, same "existing resource controller over a new one-action controller"
convention Chunk 13's `TicketController.Ghosted` restated.

**`POST /api/v1/tickets/bulk/move-stage`** — `[HasPermissionSkipValidate]`, not
`[HasJobPermission]`/`[HasPermission]` (TIER0-CHUNK14-SPEC.md §0 Decision 4). A batch can span
tickets on different jobs with different job-scoped grants that no single route parameter can
express, so authorization is instead checked PER TICKET inside
`TicketService.BulkMoveStage` — see `Services.Core/AGENTS.md` for the full mechanics. This is the
first `[HasPermissionSkipValidate]` use in this project that exists for a reason other than "the
caller isn't authenticated yet" (every prior user was `AuthController.Login` or an anonymous
`Public*Controller` action) — here the caller IS authenticated, the check is simply relocated,
not removed.

**`POST /api/v1/candidates/bulk/tag`** — plain `[HasPermission(EditCandidates)]`, the same gate
`AddTag`'s single-item endpoint already uses. No per-item authorization exception needed here
(unlike `BulkMoveStage`): `Candidate` has no job-scoped grant concept today.

**`POST /api/v1/candidates/import`** — `[HasPermission(EditCandidates)]`, `IFormFile file`
bound the same way `CandidateController.UploadResume`/`PublicApplicationController.UploadResume`
already do (no `[Consumes]` override needed — confirmed those two existing actions work without
one before copying the pattern, spec §2).

**`POST /api/v1/candidates/refer`** — `[Authorize]` + `[HasPermissionSkipValidate]`
(TIER0-CHUNK14-SPEC.md §0 Decision 7), deliberately open to **any authenticated user, gated by no
permission at all**. `[Authorize]` still requires a real login — this is not one of this project's
anonymous public/candidate-facing token surfaces (Chunks 9/10/11B/13). `[HasPermissionSkipValidate]`
on top opts this action out of the "every action needs `[HasPermission]`" convention for the
first time on a genuinely authenticated caller: every prior use of that attribute existed because
the caller had no session yet (`AuthController.Login`) or no session at all
(`Public*Controller`); this one exists because the feature's entire point is letting an employee
with zero recruiting permissions — an engineer, a salesperson — vouch for someone. **Do not add a
permission check back in here** — that would exclude exactly the people a referral program exists
for, per the spec's own stated reasoning (§0 Decision 7).

No new `appsettings.json` keys, no new rate-limit policy — Decision 6's flat batch-size caps
(`BulkActionMaxItems = 200`, `CsvImportMaxRows = 500`) are plain `public const int`s on the
services themselves, not a rate-limiting policy; these are authenticated staff actions, a
different threat model than the anonymous-public surfaces `EnableRateLimiting("public-application")`
already gates elsewhere in this project.


## Chunk 15 — Controller route/Swagger/`[Required]` normalization across all 26 controllers (2026-09-22)

Every controller in `Controllers/` was normalized to the `ControllerMainPath`/path-const +
`[SwaggerOperation]` + explicit `[Required]`+`[From*]`-parameter pattern already established by
the reference project's `AssessmentController.cs` (`Reference.RestApi/Controllers/AssessmentController.cs`).
Done across five sequential batches (see git history / PR for the file list); consolidated here
from five now-deleted `_chunk-notes/rest-api-batch-*.md` scratch files.

**This is now the REQUIRED pattern for any new controller or action added to this project going
forward.** Concretely:

- `internal const string ControllerMainPath` (the class's own resource segment) plus one
  `internal const string XxxPath` per literal route segment that appears in an `[Http*]`
  attribute — never invented, only what's actually used. The class-level route is
  `[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]`, string-interpolated exactly like
  `AssessmentController`.
- Every action gets a one-line `[SwaggerOperation(Summary = "...")]`.
- Every action parameter gets an explicit `[FromRoute]`/`[FromQuery]`/`[FromBody]`/`[FromForm]`
  plus `[Required]`, per its actual binding — **except** where adding `[Required]` would change
  runtime binding behavior (see below).
- `using System.ComponentModel.DataAnnotations;` and `using Swashbuckle.AspNetCore.Annotations;`
  added per file as needed (both explicit on every touched file). Corrected 2026-09-29: this used
  to say the project has no `GlobalUsings.cs`; it does have one now.
- Existing `[HasPermission]`/`[HasJobPermission]`/`[HasJobListPermission]`/`[Authorize]`/
  `[AllowAnonymous]`/`[HasPermissionSkipValidate]` attributes, their relative order, every method
  body, and every doc comment were preserved verbatim — this was a pure route/Swagger/binding
  normalization pass, not a behavior change.

### The `:guid` route-constraint convention

Every existing route id parameter in this project carries a `:guid` constraint (`{id:guid}`,
`{panelId:guid}`, etc.), which `AssessmentController`'s own reference pattern doesn't use. To
preserve the exact original route while still using `nameof`, the constraint is written inside the
same interpolation hole as the parameter name:

```csharp
$"{{{nameof(id)}:guid}}"
```

producing `{id:guid}` — **not** `$"{{{nameof(id)}}}:guid"`, which emits the broken, different route
`{id}:guid`. Verified by hand per-controller and, for the two largest controllers
(`JobController`, `TicketController`), by a brace/paren balance check on the final file.

### Class-route-with-baked-in-param-name edge case

A few controllers' class-level `[Route]` bakes a route parameter into the same segment as the
resource path, where `nameof(paramName)` isn't valid at class-attribute scope (the name only
exists as a *method* parameter, not a class member):

- `InterviewKitController` — class route is `interview-panels/{panelId:guid}/kit`.
  `ControllerMainPath` for this controller is therefore a **plain literal string**, `panelId:guid`
  token included verbatim, rather than an interpolated one.
- `ScorecardSubmissionController` — `interview-kits/{kitId:guid}/submissions`.
- Every `Public*Controller` — `public/{tenantSlug}/...`. Each got its own local
  `PublicPath = "public"` const (there's no shared base `PublicController` class to reference) plus
  its own `ControllerMainPath` for its own resource segment (`jobs`, `offers`, `portal`,
  `scheduling`; `PublicCareerSiteController` has no extra segment beyond `public` itself, so its
  `ControllerMainPath` **is** `"public"`).

In all these cases the class-level route param is written as a plain `{paramName}`/`{paramName:guid}`
literal inside the interpolated string. `nameof(...)` is still used everywhere a route param is
written on a *method*-level `[Http*]` attribute — this exception is scoped strictly to class-level
routes. `tenantSlug` specifically is never bound as a method parameter anywhere — it's consumed by
`PublicTenantResolutionMiddleware`, not by any action.

### Query parameters that deliberately did NOT get `[Required]`

Adding `[Required]` to an optional query parameter would make an omitted query string 400 instead
of falling through as `null` — a real binding-behavior change, which the normalization pass was
explicitly instructed not to make. These parameters kept `[FromQuery]` only, no `[Required]`:

- `AnalyticsController` — the various nullable filter parameters (`Guid? jobId`, `DateTime?
  from`/`to`) across its report actions.
- `TicketController.GetScorecardAttributeCoverage`'s `Guid? excludeInterviewKitId`.
- `OutcomeReasonController.List`'s `StageKindConstants? stageKind`.

All non-optional value-type query/route params (e.g. `ApplicationDropOff`'s `Guid jobId`) did get
`[Required]` as normal.

### Other preserved judgment calls

- `PATCH {id}/stage` on `TicketController` was kept as `stage`, not renamed to `status` — per this
  file's own Chunk 9/10 history, `stage` is a deliberate rename, not an alias.
- `TicketController.BulkMoveStage` keeps its single `[HasPermissionSkipValidate]` with no
  `[HasPermission]` added — authorization is checked per-ticket inside `TicketService.BulkMoveStage`
  (Chunk 14), not at the controller.
- `CandidateController.Refer` keeps its `[Authorize]` + `[HasPermissionSkipValidate]` with no
  `[HasPermission]` — deliberately open to any authenticated user (Chunk 14).
- `SavedViewController` (every action), `UserAccountController.Me()`, and `TenantController.Create`
  keep their existing `[HasPermissionSkipValidate]`/`[AllowAnonymous]` shapes unchanged — ownership,
  "any authenticated user," and anonymous signup respectively are each the real check, not an
  oversight.
- Every `Public*Controller`'s `[AllowAnonymous]` + `[HasPermissionSkipValidate]` +
  `[EnableRateLimiting(...)]` stack, and every local `try/catch (EntityNotFoundException) ->
  NotFound()` workaround, were preserved verbatim.

### Not verified

**No `dotnet build` was run anywhere in this pass — there was no dotnet SDK available in the
environment this work was done in.** Every change above was reasoned from reading the actual
controller source directly, cross-checked by hand (and, for the two largest files, a brace/paren
balance check), but none of it has been compiled. Run a real `dotnet build` (and ideally
`dotnet test` against the new `Nullref.HireHub.RestApi.Tests` project below) before trusting that
any of this compiles.

## Chunk 16 — `PipelineController` transition/rule/effect actions, `TicketController.GetAvailableTransitions` (2026-09-22)

No new controller — the new endpoints are appended to `PipelineController` (config surfaces) and
`TicketController` (a ticket-scoped read), same "existing resource controller over a new
one-action controller" convention Chunk 13/14 restated.

**`PipelineController`** gains `GET {pipelineId}/transitions`, `POST {pipelineId}/transitions`,
`PUT transitions/{transitionId}`, `DELETE transitions/{transitionId}`, `POST
transitions/{transitionId}/rules`, `PUT rules/{ruleId}`, `DELETE rules/{ruleId}`, `POST
transitions/{transitionId}/effects`, `PUT effects/{effectId}`, `DELETE effects/{effectId}` —
eleven actions in total, every one `[HasPermission(ManagePipelines)]`, the same gate every
existing write on this controller already uses. No new `PermissionConstants` value (see
`Infrastructure/AGENTS.md`) — **`ManagePipelines`'s scope widens** from "pipeline/stage CRUD" to
"pipeline/stage/transition/rule/effect CRUD," per §0 Decision 9's own reasoning: this is all
pipeline configuration, one coherent admin capability, not eleven separately grantable ones.

**One documented deviation from the spec:** `CreateStageTransitionModel` carries its own
`PipelineId` (`WorkflowService.Create`'s only overload takes the model, not a separate id
parameter), so `CreateTransition` copies the route's `{pipelineId}` — the authoritative one —
onto the bound body model before calling the service, rather than the service taking
`pipelineId` as its own parameter the way every other nested-create action on this controller
does (e.g. `AddStage`). Route wins over body; a `PipelineId` in the request body, if the caller
sends one, is silently overwritten by the route value.

**`TicketController.GetAvailableTransitions`** — `GET {id}/available-transitions`, same
job-scoped `[HasJobPermission(ViewCandidates, JobResourceKind.Ticket)]` read gate `GetHistory`
already uses (this is a read of the ticket's own workflow state, not a pipeline-config surface,
so it does not need `ManagePipelines`). Never omits a reachable stage, even one whose
Condition-phase rules currently fail — see `Services.Core/AGENTS.md`.
Since the enforced workflow (see the last section of this file), a stage the workflow forbids is
also listed, as unavailable, with the refusal as its reason.

## Chunk 17 — `AutomationController`, `ManageAutomations`, `AutomationPollingBackgroundService` (2026-09-22/23)

**`AutomationController`** (TIER0-CHUNK17-SPEC.md §8) — new controller, `(IMediator mediator) :
ApiControllerBase`, `ControllerMainPath = "automations"`. Nine actions: `List`/`Create` (no id),
`Get`/`Update`/`Delete` (`{id}`), `AddAction` (`{automationRuleId}/actions` — the "nested resource
id as its own route/parameter name" precedent `PipelineController.AddRule` already set, rather
than a bare `{id}`), `UpdateAction`/`DeleteAction` (`actions/{actionId}`), `ListRuns`
(`{automationRuleId}/runs`). Every action, **including `ListRuns`, is gated on
`[HasPermission(PermissionConstants.ManageAutomations)]`** — a deliberate choice, not an oversight:
an `AutomationRun`'s `ActionResults`/`Error` reveal exactly what a rule does (which email template,
which stage, which custom field), so a rule's own run history is part of the configuration
surface's blast radius, not the "read of what happened" split `TicketController.
GetAvailableTransitions` draws against `ViewCandidates` for a different, less revealing read.
Modeled closely on `PipelineController`'s Transitions/Rules/Effects actions (Chunk 16) — the
closest existing "small nested config CRUD, one permission gate, `IMediator` dispatch" precedent —
rather than `SavedViewController`'s different, ownership-based `[HasPermissionSkipValidate]`
gating model. Every dispatched Command/Query (`ListAutomationQuery`, `CreateAutomationCommand`,
`GetAutomationQuery`, `UpdateAutomationCommand`, `DeleteAutomationCommand`,
`AddActionAutomationCommand`, `UpdateActionAutomationCommand`, `DeleteActionAutomationCommand`,
`ListRunsAutomationQuery`) comes from `Nullref.Analyzers.CommandQueryGenerator` reading the
`[QueryMethod]`/`[CommandMethod]` attributes Session 5 added to `IAutomationService` — see
`Services.Core/AGENTS.md` for why those attributes weren't there yet and what adding them
involved. **No `AutomationControllerIT` integration-test file exists** — `TIER0-CHUNK17-SPEC.md`
§10 does not ask for one, unlike some other controllers; not independently re-verified as
intentional beyond that (flagged in `PROGRESS.md`'s Session 5/6 entries as worth a second look,
not silently assumed correct).

**`PermissionConstants.ManageAutomations = 44`** (`Domain.Types/Constants.cs`) — the first new
`PermissionConstants` value since Chunk 12's `ViewAnalytics = 43`. A **value** enum member per
CONVENTIONS.md A3 (`[Display]`/`[Description]`, unlike the two new grouping enums —
`Infrastructure/AGENTS.md`). Seeded automatically (`TenantSeedDataService.Seed` iterates
`Enum.GetValues<PermissionConstants>()`) and granted automatically to the seeded Admin role, with
no other seed-data change needed; categorized under `Administration` in `GetCategory` alongside
`ManagePipelines`/`ManageOutcomeReasons`/`ViewAnalytics`. **Deliberately not added to the seeded
Recruiter/Manager roles' explicit permission lists** — `FEATURES.md` itself calls automation "the
highest-risk feature in the product," and `Company.AutomationsEnabled`'s own opt-in-not-opt-out
philosophy (§0 Decision 15b) extends to this permission too: a tenant that wants a non-Admin role
to manage automations grants it explicitly via Role editing.

**`AutomationPollingBackgroundService` (`RestApi/BackgroundServices/`) is this codebase's first
`AddHostedService` registration — flag this every time `Program.cs` is read for this reason
alone.** Registered via `builder.Services.AddHostedService<AutomationPollingBackgroundService>();`
right after `AddDocuparse()`, with an inline comment naming it as the first such registration. It
drives the trigger kinds with no natural event to hang off of — `DaysInStageAtLeast` ("N days
have passed since this ticket entered its current stage") — via a bare `PeriodicTimer`
(`AutomationPollingIntervalMinutes` config key, default 15 minutes, no fail-fast; no new package
like Hangfire/Quartz, per §0 Decision 6's proportionality reasoning at this codebase's SMB tenant
scale). **The one genuinely tricky part: `AddHostedService` registers this class itself as a
SINGLETON**, but every real dependency it needs (`AdminDataContext`, `TenantDataContext`,
`IUserContextService`, `IAutomationTriggerService` and its own transitive dependencies) is
registered scoped or transient — resolving any of them from the singleton's own constructor-
injected `IServiceProvider` would either fail outright (ASP.NET Core's captive-dependency
validation) or silently hand back one shared, mutated instance reused across every tenant for the
rest of the process's life. Fixed the standard way: the class takes only
`IServiceScopeFactory` (itself singleton-safe) as a constructor dependency and opens a **fresh**
`IServiceScope` per unit of work — one scope to list provisioned tenants from the admin DB
(`PollOnce`), then one **more** scope per tenant polled in the same tick (`PollTenant`), each
disposed as soon as that tenant's work is done. Inside a tenant's own scope,
`PollTenant` sets that scope's `IUserContextService.TenantId` before resolving anything else —
reproducing exactly what `TenantIdContextMiddleware` already does per HTTP request — so the
existing scoped/transient `TenantDataContextType` registration (`AddHireHubDataContexts`) picks the
right tenant with zero new DI registrations. `PollTenant` checks `Company.AutomationsEnabled`
first and returns immediately if false, before ever touching an `AutomationRule` or `Ticket` row —
a disabled tenant does zero polling work, not just zero firing. For each active
`DaysInStageAtLeast` rule with a `TriggerDays` set, it queries tickets past that threshold
(honoring the rule's optional `JobId` scope — the identical query `AutomationTriggerService.
FireOne`'s own batch-cap check runs) and calls `IAutomationTriggerService.Fire(DaysInStageAtLeast,
ticketId: ...)` once per eligible ticket — **`Fire` itself applies the dedupe and batch-cap checks
against that same eligible set, so the poller does not duplicate either concern** (see
`Services.Core/AGENTS.md`). `PollOnce`'s per-tenant loop wraps each `PollTenant` call in its own
try/catch — one tenant's failure (a broken connection string, a mid-migration schema, anything
unexpected) is logged and never stops the remaining tenants in the same tick from being polled.
`PollOnce` is `internal`, not `private`, specifically so
`Services.Core.Tests` (via a second `InternalsVisibleTo` entry added to this project's `.csproj`)
can drive a poll tick directly against a hand-built `IServiceScopeFactory` without waiting on the
real timer. **Correction (Chunk 18 Session 0/2): `PollTenant` itself is `private`, not `internal`**
— this paragraph previously claimed otherwise; see the Chunk 18 section below for the SLA-loop
siblings that inherited the correct `internal` visibility instead.

**A stray `.git/index.lock` has now been hit and cleared by two different Cowork sessions in this
chunk alone (Session 5 and Session 6)** — a Cowork-mounted folder blocks deletes by default, so a
`git status`/`git` invocation that leaves a lock file behind (e.g. after an interrupted or
concurrent git operation) can leave the repo's own `git` commands failing with "Operation not
permitted" until someone requests delete permission and removes it. Worth knowing before assuming
`git` is simply broken in a fresh Cowork session against this repo.

## Chunk 18 (Session 2) — SLA digest loop on `AutomationPollingBackgroundService` (2026-09-23)

`AutomationPollingBackgroundService`'s `ExecuteAsync` was refactored into two independent
`PeriodicTimer` loops run concurrently via `Task.WhenAll`: the original automation-poll loop
(pulled out unchanged into `RunAutomationPollLoop`) and a new `RunSlaDigestLoop`
(`TIER0-CHUNK18-SPEC.md` §6). The new loop reads its own config key, **`SlaDigestIntervalMinutes`**
(default `1440` — once a day, no fail-fast), and on each tick calls `PollSlaDigestsOnce`, which
mirrors `PollOnce`'s own shape exactly: one scope to list provisioned tenants from the Admin DB,
then one fresh `IServiceScope` per tenant (`PollSlaDigestForTenant`), each tenant's failure caught
and logged without stopping the rest of the tick.

**Deliberately no `Company.AutomationsEnabled` (or `SlaAlertingEnabled`) check inside
`PollSlaDigestForTenant`** — unlike `PollTenant`, which checks `AutomationsEnabled` first thing,
this method calls `IStaleCandidateAlertService.SendDigests()` (`Services.Core/Features/Sla/`)
unconditionally for every provisioned tenant; `SendDigests` itself is the only place that checks
`Company.SlaAlertingEnabled`. This is the point `TIER0-CHUNK18-SPEC.md`'s own Decision 16 is most
worried about getting wrong: the automation engine's kill switch and the SLA digest's opt-in are
two independently-toggleable features, and nesting one check inside (or combining it with) the
other would silently couple them. Covered by
`PollSlaDigestsOnce_TenantWithAutomationsDisabledButSlaAlertingEnabled_StillRunsTheDigestStep` in
`AutomationPollingBackgroundServiceTests`.

**New `appsettings.json` key `"AppBaseUrl"`** — optional, read by `StaleCandidateAlertService` to
build each digest row's `{AppBaseUrl}/tickets/{ticketId}` link; left unset, the row falls back to
the raw `TicketId` rather than a broken URL. Not the same key as the pre-existing
`"PublicSiteBaseUrl"` (Chunk 6) — that one points at the external, candidate-facing career site, a
different frontend than the internal app a recruiter's digest link needs to reach.

`PollOnce`/`PollSlaDigestsOnce`/`PollSlaDigestForTenant` are `internal` for the same
test-driveability reason `PollOnce` already was. **`PollTenant` itself is `private`, not
`internal`**, correcting this file's own paragraph above (and the class's prior doc comment),
which had claimed otherwise since Chunk 17 — `TIER0-CHUNK18-SPEC.md` Session 0 §2 item 4 caught the
drift; nothing outside the class ever called `PollTenant` directly, so this was a stale comment,
not a functional gap.

**Chunk 18 Session 3 documentation check:** both new configuration keys this chunk added
(`SlaDigestIntervalMinutes`, `AppBaseUrl`) are documented above; nothing further to add.
`IStaleCandidateAlertService` needs **no** entry in `Program.cs` — like every other
`[ScopedLifetime]` feature service in this codebase, it is picked up automatically by this
project's existing assembly-scanning DI installer, the same convention `IAutomationService`/
`IWorkflowService`/etc. already rely on; `AutomationPollingBackgroundService.PollSlaDigestForTenant`
resolves it with a plain `scope.ServiceProvider.GetRequiredService<IStaleCandidateAlertService>()`
call, no registration line anywhere.

## Chunk 19 — `JobController` kickoff actions (2026-09-23)

Six new actions nested on the existing `JobController` under `/jobs/{id}/kickoff`
(TIER0-CHUNK19-SPEC.md §6) — no new controller, the same "1:1 on `Job`, nests on the same
controller `Scorecard`'s own catalog already uses" shape, unlike Chunk 11's
`InterviewKitController`/`ScorecardSubmissionController`, which needed new anchor resources `Job`
doesn't own directly. Four new `internal const string` path segments (`KickoffPath = "kickoff"`,
`SignHiringManagerPath = "sign-hiring-manager"`, `SignRecruiterPath = "sign-recruiter"`,
`SignCoordinatorPath = "sign-coordinator"`), following the same explicit-named-action style
`ApprovePath`/`RejectPath`/`ClosePath` already use for `Opening` — three named, discoverable sign
routes, deliberately not one generic `POST /kickoff/sign?role=...` action.

```
GET  /jobs/{id}/kickoff                       GetKickoff                 [HasJobPermission(ViewCandidates, Job)]
POST /jobs/{id}/kickoff                       CreateKickoff              [HasPermission(ManageJobs)]
PUT  /jobs/{id}/kickoff                       UpdateKickoff              [HasPermission(ManageJobs)]
POST /jobs/{id}/kickoff/sign-hiring-manager   SignKickoffAsHiringManager [HasJobPermission(ViewCandidates, Job)]
POST /jobs/{id}/kickoff/sign-recruiter        SignKickoffAsRecruiter     [HasJobPermission(ViewCandidates, Job)]
POST /jobs/{id}/kickoff/sign-coordinator      SignKickoffAsCoordinator   [HasJobPermission(ViewCandidates, Job)]
```

`GetKickoff` and the three `SignKickoffAs*` actions use the job-scoped `ViewCandidates` floor,
**deliberately not** the plain tenant-wide `ManageJobs` that `GetScorecard`/`CreateScorecard`/
`UpdateScorecard` use above on this same controller — see `Services.Core/AGENTS.md`'s Chunk 19
section for the full reasoning (Decision 7) and why a future reader must not "fix" this to match
the nearest precedent. `CreateKickoff`/`UpdateKickoff` reuse `ManageJobs`, matching
`ScorecardService`'s own catalog actions exactly — building the kickoff content is job
configuration, the same class of action `ManageJobs` already gates. Every action carries
`[SwaggerOperation(Summary = "...")]` and explicit `[FromRoute, Required]` per Amendment A8, same
as every existing action on this file. **No new `PermissionConstants` value** —
`PermissionConstants`'s highest value stays `44` (`ManageAutomations`, Chunk 17), confirmed
unchanged.

Every dispatched Command/Query (`GetJobKickoffQuery`, `CreateJobKickoffCommand`,
`UpdateJobKickoffCommand`, `SignAsHiringManagerJobKickoffCommand`,
`SignAsRecruiterJobKickoffCommand`, `SignAsCoordinatorJobKickoffCommand`) comes from
`Nullref.Analyzers.CommandQueryGenerator` reading `IJobKickoffService`'s own
`[QueryMethod]`/`[CommandMethod]` attributes. **Naming convention confirmed against
`ScorecardSubmissionController`'s own real generated names before writing these** (`ListScorecard
SubmissionQuery`, `CreateOrUpdateMineScorecardSubmissionCommand`,
`SubmitMineScorecardSubmissionCommand` — the generator's `<MethodName><FeatureName>Command/Query`
shape), not guessed, and re-confirmed independently in this closeout session by reading
`ScorecardSubmissionController.cs` directly alongside the new `JobController.cs` usages.


## Chunk 20 — `AnalyticsController.ReportCatalog` (2026-09-23)

One new action on the existing `AnalyticsController`, `report-catalog`
(TIER0-CHUNK20-SPEC.md §6):

```
GET /analytics/report-catalog   ReportCatalog   [HasPermission(ViewAnalytics)]
```

Follows this controller's existing per-action shape exactly — `[HasPermission(ViewAnalytics)]`
repeated on the action rather than a class-level attribute (Chunk 12's own note above on why the
class-level form doesn't compile here), `[SwaggerOperation(Summary = "...")]`, dispatched through
`IMediator` (`GetReportCatalogAnalyticsQuery`) like every other action on this controller. No new
`PermissionConstants` value — reuses `ViewAnalytics`, the same single-capability gate every other
action on this controller already uses; `PermissionConstants`'s highest value stays `44`
(`ManageAutomations`, Chunk 17), confirmed unchanged.

`HiresOverTime`/`PipelineCounts`'s return types also changed this chunk (`ActionResult<
HiresOverTimeReportModel>`/`ActionResult<PipelineStageCountsReportModel>`, replacing the bare
`ActionResult<ListItemsModel<...>>` shape) — a backend-internal consequence of `Services.Core/
AGENTS.md`'s Chunk 20 (a)/(b) wrapper-model decision, not a new action; no route or permission
changed on either.


## Chunk 21 (Session 4) -- retention purge loop on `AutomationPollingBackgroundService` (2026-09-24)

`AutomationPollingBackgroundService`'s `ExecuteAsync` gained a THIRD independent `PeriodicTimer`
loop, run concurrently with the other two via the same `Task.WhenAll` (`TIER0-CHUNK21-SPEC.md`
section 9): `RunRetentionPurgeLoop`, mirroring `RunSlaDigestLoop`'s own shape exactly. It reads its
own config key, **`RetentionPurgeIntervalMinutes`** (default `1440` -- once a day, no fail-fast),
and on each tick calls `PollRetentionPurgeOnce`, which mirrors `PollSlaDigestsOnce`'s own shape in
turn: one scope to list provisioned tenants from the Admin DB, then one fresh `IServiceScope` per
tenant (`PollRetentionPurgeForTenant`), each tenant's failure caught and logged without stopping
the rest of the tick.

**Deliberately no `Company` flag check inside `PollRetentionPurgeForTenant` itself** -- same shape
as `PollSlaDigestForTenant`'s own `Company.AutomationsEnabled`/`SlaAlertingEnabled`
non-nesting from the Chunk 18 section above: this method calls
`IRetentionPurgeService.PurgeEligibleTickets()` (`Services.Core/Features/RecordKeeping/`)
unconditionally for every provisioned tenant; `PurgeEligibleTickets` itself is the only place that
checks `Company.RetentionPurgeEnabled` (default `false` -- deliberately never flipped by this
session). Covered by
`PollRetentionPurgeOnce_TenantWithAutomationsAndSlaDisabledButRetentionPurgeEnabled_StillRunsThePurgeStep`
in `AutomationPollingBackgroundServiceTests`, the third loop's own counterpart to the Chunk 18
SLA-digest test of the same shape.

`PollRetentionPurgeOnce`/`PollRetentionPurgeForTenant` are `internal`, for the same
test-driveability reason the other two loops' equivalents already are.

**New `appsettings.json` key `"RetentionPurgeIntervalMinutes"`** (default `1440`, matching the
code's own fallback). Note this is added directly to `appsettings.json`, unlike its two sibling
keys (`AutomationPollingIntervalMinutes`, `SlaDigestIntervalMinutes`), which are documented in this
file but are NOT actually present in `appsettings.json` (confirmed by direct inspection this
session) -- both always run on their coded defaults in this codebase today. Adding this entry is a
minor, harmless inconsistency with that pre-existing precedent, done per this session's own
explicit task instruction; flagged here rather than silently deviating either way.

**CRITICAL FINDING (this session's headline result, reported to the lead for an explicit
decision, NOT fixed here): `RetentionPurgeService.PurgeEligibleTickets`'s physical delete of a
Ticket can never actually succeed for a ticket with any associated Offer/TicketEmail/
InterviewPanel/InterviewSlotOffer row.** `TenantContextBase<Guid>`'s base `OnModelCreating` call
(external `Nullref.EFCore.Extensions` package, invoked after `ApplyConfigurationsFromAssembly`)
silently overrides every FK's `OnDelete` behavior to `Restrict`, despite each entity's own
Configuration class explicitly calling `.OnDelete(DeleteBehavior.Cascade)` -- previously documented
only against generated migration SQL (the "Chunk 16 follow-up" PROGRESS.md entry, 2026-09-22);
this session is the first to confirm the SAME override governs the live, in-process EF model that
actually executes deletes, i.e. a real runtime defect, not just a migration-generation curiosity.
A SECOND, compounding consequence (also newly discovered, not previously documented anywhere):
because `RetentionPurgeService` reuses one shared `TenantDataContext` for an entire tenant's sweep
(not one per ticket), a ticket that hits this FK-Restrict failure leaves its own
`TicketStageTransition` removals (already staged before the failure) pending, uncommitted, in that
shared context's change tracker for the REST of the sweep -- so every OTHER, otherwise-healthy,
eligible ticket enumerated AFTER it in the same tick's iteration order (unspecified, since the
underlying query has no `OrderBy`) can also silently fail to be purged, not just the one poisoned
ticket. Full detail, exact EF stack trace, and the three tests that prove and document both
findings (`PurgeEligibleTickets_TicketWithAnOfferRow_ThrowsInternally_AndAlsoBlocksPurgeOfLaterTicketsInTheSameSweep`,
`Model_OfferTicketEmailAndTicketStageTransitionFKsToTicket_AreActuallyRestrict_DespiteEachConfigurationClassSayingCascade`,
and the clean happy-path `PurgeEligibleTickets_EligibleUnheldTicketWithNoChildRows_IsPhysicallyRemoved`)
are in `Services.Core.Tests/Features/RecordKeeping/Services/RetentionPurgeServiceTests.cs`. Neither
is fixed by this session, per its own explicit "stop and report rather than guess" instruction
covering exactly this kind of discovery.

**Both fixed in Session 4b (2026-09-24), scoped narrowly to `RetentionPurgeService` only** -- see
`Services.Core/AGENTS.md`'s Chunk 21 section for the fix (an explicit, dependency-ordered removal
of every real descendant row reachable from `Ticket`, since the underlying `TenantContextBase<Guid>`
override is unfixed at its source, plus a per-ticket transaction + `ChangeTracker.Clear()` to stop
one ticket's failure from contaminating the rest of the sweep). The `TenantContextBase<Guid>`
override itself remains a separate, deliberately unfixed, codebase-wide issue.

## Chunk 21 (Session 5) -- `RecordKeepingController`, `JobController.GetPostingHistory` (2026-09-24)

**`RecordKeepingController`** (`TIER0-CHUNK21-SPEC.md` §10) -- one new controller hosting the
hold/retention-policy/comparable-position REST surface, `CONVENTIONS.md` A8 throughout
(path-const pattern, `[SwaggerOperation]`, explicit `[FromRoute/FromQuery/FromBody, Required]`),
mirroring `AuditController`/`DemographicController`'s own shape. Per-action `[HasPermission]`, not
class-level, because this controller genuinely mixes two different permissions across its actions
(Decision 16) -- not merely the mechanical `[AttributeUsage(AttributeTargets.Method, ...)]`
restriction `AnalyticsController`'s own doc comment already flags, though that restriction applies
here too:

```
POST /api/v1/record-keeping/legal-holds                        ManageRecordRetention
POST /api/v1/record-keeping/legal-holds/{holdId}/close          ManageRecordRetention
GET  /api/v1/record-keeping/legal-holds                         ManageRecordRetention  (?scope=&scopeId=)
POST /api/v1/record-keeping/retention-policies                  ManageRecordRetention  (sets/rotates the current policy)
GET  /api/v1/record-keeping/retention-policies/{recordClass}            ManageRecordRetention
GET  /api/v1/record-keeping/retention-policies/{recordClass}/history    ManageRecordRetention
GET  /api/v1/record-keeping/comparable-positions                ViewAuditLog  (?jobId=&asOfDate=)
```

`ManageRecordRetention` gates every hold/retention-policy CRUD route -- holds and retention policy
are two halves of exactly one capability (Decision 16), matching `ManageCompanySettings`/
`ManageCustomFields`/`ManageOutcomeReasons`'s own "one small admin surface, one permission"
precedent rather than a Chunk 17/18-style permission split. `GetComparablePositions` reuses
`ViewAuditLog` instead -- the same "investigate something after the fact" capability
`AuditController.Search` already uses this permission for (Decision 15), not a new permission.
`IRetentionPurgeService` is **not** exposed anywhere in this controller or anywhere else in
`RestApi` -- it is background-only (Decision 16), called only from
`AutomationPollingBackgroundService`'s third loop (Chunk 21 Session 4 section above).

Every action dispatches through `IMediator` against the generated
`Nullref.Analyzers.CommandQueryGenerator` Command/Query classes for `IRecordKeepingService`'s own
`[CommandMethod]`/`[QueryMethod]`-attributed interface methods (Session 3) -- confirmed by
decompiling the built `Services.Core` assembly rather than assumed from the generator's naming
convention on other controllers, since guessing wrong here would only surface as a build error:
`OpenHoldRecordKeepingCommand`, `CloseHoldRecordKeepingCommand`, `ListHoldsRecordKeepingQuery`,
`SetRetentionPolicyRecordKeepingCommand`, `GetCurrentRetentionPolicyRecordKeepingQuery`,
`GetRetentionPolicyHistoryRecordKeepingQuery`, `GetComparablePositionsRecordKeepingQuery` -- the
same `{MethodName}{InterfaceNameMinusIAndService}{Command|Query}` pattern every other controller
in this file already relies on (`SearchAuditQuery` for `IAuditService.Search`,
`ListAutomationQuery` for `IAutomationService.List`).

**`JobController.GetPostingHistory`** (`TIER0-CHUNK21-SPEC.md` §8/§14 Session 5) --
`GET /api/v1/jobs/{id}/posting-history`, `ManageJobs`-gated, dispatching
`GetPostingHistoryJobQuery` against `JobService.GetPostingHistory` (Session 2). **A precision
note, flagged rather than silently reconciled:** the spec's own literal route table states this
action is `ManageJobs`-gated and separately says that choice is "matching `GetHistory`'s own
gate" -- but `JobController.GetHistory` (the lifecycle-event-history action, just above this one)
is actually gated by `[HasJobPermission(PermissionConstants.ViewKanbanBoard, JobResourceKind.Job)]`,
a job-scoped permission, not plain `ManageJobs`. `GetRecruiterHistory` (further down the same
controller) is the one actually gated by plain `ManageJobs`. Implemented exactly per the spec's
own literal, decided permission constant (`ManageJobs`) regardless of which existing action its
parenthetical reasoning actually matches, since the route table's own value is unambiguous on its
own -- `JobPostingSnapshot` content (title/description/location as posted) is job-configuration-
adjacent artifact data, not the job-scoped-visibility-narrowed candidate data
`HasJobPermission(ViewKanbanBoard, ...)` exists to gate, so `ManageJobs` is also the more
defensible reading on its own merits, not just the literal one. See `PROGRESS.md`'s "Chunk 21
Session 5" entry.


## Chunk 22 (Session 4) — `ApplicationIntegrityController`, `PublicApplicationController`'s two new catch blocks, a Chunk 7 correction (2026-09-24)

`TIER0-CHUNK22-SPEC.md` §9/§10 (`FEATURES.md` §5.10).

**A correction to already-shipped Chunk 7 behavior, not new-chunk-only content — read this before
the rest of this section.** `TIER0-CHUNK7-SPEC.md` §0 Decision 4 described the Tier-1 "same
candidate, same job, still-live ticket" rejection as 409-shaped. It was never actually a 409:
`AnonymousApplicationService.Submit` threw a plain `InvalidOperationException`, and no exception-
handling middleware (`UseExceptionHandler` or equivalent) has ever existed anywhere in this
`RestApi` project (`src/AGENTS.md`'s own "no global exception-to-HTTP-status mapping exists
anywhere in this project" Known Gap, which `PublicApplicationController.GetQuestions`'s own code
comment already names). An uncaught `InvalidOperationException` on this codebase's actual runtime
(Kestrel, no custom handler registered) surfaced as an unhandled-exception 500, not the 409 the
spec prose described — confirmed directly by reading `PublicApplicationController.Apply` (it
caught only `EntityNotFoundException`) before any code in this chunk was written. **Fixed this
session's own predecessor (Session 3), recorded here per this chunk's own instruction to record it
prominently as a correction, the same way `TIER0-CHUNK18-SPEC.md` Decision 2 corrected
`AnalyticsService.GetTimeInStage`'s doc claim (`Services.Core/AGENTS.md`'s Chunk 18 section):** the
rule itself is completely unchanged — the same candidate/job/live-ticket condition rejects a
submission exactly as before — only its transport is fixed. A future session must not read
`TIER0-CHUNK7-SPEC.md` §0 Decision 4's "409" language as ever having been true of the shipped
code before this chunk.

**`PublicApplicationController.Apply`** gained two new `catch` blocks after the existing
`catch (EntityNotFoundException)`, mirroring `TenantController`/`UserAccountController`'s own
confirmed-exact `catch (Duplicate*Exception ex) => Conflict(new { error = ex.Message })` shape
(`TIER0-CHUNK22-SPEC.md` §0 Decision 11's reused precedent):

```csharp
catch (DuplicateApplicationException ex)
{
    return Conflict(new { error = ex.Message });
}
catch (ApplicationBlockedException)
{
    // Deliberately generic — never reveal which of email/domain/IP matched, or that a
    // blocklist exists at all.
    return StatusCode(StatusCodes.Status403Forbidden, new { error = "Unable to process this application." });
}
```

`DuplicateApplicationException`'s message is safe to surface (it's the same "you already have a
live application for this job" text the old, untyped exception carried); `ApplicationBlockedException`'s
own message is deliberately never shown — see `Services.Core/AGENTS.md`'s Chunk 22 section for both
exception types and the full `Submit` rewrite they came out of.

**New `ApplicationIntegrityController`** — the only REST-callable surface of
`IApplicationIntegrityService` (`IsBlocklisted`/`EvaluateHeuristics` are internal-caller-only,
never exposed here, Decision 10):

```
GET    /api/v1/application-integrity/blocklist          ManageApplicationIntegrity
POST   /api/v1/application-integrity/blocklist          ManageApplicationIntegrity
DELETE /api/v1/application-integrity/blocklist/{id}     ManageApplicationIntegrity
```

`CONVENTIONS.md` A8 throughout (`ControllerMainPath`/`BlocklistPath` consts,
`[SwaggerOperation]`, explicit `[FromRoute/FromBody, Required]`). `IMediator`-dispatched against
the generated `Nullref.Analyzers.CommandQueryGenerator` classes for `IApplicationIntegrityService`'s
three `[QueryMethod]`/`[CommandMethod]` members — confirmed directly from the generator's own
`EmitCompilerGeneratedFiles` output before writing any dispatch call, the same "don't guess the
generated name" discipline `RecordKeepingController`'s own Chunk 21 Session 5 section already
used: `ListBlocklistEntriesApplicationIntegrityQuery`, `AddBlocklistEntryApplicationIntegrityCommand`,
`RemoveBlocklistEntryApplicationIntegrityCommand` — the same
`{MethodName}{FeatureName}{Command|Query}` pattern every other controller in this file relies on.
`AddBlocklistEntry` catches `DuplicateSpamBlocklistEntryException` → `Conflict(new { error =
ex.Message })` (`Services.Core/AGENTS.md`'s Chunk 22 section — the exception Session 2 introduced
for the composite-index-came-out-non-unique finding, mapped to HTTP here for the first time).
`RemoveBlocklistEntry` catches `EntityNotFoundException` → `NotFound()`, the same shape every
other by-id delete action in this project uses.

**Per-action `[HasPermission(ManageApplicationIntegrity)]`, repeated three times — not a
class-level attribute, despite this controller having exactly one permission across all three
actions.** `TIER0-CHUNK22-SPEC.md` §10's own prose describes a single class-level
`[HasPermission(...)]` "matching `OutcomeReasonController`'s own class-level shape" — that premise
is false, and was already caught in this chunk's own Session 0 and resolved by the lead session
before Session 1 started (`PROGRESS.md`'s "Lead session: resolving Chunk 22 Session 0's one
contradiction" entry): `HasPermissionAttribute` is
`[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]`, method-only — a class-level use
would not compile — and `OutcomeReasonController` itself repeats
`[HasPermission(ManageOutcomeReasons)]` on every single action (confirmed by reading it directly),
not once at class level. This is the same mechanical restriction `AnalyticsController`'s own doc
comment already flags and `RecordKeepingController`'s Chunk 21 Session 5 section above already
worked around for a genuinely-mixed-permission controller; this controller's own case is simpler
(one permission, repeated) but the attribute shape is identical either way.

**Four new configuration keys** (`Services.Core/AGENTS.md`'s Chunk 22 section has the full
threshold/behavior writeup): `ApplicationIntegrityVelocityWindowMinutes` (default `60`),
`ApplicationIntegrityIpVelocityThreshold` (default `5`),
`ApplicationIntegrityEmailDomainVelocityThreshold` (default `10`),
`ApplicationIntegrityCrossJobDuplicateThreshold` (default `3`) — all read via
`configuration.GetValue("Key", default)`, none of them added to `appsettings.json`. This follows
the majority precedent of this project's own two prior, comparably-shaped keys,
`AutomationPollingIntervalMinutes`/`SlaDigestIntervalMinutes` (documented in this file but never
present in `appsettings.json`, always running on their coded defaults), rather than
`RetentionPurgeIntervalMinutes`'s own minor, session-specific inconsistency (Chunk 21 Session 4's
own section above) of adding one such key to the file. `IApplicationIntegrityService`/
`IIdentityVerificationService` need no `Program.cs` registration line — like every other
`[ScopedLifetime]` feature service in this codebase, both are picked up automatically by the
existing assembly-scanning DI installer.

**Independent full build/test re-run this session (not trusting Sessions 1–3's own logged numbers
at face value, per this chunk's own §14 instruction):** `dotnet build` — 0 errors, 0 new warnings
(the same 25 pre-existing warnings surface on a from-scratch rebuild; this session's own
incremental rebuild after only touching this controller and documentation files recompiled a
smaller warning-eligible subset, consistent with MSBuild's normal up-to-date-project reprint
behavior, not a warning-count regression). `Services.Core.Tests` — **663/663 passed** on a clean
run. `RestApi.Tests` — **235 passed / 126 failed / 361 total**, identical to Session 3's own
documented re-run and consistent with the ~234–235/126–127/361 baseline every prior chunk since
Chunk 17 has documented (needs a live Postgres connection this Cowork VM sandbox doesn't have) —
not meaningfully worse, no regression from this session's own controller addition.

See `Services.Core/AGENTS.md`'s Chunk 22 section for the full service-layer writeup (both new
services, the `Submit` rewrite, the two exception types) and `TenantDataContext/AGENTS.md` for the
schema.


## Chunk 23 — no new route; `GetFeedXml`'s new `<salary>` element (2026-09-24)

`TIER0-CHUNK23-SPEC.md` §9 (`FEATURES.md` §8.5).

**No new route, and no existing route's shape changed.** Decision 8/15 — `CompensationMin`/
`CompensationMax`/`CompensationCurrency`/`CompensationPeriod` join `JobModel`/`CreateJobModel`/
`UpdateJobModel` as plain, directly-editable fields with no purpose-built write path of their
own, the same class `Title`/`Description`/`Location` already belong to. `POST /jobs`
(`JobController.Create`) and `PUT /jobs/{id}` (`JobController.Update`) are both already
`[HasPermission(PermissionConstants.ManageJobs)]`-gated (`Update` is actually
`[HasJobPermission(PermissionConstants.ManageJobs, JobResourceKind.Job)]`, the per-resource
variant — a precision note carried over from this chunk's own Session 0, not a scoping change:
the permission checked is still `ManageJobs` either way) — the new fields simply ride along on
every existing request/response body. `GET /jobs/{id}/posting-history` (`JobController.
GetPostingHistory`, `TIER0-CHUNK21-SPEC.md`'s `JobPostingSnapshot` history endpoint) carries the
same four fields through `JobPostingSnapshotModel` unchanged. `GET /public/{tenantSlug}/jobs` and
`GET /public/{tenantSlug}/jobs/{jobId}` (`PublicCareerSiteController.ListJobs`/`GetJob`) likewise
need no route/action change — `PublicJobModel`/`PublicJobDetailModel` simply gained the four
fields, which `Services.Core/AGENTS.md`'s `PublicCareerSiteService` projections now populate.
`PermissionConstants` is unchanged at its Chunk 22 ceiling, `46` (`ManageApplicationIntegrity`) —
no new permission this chunk.

**`GET /public/{tenantSlug}/feed.xml` (`PublicCareerSiteController.GetFeed`,
`PublicCareerSiteService.GetFeedXml`)** — same route, same `application/xml` response, one new
optional `<salary>` element per `<job>` (Decision 11), present only when that job's compensation
range is fully set, in the documented free-text format (e.g. `"120,000 - 150,000 USD per year"`).
See `Services.Core/AGENTS.md`'s Chunk 23 section for `FormatSalary`'s exact shape and the Known
Gap this element carries (a best-effort value, not certified against any specific aggregator's
own strict salary schema).

**Independent full build/test re-run this session (not trusting Session 1's own logged numbers at
face value, per this chunk's own §10/§11 instruction):** `dotnet build` from `src/` — 0 errors, 0
new warnings beyond the same pre-existing set every prior chunk's own rebuild has reported.
`Services.Core.Tests` — **696/696 passed** on a clean run (690 + this session's own 6 new
`PublicCareerSiteServiceTests` additions; the `SavedViewServiceTests` ordering flake Session 1
flagged as pre-existing and order-nondeterministic did not reproduce this run). `RestApi.Tests` —
**234 passed / 127 failed / 361 total**, consistent with the long-standing missing-live-Postgres
baseline every chunk since Chunk 17 has documented, combined with Session 1's own already-flagged
`JobControllerIT` `Fake.Of<T>()`/enum-deserialization gap (28 of 58 `JobControllerIT` tests failed
in isolation this run, in the same ballpark as Session 1's own 30-of-64 count — not a regression,
not meaningfully worse than the combined known baseline).

See `Services.Core/AGENTS.md`'s Chunk 23 section for the full service-layer writeup and
`TenantDataContext/AGENTS.md` for the schema.


## Chunk 27 — `AnalyticsController.OfferAcceptance`/`InterviewerLoad` (2026-09-24)

Two new actions on the existing `AnalyticsController`, implementing the two §5.2 metrics Chunk
12/20 each explicitly deferred:

```
GET /analytics/offer-acceptance?jobId=&from=&to=   OfferAcceptance    [HasPermission(ViewAnalytics)]
GET /analytics/interviewer-load?jobId=&from=&to=   InterviewerLoad    [HasPermission(ViewAnalytics)]
```

Both follow this controller's existing per-action shape exactly — `[HasPermission(ViewAnalytics)]`
repeated on the action (Chunk 12's own note above on why the class-level form doesn't compile
here), `[SwaggerOperation(Summary = "...")]`, optional `Guid? jobId`/`DateTime? from`/`DateTime?
to` query params matching every other date-rangeable report action (Funnel, SourceEffectiveness,
etc.), dispatched through `IMediator` (`GetOfferAcceptanceAnalyticsQuery`/
`GetInterviewerLoadAnalyticsQuery`, generated by `[QueryMethod]` on the new
`IAnalyticsService` methods). No new `PermissionConstants` value — reuses `ViewAnalytics`, the same
single-capability gate every other action on this controller already uses.

See `Services.Core/AGENTS.md`'s Chunk 27 section for the full service-layer writeup (the
maturity-gate and report-type-classification interpretive calls) and the two new response models
(`OfferAcceptanceReportModel`/`InterviewerLoadReportModel`) in `AnalyticsModels.cs`.

## 2026-09-26 — login and federation fixed for a real backend

Found by running the API against the MockData-seeded Postgres. Nothing worked:
- `UserFederationMiddleware` and `AuthService` injected `DbContextOptions<TenantDataContextType>`,
  which `AddHireHubDataContexts` never registers (the 2026-09-21 provisioning fix replaced it with a
  `Func<Guid, DbContextOptions<TenantDataContextType>>`). **Every authenticated request and every login
  returned 500.** `CustomWebApplicationFactory` had papered over it by registering the bare type. Both now
  take the factory and call it with the UserMapping's tenant id; the test factory's workaround is removed.
- A failed login (unknown e-mail, wrong password, deactivated user) returned **500 instead of 401**:
  the generated MediatR query handler throws `NullReferenceException` on a null service result, so
  `AuthService.Login`'s "null = bad credentials" contract could never reach the controller. `Login` now
  throws `InvalidCredentialsException` and `AuthController` maps it to 401. General lesson: a
  `[QueryMethod]` must not use null as a meaningful return value.

## Chunk 40 — `UserAccountController.ListDirectory` (`GET /users/directory`) (2026-09-27)

New action, the one exception (besides `Me()`) to "every `UserAccountController` action needs
`[HasPermission(ManageUsers)]`": gated on `[HasPermission(PermissionConstants.ViewKanbanBoard)]`
instead. Fixes the board showing "Unknown user" for a plain recruiter — `Website`'s
`TicketLookupService` called `GET /users` (`List()`, `ManageUsers`-gated) to resolve
ticket-assignee display names, which 403s for most recruiters. Rather than relax `List()`'s gate
(would leak every user's `Email`/`RoleList` tenant-wide), this adds a minimal id/name-only
endpoint gated on the same permission that already gates board access itself
(`PipelineController`'s read actions — "the board cannot render its columns without them").
Anyone who can view the board already sees these same users' names on tickets/history, so
`ListDirectory` discloses nothing new.

- New model `UserDirectoryEntryModel` (`UserId`/`FirstName`/`LastName` only, no `Email`/`RoleList`/
  `IsActive`) in `UserAccountModel.cs`.
- New path const `DirectoryPath = "directory"`; new action `ListDirectory()` → generated
  `ListDirectoryUserAccountQuery` (confirmed by a real build — the generator's
  `{Method}{Interface-minus-I/Service}{Query|Command}` naming rule held exactly).
- `Website`'s `UserService.listDirectory()` / `TicketLookupService` now call this instead of
  `list()`. See `Services.Core/AGENTS.md`'s UserAccount section and `Website/AGENTS.md` for the
  rest.

Verified with a real local `dotnet build`/`dotnet test` (SDK installed to `/tmp/dotnet-sdk` on the
device, `-p:RestoreConfigFile=` override, `--artifacts-path` outside the mounted folder — same
one-time setup prior sessions document): `Services.Core`/`Services.Core.Tests`/`RestApi`/
`RestApi.Tests` all build 0 errors. `Services.Core.Tests` full suite 712/712 (711 + 1 new, 0
regressions). `RestApi.Tests` filtered `UserAccountControllerIT` 13/13; full suite 369/370, the
one failure being the pre-existing, environment-only `ApiSpecTest.OutputApi` (can't find the
solution dir when built with `--artifacts-path` — unrelated to this chunk). `ng build
--configuration development`: 0 errors before and after (the previously-documented `apply.ts:188`
`TS2741` did not reproduce here — likely fixed by an intervening commit; confirmed no *new*
errors either way).

## Chunk 43 — `CandidateBearer` scheme, `CandidateContextMiddleware`, `CandidateHubController`, `candidate-auth` limiter (2026-09-29)

**Second JWT scheme.** `AuthInstaller` now registers `CandidateBearer` next to the staff default
scheme, both built from `JwtValidationParametersFactory` so they differ only in audience and key.
A staff token cannot authenticate to a candidate route and vice versa (different audience and
signing key). Config keys (`Jwt:` section):
- `Jwt:CandidateAudience` — default `hirehub-candidate`.
- `Jwt:CandidateSigningKey` — **required outside Development; startup throws if empty.** Must
  differ from the staff key.
- `Jwt:CandidateExpirationMinutes` — default 60. No refresh, no revocation.
`PublicSiteBaseUrl` (Chunk 6) is now also required in production for the magic link, which is
`{PublicSiteBaseUrl}/careers/{slug}/my/verify#token=...`; if empty nothing is sent and a warning
is logged (in Development `LoggingEmailSender` writes the mail to the outbox folder).

**Claims and context.** `CandidateClaimTypes` carries the candidate email and tenant slug/id but
deliberately not `NameIdentifier`, `Email` or `hirehub_tenant_id`, so nothing that reads staff
claims can mistake a candidate for a user. `ICandidateContextService` exposes `Email`, `TenantId`,
`Slug`.

**Middleware order.** `CandidateContextMiddleware` runs only for paths under `/api/v1/candidate`
and sits **right after `UseAuthentication`**. It leaves `HttpContext.User` alone, fills
`ICandidateContextService`, and sets `IUserContextService.TenantId` (so tenant DB resolution
works) but **never `UserId`**. Do not move it before authentication or extend it to other paths.

**Controller.** `CandidateHubController` (`api/v1/candidate`), `[Authorize(AuthenticationSchemes =
"CandidateBearer")]` on the class; `GET me`, `GET applications`. It is not called
`CandidateController` because that name is the staff "candidates" API. There is no fallback
authorization policy, so the explicit scheme attribute on every candidate controller is what keeps
it candidate-only (guarded by a reflection test).

**Public auth endpoints.** `PublicCandidateAuthController`: `POST api/v1/public/{tenantSlug}/
candidate-auth/request-link` (always 202; enqueues to `CandidateLinkDispatcher`) and `/verify`
(200 `CandidateSessionModel`, or a bare 400 identical for every failure). Both carry the new
**`candidate-auth`** rate-limit policy (fixed window 10/min, partitioned per client IP; behind a
proxy configure forwarded headers). Known limit: two concurrent `verify` calls with the same token
can both succeed (tracked `SaveChanges`, not atomic).

**Migration.** `20260929140000_AddCandidateLoginToken` adds tenant table `candidate_login_token`;
existing tenant databases need the migrations runner. SQL not yet run against real Postgres.
See `Services.Core/AGENTS.md`'s Chunk 43 section.

## Messaging controllers

- `MessageController` (`api/v1/messages`, `[Authorize]`, ViewCandidates to read, EditCandidates to write)
  and `CandidateMessageController` (`api/v1/candidate/messages`, candidate scheme,
  `[HasPermissionSkipValidate]`, `public-application` rate limit; satisfies
  `CandidateHubArchitectureTests`). Same sub-routes: `GET conversations?ticketId=&includeArchived=`,
  `GET conversations/{id}`, `POST conversations` (201), `POST conversations/{id}/messages` (201),
  `PUT conversations/{id}/read`, `PUT conversations/{id}/archive?isArchived=`,
  `DELETE messages/{messageId}` (204), `GET unread-count`.
- New `Exceptions/ServiceExceptionHandler` (registered in `Program.cs`): `ForbiddenException` -> 403,
  `RequestValidationException` -> 422 validation problem details. This is global, not messaging-only.
- `swagger.json` was regenerated by `ApiSpecTest` (diff limited to 14 new paths, 9 schemas and a
  required `ticketId` on `CandidateApplicationModel`). Delete route is
  `DELETE api/v1/messages/messages/{messageId}` (candidate: `api/v1/candidate/messages/messages/{messageId}`).
  Status codes: `[ApiController]` binding/DataAnnotation failures (empty body, >10000 chars) 400;
  `RequestValidationException` 422; not a participant 403; unknown/foreign ticket or conversation 404.

## Chunk 45 — `ApiToken` scheme, `ApiTokenContextMiddleware`, `ApiTokenController`, `MachinePingController`, `machine-api` limiter (2026-09-29)

> **Superseded in part by Chunk 46a (2026-09-30).** Only `ApiTokenController` (staff admin CRUD) still lives in the
> RestApi. The `ApiToken` scheme, its handler, `ApiTokenContextMiddleware`, `MachinePingController` and the `machine-api`
> limiter moved to / were replaced by the separate IntegrationApi host (`Nullref.HireHub.Hosting`,
> `Nullref.HireHub.IntegrationApi`); an API token is now rejected here structurally (the scheme is not registered) and
> `api/v1/machine/ping` is 404. Read the bullets below as history for those pieces.

A THIRD authentication scheme, for a future machine-to-machine API (other job boards feeding
candidate data into HireHub). Design and rationale are in `Services.Core/AGENTS.md` (Chunk 45);
this section is the HTTP side.

- **Scheme `ApiToken`** (`ApiTokenAuthDefaults.Scheme`, next to `CandidateAuthDefaults` in
  `AuthInstaller.cs`): `Authentication/ApiTokenAuthenticationHandler.cs`, a plain
  `AuthenticationHandler<AuthenticationSchemeOptions>` reading `Authorization: Bearer <token>`
  (not a JWT, opaque `hh_...`). It calls `IApiTokenValidationService.Validate` and on success
  builds a principal with ONLY `hirehub_api_token_id`, `hirehub_api_token_tenant`,
  `hirehub_api_token_name`, `token_use=api` (`ApiTokenClaimTypes`) - never NameIdentifier / Email /
  `hirehub_tenant_id`, so nothing staff-like can recognise it. The token's expiry travels in
  `AuthenticationProperties` (not a claim). Failure says nothing about why. Registered with
  `.AddScheme<...>` by name only: it is NOT the default, so a plain `[Authorize]` never consults it.
- **Both directions are isolated.** An API token on a staff endpoint is not a JWT, so the default
  JwtBearer scheme rejects it (401); on a candidate endpoint `CandidateContextMiddleware` rejects it
  (401). A staff or candidate JWT on a machine endpoint is just an unknown token (401). Covered
  end to end by `ApiTokenControllerIT`.
- **`ApiTokenContextMiddleware`** (`RoutePrefix = "/api/v1/machine"`, `UseApiTokenContext()`, right
  after `UseCandidateContext()`): modelled exactly on `CandidateContextMiddleware`. For the prefix
  only it runs `AuthenticateAsync("ApiToken")`, 401 with no body on failure, fills the scoped
  `IApiTokenContextService` (TokenId, TenantId, Name, ExpiresAt) and `IUserContextService.TenantId`
  (so `ServiceBase.TenantContext` resolves the token's tenant schema), and NEVER sets `UserId` (so
  `HasUserValue` stays false and no `[HasPermission]` filter can treat the caller as staff). It
  leaves `HttpContext.User` alone until the controller's own `[Authorize(AuthenticationSchemes =
  "ApiToken")]` authenticates again inside `UseAuthorization()` (answered from the token cache, not
  the database). `UserFederationMiddleware` acts on `HttpContext.User`, which is why the token
  principal is never placed there earlier.
- **`ApiTokenController`** (`api/v1/api-tokens`, staff, default scheme, every action
  `[HasPermission(ManageCompanySettings)]`): `List`, `Create` (returns `{ token, apiToken }`, the
  plaintext exactly once), `Delete` (204, 404 for an unknown or other tenant's id). No new
  permission was added on purpose: a new `PermissionConstants` member has no backfill path for
  existing tenants' roles. Invalid input answers 400 (MVC's automatic model validation, incl. the
  model's `IValidatableObject` rules) before the service's own `Validate()` (422) is reached.
- **`MachinePingController`** (`api/v1/machine/ping`, `GET` -> `{ tokenName, expiresAt }`): class-level
  `[Authorize(AuthenticationSchemes = ApiTokenAuthDefaults.Scheme)]` + `[HasPermissionSkipValidate]`
  + `[EnableRateLimiting("machine-api")]`. A token self-check, and the pattern every future machine
  controller must copy (`ApiTokenArchitectureTests` enforces: exactly one class-level
  ApiToken-only `[Authorize]`, no `AllowAnonymous`, no `[HasPermission]`, route under the
  middleware prefix, and no other controller may name the scheme).
- **`machine-api` rate limiter**: per client IP, 600/min, in the style of `candidate-auth`. The
  limiter runs AFTER authentication, so it does not protect the token lookup itself (see gaps).
- **Tests**: `ApiTokenArchitectureTests`, `Controllers/ApiTokenControllerIT` (own
  `ApiTokenRealAuthFactory`, a test-only `ApiTokenProbeController` under `/api/v1/machine/probe`
  that reports the middleware's context and the principal's exact claim types).
- **Known gaps**: a flood of BAD tokens costs one indexed Admin-DB lookup each (no negative
  caching, and rate limiting runs after auth); revocation reaches other API instances only after
  their cache TTL (up to 5 minutes); no per-token scopes and no IP allow-list.

## Chunk 46a — machine authentication removed, shared plumbing moved to Hosting (2026-09-30)

- `Program.cs` now calls `AddHireHubDataContexts(builder.Configuration)` and `AddHireHubEmailSender(builder.Configuration)`
  (from `Nullref.HireHub.Hosting`) right after `InstallServicesAllAssemblies`; `DataContextInstaller`/`EmailSenderInstaller`
  are deleted. The exception handlers (`AddExceptionHandler<...>`) come from `Nullref.HireHub.Hosting.Exceptions`;
  `ValidationResponseModels.cs` and `DefaultApiResponses` moved to `Nullref.HireHub.Hosting` (`Exceptions/`, `Controllers/`) on 2026-10-02 so the IntegrationApi and MobileApi share the same convention.
- `AuthInstaller` registers only the staff and candidate JWT schemes; `ApiTokenAuthDefaults` moved to Hosting. The
  `IApiTokenContextService` registration is gone from the RestApi (asserted).
- `ApiTokenArchitectureTests` is inverted (nothing here names the ApiToken scheme or routes under `/machine`);
  `ApiTokenControllerIT` keeps the admin CRUD and the "token rejected on staff and candidate endpoints" checks, and the
  machine-side checks moved to `IntegrationApi.Tests`. RestApi.Tests: 502 -> 487.
- `ApiSpecTest` was not re-run against the real Website folder, so `swagger.json` and the generated Angular client still
  contain `machine-ping`; run it on Windows to regenerate.

## Chunk 46b — `IntegrationClientController` (2026-09-30)

`api/v1/integration-clients` (`ControllerMainPath = "integration-clients"`): `GET` list, `POST` create (200, like the other creates), `PUT {id:guid}` update,
`POST {id:guid}/deactivate`, `POST {id:guid}/activate`; class `[Authorize]` on the default staff scheme, every action
`[HasPermission(ManageCompanySettings)]`, `IMediator` only, `[SwaggerOperation]`, `[FromX, Required]`. Every action returns `IntegrationClientModel`
(list: `ListItemsModel<IntegrationClientModel>`). There is no delete. `ApiTokenController.Create` now needs `integrationClientId` in the body (400 empty, 422
unknown). Errors: slug pattern/length and blank fields 400 (MVC model validation), duplicate slug 409 `slug_taken`, unknown pipeline/recruiter 422, unknown id
404. Verified by `IntegrationClientControllerIT` and an architecture assertion in `ApiTokenArchitectureTests`. The regenerated `swagger.json` and Angular client were NOT
committed from this backend pass (see the coordinator report); the new paths and schemas appear when `ApiSpecTest` is run against the Website folder.

## Chunk 47 — `PublicDemoController` (pick-and-click demo sign-in, 2026-09-30)

`api/v1/public/demo` (anonymous, `[HasPermissionSkipValidate]`, class limiter `demo-staff-login` 20/min/IP): `GET staff-accounts`
(`List<DemoStaffAccountModel>`, its own looser `candidate-auth-demo-links` limiter because the login and `/demo` pages call it on every load) and
`POST staff-login` (`{ key }` -> `LoginResponseModel`, the same shape as `auth/login`). Both answer a bare 404 (`DemoSignInDisabledException`)
unless `DemoSite:StaffLoginsEnabled` is true (false in `appsettings.json`), and `staff-login` also 404s for an unknown key or a missing/inactive user.
The list never contains an email; the sign-in takes the config key, not an address.

**The route shares the `/api/v1/public` prefix with the per-tenant public controllers**, so `PublicTenantResolutionMiddleware` skips the reserved first
segment `demo` (`DemoSignInService.ReservedSlug`) instead of looking it up as a tenant slug; `TenantProvisioningService.GenerateUniqueSlug` never
issues `demo` (a company called "Demo" gets `demo-2`). Do not add a per-tenant public route whose first segment could be `demo`.

**Personas live only in the gitignored `appsettings.development.json`** (`DemoSite:StaffAccounts`), so this is the reference copy (emails are
real seeded users from `Nullref.HireHub.MockData/Catalog/DemoTenants.cs`; the seeder's password is never used by this path). Fields: `key`
(posted back), `tenantSlug` (must match the tenant the email maps to), `email`, `persona`, `title` (config, because `UserAccount` has no title
column), `blurb`. Entries whose user is missing or inactive are simply not offered.

```json
"DemoSite": {
  "CandidateLinksEnabled": true,
  "StaffLoginsEnabled": true,
  "StaffAccounts": [
    { "key": "bw-admin", "tenantSlug": "brightwater-analytics", "email": "alex.morgan@brightwater.example",
      "persona": "Admin", "title": "Head of People", "blurb": "Sets up the company: users, roles, pipelines, settings and every report." },
    { "key": "bw-recruiter", "tenantSlug": "brightwater-analytics", "email": "riley.chen@brightwater.example",
      "persona": "Recruiter", "title": "Senior Recruiter", "blurb": "Runs day-to-day hiring: the board, candidates, emails." },
    { "key": "bw-hiring-manager", "tenantSlug": "brightwater-analytics", "email": "priya.raman@brightwater.example",
      "persona": "Hiring manager", "title": "Engineering Manager, Platform", "blurb": "Owns her open roles: reviews candidates, scorecards and offers." },
    { "key": "bw-interviewer", "tenantSlug": "brightwater-analytics", "email": "marcus.lee@brightwater.example",
      "persona": "Interviewer", "title": "Staff Software Engineer", "blurb": "Sees only his interviews and submits scorecards." },
    { "key": "cg-admin", "tenantSlug": "cedar-grove-health", "email": "helen.brooks@cedargrove.example",
      "persona": "Admin", "title": "HR Director", "blurb": "Sets up the clinic network: users, roles, pipelines, settings and reports." },
    { "key": "cg-recruiter", "tenantSlug": "cedar-grove-health", "email": "luis.ferreira@cedargrove.example",
      "persona": "Recruiter", "title": "Talent Acquisition Partner", "blurb": "Fills clinical roles: the board, candidates, emails." },
    { "key": "cg-hiring-manager", "tenantSlug": "cedar-grove-health", "email": "anita.desai@cedargrove.example",
      "persona": "Hiring manager", "title": "Chief Nursing Officer", "blurb": "Owns nursing requisitions: reviews candidates, scorecards and offers." },
    { "key": "cg-interviewer", "tenantSlug": "cedar-grove-health", "email": "rosa.alvarez@cedargrove.example",
      "persona": "Interviewer", "title": "Charge Nurse", "blurb": "Sees only her interviews and submits scorecards." }
  ]
}
```

Tests: `PublicDemoControllerIT` (real mediator; disabled -> 404 for both endpoints, enabled -> list without any `@`, login returns a token, unknown key
404; it replaces the `JwtSettings` singleton because the test host has no staff signing key), `DemoSignInServiceTests` in Services.Core.Tests.

## Chunk 46c — effects on the RestApi (2026-09-30)

No new controller. `JobController.Update` and `RecordEvent` can now answer 409 `job_managed_by_integration` (client-owned job); `JobModel` has
`integrationClientId`, `integrationClientName`, `externalUrl`; the public career-site models have `externalUrl` and `externalSourceLabel`; the public apply
endpoint answers 409 `apply_on_source_site` for an external job; the integration-client models have `canReadPostings`. Validation 422s carry
`code=validation_failed`. `swagger.json` and the Angular client were regenerated by `ApiSpecTest`.

## Chunk 48 -- `SetupController` and the template endpoints (2026-09-30)

- `GET api/v1/setup/status` (`SetupController`, `[HasPermission(ManageCompanySettings)]`): the wizard's progress; the rest of the wizard uses existing endpoints.
- `PipelineController`: `GET pipelines/templates` and `POST pipelines/from-template` body `{ templateKey, name?, makeDefault }`, both `ManagePipelines` (declared before the
  `{id:guid}` routes, no clash because of the guid constraint). Unknown template -> 422 with the field error on `templateKey`.
- `JobController`: `GET jobs/templates`, `ManageJobs`.
- The `*ControllerIT` classes mock `IMediator`, so they only prove routing and the permission attribute (200 / 403 / 401); an assertion on the response body sees the mock's
  empty result. Behaviour is covered in `Services.Core.Tests`.

## Chunk 51 -- email actions for hiring managers (2026-09-30)

`PublicStaffActionController` (`api/v1/public/{tenantSlug}/staff-actions/resolve` and `/execute`, both POST with a body, `[AllowAnonymous]`, `[HasPermissionSkipValidate]`, rate limit `staff-action` 20/min per client IP, `Cache-Control: no-store`). There is deliberately no GET. Unknown tenant slug is 404 via `PublicTenantResolutionMiddleware`; bad tokens are a normal 200 with a state, identical for forged/unknown/other-tenant tokens.

## Chunk 50a -- reminders for overdue interview feedback (2026-09-30)

`AutomationPollingBackgroundService` now runs FOUR concurrent loops: automation poll, SLA digest, retention purge, and `RunFeedbackReminderLoop` (`FeedbackReminderIntervalMinutes`, default 60, minimum 1; `PollFeedbackRemindersOnce` / `PollFeedbackRemindersForTenant` are `internal` for tests). Like the SLA and retention steps it has no Company check of its own; `IFeedbackReminderService.SendReminders` owns `FeedbackRemindersEnabled`. It lives only in this host (IntegrationApi has no hosted services) and there is no distributed lock, so keep one RestApi instance. `swagger.json` changed only by the two new `CompanyModel` / `UpdateCompanyModel` properties.

## Chunk 50b -- Slack / Teams (2026-09-30)

`ChatChannelController` (`chat-channels`): GET list/get need ManageCompanySettings or ManageAutomations (the automation editor's channel picker); POST, PUT, DELETE and `POST {id}/test` need ManageCompanySettings. `ChatNotificationBackgroundService` is the FIFTH hosted service: it drains `IChatDeliveryQueue` with up to 4 deliveries at once and sets `IsConsumerRunning`. There is no distributed lock, so run it in exactly one host; posts still queued at a restart are lost (v1). `Program.cs` calls `AddHireHubChat` (see Hosting/AGENTS.md; first `IHttpClientFactory` use, no redirects, HttpClient logging removed). New appsettings key `DataProtection:KeysPath` (empty by default; set it in any real deployment so webhook URLs survive restarts). The Test endpoint posts synchronously (single attempt) and records the outcome on the channel.

## `GET /users/me` now returns role names (2026-09-30)

`CurrentUserModel` gained `Roles: List<CurrentUserRoleModel { RoleId, Name }>` (resolved from the tenant's `Role` table in `UserAccountService.GetCurrent()`, ordered by name, dangling ids omitted) next to the unchanged `RoleList` (ids). The endpoint is still `[HasPermissionSkipValidate]` (any authenticated user). Role names are for UI display only; admin access is decided from `Permissions`. There is deliberately NO server-side `CanAccessAdmin`: the admin-permission list lives once on the client (`ADMIN_ACCESS_PERMISSIONS`), and duplicating it here would create a second list to drift. Tests: `UserAccountServiceTests.GetCurrent_*` (no roles, Admin, Recruiter, multiple + dangling) and `UserAccountControllerIT.Me_ZeroPermissionUser_*`. Not run: no .NET SDK in the device VM.

## Workflow read and enforcement (2026-09-30)

`PipelineController.GetWorkflow`: `GET {id:guid}/workflow` (`WorkflowPath`), `[HasPermission(ViewKanbanBoard)]`, sends the generated `GetWorkflowPipelineQuery(id)` and returns `WorkflowModel`
(stages plus the allowed moves; pipelines with no persisted transitions get the defaults derived on the fly). Any stage-changing action that reaches `TicketService.MoveStage`
(`TicketController.MoveStage`/`BulkMoveStage`, hire/offer flows) can now answer `409` with problem code `workflow_transition_not_allowed` (`ConflictException` is mapped by the existing
exception filter; extensions `fromStageId`, `toStageId`, `allowedStageIds`); `BulkMoveStage` reports it per ticket. This supersedes the Chunk 16 wording that a move with no
configured transition is unconditionally allowed. `swagger.json` under the Website was hand-edited to add the path and the `WorkflowModel`/`PipelineTransitionModel` schemas
(ApiSpecTest regenerates it; re-run it in Debug to confirm the file is byte-identical).

## Chunk 52a additions (2026-09-30)

`TicketController.GetBoardSignals` -> `GET /api/v1/tickets/board/signals` (`BoardSignalsPath = "board/signals"`), `[HasJobListPermission(ViewKanbanBoard)]` like `GetBoard`, sends `ListSignalsBoardSignalsQuery`, returns `ListItemsModel<BoardCardSignalsModel>`. A literal two-segment route, so it does not collide with `tickets/{id}`. `swagger.json` regenerated by `ApiSpecTest` (357 added lines, all additive) and the Angular client regenerated with ng-openapi-gen 0.53 from it (4 new files, `models.ts` and `ticket.service.ts` extended).

## Chunk 52c additions (2026-09-30)

`TicketController.Block` -> `POST api/v1/tickets/{id}/block` (`BlockPath = "block"`, body `BlockTicketModel { reason }`, 3 to 280 characters after trimming, else 400) and `Unblock` -> `DELETE api/v1/tickets/{id}/block`. Both `[HasPermission(EditCandidates)]` (401 without a token, 403 without the permission), send `BlockTicketCommand` / `UnblockTicketCommand`, and return the `TicketModel` (with `blockedReason`, `blockedAt`, `blockedByUserId`). Job-level access is enforced in the service (a ticket the caller cannot see is a 404). `PipelineController` passes `minTickets` / `maxTickets` through on add and update stage (on update stage, min > max or a negative gives 400; the same model validation runs on add). `CompanyController` PUT accepts `boardHideClosedAfterDays` 1 to 365 or null (400 outside that range); omitting it means 14, null means never hide. `BoardCardSignalsModel` gained `isBlocked` and `blockedReason`. `swagger.json` was regenerated by `ApiSpecTest`.

## Chunk 52d additions (2026-09-30)

`BoardColorController`, route `api/v1/board`: `GET color-settings` (`[HasJobListPermission(ViewKanbanBoard)]`, returns `BoardColorSettingsModel`: the company colour mode, pill layout and the rules with view names; an EXTRA endpoint the plan did not list, because the board runs with `ViewKanbanBoard` and the rules CRUD needs `ManageCompanySettings`, so the board could not read the rules any other way), `GET color-rules`, `POST color-rules`, `PUT color-rules/{id}`, `DELETE color-rules/{id}` and `PUT color-rules/order` (body `{ ruleIds }`, returns the rules in the new order), all `[HasPermission(ManageCompanySettings)]`. `color-rules/order` is a literal segment, so it does not collide with `color-rules/{id:guid}`. Errors: 400 for a private view, a bad palette key or the 10-rule limit; 404 for an unknown rule or a view the caller cannot see; 409 (`saved_view_in_color_rule`) from `SavedViewController` when a view in use is deleted or un-shared.

`TicketController.GetBoardSignals` takes `[FromQuery] BoardCardColorModeConstants? colorMode`: the viewer's own choice, so the server evaluates rules (and fills `colorRuleId`) when the viewer picked Rules even though the company default is something else. Omitted = the company's mode. `swagger.json` regenerated by `ApiSpecTest` (+699 lines, additive) and the Angular client regenerated with ng-openapi-gen 0.53.

## Chunk 52e additions (2026-09-30)

`TicketController.GetBoard` and `GetBoardSignals` take `[FromQuery] Guid? savedViewId` (`ListBoardTicketQuery(savedViewId)`, `ListSignalsBoardSignalsQuery(colorMode, savedViewId)`). A saved view that is someone else's private view, or does not exist, is a 404 (`KeyNotFoundException`), never a 403. `GET tickets` (`SavedViewId`) now answers 404 for the same case instead of 500. `swagger.json` regenerated by `ApiSpecTest`; `api/fn/ticket/api-v-1-tickets-board{,-signals}-get.ts` gained the `savedViewId` query param by hand in ng-openapi-gen style (`ApiV1TicketsBoardGet$Params` was empty before).


## Chunk 52f additions (2026-09-30)

Two more actions on `AnalyticsController` (fourteen with Chunks 55c and 55b, sixteen with Chunk 55d, all `[HasPermission(ViewAnalytics)]`; the reflection test that counts the `[HttpGet]` methods lives in `Services.Core.Tests/Features/Analytics/Services/AnalyticsServiceTests`, not RestApi.Tests, and was stale until 55d, see below):

```
GET /analytics/stage-flow?jobId=&from=&to=                 StageFlow       -> StageFlowReportModel
GET /analytics/stage-durations?jobId=&stageId=&from=&to=   StageDurations  -> StageDurationsReportModel
```

`jobId` (and `stageId`) are required (missing = 400); `from`/`to` are `DateOnly?` (`yyyy-MM-dd`, swagger `format: date`) and default to the trailing 90 days ending today (UTC). Over 180 days or `from > to` is a 422 (`RequestValidationException`), an unknown job or stage or a confidential job the caller cannot see is a 404. The two routes are not in the report catalog on purpose (they have their own tabs); `AnalyticsService_GetReportCatalog...` still expects ten rows and its path-constant scan skips `StageFlowPath` and `StageDurationsPath`. `swagger.json` regenerated by `ApiSpecTest` (additive: 2 paths, 5 schemas) and the Angular client regenerated with ng-openapi-gen 0.53 from it (`api/fn/analytics/api-v-1-analytics-stage-{flow,durations}-get.ts`, five `models/stage-*` files, `models.ts`, `services/analytics.service.ts`).

## M2

The four context/federation middlewares, `[HasPermission*]` filters and `JwtValidationParametersFactory` moved to `Hosting` (namespaces `Hosting.Middleware/Attributes/Authentication`); `HasAudited` stays here.

## M5 -- push workers (2026-10-01)

`PushDispatchBackgroundService` (5 s `PeriodicTimer`, sixth/seventh hosted services with the scheduler below) takes each provisioned tenant's Pending `Notification` rows (oldest first, 100 per tick) and sends them through `IPushSender` to the party's active devices with a token: no devices, push off for the type, quiet hours (compared in the device's `TimeZone`, UTC when unknown; windows may wrap midnight), already read, or older than 2 hours -> Skipped; any device accepting -> Sent (`PushedAt`); UNREGISTERED/invalid token -> that `DeviceRegistration` is deactivated (and the row Skipped when no device was left); a transient failure counts `PushAttempts` and retries after 15 s then 1 min (in-memory delay), the third failure -> Failed; a permanent refusal -> Failed. Data block is exactly `type`, `route`, `tenantSlug`; the APNs badge is the party's unread notification count. `PushSchedulerBackgroundService` (60 s) runs `IScheduledPushService.PublishInterviewNotifications` (InterviewSoon for the staff on a panel 30 min before; InterviewReminder for the candidate at 24 h and 1 h, skipped when the panel was booked closer to the start than the lead time; idempotent per party+panel+start time+reminder, read from the notification rows) and `IHeldMessageEmailService.SendDue` (the held "new message" emails, see Services.Core). Both are RestApi only, one instance (no lock), and swallow a failing tick so the host never stops. `Program.cs` calls `AddHireHubPush`; config `Firebase:ServiceAccountJson` (compose: `FIREBASE_SERVICE_ACCOUNT_JSON`).

## M13 (credential wallet, staff side)

`CandidateCredentialController` (`candidates/{candidateId}/credentials`: list, `{credentialId}`, `{credentialId}/file`, `POST .../verify`, `POST .../reject` body `{reason}`; ViewCandidates to read, EditCandidates to verify/reject; viewing and verifying are audited as `AuditSubjectTypeConstants.CandidateCredential`; the credential must belong to that candidate's email or it is a 404) and `CredentialTypeController` (`credential-types`: GET with ViewCandidates or ManageCompanySettings, POST/PUT with ManageCompanySettings). `BackgroundServices/CredentialExpiryBackgroundService`: hourly tick, one run per UTC day from 13:00 UTC, one scope per tenant (tenant set first); the work is `ICredentialExpiryService.SendDueRemindersOn` (idempotent through `CandidateCredential.LastReminderDays`). Tested in Services.Core.Tests (`CredentialExpiryBackgroundServiceTests`), like the other workers.

## M14 (availability, job credential requirements)

`CandidateAvailabilityController` (`api/v1/candidates/{candidateId}/availability`, GET only, ViewCandidates; `Exists` false when never filled in). `JobController`: `GET jobs/{id}/credential-requirements` and `PUT` (both ManageJobs; PUT replaces the whole list, an empty list clears it); `CredentialTypeController` GET now also allows ManageJobs so the job form can list the types. `BackgroundServices/AvailabilityReminderBackgroundService`: hourly tick, one run per UTC day from 15:00 UTC, one scope per tenant; the work is `AvailabilityReminderService.SendStaleReminders`. Tests: `CandidateAvailabilityControllerIT`, the credential-requirements region of `JobControllerIT`.

## Chunk 53a (2026-10-03, not compiled or run)

`TicketController.GetCredentialReadiness` -> `GET api/v1/tickets/{id}/credential-readiness` (`CredentialReadinessPath = "credential-readiness"`, `HasJobPermission(ViewCandidates, JobResourceKind.Ticket)`), sends `GetChecklistCredentialReadinessQuery(id)`, returns `TicketCredentialChecklistModel`; 404 for a ticket the caller cannot see. No `[ProducesResponseType]`. The readiness block itself rides `GET tickets/board/signals`. `RestApi.Tests/Controllers/TicketControllerIT` has 3 new tests (OK, 401, 404).

## Chunk 53b (2026-10-03, not compiled or run)

`CredentialExpiryController` (`api/v1/credentials`): `GET expiring?days=90&recruiterUserId=` (`ViewCandidates`; `days` outside 7..182 is clamped, not rejected) sends `GetExpiringCredentialExpiryRadarQuery(days, recruiterUserId)` and returns `CredentialExpiryRadarModel`; `POST {credentialId}/renewal-reminder` (`EditCandidates`, because it contacts the candidate) sends `SendRenewalReminderCredentialExpiryCommand(credentialId)` and returns `RenewalReminderResultModel`; 404 for an unknown credential, 422 with a code for the refusals (see Services.Core/AGENTS.md "Chunk 53b"). Job visibility is applied inside the service. No `[ProducesResponseType]`. `RestApi.Tests/Controllers/CredentialExpiryControllerIT` (7 tests, mocked mediator: OK/403/401 for both actions and the query string reaching the query). Staff still open one candidate's wallet through `candidates/{id}/credentials`.

## Chunk 54a: assignment endpoints (2026-10-03, not compiled or run)

On `TicketController` (reads `[HasJobPermission(ViewCandidates, JobResourceKind.Ticket)]`, writes `[HasPermission(EditCandidates)]`, no per-action `[ProducesResponseType]`): `GET tickets/{id}/assignment`, `POST` (record by hand), `PUT` (details), `POST .../assignment/extend`, `POST .../assignment/end-early`, `POST .../assignment/cancel`. On `CandidateController`: `GET candidates/{id}/assignments` (`ViewCandidates`, list wrapped in an items model, only tickets the caller may see). Rates are in the answers only for callers with `ViewRates`; the service enforces it, not the controller. Tests: `RestApi.Tests/Controllers/AssignmentControllerIT`.

## Chunk 54b: assignment timeline endpoint (2026-10-03, not compiled or run)

`AssignmentController` (new, route `api/v1/assignments`): `GET assignments/timeline?from&to&recruiterUserId&facility` (`DateOnly?` query values), `[HasPermission(ViewCandidates)]` (the same gate as `GET candidates/{id}/assignments`), no per-action `[ProducesResponseType]`, not `[HasAudited]` (like the credential radar). Job visibility is applied inside the service. A window over 18 months or a reversed one is a 422 (`window_too_large`, `invalid_window`). Changing an assignment (extend included) still goes through `tickets/{id}/assignment/...`. Test: `AssignmentTimelineControllerIT` (mocked mediator).

## Chunk 54c: ending-soon endpoints (2026-10-03, not compiled or run)

`AssignmentController`: `GET assignments/ending-soon?days=28` (`[HasPermission(ViewCandidates)]`, 422 `invalid_days` outside 1 to 90), `POST assignments/{id}/redeploy` (body `{jobId}`, `[HasPermission(EditCandidates)]`, returns `RedeployResultModel`; 200 whether a ticket was created or the existing one returned, `created` says which) and `POST assignments/{id}/redeploy-outcome` (body `{outcome, note}`, `EditCandidates`, returns the logged `RedeployOutcomeModel`). No per-action `[ProducesResponseType]`; job and ticket visibility is applied in the service (404 for what the caller cannot see). `AutomationPollingBackgroundService.PollTenant` now also loads active `AssignmentEndingInDays` rules and fires them for every due hired ticket (`AssignmentEndingTrigger`); it returns early only when there is no rule of either time-based kind. Test: `AssignmentRedeploymentControllerIT` (mocked mediator). The mobile Today screen can call `GET assignments/ending-soon` later; it is not wired.

## Chunk 55a: `GET api/v1/desk/me` (2026-10-03, NOT compiled or run)

`DeskController` (`[Authorize]`, `[HasPermissionSkipValidate]`: every number is the caller's own and the service omits what the caller may not see). `GET me?timeZone=` (action `GetMe`) sends `new GetMineDeskQuery(timeZone ?? string.Empty)`. No per-action `[ProducesResponseType]` (the `DefaultApiResponses` convention covers a Get). `PUT /users/me` now also accepts an optional `landingPage`. `swagger.json` was edited by hand.

## Chunk 55c: `GET api/v1/analytics/source-yield` (2026-10-03, NOT compiled or run)

One more `AnalyticsController` action (`GetSourceYield`, thirteen now), `[HasPermission(ViewAnalytics)]`. `GET analytics/source-yield?from=&to=&specialty=` sends `GetSourceYieldAnalyticsQuery(from, to, specialty)`; dates default to the trailing 90 days through `ResolveDays`; over 366 days or `from > to` is a 422. Returns `SourceYieldReportModel`. No per-action `[ProducesResponseType]`. `swagger.json` was edited by hand (path plus four schemas); `ApiSpecTest` should regenerate it and any diff is the truth.

## Chunk 55b: `GET api/v1/analytics/recruiter-conversion` (2026-10-03, NOT compiled or run)

One more `AnalyticsController` action (`GetRecruiterConversion`, fourteen now), `[HasPermission(ViewAnalytics)]`. `GET analytics/recruiter-conversion?from=&to=` sends `GetRecruiterConversionAnalyticsQuery(from, to)`; dates default to the trailing 90 days through `ResolveDays`; over 366 days or `from > to` is a 422. Returns `RecruiterConversionReportModel`. No per-action `[ProducesResponseType]`. `swagger.json` was edited by hand (path plus three schemas, reusing `DeskMetricConstants` and `ReportTypeConstants`); `ApiSpecTest` should regenerate it and any diff is the truth.

## Chunk 55d: `GET api/v1/analytics/demand` and `openings-flow` (2026-10-03, NOT compiled or run)

Two more `AnalyticsController` actions (`GetDemand`, `GetOpeningsFlow`; sixteen analytics actions now, 17 `[HttpGet]` counting the catalog), both `[HasPermission(ViewAnalytics)]`, no `[ProducesResponseType]`. `GET analytics/demand?groupBy=specialty,state` (only that value is accepted, default the same) and `GET analytics/openings-flow?from=&to=`; the flow dates default to today and the Monday 25 weeks before it (26 weeks). Swagger and the generated Angular models were hand-edited. See Services.Core for the rules.

## Chunk 53c: `GET api/v1/candidates/{candidateId}/licence-states` (2026-10-03, NOT compiled or run)

`CandidateLicenceStateController` (`ControllerMainPath = "candidates"`, `LicenceStatesPath = "licence-states"`), one action `Get`, `[HasPermission(ViewCandidates)]`, no `[ProducesResponseType]`; sends `GetForCandidateLicenceStateQuery`. Answers 404 for an unknown candidate. `GET candidates` also takes `licensedIn=OR,WA` (`CandidateListQueryModel.LicensedIn`). `swagger.json` was hand-edited, see the Website notes.

## Chunk 57a: `api/v1/clients` (2026-10-08)

`ClientController` (`ControllerMainPath = "clients"`, `FacilitiesPath`, `ContactsPath`), no per-action `[ProducesResponseType]`: `GET clients` (paged, `ClientListQueryModel`: `Search`, `IncludeInactive`, paging), `GET clients/{id}`, `POST clients`, `PUT clients/{id}`; `GET clients/facilities` (every client's facilities, grouped, the picker's feed), `GET/POST clients/{id}/facilities`, `PUT clients/{id}/facilities/{facilityId}`; `GET/POST clients/{id}/contacts`, `PUT clients/{id}/contacts/{contactId}`. Reads are `[HasPermissionSkipValidate]` (any signed-in staff user); every write is `[HasPermission(ManageClients)]`. Route order matters: the literal `facilities` is declared next to the `{id:guid}` routes, which the `:guid` constraint keeps apart. The job and assignment endpoints gain `facilityId` fields only. `swagger.json` was regenerated by `ApiSpecTest` and checked additive against HEAD. RestApi.Tests: 727 total, the same 26 failures as at HEAD.

## Chunk 58a: submittals on the ticket (2026-10-08)

`TicketController` gains `SubmittalsPath = "submittals"` and `StatusPath = "status"` and three actions (no per-action `[ProducesResponseType]`): `GET tickets/{id}/submittals` (`[HasJobPermission(ViewCandidates, Ticket)]`, `ListForTicketSubmittalQuery`), `POST tickets/{id}/submittals` (`[HasJobPermission(MoveTicketStage, Ticket)]`, `CreateSubmittalCommand`, body `SubmittalDetailsModel`) and `PUT tickets/{id}/submittals/{submittalId}/status` (`MoveTicketStage`, `UpdateStatusSubmittalCommand`, body `UpdateSubmittalStatusModel`). The service still 404s a ticket the caller cannot see and refuses a rate without `ViewRates` (403 `view_rates_required`); contact problems are 422 with `contact_not_found` / `contact_inactive` / `contact_not_at_client`. `PATCH tickets/{id}/stage` takes an optional `submittal` object (`MoveTicketStageModel.Submittal`) for a move into a Submitted-to-client stage. `GET tickets/board/signals` items gain `latestSubmittal`. `SubmittalControllerIT` covers the routes. `swagger.json` was regenerated by `ApiSpecTest` (additive: three routes, five models, enum values).

## Chunk 57b: summaries and client scope (2026-10-08)

`GET clients/{id}/summary` (`ClientController.SummaryPath`, `[HasPermissionSkipValidate]`: a sign-in is enough, like the client list) and `GET jobs/{id}/summary` (`JobController`, `HasJobPermission(ViewKanbanBoard, Job)`) return `SummaryModel`; a confidential job the caller cannot see is a 404. `GET tickets/board` and `GET tickets/board/signals` gain `clientId` and `facilityId`; `GET assignments/timeline` and `GET assignments/ending-soon` gain `clientId`. **Generator trap:** adding a parameter to `AssignmentController.Timeline` made the generated query binder throw `ArgumentNullException (facility)` when `facility` was absent, so the action passes `facility ?? string.Empty` (comment in the code); reordering the parameters did not help. `SummaryControllerIT` covers both routes, and `swagger.json` was regenerated by `ApiSpecTest`.

## Chunk 58b: submittals list (2026-10-09)

`SubmittalController` (route `submittals`, `[HasJobListPermission(PermissionConstants.ViewKanbanBoard)]`, no per-action `[ProducesResponseType]`): `GET submittals?mine&awaiting&noReply&status&clientId&from&to&search&pageNumber&pageSize` -> `ListSubmittalQuery`, returns `PaginatedResponseModel<SubmittalListItemModel>`. `PUT companies` accepts `submittalFeedbackHours`. `AutomationPollingBackgroundService` polls `SubmittalAwaitingFeedback` rules every cycle with the company window. `SubmittalListControllerIT` covers the route (the 58a `SubmittalControllerIT` is a different file; do not overwrite it). `swagger.json` was regenerated by `ApiSpecTest`.

## Chunk 57c: client credential requirements (2026-10-09)

`ClientController`: `GET clients/{id}/credential-requirements` (`HasPermissionSkipValidate`, any signed-in user, returns `ListItemsModel<ClientCredentialRequirementModel>`) and `PUT clients/{id}/credential-requirements` (`ManageClients`, body `SetClientCredentialRequirementsModel`, replaces one scope). `CredentialTypeController` GET also allows `ManageClients` so the client page can load the type list. No per-action `[ProducesResponseType]`. Test: `ClientCredentialRequirementControllerIT`.

## Chunk 58c: duplicate check (2026-10-09)

`TicketController`: `GET tickets/{id}/submittals/duplicates` (`GetSubmittalDuplicates`, `HasJobPermission(ViewCandidates, Ticket)`, path constant `DuplicatesPath`) returns `SubmittalDuplicateCheckModel`; 404 for a ticket the caller may not see. The refusal itself comes from `POST tickets/{id}/submittals` and the stage move as the usual 422 `transition_rule_failed`. No per-action `[ProducesResponseType]`. Tests in `SubmittalControllerIT`.

## Chunk 59a: pipeline grid (2026-10-09)

- `GET api/v1/tickets/grid` (`TicketController.GetGrid`, `[HasJobListPermission(ViewKanbanBoard)]`, `[FromQuery, Required] TicketGridQueryModel`, mediator `ListTicketGridQuery`); `PATCH api/v1/tickets/{id}/fields` (`ExecutePatchFields`, `[HasPermission(EditCandidates)]`, `PatchFieldsTicketCommand`); `PUT api/v1/saved-views/{id}/grid-state` (`SavedViewController.UpdateGridState`, `[HasPermissionSkipValidate]`, the service checks ownership).
- Action names must start with Get / Create / Update / Delete / Upload / Execute / Queue (`ApiConventionTests.EveryAction_IsNamedForTheDefaultApiResponsesConvention`): `SaveGridState` failed it, `UpdateGridState` passes.
- Generated Angular query names for paged endpoints are PascalCase (`PageNumber`, `PageSize`, `Order`, `Search`, `AssigneeIds` repeated).
- `RestApi.Tests`: the controller ITs use a mock mediator, so they assert the command sent and the status mapped, not service behaviour. `Fake.Of<PaginatedResponseModel<TicketGridRowModel>>()` throws (DateOnly / DateTime); build the result by hand.

## Chunk 59c: CSV export (2026-10-09)

- `GET tickets/grid/export` (`TicketController.GetGridExport`, `[HasJobListPermission(ViewKanbanBoard)]`), `GET candidates/export` (`CandidateController.GetExport`, ViewCandidates), `GET submittals/export` (`SubmittalController.GetExport`, `[HasJobListPermission(ViewKanbanBoard)]`), `GET analytics/export` (`AnalyticsController.GetExport`, ViewAnalytics). Each returns `CsvFile(...)` from `ApiControllerBase`: `text/csv; charset=utf-8`, `Content-Disposition: attachment`, `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`. No per-action `[ProducesResponseType]`.
- `ExportControllerIT` covers the headers, the BOM, 401 / 403, the filters reaching the service and 422 `export_too_large`. Use a plain status check, not `AssertOkResponse` (it asserts JSON).

## Chunk 59b: hotlists (2026-10-09)

- `HotlistController` (`api/v1/hotlists`): `GetList`, `Get`, `GetItems` (`{id}/items`), `Create`, `Update`, `Delete`, `CreateItems` (POST `{id}/items`), `ExecuteRemoveItems` (POST `{id}/items/remove`), `UpdateItemOrder` (PUT `{id}/items/order`, 204), `ExecuteEmail` (POST `{id}/email`, EditCandidates), `GetExport` (`{id}/export`, `text/csv`). Everything except the email is `HasPermissionSkipValidate`: the service checks ownership and visibility. Action names must start with Get / Create / Update / Delete / Upload / Execute / Queue (`ApiConventionTests`).
- Mediator names come from the service methods: `ListHotlistQuery`, `ListItemsHotlistQuery`, `AddItemsHotlistCommand`, `GetHotlistExportQuery`. A command with no result mocks as `IRequest<Unit>` with `ReturnsAsync(Unit.Value)`.

## Chunk 60b: queues (2026-10-09)

- `QueueController` (`api/v1/queues`): `GetCounts` (`counts`), `GetList` (`{kind}`, `QueueKindConstants` by name), `GetSavedView` (`views/{savedViewId:guid}`). `SavedViewController.UpdateQueuePin` (`PUT {id}/queue-pin`). Action names must start with Get / Create / Update / Delete / Upload / Execute / Queue.
- A pinned view that is not the caller's, or not pinned, is a 404; the 11th pin is a 422 with code `queue_pin_limit`.

## Chunk 62a: spread (2026-10-09)

- `GET analytics/spread?from&to&groupBy` (`GetSpread`, path constant `SpreadPath`) carries two stacked `[HasPermission]` attributes: ViewAnalytics AND ViewRates. Default range is the trailing 90 days (`ResolveDays`). It is not a report-catalog row, so the catalog test excludes `SpreadPath`.
- `GET analytics/export?Report=spread&GroupBy=...` serves the same table (59c writer); the service refuses a caller without ViewRates.
- `POST assignments/{ticketId}/extend` accepts `newPayRate` and `newBillRate` (additive; Integration and Mobile APIs unchanged).

## Chunk 62b: recruiter targets (2026-10-09)

- `RecruiterTargetController` (`api/v1/recruiter-targets`): `GetList`, `Create`, `Update` (`PUT {id}`: amount and first day only), `Delete`; every action `[HasPermission(ManageUsers)]`. The ViewRates rule for spread rows is in the service (403 on create, 404 on update and delete, hidden from the list), not an attribute. My Desk and the Team tab read targets inside `desk/me` and `analytics/recruiter-conversion`; no other endpoint. Additive fields on both responses; the Integration and Mobile APIs are unchanged.

## Chunk 61: calendar (2026-10-09)

- `CalendarController` (`api/v1/calendar`): `GetEvents` (`from`, `to` as `DateOnly`, `types`, `mine`, `timeZone`) and `GetUnscheduled` (`calendar/unscheduled`), both `[HasPermission(ViewKanbanBoard)]`. The generated query constructors reject null strings, so the controller passes `types ?? string.Empty` and `timeZone ?? string.Empty`. Range errors are 422 with a code.

## Chunk 63a: `GET api/v1/analytics/cross-tab` (2026-10-09)

- `AnalyticsController.GetCrossTab` (`CrossTabPath`), `[HasPermission(ViewAnalytics)]`, no `[ProducesResponseType]`; `from`/`to` default to the trailing 90 days (`AnalyticsRanges.Days`), `groupBy` is passed through (a bad pair is a 422 from the service). The report-catalog test did not need a new row (it is not a catalog report); the CSV export takes `report=cross-tab&groupBy=rows,columns`.

## Chunk 63c: `GET api/v1/analytics/time-to-fill-chart` (2026-10-09)

- `AnalyticsController.GetTimeToFillChart` (`TimeToFillChartPath`), `[HasPermission(ViewAnalytics)]`, no `[ProducesResponseType]`; `from`/`to` default to the trailing 90 days (`AnalyticsRanges.Days`); more than 366 days or from after to is a 422 from the service. Not a catalog report (excluded from the catalog path check like the other tab reports). The CSV export takes `report=time-to-fill-chart`.

## Chunk 63d: `api/v1/digests` and the weekly digest loop (2026-10-09)

- `ScheduledDigestController` (`ControllerMainPath = "digests"`): list, `options`, create, `PUT {id}`, `DELETE {id}`, `POST {id}/send-now` (action `ExecuteSendNow` because of the naming convention test). All `[Authorize]` + `[HasPermissionSkipValidate]`: the service only ever touches the caller's own digests.
- `AutomationPollingBackgroundService` has a fifth loop, `RunWeeklyDigestLoop` (`WeeklyDigestIntervalMinutes`, default 15), `PollWeeklyDigestsOnce` and `PollWeeklyDigestsForTenant` (a scope per tenant, `IScheduledDigestService.SendDue()`). Each tenant's digest tick takes `IDistributedLockService.TryAcquire(WeeklyDigestLockName(tenantId))` first (2026-10-11); a host that does not get it skips silently (Debug log) and the lease is released in `await using`, so several hosts may run; `LastSlotStartUtc`/`LastSentAt` idempotence stays.

## Chunk 63e: `GET api/v1/wallboard` (2026-10-09)

- `WallboardController` (`ControllerMainPath = "wallboard"`): one `Get` action, `[Authorize]` + `[HasPermissionSkipValidate]`, `timeZone` query passed through (`GetWallboardQuery(timeZone ?? string.Empty)`), no `[ProducesResponseType]`.

## Chunk 63f: `GET api/v1/tickets/compare` (2026-10-09)

- **Two to four tickets (2026-10-11):** the limit is `TicketCompareRules.MaxTickets` (4); fewer than 2 or more than 4 is a 422 validation error on `ticketIds`. Swagger summary: "Compares two to four candidates on the same job side by side" (Website `swagger.json` and the generated `api/services/ticket.service.ts` comments were edited by hand to match).
- `TicketController.GetCompare` (`ComparePath = "compare"`), `[HasJobListPermission(ViewKanbanBoard)]`, `[FromQuery] TicketCompareQueryModel` (repeat `ticketIds`), no `[ProducesResponseType]`. The static `compare` segment is not shadowed by `{id:guid}`.

## Wallboard kiosk token (2026-10-11)

- `WallboardController` has `kiosk-token` GET/POST/DELETE, `[HasPermission(ManageCompanySettings)]`; POST is `Cache-Control: no-store` and returns the plaintext once.
- `PublicWallboardController`: `GET api/v1/public/{tenantSlug}/wallboard`, `[AllowAnonymous]`, `[HasPermissionSkipValidate]`, `[EnableRateLimiting("public-career-site")]`. The token travels only in the `X-Kiosk-Token` header (a query-string token is ignored); response is `no-store`; wrong, absent or revoked is 404. Not audited per request. Swagger and the generated client are hand-patched.

## Chunk 64a (2026-10-29)

- `AnalyticsController`: `GET booked-gp?weeks=13` (`GetBookedGp`) and `GET heads-on-billing?from&to` (`GetHeadsOnBilling`), both ViewAnalytics; the class now has 23 actions (pinned in `AnalyticsServiceTests`, and both paths are in the report-catalog exclusion list). `heads-on-billing` calls `HeadsOnBillingRules.Resolve` in the controller, so a bad range is a real 422 before the mediator. Booked GP without ViewRates is a 200 with null money.
- `AnalyticsControllerIT` mocks the mediator: a 422 raised inside the service has to be simulated with `ThrowsAsync(new RequestValidationException(...))`.
- The RestApi test run regenerates `Website/swagger.json` and the generated Angular client in the container (ship only the files whose CR-stripped hash changed).


## Chunk 65a (2026-10-29)

- `ClientController`: `GET clients/{id}/scorecard?from&to` (ViewAnalytics; 200 with money nulled without ViewRates). `AnalyticsController`: `GET analytics/client-scorecards?from&to` (now 24 actions pinned in `AnalyticsServiceTests`; the path is in the catalog exclusion list). Export: `report=client-scorecard` needs `clientId` (422 otherwise), `report=client-scorecards`.


## Chunk 65b (2026-10-29)

- `AnalyticsController`: `GET analytics/gp-concentration?from&to` (stacked `[HasPermission(ViewAnalytics)]` + `[HasPermission(ViewRates)]`, so 25 actions pinned and a second stacked action in `AnalyticsController_EveryActionRequiresViewAnalytics`; the path is in the catalog exclusion list). CSV `report=gp-concentration` (position 23, audit id `...17`) is 403 without ViewRates.


## Chunk 66a (2026-10-29)

- `AnalyticsController`: `GET analytics/supply-demand?horizonDays=30` (ViewAnalytics, 422 outside 1-180; 26 actions pinned; path in the catalog exclusion list). CSV `report=supply-demand` (position 24, audit id `...18`) with `HorizonDays`. `GET candidates` and `GET candidates/export` accept `availableWithinDays`, `specialty`, `benchState`.


## Chunk 66b (2026-10-29)

- `JobController`: `GET jobs/{id}/licence-reach` with stacked `[HasJobPermission(ViewKanbanBoard, JobResourceKind.Job)]` + `[HasPermission(ViewCandidates)]` (AND: `HasPermissionAttribute` allows multiples, `HasJobPermission` is a separate filter; a test shows 403 with only one of the two). 404 for an unknown job or a confidential job the caller cannot see. Audit: `[HasAudited(Candidate, ListView, ..., routeParam: null)]` because the route id is a job id.

## Chunk 67a (2026-10-29)

- `AssignmentCancellationReasonController` (`assignment-cancellation-reasons`): `GET` (ManageOutcomeReasons OR ViewKanbanBoard OR EditCandidates; `includeInactive`), `POST` and `PUT {id}` (ManageOutcomeReasons). `AnalyticsController` `GET analytics/fall-offs` (ViewAnalytics; `groupBy ?? string.Empty`).
- Cancel and end-early bodies now require `cancelledBy` and `cancellationReasonId`.

## Chunk 67b-1 (2026-10-29)

- `TicketController`: `GET/PUT tickets/{id}/assignment/evaluation` (ViewCandidates on the ticket / EditCandidates), `POST .../evaluation/{evaluationId}/clear-do-not-return` (ManageDoNotReturn). `CandidateController`: `GET candidates/{id}/evaluation-summary` (ViewCandidates). `AnalyticsController`: `GET analytics/evaluations` (ViewAnalytics).
- `EvaluationPrivacyTests`: "candidate-facing" = controllers under the candidate route plus every class-level `[AllowAnonymous]`; no `*Evaluation*`/`*DoNotReturn*`/`*WouldRehire*`/`Rating` in their responses; both openapi files must not mention them except `ManageDoNotReturn` once in MobileApi's permission enum (and the one interviewer-scorecard `rating`).

## Chunk 67c (2026-10-29)

- `AnalyticsController`: `GET analytics/retention-cohorts` (`GetRetentionCohorts`, ViewAnalytics) and `GET analytics/clinician-ltv` (`GetClinicianLtv`, ViewAnalytics; money nulled without ViewRates, a 200). CSV keys 29-31.

## Chunk 68a (2026-10-29)

- `CandidateController`: `PUT candidates/{id}/home-location` (`UpdateHomeLocation`, EditCandidates). `TicketController`: `GET tickets/{id}/distance` (`GetDistance`, `HasJobPermission(ViewCandidates, Ticket)`). MobileApi `PUT candidate/profile/home-location`. IntegrationApi: three optional home fields (additive). Hosts call `.Include<IZipCentroids>()`.

## Chunk 68c (2026-10-29)

- `JobController`: `GET jobs/{id}/nearby-candidates` (`GetNearbyCandidates`, tenant-wide ViewCandidates, audited ListView, 404 for jobs the caller cannot see, `withinMiles` 25/50/100/250). `GET candidates` and `GET candidates/export` take `NearFacilityId`, `NearZip`, `WithinMiles`. No openapi change for Integration or Mobile.

## Chunk 68d (2026-10-29)

- `AnalyticsController.GetPlacementMap` (`GET analytics/placement-map?includeFlows=`, ViewAnalytics; GP null without ViewRates, a 200). CSV key `placement-map` = 32 (audit id ...0020). The wallboard and kiosk routes are unchanged; their model gained `placementMap`.

## Chunk 64b (2026-10-29)

- `AssignmentController.GetClearToStart` (`GET assignments/clear-to-start?days=14`, ViewCandidates, 422 `invalid_days`, money null without ViewRates). The radar route now returns `gpAtRisk`, `totalGpAtRisk`, `gpAtRiskAvailable`.

## Chunk 69 (2026-10-29)

- `SourceSpendController` (`GET/PUT source-spend`, ManageSourceSpend + ViewRates), `AnalyticsController.GetSourceRoi` (`GET analytics/source-roi`, ViewAnalytics, money null without ViewRates). CSV key `source-roi` = 33 (audit id ...0021); the analytics action pin count is 32.

## Chunk 70 (2026-10-29)

- `AnalyticsController.GetFileCompleteness` (`GET analytics/file-completeness?month=`, ViewAnalytics, month validated before the mediator: 422), `CredentialTypeController.UpdateRole` (`PUT credential-types/{id}/role`, ManageCompanySettings). CSV keys `file-completeness` = 34 (audit id ...0022) and `incomplete-files` = 35 (...0023).
