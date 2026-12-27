# AGENTS.md — Nullref.HireHub.RestApi.Tests

**Nothing in this project has been compiled or run.** It was scaffolded and filled entirely in an
environment with no dotnet SDK available. Every class, member name, and API signature below was
reasoned from reading source directly (this repo, the reference project, northwindtherapy, and the pinned
`Nullref.Common.Testing` package's IL/XML docs) — not guessed, but also never compiler-checked. A
real `dotnet build` followed by `dotnet test` against this project is the critical next step
before relying on anything here. If `PermissionControllerIT` (the smallest, most-scrutinized file)
doesn't pass, treat every other file in `Controllers/` as suspect until it does.

## What this project is

A `WebApplicationFactory`-based integration test host for `Nullref.HireHub.RestApi`, closing the
"no `WebApplicationFactory`-equivalent test host" gap `RestApi/AGENTS.md` has flagged as a known
gap since its own Chunk 3. One `*ControllerIT.cs` class per controller under
`Controllers/`, covering all 26 controllers in `Nullref.HireHub.RestApi/Controllers/`.

Also touched, outside this project:
- `src/Directory.Packages.props` — added `PackageVersion` entries for `Nullref.Common.Testing`
  (2026.906.1725) and `Microsoft.AspNetCore.Mvc.Testing` (10.0.5); neither was previously pinned.
- `src/Nullref.HireHub.RestApi/Nullref.HireHub.RestApi.csproj` — added an `InternalsVisibleTo`
  `AssemblyAttribute` for `Nullref.HireHub.RestApi.Tests`, matching the reference project's own RestApi
  csproj. Needed because every controller's `ControllerMainPath`/`XxxPath` consts are `internal`.
- `src/Nullref.HireHub.slnx` — the new project's `<Project Path="..." />` entry (confirmed present,
  right after `Nullref.HireHub.RestApi`).

## The DB-swap mechanism

`CustomWebApplicationFactory : WebApplicationFactory<Program>` builds three InMemory
`DbContextOptions<T>` (Admin/Tenant/Demographic), suffixed with one shared `Guid.NewGuid():N` per
factory instance so parallel test classes never collide, `EnsureCreated()`s all three, and seeds
the Tenant one via `new TenantSeedDataService().Seed(seedContext)` — the same seeding call
`Nullref.HireHub.Services.Core.Tests/TestBase.cs` already proves works (full
`Permission` catalog, three default Roles, default six-stage Pipeline).

`ConfigureWebHost` does two things:

1. **`ConfigureAppConfiguration`** injects a non-empty, throwaway `["ConnectionString"]` value so
   `AddHireHubDataContexts`'s fail-fast check doesn't fire while `InstallServicesAllAssemblies` runs
   during the real host build (which happens before `ConfigureTestServices` gets a chance to
   replace anything). The value is never actually connected to.
2. **`ConfigureTestServices`** removes and replaces every DB registration `AddHireHubDataContexts`
   made, with the same `.Create(options, tenantId)` calls `TestBase.cs` already uses:
   `DbContextOptions<AdminDataContextType>` → InMemory `AdminOptions`;
   `DbContextOptions<TenantDataContextType>` → InMemory `TenantOptions`, registered as a
   **singleton, directly** (see "A real production bug" below);
   `Func<Guid, DbContextOptions<TenantDataContextType>>` → always returns `TenantOptions`
   regardless of the `Guid` argument; the transient per-request `TenantDataContextType` →
   replaced to **ignore** `IUserContextService.TenantId` entirely and always resolve the one fixed
   `CustomWebApplicationFactory.TenantId`; `DemographicDataContextType` → same shape.

This last point is deliberate and load-bearing: every request in one factory/`IClassFixture` is
arranged (via `TestAuthHandler`, below) to authenticate as a user of that one fixed tenant anyway,
so there's never a reason for the test host to resolve a different tenant.

### A real production bug found while building this (re-verified, not just a test-scaffold quirk)

**`AddHireHubDataContexts.cs` never registers `DbContextOptions<TenantDataContextType>` directly** —
confirmed by reading `Nullref.HireHub.Hosting/DataContexts/DataContextRegistration.cs`: it registers
`DbContextOptions<AdminDataContextType>` as a plain singleton, but for `TenantDataContextType` it
only registers `Func<Guid, DbContextOptions<TenantDataContextType>>` (added specifically for
`TenantProvisioningService`'s brand-new-tenant case, per that file's own "BUG FIX (2026-09-21)"
comment, which says a single pre-resolved `DbContextOptions<TenantDataContextType>` was
deliberately removed because it "can never be correct for a tenant id that doesn't exist yet").

But `Middleware/UserFederationMiddleware.cs`'s `Invoke` method has this parameter — confirmed by
reading the file directly:

```csharp
public async Task Invoke(
    HttpContext context,
    AdminDataContextType adminContext,
    Microsoft.EntityFrameworkCore.DbContextOptions<TenantDataContextType> tenantOptions,
    IMemoryCache cache,
    ILogger<UserFederationMiddleware> logger)
```

`UserFederationMiddleware` is a conventional (non-`IMiddleware`) class — its `Invoke` method's
non-`HttpContext` parameters resolve from the current request's `IServiceProvider`, standard
ASP.NET Core convention-based middleware behavior. Since `DbContextOptions<TenantDataContextType>`
is never registered directly anywhere in `AddHireHubDataContexts`, this should throw
`InvalidOperationException: Unable to resolve service for type
'DbContextOptions\`1[...TenantDataContext]' while attempting to activate
'UserFederationMiddleware'` on **every real authenticated API call** outside
`UserFederationMiddleware.AnonymousPathSegments` (`/api/v1/auth`, `/swagger`, `/favicon.ico`).

This project's own `ConfigureTestServices` registering `DbContextOptions<TenantDataContextType>`
as a singleton (needed anyway for the DB swap above) happens to also satisfy this DI resolution
inside tests — so it will not surface as a test failure here, even though it would very likely
surface as a real 500 on `dotnet run` in production. **This was not fixed in production code**
(out of scope for a test project) — the fix belongs in `AddHireHubDataContexts.cs`: register
`DbContextOptions<TenantDataContextType>` directly for the general per-request case, the same way
`AdminDataContextType`'s options are registered, separate from the brand-new-tenant `Func`. This
could not be confirmed by actually running the app (no SDK available) — treat it as a strong,
source-verified hypothesis that a real `dotnet run` against an authenticated endpoint should
confirm or refute quickly.

## The auth-faking mechanism

Deliberately does **not** reuse `Nullref.Common.Testing.MockAuthenticationHandler` (confirmed to
exist in the pinned package, a 1:1 mirror of the reference project's own handler). That handler's fixed
Azure-AD-style identity fits the reference project's model, where the controller's `IMediator` is mocked and
nothing downstream ever resolves a permission from a real user row. **HireHub has no `IMediator`
to mock** — every controller calls its feature service directly against a real (if in-memory)
database, so both federation and authorization are live code paths a fake identity has to satisfy
for real. `TestAuthentication.cs` hand-ports the mechanics instead:

1. A test calls `.WithPermission(PermissionConstants.X, ...)` on the outgoing
   `HttpRequestMessage` — a local extension method this project defines (mirroring how the reference project's
   own `WithPermission` is also a local extension, not part of `Nullref.Common.Testing`, in both
   codebases). **Zero arguments** (`.WithPermission()`) means "a real, authenticated user with no
   permissions at all" — use this, not `WithInvalidAuthorizationHeader()`, to prove a **403**
   rather than a 401.
2. This sets one header, `X-Mock-User-Permission` (comma-joined `PermissionConstants` names) — the
   constant name matches `Nullref.Common.Testing.MockAuthenticationHandler`'s own for ecosystem
   consistency, but it is this project's own constant/handler; the real
   `Nullref.Common.Testing.MockAuthenticationHandler` is never registered here.
3. `TestAuthHandler.HandleAuthenticateAsync` reads that header: **absent** (including a request
   built with `WithInvalidAuthorizationHeader()`, which only sets `Authorization` — this handler
   never looks at that header at all) → `AuthenticateResult.NoResult()` → `[Authorize]` 401s, which
   is why `WithInvalidAuthorizationHeader()` still works here even though it was written for a
   different handler. **Present** → parsed into zero-or-more `PermissionConstants`, handed to
   `TestUserProvisioner`.
4. `TestUserProvisioner` (one singleton per `CustomWebApplicationFactory`) caches by permission
   SET (order-independent): the first request for a given set inserts a real `Role` (exactly those
   permissions) + a real `UserAccount` (that role, active) directly into the seeded InMemory
   `TenantDataContext` via plain EF `Add`/`SaveChanges` — not through `IUserAccountService.Create`,
   which enforces a password policy and Admin-DB mirroring neither needed here. Subsequent
   requests for the same set reuse the cached `UserId`.
5. The handler builds a `ClaimsPrincipal` with exactly two claims — `NameIdentifier` and
   `UserFederationMiddleware.TenantIdClaimType` (`"hirehub_tenant_id"`) — **deliberately no `Email`
   claim**. `UserFederationMiddleware` still runs, but its own null-email guard short-circuits it
   immediately, which is why `AdminDataContext.UserMapping` never needs seeding in this scaffold.
6. `CheckPermissionFilter` then runs for real against the real (in-memory) DB — a permission the
   caller's manufactured `Role` doesn't contain genuinely 403s, exactly like a real
   under-permissioned caller. This is not a mock of the authorization *decision*, only of how the
   caller's identity got established.

**Do not seed `AdminDataContext.UserMapping`** to make a fake user "real" — it's pointless, per
step 5. **Do not use `WithInvalidAuthorizationHeader()` to test a 403** — it produces a 401. Use
`.WithPermission()` with zero args (any authenticated user, no permissions) or with a permission
other than the one required.

## The `DomainPath` convention every future IT class MUST follow

```csharp
private static TestUrl DomainPath => BaseUrl().Add(XyzController.ControllerMainPath);
```

`BaseUrl()` (on `IntegrationTestBase`) returns `new TestUrl("api/v1/")`. Append further segments
the way the reference project's `AssessmentControllerIT` does: `DomainPath.AddGuid()`,
`DomainPath.Add(XyzController.SomeSubPath)`, `DomainPath.Add(someSpecificGuid)` (confirmed —
`TestUrl.Add` does have a `Guid` overload alongside `Add(string)` and `AddGuid()`'s always-random
one). Requires `XyzController.ControllerMainPath` to be visible, which it is automatically via the
`InternalsVisibleTo` above. For a controller whose `ControllerMainPath` bakes a route-template
segment into itself (`InterviewKitController`), the usual `DomainPath` convention doesn't fit — use
a local helper instead (see `InterviewKitControllerIT.cs`'s `KitPath(Guid panelId)`).

For a `PATCH` action, use `CreateRequest(HttpMethod.Patch, ...)` — `IntegrationTestBaseScaffold`
has no dedicated `CreatePatchRequest`.

## `.WithPermission(...)` — what it actually does

Not a mock of authorization. It provisions (or reuses a cached) real `Role` + `UserAccount` row in
the same InMemory tenant database every other request in the class uses, holding exactly the
permission set passed in, and authenticates the outgoing request as that user. `CheckPermissionFilter`
/`CheckJobPermissionFilter`/`CheckJobListPermissionFilter` then run unmodified against that real
row. See "The auth-faking mechanism" above for the full mechanics.

## Coverage — known gaps and partial-coverage controllers (punch list)

Every one of the 26 controllers has a `*ControllerIT.cs` file with at least a happy-path and an
unauthenticated `[Fact]` per action. The following is what a future engineer should read before
assuming any given action is fully covered:

- **`InterviewKitController`** — `Create`/`Update`/`Get` only have 401 coverage (plus a genuine
  fixture-free 403 for `Get`, via its `CanReadPanel` short-circuit). **No 200/happy-path test
  exists for any of its three actions** — `Get`'s 200 needs a real Ticket→Job chain plus a
  job-scoped role assignment satisfying `IJobAuthorizationService.HasResourcePermission` for the
  fake test user, which nothing in this scaffold currently provisions; `Create`/`Update`'s 200
  needs a real `InterviewPanel` (pointing at a real Ticket/Job) **and** a Scorecard already
  defined on that job (both throw `InvalidOperationException` otherwise). Left as `// TODO:`
  comments in the file itself rather than guessed at.
- **`JobController`** — no 403/Forbidden test per action (only `PermissionControllerIT`'s one
  stack-level 403 smoke test covers that path for this controller's permission set). No test
  exercises the `JobRoleActor` job-scoped-grant *fallback* branch of `[HasJobPermission]` — every
  job-scoped action here is satisfied via the tenant-wide fast path only.
- **`TicketController`** — same two gaps as `JobController` (no per-action 403, no job-scoped-grant
  fallback coverage), flagged with a `// TODO:` comment in the file.
- **`ScorecardSubmissionController`** — `GetMine`/`CreateOrUpdateMine`/`SubmitMine` rely on a
  `GetOrCreateUserIdAsync` helper that discovers the fake test user's internally-fabricated
  `UserId` by matching its manufactured `Role`'s exact permission set back in the DB — this is a
  discovery mechanism this batch invented, not proven anywhere else in the scaffold. Worth a
  second look once a compiler is available.
- **`PublicApplicationController`** — **`UploadResume` has no test at all.** `RestApi`'s
  `appsettings.json` ships `"ResumeStoragePath": ""` by design (fails fast on first use when
  empty) and `CustomWebApplicationFactory` doesn't override it for this controller's test class
  the way `CandidateControllerIT` does for its own resume tests — asserting a status here would
  have been a guess. `RecordFunnelEvents`'s unknown-job-id behavior is also untested (no local
  exception handling to reason from).
- **`PublicSchedulingController`** — `Select`'s happy path depends on `ICalendarSyncService`
  resolving to a no-op implementation in the test host; not traced through DI registration to full
  certainty.
- **`TenantController`** — the one `[Fact]` here provisions a brand-new tenant into the *same*
  shared InMemory tenant DB every other test in the class uses (per `CustomWebApplicationFactory`'s
  fixed-tenant DB swap) rather than an isolated one — expected to be harmless under InMemory's
  relaxed constraint enforcement, but unverified.
- **`RoleController`** — `Update`/`Delete`'s `RoleNotEditableException` → 400 branch (editing a
  seeded non-editable built-in role) is not exercised.
- No controller in this project has a 404 test (`Get`/`Update`/`Delete` against a random,
  never-created id) — out of scope for this pass, which prioritized happy-path/401(/403 for some
  batches) coverage.
- No test anywhere in this project exercises `[HasJobPermission]`/`[HasJobListPermission]`'s
  job-scoped-`JobRoleActor`-grant fallback path (as opposed to the tenant-wide fast path) — would
  need a new `TestAuthentication.cs` helper (e.g. `.WithJobRole(jobId, role)`) this scaffold
  doesn't yet have.

## Other things worth knowing

- `CandidateController.UploadResume`/`GetResume` needed one shared-infrastructure fix:
  `CustomWebApplicationFactory.ConfigureAppConfiguration` now also injects a throwaway,
  non-empty `["ResumeStoragePath"]` (a fresh temp directory per factory instance), since
  `LocalDiskResumeStorageService`'s constructor throws on the empty string `appsettings.json`
  ships by design. This is additive shared scaffold infrastructure, not scoped to
  `CandidateControllerIT.cs` alone — but note it was **not** applied to
  `PublicApplicationControllerIT`'s test class (see `UploadResume` gap above).
- Every `Create`/`Update`-shaped action across this whole project returns `Ok(...)`, never
  `Created(...)`/`201` — confirmed per-controller by reading the actual action body, not assumed
  from the reference project's `AssessmentController` convention. Only `Delete*` actions and a couple of
  others returning `NoContent()` assert `AssertNoContentResponse`.
- Every fixture row is arranged through a real prior HTTP call (a private `CreateXAsync` helper) or
  a direct EF insert against `TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId)`
  — never a mocked/stubbed service — per this project's explicit preference. Direct-EF insertion is
  used specifically for entities reached only via an opaque token (`Offer.Token`,
  `InterviewSlotOffer.Token`, `Ticket.PortalToken`) or a multi-step state machine, to seed the
  target state directly rather than walking every intermediate HTTP transition.
- Every `Public*Controller` test class seeds one `Tenant` row (`Slug = "acme-test"`,
  `IsCreated = true`) into `AdminDataContextType` so `PublicTenantResolutionMiddleware` resolves
  the slug. That row's own `Id` does **not** need to equal `_factory.TenantId` — the DB swap always
  resolves the one fixed tenant database regardless of which tenant id the middleware sets, which
  simplifies every public-controller fixture significantly.

## Run

No dotnet SDK was available anywhere in this session, so this has never been run. Once one is
available:

```
cd src/Nullref.HireHub.RestApi.Tests
dotnet test
```

Per the scaffold's own priority order: get `PermissionControllerIT` passing first (it's the
smallest and most load-bearing proof that the auth-faking chain works at all), then move on to the
rest of `Controllers/`.

## MessageControllerIT

Uses `CandidateHubRealAuthFactory` (real candidate auth). Covers 401s on both route sets (none, staff
token on candidate routes, expired/forged tokens, candidate token on staff routes), permission 403s,
and an end-to-end candidate <-> staff conversation. Written without a dotnet SDK, then run in the
cloud workspace: full `RestApi.Tests` 463/463.

## API-token tests after Chunk 46a (2026-09-30)

`ApiTokenArchitectureTests` now asserts the inverse of Chunk 45 (no controller names the ApiToken scheme, none is routed under
`/machine`, the handler/middleware/ping controller types are gone from the RestApi assembly). `ApiTokenControllerIT` covers the
staff admin CRUD (checking the token row in the Admin DB instead of pinging), that the old `api/v1/machine/ping` is 404 for every
caller, that an API token is 401 on staff and candidate endpoints, and that the ApiToken scheme and `IApiTokenContextService` are
not registered. Whether a token really authenticates (expiry, revocation, cache, tenant context) is tested against the machine
host in `Nullref.HireHub.IntegrationApi.Tests`. The test-only probe controller moved there too.

## Integration-client and token-binding tests (Chunk 46b, 2026-09-30)

`Controllers/IntegrationClientControllerIT.cs` (own factory type `IntegrationClientRealAuthFactory`, real staff JWT scheme): 401 anonymous, 403 without
`ManageCompanySettings` (nothing changes), CRUD and wire shape, tokens and `lastSeenAt` from the Admin DB, 409 `slug_taken`, 400 invalid slug/blank fields, 422
unknown pipeline/recruiter, 404 unknown id, idempotent activate/deactivate, no delete route, an API token is 401 here. `ApiTokenControllerIT` now seeds a client
(`SeedClient`) and binds every created token; new checks for the bound id/name, 400 for a missing or empty client, 422 for an unknown one, and null client fields
for a legacy token. `ApiTokenArchitectureTests` also asserts the new controller's permission and scheme. Full `RestApi.Tests`: 517 (was 491); the 516 run without
`ApiSpecTest` here were all green, and `ApiSpecTest` was run in a scratch copy of `src` (it writes into the Website folder, which the Angular work owns).

## Chunk 46c additions (2026-09-30)

`IntegrationClientControllerIT.CanReadPostings_...` (default off, set on create, toggled on update; the wire-shape test lists `canReadPostings`),
`JobControllerIT.Update_ClientManagedJob_Returns409WithTheStableCode` and `PublicApplicationControllerIT.Apply_ForAnExternalJob_Returns409WithTheStableCode`
(mocked mediator throws the `ConflictException`; the real guards are covered in Services.Core.Tests). Full run: 524 (was 521). `ApiSpecTest` writes LF
files into `Website/src/app/api` and `swagger.json`: the diff only shows real changes, but those files are LF in the working tree (unlike most of the repo).

## Chunk 46d additions (2026-09-30)

`AuditControllerIT.Search_ReturnsTheMachineActorColumns_OfAnIntegrationWrite` checks that `GET /audit` returns `actorApiTokenId`, `actorIntegrationClientId` and the `ExternalReference`
subject type. `ApiSpecTest` regenerated `swagger.json` and the Angular client for those additions (audit model fields, subject type enum); nothing else in the RestApi changed. Count: 525.

## Chunk 46e additions (2026-09-30)

`TicketControllerIT.Get_ReturnsWhereTheApplicationCameFromAndWhatTheIntegrationClientsFormCollected` checks the ticket model's `integrationClientId`, `integrationClientName`, `source` and
`externalSubmission`. `ApiSpecTest` regenerated `swagger.json` and the Angular client (ticket model fields, two new types). Count: 526.

## Chunk 51 -- email actions for hiring managers (2026-09-30)

`PublicStaffActionControllerIT` uses the real mediator: resolve is no-store, GET is 405, a query-string token is ignored, approve then replay gives Used, forged tokens look identical, a not-allowed decision is 422 and keeps the link, unknown slug 404, 21st call in a minute is 429, plus reflection architecture tests.

## Chunk 50b tests (2026-09-30)

`Chat/ChatWebhookSenderTests.cs` uses fake HTTP handlers (no network; one loopback `HttpListener` test proves redirects are not followed) and covers the Data Protection protector. `Controllers/ChatChannelControllerIT.cs` covers routes and permissions.

## Chunk 52a tests (2026-09-30)

Six cases in `TicketControllerIT` (`GetBoardSignals_*`): 200 and the mediator receives `ListSignalsBoardSignalsQuery`; the JSON is camelCase with string enums and contains no amount/compensation; 403 with `ViewCandidates` only and with no permission (and the query is never sent); 401; and a reflection check that the action carries the same `[HasJobListPermission]` argument and route as `GetBoard`. `ApiSpecTest` regenerated `swagger.json` (Debug also calls `npm run generate:test`, which needs the Website's `node_modules`; without npm the file is still written first).

**Baseline in this container:** RestApi.Tests was 591 before 52a (the 587 in the 50b notes is stale) and 597 after. **Two tests fail before and after, unrelated to 52a:** `PipelineControllerIT.GetWorkflow_UnknownPipeline_ReturnsNotFound` and `GetWorkflow_WithViewKanbanBoardPermission_ReturnsTheStagesAndTheAllowedMoves` (the response is an empty default `WorkflowModel` and 200 for an unknown pipeline, as if the mocked mediator answered instead of the real one). Not investigated further.

## Chunk 52c tests (2026-09-30)

`TicketControllerIT`: `POST` and `DELETE` `tickets/{id}/block` (401 without a token, 403 without `EditCandidates`, 200 with it and the mediator receives `BlockTicketCommand`/`UnblockTicketCommand` with the id and reason; 400 for an empty, 2-character or 281-character reason). `PipelineControllerIT`: update stage passes `minTickets`/`maxTickets` through (asserted on the captured `UpdateStagePipelineCommand`); min > max and a negative give 400. Add stage shares the same model validation but has no dedicated controller test. `CompanyControllerIT`: `boardHideClosedAfterDays` 0 and 366 give 400; a value, an explicit null and an omitted property are asserted on the captured `UpdateCompanyCommand` (omitted = 14, null = never hide). The mediator is mocked, so these tests assert what the controller SENDS (capture the command), never what a handler would return. `swagger.json` regenerated by `ApiSpecTest`.

**Numbers:** RestApi.Tests 597 before 52c, 610 after (+13). The same two `PipelineControllerIT.GetWorkflow_*` tests fail before and after. IntegrationApi.Tests 158, unchanged.

## Chunk 52d tests (2026-09-30)

`BoardColorControllerIT`: every route's permission (401 without a token, 403 without `ViewKanbanBoard` for `color-settings` and without `ManageCompanySettings` for the rules), what the mediator receives on create, update, delete and reorder, 400 for a bad colour and for a repeated id in the new order, and the `colorMode` query string reaching `ListSignals` from `TicketController` (omitted = the company's). `CompanyBoardColourIT`: PUT company passes `boardCardColorMode` and `boardCardPills` through, and rejects 4 pills, a repeated pill and an unknown value with 400.

**Numbers:** RestApi.Tests 610 before 52d, 629 after (+19; 627 pass, the same two `PipelineControllerIT.GetWorkflow_*` tests fail before and after). IntegrationApi.Tests 158, unchanged.

## Chunk 52e tests (2026-09-30)

`TicketControllerIT`: `savedViewId` reaches `ListBoardTicketQuery` and `ListSignalsBoardSignalsQuery` (and omitted means null); a `KeyNotFoundException` from the service is a 404 on both endpoints.

**Numbers:** RestApi.Tests 629 before 52e, 632 after (+3; 630 pass, the same two `PipelineControllerIT.GetWorkflow_*` tests fail before and after). IntegrationApi.Tests 158, unchanged.


## Chunk 52f tests (2026-09-30)

`AnalyticsControllerIT` (+12): `stage-flow` and `stage-durations` return 200 and the mediator receives the query with the job, stage and dates (`DateOnly`); omitted dates default to a 90-day span ending today; 401 without a token; 403 with `ViewCandidates` or only `ViewKanbanBoard` and the query is never sent; a missing `jobId` is 400; a `RequestValidationException` from the service is 422 and an `EntityNotFoundException` is 404; the JSON is camelCase with string enums, ISO dates, `counts` arrays and `targetDays`, and the durations JSON contains no "candidate". The mediator is mocked, so the 180-day rule itself is tested in Services.Core.Tests.

**Numbers:** RestApi.Tests 632 before 52f, 644 after (+12; 642 pass, the same two `PipelineControllerIT.GetWorkflow_*` tests fail before and after). IntegrationApi.Tests 158, unchanged. `ApiSpecTest` regenerated `swagger.json`.

## Chunk 54a (2026-10-03, not compiled or run)

`Controllers/AssignmentControllerIT`: mocked-mediator checks for each ticket/candidate assignment action (status codes, permission attributes, 401/403).

## Chunk 54b (2026-10-03, not compiled or run)

`Controllers/AssignmentTimelineControllerIT`: `GET assignments/timeline` (200 with ViewCandidates and defaults, query string reaches `GetAssignmentTimelineQuery`, 403 with another permission, 401).

## Chunk 54c (2026-10-03, not compiled or run)

`Controllers/AssignmentRedeploymentControllerIT`: `GET assignments/ending-soon` (200 with ViewCandidates, default 28 days and a passed `days` reach `ListEndingSoonAssignmentRedeploymentQuery`, 403, 401), `POST .../redeploy` (200 with EditCandidates, empty job id 400, ViewCandidates-only 403) and `POST .../redeploy-outcome` (200, 403, 401). The mediator is mocked, so the rules are tested in Services.Core.Tests.

## Chunk 55a: desk tests (2026-10-03, NOT compiled or run)

`Controllers/DeskControllerIT` checks that `GET api/v1/desk/me` needs a signed-in user, passes the time zone through (an empty string when absent) and returns the model. **Not run.**

## Chunk 55c: source-yield tests (2026-10-03, NOT compiled or run)

`AnalyticsControllerIT` gained five tests for `GET analytics/source-yield`: parameters reach the query, 90-day default, camelCase/enum/date JSON, 401, 403 without `ViewAnalytics`. The reflection test that counts `[HttpGet]` methods may need its expected number raised if it exists in this form; not checked by running.

## Chunk 55b: recruiter-conversion tests (2026-10-03, NOT compiled or run)

`AnalyticsControllerIT` gained five tests for `GET analytics/recruiter-conversion`: dates reach the query, 90-day default, camelCase/enum/date JSON, 401, 403 without `ViewAnalytics`. **Not run.**

## Chunk 55d: demand and openings-flow tests (2026-10-03, NOT compiled or run)

`Controllers/AnalyticsControllerIT` has a "Demand and OpeningsFlow (Chunk 55d)" region of nine tests (permission gating, defaults, 422s, the confidential rule, shape). Not compiled or run.

## Chunk 53c: licence-state tests (2026-10-03, NOT compiled or run)

`Controllers/CandidateLicenceStateControllerIT` (200 with ViewCandidates, 403, 401) and `CandidateControllerIT.List_PassesTheLicensedInFilterOn_Chunk53c` (the query string reaches `.Query.LicensedIn`). Not compiled or run.

## Chunk 59b (2026-10-09)

- `Controllers/HotlistControllerIT` (9 tests): routes, 401 / 403 / 404 / 409, the per-entry result body, the 204 on reorder and the CSV headers. `ListItemsModel` and `PaginatedResponseModel` need `using Nullref.Common.ModelBases.Models`; `ConflictException` is in `Nullref.HireHub.Services.Models`.
- The suite is 785 tests with the same 26 failures as before 59b.

## Chunk 60b (2026-10-09)

- `Controllers/QueueControllerIT`: routes, 401 / 403 / 404 (a queue the viewer may not see), paging, the order and the pinned-view route. Four queue-pin tests in `SavedViewControllerIT` (owner only, the limit, unpin, the list shows the flag).
- The suite is 799 tests with the same 26 failures as before 60b.

## Chunk 62a (2026-10-09)

- `AnalyticsControllerIT` gained a "Spread (Chunk 62a)" region: both permissions return OK, either alone is 403, no token is 401.
- The suite is 802 tests with the same 26 failures as before 62a.

## Chunk 62b (2026-10-09)

- `Controllers/RecruiterTargetControllerIT`: the list needs ManageUsers (ViewAnalytics or ViewRates alone is 403, no token 401), create sends its body, a duplicate is 409 `target_exists`, a spread row without ViewRates is 403 `view_rates_required`, update and delete send the id and an unknown row is 404.
- The suite is 805 tests with the same 26 failures as before 62b.

## Chunk 61 (2026-10-09)

- New: `Controllers/CalendarControllerIT` (the controller passes every parameter on, the dates are required, a refused range is 422, ViewKanbanBoard is required and an anonymous caller gets 401).
- The suite is 813 tests with the same 26 failures as before 61.

## Chunk 63a (2026-10-09)

- Extended `Controllers/AnalyticsControllerIT`: cross-tab sends the range and `groupBy`, ViewAnalytics is required (other permission 403, no token 401).

## Chunk 63c (2026-10-09)

- Extended `Controllers/AnalyticsControllerIT`: time-to-fill-chart sends the range, ViewAnalytics is required (other permission 403, no token 401).

## Chunk 63d: digests (2026-10-09)

- `ScheduledDigestControllerIT` covers the six actions (signed-in, no permission, the id and body reach the command). The `SendNow` action must be named `ExecuteSendNow` or the convention test fails.

## Chunk 63e: wallboard (2026-10-09)

- `WallboardControllerIT`: zero-permission user is OK, the time zone reaches the query, no token is 401. The mocked mediator returns `new WallboardModel()` (`Fake.Of` cannot build a `DateOnly`).

## Chunk 63f: compare (2026-10-09)

- `TicketCompareControllerIT`: ids reach the query in order, ViewAnalytics is 403, no token is 401, a `KeyNotFoundException` from the mediator is 404.
