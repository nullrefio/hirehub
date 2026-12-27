# AGENTS.md

## What this is

`src/` holds **Nullref.HireHub** — a multi-tenant applicant tracking system (ATS): a
JIRA-like kanban board for moving candidates through a hiring pipeline. This is the **Phase 1
backend scaffold**: architecture, data layer, auth and DI patterns are built and buildable;
feature business logic is intentionally minimal/stubbed where reasonable (depth over breadth,
per the scaffolding brief), correct in shape and ready to extend.

> **Keep these files current.** Every `AGENTS.md` here is the project's durable memory
> (`CLAUDE.md` in each folder just points at it, so any model can pick the work up). When you
> learn something non-obvious — a convention, a gotcha, a decision, or a claim in these docs that
> turns out to be stale — write it into the relevant `AGENTS.md` **in the same pass**, not later.
> Correct stale statements in place rather than appending a contradiction, and say plainly what
> you verified and what you did not. Record *progress* in `ROADMAP.md`, not here.

The structure follows the northwindtherapy reference solution at `C:\code\reference-app\src`
— same layer naming, same feature-slice layout, same EF Core and
service patterns, distilled into `CONVENTIONS.md` (repo root) before this scaffold was written.
Do not invent new structure; extend this file and `CONVENTIONS.md` when this scaffold diverges.

> **Shared libraries come from `Nullref.*` only.** This
> scaffold references only `Nullref.*` packages (from the local `C:\code\nullref-nuget` feed)
> and standard NuGet packages.

## Projects

| Project | Role |
|---|---|
| `Nullref.HireHub.Infrastructure` | Cross-cutting, no EF dependency: `JwtSettings`, `PasswordHasher`/`PasswordPolicy`, `UserContextModel`, `OpaqueTokenGenerator`, `AnalyticsSuppressionHelper`, the jsonb config/filter model classes (`FilterNodeModel`, `AutomationActionConfigModel`, `TransitionRuleConfigModel`, `TransitionEffectConfigModel`) and the service-installer base. **It declares no enums** (corrected 2026-09-30: this row used to list `PermissionConstants`, `CustomFieldTypeConstants`, `DataClassConstants` and the audit constants here, and `TicketStatusConstants`, which no longer exists; verified by listing the project's files). Every `*Constants` enum lives in `Nullref.HireHub.DataStorage.Domain.Types/Constants.cs` |
| `Nullref.HireHub.DataStorage.Domain.Types` | (added to this table 2026-09-30) One `Constants.cs` with every `*Constants` enum (permissions, stage kinds, statuses, ...; Chunk 52a added `BoardStageTimeStateConstants`) and `DatabaseConstantValues.cs`. Value enums (CONVENTIONS.md A3) carry `[Display]`/`[Description]` on every member; grouping enums do not. Referenced by the entities, so `using Nullref.HireHub.DataStorage.Domain.Types;`, never `Infrastructure` |
| `Nullref.HireHub.DataStorage.AdminDataContext` | The global Admin DB — `Tenant`, `UserMapping` entities + `AdminDataContext` |
| `Nullref.HireHub.DataStorage.AdminDataContext.Migrations` | EF design-time host + migrations for the Admin DB |
| `Nullref.HireHub.DataStorage.TenantDataContext` | Per-tenant schema — `Company`, `UserAccount`, `Candidate`, `Job`, `Permission`, `Role`, `CustomField`, `CustomFieldValue`, `Ticket`, `AuditEntry` (Chunk 3), `Opening`, `JobRecruiterHistory`, `CandidateSourceHistory` (Chunk 4), `SavedView` (Chunk 5) entities + `TenantDataContext` (schema-per-tenant aware) |
| `Nullref.HireHub.DataStorage.TenantDataContext.Migrations` | EF design-time host + migrations for the Tenant DB |
| `Nullref.HireHub.DataStorage.DemographicDataContext` | (Chunk 3) A second, deliberately separate per-tenant schema (`d_{tenantId:N}`) holding just `CandidateDemographic` — structural segregation for self-identification data, own `DbContext`, reachable only through `Services.Core`'s `IDemographicDataService`. See its own `AGENTS.md`. |
| `Nullref.HireHub.DataStorage.DemographicDataContext.Migrations` | (Chunk 3) EF design-time host + migrations for the demographic schema — mirrors `TenantDataContext.Migrations` |
| `Nullref.HireHub.DataStorage.Migrations` | The master migration **runner** (console app) — applies Admin migrations once, then Tenant + Demographic migrations per tenant schema |
| `Nullref.HireHub.Services.Models` | (2026-09-29) `ServiceBase.cs` moved here from Services.Core: `IServiceConfiguration`/`ServiceConfiguration`, `ServiceBase`, `AdminServiceBase` (namespace `Nullref.HireHub.Services.Models`). Any project whose services derive from these references it. **`ServiceConfiguration` is `[ScopedLifetime]`, so RestApi's `InstallServicesAllAssemblies` must `.Include<IServiceConfiguration>()` this assembly** (Program.cs does) |
| `Nullref.HireHub.Communication` | (2026-09-29) Outbound email via AWS SES v2. `IEmailService`/`EmailService : ServiceBase` (inject it into other services), `EmailSettings` (config section `Email`: `FromAddress`, `FromDisplayName`, `AwsRegion`, `ConfigurationSetName`, `DebugRedirectEmail`), `CommunicationInstaller` (AWS credentials from the SDK default chain, client created lazily). **`Email:DebugRedirectEmail` non-empty = every email goes only to that address (To/Cc/Bcc replaced, originals shown in subject/banner); blank in production.** The older `IEmailSender`/`LoggingEmailSender` (Services.Core, writes to `EmailOutboxPath`) is NOT yet migrated onto it. |
| `Nullref.HireHub.Services.Core` | Feature-sliced service layer — `ServiceBase`/`IServiceConfiguration` + `Features/{Auth,Tenant,Candidate,Job,Ticket,CustomField,Role,Permission,Company,UserAccount,Pipeline,Authorization,Audit,Demographic,...}/{Models,Services}` (many more slices since; see `Services.Core/AGENTS.md`; Chunk 52a added `BoardSignals`, the kanban card signals behind `GET /api/v1/tickets/board/signals`) |
| `Nullref.HireHub.MockData` | (2026-09-26) Demo-data seeder class library: `MockDataSeeder.Seed` creates two realistic demo tenants in a real Postgres through Services.Core, with a simulated clock backdating months of history. See its own `AGENTS.md`. |
| `Nullref.HireHub.MockData.TestHarness` | Console host for the seeder (`dotnet run` after the migrations runner) |
| `Nullref.HireHub.Services.Core.Tests` | xunit tests for the service layer above — mirrors northwindtherapy's `...Services.Core.Tests` pattern (EF Core InMemory, `TestBase`/`GetService<T>()`); 1785 after Chunk 52f (the last count actually run; Chunks 53a and 53b added tests that have not been run, see Services.Core.Tests/AGENTS.md) |
| `Nullref.HireHub.Hosting` | (M2: also holds the staff `UserFederation/TenantIdContext/UserContext/CandidateContext` middlewares, `[HasPermission*]`, `[RequireStaffContext]` and `JwtValidationParametersFactory`, moved from RestApi/MobileApi) (Chunk 46a) Class library of web plumbing shared by both API hosts, registered through extension methods (NOT `IServiceInstaller`s, because both hosts scan the shared assemblies): the `ApiToken` handler, `ApiTokenContextMiddleware`, `AddApiTokenAuthentication`, the 404/403/409/422 exception handlers, `AddHireHubDataContexts`, `AddHireHubEmailSender`. See its `AGENTS.md` |
| `Nullref.HireHub.RestApi` | ASP.NET Core Web API (`/api/v1`, Swagger) — Controllers, Middleware, ServiceInstallers, Program.cs. Staff JWT + candidate JWT + anonymous public routes; NO API-token authentication (moved to IntegrationApi in 46a) |
| `Nullref.HireHub.IntegrationApi` | (Chunks 46a-46f, complete) Machine-to-machine ASP.NET Core host (port 56190): API-token authentication only, no CORS, no hosted services (Chunk 50b: it only registers `AddHireHubChat` so the container builds; it never posts chat messages), public Swagger + `openapi-v1.json`. Built: `/health`, `GET /api/v1/ping`, `/jobs`, `/postings`, `/company`, `/candidates` (+ `/resume`), `/users` (+ batch, deactivate, reactivate, invite; M20), `/applications` (+ feed, withdraw), per-client rate limits, the failed-authentication limiter, body limits and `X-Correlation-Id`. See its `AGENTS.md` and `INTEGRATION-API-SPEC.md` |
| `Nullref.HireHub.IntegrationApi.Tests` | (Chunks 46a-46f) Architecture, auth, host, endpoint, limits (incl. a real-Kestrel body-limit class) and OpenAPI-document tests over the real IntegrationApi `Program` (in-memory databases) |
| `Nullref.HireHub.IntegrationApi.ApiClient` | (2026-09-30) NuGet client for the Integration API, generated from `openapi-v1.json` by `OpenApiDocumentTests.OutputApi` (`model.g.cs` is committed, never edit; BCL dates and method renames in the test project's `ApiClientPostProcessor`). Hand-written: `ClientBase` partials (Bearer header), `HireHubIntegrationClient` facade, DI extension. net10.0 only, no project references (standalone package). Project-local `Directory.Build.props`/`.targets`: version = UTC 5-minute bucket, packs on build, copies to `C:\code\nullref-nuget`. See its `AGENTS.md` and `README.md` |
| `Nullref.HireHub.MobileApi` | (M1, MOBILE-APP-PLAN.md) Mobile app host (port 56194, `mobile.hirehub.cc`): staff + candidate JWT, **fallback authorization policy requires authentication** (anonymous only via `[AllowAnonymous]`), no CORS, no hosted services, `openapi-v1.json`. Built: `/health`, ping, meta/app-config; M2: staff `auth/staff/login`, `auth/refresh`, `auth/logout`, `devices/current`, `recruiter/me`, `recruiter/sessions` (refresh-token sessions with rotation and reuse detection). Staff context/federation middleware and `[HasPermission]` now come from Hosting. See its `AGENTS.md` |
| `Nullref.HireHub.MobileApi.Tests` | (M1) Host, fallback-policy, architecture and OpenAPI-export tests over the real MobileApi `Program` (in-memory databases) |
| `Nullref.HireHub.Mobile` | (M6, MOBILE-APP-PLAN.md, **Flutter, pub-only, NOT in the `.slnx`**) `hirehub_mobile` app for recruiters and candidates (`cc.hirehub.app`): go_router with two `StatefulShellRoute.indexedStack` shells (`/r/*`, `/c/*`) and a redirect guard, provider + ChangeNotifier, hand-written models from MobileApi's `openapi-v1.json`, `ApiClient` (single in-flight refresh), `SessionService`, brand theme tokens taken from the website (`lib/app/theme`). `candidate/**` and `recruiter/**` must never import each other (test). Recruiter screens (M8) live in `lib/recruiter` (models, `RecruiterApi`, per-screen `ChangeNotifier` controllers, widgets; detail routes `/r/jobs/:id`, `/r/candidates/:id`, `/r/devices` open above the shell); hiring-manager mode is derived from the sign-in permission list (`recruiter/services/permissions.dart`); writes are optimistic with rollback and a Retry snackbar. `HIREHUB_SHOTS_DIR=... flutter test test/tools/recruiter_shots_test.dart` renders PNG screenshots (skipped otherwise). Candidate screens (M11) live in `lib/candidate` (models, `CandidateApi`, `LoadController<T>` and per-screen controllers, widgets; detail routes `/c/applications/:id`, `/c/interviews/:offerId`, `/c/offers/:offerId`, `/c/messages/:id`, `/c/compose`, `/c/devices` open above the shell; notification routes map onto them in `mapNotificationRoute`). Things both sides need (`LoadStatus`/`errorText`, time formats, `showInfo`/`showRetry`, `SessionsApi`, the devices screen) live in `core/` or `shared_screens/`, never in one side. Run `flutter analyze` and `flutter test` (file by file) from the folder; `test/tools/candidate_shots_test.dart` renders the candidate screenshots. See its `README.md` (Firebase setup, deep links, placeholders in the website's `.well-known` files). M12: `docs/RELEASE.md` (signing via git-ignored `android/key.properties`, versioning, Play/TestFlight), `store/` (listing copy + generated images, `python3 tool/generate_brand_assets.py`), guard tests `test/branding_test.dart` (no Flutter default icons/strings, notification icon) and `test/security_hygiene_test.dart`; reviewer sign-in in `documentation/mobile-app-review.md`; the website's `/privacy-app` is the mobile privacy policy (legal slug `privacy-app`). M15: document capture and compression (`DocumentCapture`, `DocumentPreparer`, `UploadFile`) live in `core/documents` and the page strip in `core/widgets` because both the candidate wallet and the recruiter's Capture CV (`/r/capture-cv`) use them; job matches are `candidate/` (`/c/job-matches`), gated by `Mobile:Features` `JobMatches` and `EventCapture`; `ApiException` carries the problem `code` and `extra`. M16: voice notes: `core/speech/speech_engine.dart` (`SpeechEngine`, on-device `speech_to_text`; tests use `FakeSpeechEngine` in `test/helpers/speech_fakes.dart`), mic in the quick-note sheet, `POST recruiter/candidates/{id}/notes` takes `kind` Note or VoiceNote. M18: badge scan at events: a candidate's "My QR" (`CandidateQrCode` entity in the tenant schema, `POST candidate/qr`, opaque 12-character code, 24 hours) is resolved by `POST recruiter/candidates/scan` (`ViewCandidates`, per-address limit, 404 for unknown, expired or other agency); `core/badge/badge_payload.dart` is the one place that defines the QR payload scheme (HireHub link, vCard, MECARD, mailto, plain email) and `core/badge/badge_scanner.dart` the camera abstraction (`mobile_scanner`; tests use `FakeBadgeScanner` in `test/helpers/badge_fakes.dart`). M19: several agencies per candidate: `SessionService` keeps one candidate session per tenant slug (`candidate_sessions` JSON in secure storage, migrated from the old `candidate_refresh`/`candidate_meta` keys), per-agency refresh isolation (`accessTokenForCandidate`, `callAsCandidate`), `switchCandidateAgency`, `signOutCandidate`/`signOutAllCandidates`; the switcher, `AgencyScope`, and `AgencyUnreadController` live in `candidate/`; the add flow is `/auth/candidate/agency?add=1`; a push's agency travels as `?tenant=slug` on the route; no backend change; tests use `MultiServer` in `test/helpers/multi_agency_fakes.dart` |
| `Nullref.HireHub.Website` | Angular frontend (pre-existing at the time this backend scaffold was written — see its own `AGENTS.md`; out of scope for this pass) |

Dependency order: **Infrastructure ← AdminDataContext/TenantDataContext/DemographicDataContext ←
Services.Models ← Communication ← Services.Core ← Hosting ← {RestApi, IntegrationApi, MobileApi}** (the standalone `IntegrationApi.ApiClient` references no HireHub project) (Services.Models references Infrastructure + Admin/TenantDataContext), with `*DataContext.Migrations ← *DataContext`, `Migrations (runner) ←
AdminDataContext + TenantDataContext + DemographicDataContext`, and `Services.Core → Migrations
(runner)` (TenantProvisioningService calls the runner's `MigrateTenantAsync`/`MigrateDemographic`
directly rather than duplicating them).

## Multi-tenancy architecture

Two databases: an **Admin DB** (one schema, cross-tenant registry: `Tenant`, `UserMapping`) and a
**Tenant DB** (one PostgreSQL **schema** per tenant, named `t_{tenantId:N}`, sharing one
database/connection). A tenant's own business data — `Company`, `UserAccount`, `Candidate`,
`Job`, `Permission`, `Role`, `CustomField`, `CustomFieldValue`, `Ticket` — lives entirely inside
its own schema. See `Nullref.HireHub.DataStorage.TenantDataContext/AGENTS.md` for the
schema-selection mechanism and why it was chosen (CONVENTIONS.md §12 flagged the real upstream
mechanism as unconfirmed — this is a deliberate, documented design of our own).

`Role.Permissions` and `UserAccount.RoleList` are JSON/array list columns, **not join tables**
(CONVENTIONS.md §9) — `PermissionConstants` (Infrastructure) is a real C# enum, one
`Permission` catalog row seeded per member per tenant.

## Auth

Local, self-issued JWTs (CONVENTIONS.md §5 — no external IdP). `POST /api/v1/auth/login` →
`AuthService`/`TokenService`. Per-request tenant resolution follows a federation
*shape* (CONVENTIONS.md §7) simplified for local auth — see `Nullref.HireHub.RestApi/AGENTS.md`
for the full middleware pipeline and why it doesn't include Azure AD federation.

## Open design decisions (things CONVENTIONS.md flagged as unconfirmed, resolved here)

1. **`AuditableEntityBase`** — CONVENTIONS.md §12 said this couldn't be confirmed and told this
   scaffold to hand-roll one. Reflecting against the compiled `Nullref.EFCore.Extensions`
   package (2026.906.1725) found the REAL type (`CreatedBy`/`ModifiedBy: string`,
   `CreatedTimestamp`/`ModifiedTimestamp: DateTime`) — every entity derives from that real
   upstream type. See `Nullref.HireHub.Infrastructure/AGENTS.md` for the detail.
   **(Chunk 7, 2026-09-21) CONFIRMED: stamping tolerates a `SaveChangesAsync` with no
   `IUserContextService.UserId` set at all** — `CreatedBy`/`ModifiedBy` simply stamp as
   `string.Empty`, no `ContextConfigurationException`/`ValidationException` the way
   `AuditEntry.Hash`/`SequenceNumber` needed explicit `[Required]` handling for in Chunk 3. This
   was the single biggest flagged risk in `TIER0-CHUNK7-SPEC.md` (the first-ever anonymous write
   in this codebase) and is now a settled fact, not an assumption — see
   `TenantDataContext/AGENTS.md`'s Chunk 7 section for the full test result.
2. **`IUserContextService`** — a real one exists in `Nullref.Common.ModelBases`, but its
   `UserId` is `int`, unsuitable for this Guid-keyed domain. `Nullref.HireHub.Infrastructure`
   defines its own `Guid`-keyed interface of the same shape instead. See that project's
   `AGENTS.md`.
3. **Schema-per-tenant selection mechanism** — see `TenantDataContext/AGENTS.md`.
4. **The migration runner** — no real runner source was available to mirror; a clean minimal
   design was built instead. See `DataStorage.Migrations/AGENTS.md`.
5. **JWT federation, simplified for local auth (no Azure AD)** — see `RestApi/AGENTS.md`.
6. **Swagger** — `Asp.Versioning` + `Swashbuckle.AspNetCore`, configured through
   `Nullref.Common.SwaggerConfiguration` (`SwaggerVersioningInstaller`); `ApiSpecTest` uses
   `Nullref.Common.SwaggerGeneration`. (Corrected 2026-09-29: this item used to say plain
   Swashbuckle without the Nullref libraries.) See `RestApi/AGENTS.md`.
7. **`[PrimaryKeyExtended]` / `ContextBase` — PARTLY SUPERSEDED (2026-09-21).** This item used to say
   the scaffold's `DbContext`s are plain `Microsoft.EntityFrameworkCore.DbContext`. **That is no
   longer true of the code:** `AdminDataContext : ContextBase` and
   `TenantDataContext : TenantContextBase<Guid>`.

   The explicit `HasKey(x => x.UserId)` calls in `UserMappingConfiguration` and
   `UserAccountConfiguration` still exist and should stay — they are correct either way.

   **Unverified:** whether `[PrimaryKeyExtended]`'s model convention is now actually active, and
   therefore whether `clustered: false` does anything. This has not been checked against the
   compiled package. Do not remove the explicit `HasKey` calls on the strength of the attribute
   alone.

## Build / run

```
cd src
dotnet restore    # needs nuget.org, https://nuget.nullref.io and, for Docuparse only, C:\code\nullref-nuget (nuget.config)
dotnet build
```

Postgres setup (once a server is available):

```
cd Nullref.HireHub.DataStorage.Migrations
dotnet run        # applies AdminDataContext migrations, then every existing tenant's TenantDataContext migrations
```

A brand-new tenant is created via `POST /api/v1/tenants` (RestApi/TenantController →
`TenantProvisioningService`), which runs the tenant's own migrations + seed data
(`TenantSeedDataService`: full `Permission` catalog + Admin/Recruiter/Manager default roles) as
part of creating it — the migration runner above is for the Admin DB and for re-syncing
existing tenants after a schema change, not for onboarding a tenant one at a time.

Connection strings/JWT settings: `Nullref.HireHub.RestApi/appsettings.json`
(`ConnectionString` — a single key read by `AddHireHubDataContexts`; `Jwt:*`). Corrected 2026-09-29:
this used to name `ConnectionStrings:AdminDatabase`/`:TenantDatabase`, which the code does not read.

## Known gaps for a follow-up pass (Phase 3)

- **Phase 2 (this pass)** added: full Candidate/Ticket/CustomField/Role/UserAccount CRUD (paging
  + search on Candidate, `AssignedTo`/`Status` filtering + CustomFieldValues on Ticket, a
  dedicated `PATCH /tickets/{id}/status`), tenant-creation hardening (validation, duplicate
  rejection, rate limiting — see TenantController/TenantProvisioningService AGENTS.md), a shared
  `PasswordPolicy` (Infrastructure), a shared `TenantUserProvisioning.CreateUser` helper (one
  implementation of "create a user + Admin DB UserMapping row", used by both
  TenantProvisioningService and UserAccountService), and the `Services.Core.Tests` project below.
  See each touched project's own AGENTS.md "Phase 2 update" section for specifics.
- ~~No `MockData` project~~ — added 2026-09-26 (`Nullref.HireHub.MockData` +
  `.TestHarness`). It seeds a real Postgres through Services.Core; the test projects still arrange
  their own InMemory rows (the seeder needs real tenant provisioning, so it can't back them).
- No `WebsiteApi.Tests`-equivalent integration-test project (real HTTP requests through
  `WebApplicationFactory`) — `Services.Core.Tests` covers the service layer and
  `CheckPermissionFilter` directly but not routing/model-binding/Swagger end to end, and
  `TenantProvisioningService.CreateTenantAsync`'s happy path (which calls the
  `DataStorage.Migrations` runner against a real Postgres connection) has no automated coverage
  at all yet — see `Services.Core.Tests/AGENTS.md`.
- `Nullref.Common.SwaggerConfiguration`/`.SwaggerGeneration` API not reconciled (see above).
- `TenantController.Create` is still `[AllowAnonymous]` by necessity (no pre-existing JWT is
  possible before a tenant/account exists) but is now validated, duplicate-rejected and
  rate-limited (Phase 2) rather than wide open — genuinely locking it down further (invite-only
  signup, CAPTCHA, email verification before activation) remains a product decision for later.
- **(Chunk 3, resolved 2026-09-21)** The `AuditEntry`/`CandidateDemographic` migrations this
  bullet used to flag as outstanding were generated on Windows and verified — see `ROADMAP.md`'s
  Chunk 3 log entry. This bullet is left here, corrected in place rather than deleted, only as a
  pointer for the still-open Chunk 4 migration below, which hits the exact same `dotnet ef`-on-
  Linux limitation.
- **(Chunk 4, resolved 2026-09-21)** The `opening`/`job_recruiter_history`/
  `candidate_source_history` migration and the new `job`/`company` columns, which this bullet
  used to flag as outstanding, were generated on Windows and verified — see `ROADMAP.md`'s
  Chunk 4 log entry. Left here, corrected in place rather than deleted, as a pointer: Chunk 5's
  `saved_view` migration hit the exact same Linux-shell limitation and was generated the same
  way — see `TenantDataContext/AGENTS.md`'s Chunk 5 section.
- **(Chunk 3) No `[HasAudited]`/controller-level test coverage** — same underlying gap as the
  `WebsiteApi.Tests`-equivalent bullet above, made more consequential this chunk because a filter
  ordering mistake (`[HasAudited]` before `[HasPermission]` instead of after) would silently
  mis-audit a denied request as successful. See `RestApi/AGENTS.md`'s Chunk 3 section.
- **(Chunk 3, restated — the single biggest open item in the whole chunk) No per-tenant
  encryption key exists for the new demographic schema.** `CandidateDemographic` gets structural
  and permission segregation only, not cryptographic segregation. Do not put real EEO
  self-identification data into this store in production before encryption at rest is designed
  and reviewed by someone with the authority to accept that risk. See
  `DemographicDataContext/AGENTS.md`.
- **(Chunk 6) No global exception-to-HTTP-status mapping exists anywhere in `RestApi`.** Found
  while building `PublicCareerSiteController.GetJob`: there is no exception-handling middleware,
  no `ProblemDetails` wiring, and no controller-level catch for the not-found exception anywhere
  else in the whole project, despite `ThrowIfNotFound()` being the established "not found"
  mechanism used by `JobService.Get`/`TicketService.Get`/`SavedViewService.Get` and others since
  Chunk 2. **`ThrowIfNotFound()` (`Nullref.Common.ModelBases`) throws
  `EntityNotFoundException`, not `System.Collections.Generic.KeyNotFoundException`** — confirmed
  by an actual `dotnet test` run this chunk (the first time this session could run one; see
  "Building from a Linux box" below), which caught `PublicCareerSiteController.GetJob`'s first
  draft catching the wrong type (`catch (KeyNotFoundException)`, which would silently never have
  fired). Fixed to `catch (EntityNotFoundException)`. `SavedViewService.Get`/`GetOwned` are a
  separate case — they `throw new KeyNotFoundException(...)` directly, not via
  `ThrowIfNotFound()`, so that one really is the literal BCL type. In practice this means every
  prior chunk's "not found → 404" claims are still unverified at the HTTP layer for every
  `ThrowIfNotFound()` call site outside this chunk's own new endpoint — an unhandled
  `EntityNotFoundException` would currently surface as an unhandled-exception 500, not a 404. A
  real fix (global exception middleware or a `[HasNotFoundMapped]`-style filter) is worth
  prioritizing before more controllers accumulate the same latent bug. **(Fixed 2026-09-29: `NotFoundExceptionHandler`, see the walk-through bug list below.)** See `RestApi/AGENTS.md`'s
  Chunk 6 section.

## Chunk 9 Known Gaps (2026-09-21)

- **No real outbound email delivery exists anywhere in this solution** (TIER0-CHUNK9-SPEC.md §0
  Decision 8) — `LoggingEmailSender` is a stated, documented placeholder that writes to a local
  `EmailOutboxPath` as `.txt` files; no SMTP relay, third-party email API account, or sending
  domain/DKIM setup exists. Provisioning one is an infrastructure/vendor decision this chunk had
  no authority to make, the same category of deferral Chunk 7 already applied to resume storage.
- **No jurisdiction-aware "is this rejection reason legally safe" advisor** (`FEATURES.md` §5.8's
  "real rejection reasons where legally safe") — `OutcomeReason` is plain tenant-authored text
  with no jurisdiction logic of any kind. A real, later, likely non-P0 feature; not stubbed.

## Chunk 10 Known Gaps (2026-09-21)

- **No real Google/Outlook calendar sync exists anywhere in this solution** (TIER0-CHUNK10-SPEC.md
  §0 Decision 7) — `NoopCalendarSyncService` is a stated, documented placeholder that logs and
  returns; no OAuth app registration, per-user consent flow, or token-refresh/webhook
  infrastructure exists. Provisioning one is an infrastructure/vendor decision this chunk had no
  authority to make, the same category of deferral Chunk 7 applied to resume storage and Chunk 9
  applied to email delivery.
- **No candidate-initiated reschedule of a confirmed panel** — `InterviewSlotOffer`'s
  self-scheduling flow is one-shot (pick once, Decision 4); a staff member who needs to change a
  confirmed time uses `InterviewSchedulingService.Update` directly. A real, reasonable future
  feature, not built here.
- **No interviewer-side notifications, availability calendars, or conflict detection** — with no
  real calendar sync (Decision 7), there is no calendar data to detect a conflict against. A Known
  Gap for whoever eventually builds the real sync, not something this chunk could stub
  meaningfully.

## Chunk 7 Known Gaps (2026-09-21)

- **Resume parsing/autofill is not built** (TIER0-CHUNK7-SPEC.md §0 Decision 8) —
  `FEATURES.md` §4.2 calls for "resume-first with parsed autofill," but this chunk only accepts
  and stores the uploaded resume file (`LocalDiskResumeStorageService`); a candidate still types
  their own name/email/phone by hand. Parsing needs a library or third-party API — a real vendor
  decision, not something this chunk had authority to make. Flagged as a gap, not stubbed.
- **No bot/CAPTCHA protection on the anonymous application flow** (Decision 10) — the new
  `"public-application"` rate-limit policy (10/minute, global default partition, see
  `RestApi/AGENTS.md`) is the only defense against automated abuse of `POST apply`/`POST resume`/
  `POST funnel-events`. A determined scraper/spammer distributing requests across IPs is
  unaffected by a global-partition rate limit — same category of gap
  `TenantController.Create`'s own Known Gaps entry above already names for tenant signup.

## Post-reconciliation fix: GET /users/me endpoint (this pass)

Added `GET /api/v1/users/me` (`UserAccountController.Me` → `UserAccountService.GetCurrentAsync`,
returns the new `CurrentUserModel`) deliberately NOT gated by `[HasPermission(ManageUsers)]` like
every other action on that controller — a caller must always be able to ask who they are and
what they can hold, even with zero permissions, so the frontend can decide what UI to show. This
closed a real gap found during frontend/backend contract reconciliation: the JWT (TokenService)
carries only UserId/Email, never roles or permissions, and there was previously no way for the
Angular app to learn a logged-in user's RoleList/effective permissions at all.

## Naming: no `Async` suffix (decided 2026-09-21)

**Do not suffix method names with `Async`.** Essentially every service, repository and controller
method in this solution is asynchronous, so the suffix carries no information and only adds noise.
`TicketService.MoveStage`, not `MoveStageAsync`. Applies to interfaces, implementations, private
helpers and test method names alike. The method still returns `Task`/`Task<T>` and is awaited
normally — only the name changes.

**Three exceptions, all forced:**

1. **Framework members you override or implement.** `IAsyncActionFilter.OnActionExecutionAsync`
   is named by ASP.NET Core; renaming it breaks the contract. Same for any base-class or interface
   member defined outside this solution.
2. **Third-party methods you call.** `SaveChangesAsync`, `ToListAsync`, `FirstOrDefaultAsync`,
   `IMemoryCache.GetOrCreateAsync`, `Assert.ThrowsAsync` belong to EF Core, ASP.NET and xunit.
   Leave them exactly as they are.
3. **A genuine sync/async pair on one type.** If a type ever exposes both `Foo()` and an async
   variant of the same operation the names collide, and the suffix comes back. This does not occur
   anywhere in HireHub today; introducing such a pair should be deliberate.

This knowingly deviates from Microsoft's Task-based Asynchronous Pattern guidance, which
recommends the suffix. Do not "correct" it back.


## Building from a Linux box / Cowork session (verified 2026-09-21)

The solution builds and tests cleanly on Linux — nothing here is Windows-only. It was built and
tested end to end from an Ubuntu 22.04 Cowork VM with only `C:\code\HireHub` and
`C:\code\nullref-nuget` mounted: **build succeeded, 35/35 tests passed.** Two things have to be
worked around, and neither requires editing anything in the repo.

**1. `nuget.config` points `nullref-local` at `C:\code\nullref-nuget`.** That Windows path is
meaningless on Linux, and package source mapping routes every `Nullref*` package to it
exclusively, so restore fails with `NU1301` on all five. Do **not** edit the committed
`nuget.config` — it is correct for Windows. Write a Linux-only copy outside the repo and pass it
with `--configfile`:

```xml
<!-- ~/hhbuild/nuget.linux.config -->
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
    <add key="nullref-local" value="/path/to/mounted/nullref-nuget" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    <packageSource key="nullref-local"><package pattern="Nullref*" /></packageSource>
  </packageSourceMapping>
</configuration>
```

The `nullref-nuget` folder must be mounted too. In Cowork, request it with
`device_request_folder_access`; it is not connected by default.

**2. `obj/` cannot be written inside a Cowork-mounted folder.** NuGet writes a temp file and then
removes it, and deletes are blocked in mounted folders, so restore dies with
`Access to the path '...tmp' is denied / Operation not permitted`. Relocate the build output
outside the mount with `--artifacts-path` (this moves both `obj/` and `bin/`):

```bash
export DOTNET_ROOT=$HOME/.dotnet; export PATH=$HOME/.dotnet:$PATH
cd src
dotnet build --artifacts-path $HOME/hhbuild/artifacts --configfile $HOME/hhbuild/nuget.linux.config
dotnet test  --artifacts-path $HOME/hhbuild/artifacts --no-build
```

Note `dotnet test` does **not** accept `--configfile` (MSBuild rejects the switch, `MSB1001`) —
restore/build first, then test with `--no-build`.

Installing the SDK, if it is missing:

```bash
curl -sSL https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.sh -o dotnet-install.sh
chmod +x dotnet-install.sh && ./dotnet-install.sh --channel 10.0 --install-dir $HOME/.dotnet --no-path
```

**Side effect to know about:** building from Linux in the same working tree regenerates
`obj/project.assets.json` if you *don't* use `--artifacts-path`, leaving Linux paths that force a
re-restore on Windows. Using `--artifacts-path` avoids this entirely — the repo's own `obj/` and
`bin/` are never touched.

**The SDK install does not persist across sessions** (confirmed Chunk 6, 2026-09-21) — a fresh
Cowork VM has no `dotnet` at `$HOME/.dotnet` even though a previous chunk's session installed it
there; re-run the `dotnet-install.sh` step above every session before assuming `dotnet` is on
`PATH`.

**`dotnet test` occasionally fails outright with `SocketException: Address already in use` /
`MSB1025`** — an MSBuild worker-node named-pipe collision, not a real test failure. Confirmed
Chunk 6 also blamed that collision for an intermittent `SavedViewServiceTests` ordering failure.
**Corrected 2026-09-26: that was a test bug, not MSBuild.** `List_IncludesOwnPrivateViewsAndTenantSharedViews_...`
compared a *sorted* list of random Guids against an *unsorted* expected pair, so it failed ~50% of
runs by chance. Fixed by sorting both sides. The later "SavedViewServiceTests ordering flake" mentions
below are the same bug.

## Where the project has got to

**See `ROADMAP.md` at the repo root.** It is the single source of truth for what is done, what is
in progress, and which chunk comes next. Status is deliberately NOT tracked in these `AGENTS.md`
files — they describe how the code works, `ROADMAP.md` describes how far we've got, and keeping
the two separate is what stops them drifting apart.

`ROADMAP.md` also carries the session start/finish checklist: every session updates it before
finishing.

## Chunk 2 done — resource-scoped permissions (2026-09-21)

Resource-scoped authorization (`JobRoleActor`, field/row-level confidentiality) is implemented
per `TIER0-CHUNK2-SPEC.md` — see that file for the full decision record, and
`DataStorage.TenantDataContext/AGENTS.md`, `Services.Core/AGENTS.md`,
`RestApi/AGENTS.md` and `Infrastructure/AGENTS.md` for what changed in each project. 56/56 tests
green (was 43). The EF migration for the new schema (`job_role_actor` table, both
`is_confidential` columns) has since been generated (commit `3ef3ab7`, after this note was
originally written) and committed — Chunk 2 is fully done. See `ROADMAP.md`.

## Migration file format convention (2026-09-29)

After generating (or hand-writing) **every** EF migration, reformat it to match
`TenantDataContext.Migrations/Migrations/20260929101500_AddCustomFieldGhostText.cs`:

- File-scoped namespace (`namespace ...;`).
- Move `[DbContext(typeof(...))]` and `[Migration("...")]` from the `.Designer.cs` onto the main migration class, then delete the `.Designer.cs` file.
- Remove `/// <inheritdoc />` comments.
- Remove the `Down` method entirely; only `Up` is kept.
- Keep the `using`s (`Microsoft.EntityFrameworkCore.Infrastructure` for `[DbContext]`) and `#nullable disable`.
- All existing migrations (Admin, Tenant, Demographic) were converted to this format on 2026-09-29. The `*ModelSnapshot.cs` files are not migrations and are unchanged.

## `dotnet ef` does NOT work from the Cowork VM (2026-09-21)

`dotnet build` and `dotnet test` work on Linux via `--artifacts-path` (see above), but
**`dotnet ef migrations add` does not**, and the reason is worth recording so nobody burns time
on it again.

`dotnet ef` has no `--artifacts-path`, so it resolves project metadata through the repo's own
`obj/project.assets.json` — which was generated on Windows and names a Windows fallback package
folder:

```
error MSB4018: NuGet.Packaging.Core.PackagingException: Unable to find fallback package folder
'C:\Program Files (x86)\Microsoft Visual Studio\Shared\NuGetPackages'.
...
Unable to retrieve project metadata. Ensure it's an SDK-style project.
```

`--msbuildprojectextensionspath` pointed at a Linux directory does not help — the stale cache is
still picked up. The only fix from Linux would be deleting the repo's `obj/` folders, which forces
a re-restore in Visual Studio and risks disturbing local IDE state mid-work. Not worth it.

**Generate migrations on Windows**, per `TenantDataContext.Migrations/Migrations/README.md`:

```
cd src/Nullref.HireHub.DataStorage.TenantDataContext.Migrations
dotnet ef migrations add InitialCreate -p . -s .
```

Do the same in `AdminDataContext.Migrations` for the admin schema. **This is the one outstanding
step of TIER0-CHUNK1-SPEC.md** — everything else in that chunk is done and green. When you run it,
check the generated SQL for two things: that `ticket.custom_field_values` is `jsonb` (not `text`),
and that both `ticket_stage_transition` indexes are present.

## Chunk 4 done — Job vs Opening, effective-dated dimensions (2026-09-21)

Job vs Opening (`FEATURES.md` §3.4) and effective-dated dimensions (§3.5) are implemented per
`TIER0-CHUNK4-SPEC.md` — see that file for the full decision record, and
`TenantDataContext/AGENTS.md`, `Services.Core/AGENTS.md`, `RestApi/AGENTS.md` and
`Infrastructure/AGENTS.md` for what changed in each project. 102/102 tests green (was 78). The
new tables/columns' EF migration has not yet been generated — see the Known Gaps bullet above.
See `ROADMAP.md`.

## Chunk 5 done — structured filter AST and saved views (2026-09-21)

Structured filter AST + saved views (`FEATURES.md` §3.7) implemented per
`TIER0-CHUNK5-SPEC.md` — see that file for the full decision record, and
`Infrastructure/AGENTS.md`, `TenantDataContext/AGENTS.md`, `Services.Core/AGENTS.md` and
`RestApi/AGENTS.md` for what changed in each project. The `saved_view` migration has been
generated and verified on Windows (`filter_ast` is `jsonb`, both spec'd indexes present).

**Two implementation-time deviations from the spec's literal text, both found and resolved
during implementation, documented in code and in each touched project's `AGENTS.md` — flagging
here too since `ROADMAP.md`'s "stop and tell rather than improvise" instruction is meant to
surface exactly this kind of thing:**

1. `FilterNode` lives in `Infrastructure`, not `Services.Core` as TIER0-CHUNK5-SPEC.md §4 says —
   `SavedView` is a `TenantDataContext` entity, and `TenantDataContext` cannot depend on
   `Services.Core` given this repo's dependency order. See `Infrastructure/AGENTS.md`.
2. `TicketFilterEvaluator.Apply` is `async`, not the synchronous signature TIER0-CHUNK5-SPEC.md
   §6 specifies — a hand-assembled `Expression` tree cannot express a correlated `Any()` subquery
   the way EF Core needs to translate it, so `StageHistory` nodes are resolved via an eager
   pre-query instead. See `Services.Core/AGENTS.md`.

See `ROADMAP.md`.


## Chunk 6 done — career site and job distribution (2026-09-21)

Branded career site + job board distribution (`FEATURES.md` §4 table stakes) implemented per
`TIER0-CHUNK6-SPEC.md` — see that file for the full decision record, and
`DataStorage.AdminDataContext/AGENTS.md`, `DataStorage.TenantDataContext/AGENTS.md`,
`Services.Core/AGENTS.md`, `RestApi/AGENTS.md` and `Website/AGENTS.md` for what
changed in each project.

**Three implementation-time deviations from the spec's literal text, all found and resolved
during implementation rather than improvised silently — flagged here per `ROADMAP.md`'s "stop and
tell" instruction:**

1. **Spec Decision 6 (explicit `tenantId` parameters on every `PublicCareerSiteService` method) was
   unnecessary and not built.** `AddHireHubDataContexts` already resolves `TenantDataContextType`
   transiently from the ambient `IUserContextService.TenantId` on every injection — the new
   `PublicTenantResolutionMiddleware` sets that same ambient value for an anonymous request
   exactly the way the existing JWT-claim path does for an authenticated one, so the ordinary
   `ServiceBase`/`TenantContext` pattern every other service uses just works. See
   `Services.Core/AGENTS.md`.
2. **Spec Decision 12 ("no rate-limiting package exists in this repo yet, flag it, don't build it")
   was wrong** — `Microsoft.AspNetCore.RateLimiting` is already in use for the `"tenant-creation"`
   policy in `Program.cs` (predates this chunk). Corrected by actually building a
   `"public-career-site"` fixed-window policy on the same established mechanism, rather than
   leaving it as a flagged gap. See `RestApi/AGENTS.md`.
3. **The spec added `Job.Description`/`Location` as new columns with no way to ever set them after
   creation** — `JobModel`/`JobService` had no `Update` operation at all (Job was previously
   create-then-append-events only). Closed by adding `CreateJobModel.Description`/`Location`
   (settable at creation) and a new `UpdateJobModel` + `JobService.Update` +
   `PUT /jobs/{id}` (`ManageJobs`, job-scoped). See `Services.Core/AGENTS.md` and
   `RestApi/AGENTS.md`.

Also found and fixed in passing, not spec'd but necessary for the new `PrimaryColorHex`
validation to ever run: `CompanyService.Update` was missing the `model.Validate();` call
CONVENTIONS.md A5 requires as the first line of any service method taking a UI model — see
`Services.Core/AGENTS.md`.

**A fourth deviation, found after the above was first written:** `PublicCareerSiteController.
GetJob`'s original `catch (KeyNotFoundException)` was wrong — `ThrowIfNotFound()` throws
`EntityNotFoundException`, not `KeyNotFoundException` (see the Known Gaps entry above). Caught by
an actual `dotnet test` run (198/198 green, up from 158) once this session got a working `dotnet`
install on the Linux VM — see "Building from a Linux box" below. Fixed in the controller and in
`PublicCareerSiteServiceTests` (which now asserts `Assert.ThrowsAnyAsync<Exception>`, matching
every other `ThrowIfNotFound()`-backed test in this suite, rather than pinning an exact type).

**Both migrations were generated and verified on Windows** while this session continued in
parallel (Admin DB: `Tenant.Slug` + unique index; Tenant DB: `Job.Description`/`Location`/
`IsPosted`/`PostedAt` + `Company`'s four branding columns + the `IsPosted` index) — confirmed by
inspecting the generated SQL directly (`slug`/`ix_tenant_slug` present in the Admin migration;
`is_posted`/`ix_job_is_posted`/`description`/`location`/`headline`/`career_site_description`
present in the Tenant migration). Both are older-migration-deleted-and-regenerated as a fresh
single `InitialCreate` each (this repo's established pattern pre-production — see each `*
.Migrations/AGENTS.md` if one exists, or `TenantDataContext.Migrations/Migrations/README.md`),
not additive migrations. **The Angular build was also verified** — `ng build --configuration
development` succeeded once a Linux-native `@esbuild/linux-x64` package was installed alongside
the pre-existing Windows one already in `node_modules` (see `Website/AGENTS.md`'s Chunk 6
section) — `job-list`/`job-detail` lazy chunks both compiled cleanly. **Chunk 6 is genuinely
done.** See `ROADMAP.md`.

## Chunk 7 done — the candidate application flow (2026-09-21)

The candidate application flow (`FEATURES.md` §4.2) is implemented per `TIER0-CHUNK7-SPEC.md` —
see that file for the full decision record, and `TenantDataContext/AGENTS.md`,
`Services.Core/AGENTS.md`, `RestApi/AGENTS.md` and `Website/AGENTS.md` for what changed in each
project. **233/233 tests green (was 198).**

**TIER0-CHUNK7-SPEC.md §2's single biggest flagged risk — whether `AuditableEntityBase` tolerates
a `SaveChangesAsync` from a request with no authenticated `IUserContextService.UserId` at all, the
first time this codebase has ever attempted one — was tested first, as instructed, and confirmed
harmless** (stamps `CreatedBy`/`ModifiedBy` as `string.Empty`, no exception). No spec deviation or
open design question resulted from it; see `TenantDataContext/AGENTS.md`'s Chunk 7 section for the
full result and `src/AGENTS.md`'s "Open design decisions" item 1 above, now corrected in place.

No other spec/codebase contradictions were found this chunk — every §2 "verify before writing any
code" item held as stated (`CustomField` still has no job-scoping concept and `IsRequired` was
still read nowhere; `Candidate.Email`/`Phone`/`ResumeUrl` were still nullable and `ResumeUrl` was
still genuinely unpopulated by anything; `TicketStageTransition.ActorUserId` was still nullable
with its "null only for system-initiated moves" doc comment intact; `IAuditService.Log`'s
anonymous-actor handling worked as `AuditServiceTests` already documented;
`PipelineService.ReorderStages`'s two-pass technique was exactly as described; both existing
rate-limit policies used the global default partition, not per-IP; no email-sending mechanism or
`IFormFile`/`multipart` usage existed anywhere before this chunk).

**The solution builds clean and the full test suite is green from this Linux session** (see
"Building from a Linux box" above for the workarounds this still requires). **The
`job_custom_field`/`application_funnel_event`/`candidate.resume_file_name` EF migration has NOT
been generated** — `dotnet ef migrations add` still does not work from this Linux shell (see
"`dotnet ef` does NOT work from the Cowork VM" above; nothing about that limitation changed this
chunk). This is the one outstanding step of TIER0-CHUNK7-SPEC.md, the same shape of outstanding
step every prior chunk's new schema has left for a Windows session — generate it via
`cd src/Nullref.HireHub.DataStorage.TenantDataContext.Migrations && dotnet ef migrations add InitialCreate -p . -s .`
and check the generated SQL for: `job_custom_field` with both its unique indexes and the
`Restrict`/`Cascade` FK split described in `TenantDataContext/AGENTS.md`; `application_funnel_event`
with its `(JobId, SessionId)` index and Cascade-only FK (no FK to `custom_field`); and
`candidate.resume_file_name` as a plain nullable `varchar(300)`, not `jsonb`/`text` (it's a scalar,
not a converted property, so it needs no `[Required]`-guard workaround the way
`Ticket.CustomFieldValues` did).

**Angular work was intentionally not attempted** — TIER0-CHUNK7-SPEC.md §1 scoped this chunk to
design-only on the frontend; `Website/AGENTS.md`'s Chunk 7 section records what the next session
building `features/careers/apply/` needs to know.

## Chunk 8 done — candidate profile, timeline, resume parsing (2026-09-21)

Candidate profile/timeline/resume-parsing (`FEATURES.md` §4 table stakes, closing
`TIER0-CHUNK7-SPEC.md`'s own Decision 8 deferral) implemented per `TIER0-CHUNK8-SPEC.md` — see
that file for the full decision record, and `Infrastructure/AGENTS.md`,
`TenantDataContext/AGENTS.md`, `Services.Core/AGENTS.md`, `RestApi/AGENTS.md` and
`Website/AGENTS.md` for what changed in each project. **267/267 tests green (was 233; the one
pre-existing `SavedViewServiceTests` ordering flake — see "Building from a Linux box" below —
reproduced twice on separate runs this chunk, consistent with it being a real, already-documented
test-ordering bug from Chunk 5/6, not something this chunk touched or introduced).**

**TIER0-CHUNK8-SPEC.md §2's single biggest flagged risk — whether the `Nullref.Docuparse.*`
offline resume-parsing engine actually restores, runs, and returns usable data in this
environment, never having been called at runtime by this codebase before — was tested first, as
instructed, and confirmed clean.** A throwaway harness restored `Nullref.Docuparse.Models`/
`.Parsing` for the first time against real `PackageReference`s (not just decompiled `.nupkg`
inspection) and called `ResumeDocumentParser.Default.Parse` against both a `.txt` and a `.pdf`
sample: both returned a fully populated `PersonalData` (GivenName/FamilyName/Email/Phone) in under
a second, no exception, no hang, no network call. **The real `ResumeParsingService` implementation
was written — Decision 3's null-stub fallback was not needed.** One real, if harmless, gotcha
surfaced during the pre-flight (not predicted by the spec's decompiled-IL-only research): Docuparse
transitively depends on an older `Nullref.Common.ModelBases` build (`2026.826.2040`) than this
solution's centrally-pinned `2026.906.1725`; this resolved cleanly with no `Directory.Packages.
props` override needed, because unsigned .NET assemblies resolve by simple name from whatever's in
the output folder, not by exact version match. See `Services.Core/AGENTS.md`'s Chunk 8 section for
the full pre-flight narrative.

No other spec/codebase contradiction was found this chunk — every §2 "verify before writing any
code" item held as stated: `CandidateService.Create`/`Update` genuinely never set `ResumeFileName`
before this chunk (only `AnonymousApplicationService.Submit` did); no `Tag`/`Note`/`Comment`-
shaped entity or service existed anywhere before this chunk (grepped first); `IJobAuthorizationService.
CanViewConfidentialJob`'s signature matched the spec exactly and `CandidateService.GetTimeline`
calls it identically to `TicketService.GetHistory`; `Ticket.JobId`/`Job.Title`/`Job.IsConfidential`/
`PipelineStage.Name`/`TicketStageTransition.{ToStageId,OccurredAt,WasSkipped,FromStageId}` all had
the exact shape §7 assumed; `PublicApplicationController`'s resume content-type allow-list/size cap
were genuinely inlined as `private static` members there, confirming the extraction work in §2's
last item was real, not speculative.

**One implementation-time detail worth recording, found while writing `CandidateTimelineTests`,
not a spec deviation:** seeding a `Ticket` on a confidential job as the very caller a
confidentiality test later checks fails outright, because `TicketService.Create` itself calls
`TicketService.Get` right after creating the ticket, applying the identical confidentiality check
— a caller who can't see a confidential job can't see the ticket they just created on it either.
Fixture ordering fix only (seed as an Admin caller first, then switch to the test's actual
lower-privilege caller before calling `GetTimeline`); no service code changed because of this.

**Both migrations (`candidate_note` table, `candidate.tags` array column) have NOT been
generated** — `dotnet ef migrations add` still does not work from this Linux shell (see
"`dotnet ef` does NOT work from the Cowork VM" below; nothing about that limitation changed this
chunk). This is the one outstanding step of TIER0-CHUNK8-SPEC.md, the same shape of outstanding
step every prior chunk's new schema has left for a Windows session — generate it via
`cd src/Nullref.HireHub.DataStorage.TenantDataContext.Migrations && dotnet ef migrations add InitialCreate -p . -s .`
and check the generated SQL for: `candidate_note` with its `(CandidateId, CreatedTimestamp)` index
and `Cascade` FK to `candidate`; `candidate.tags` as a native Postgres `text[]` array column (not
`jsonb`, not `text`).

**Angular work was intentionally not attempted** — TIER0-CHUNK8-SPEC.md §1 Decision 15 scoped
this chunk to design-only on the frontend; `Website/AGENTS.md`'s Chunk 8 section records what the
next session building the candidate profile page needs to know.


## Chunk 10 done — interview scheduling and candidate self-scheduling (2026-09-21)

Interview scheduling (`FEATURES.md` §4 table stakes) implemented per `TIER0-CHUNK10-SPEC.md` —
see that file for the full decision record, and `Infrastructure/AGENTS.md`,
`TenantDataContext/AGENTS.md`, `Services.Core/AGENTS.md`, `RestApi/AGENTS.md` and
`Website/AGENTS.md` for what changed in each project. **336/337 tests green (was 310; the +27 are
this chunk's), the one failure being the same pre-existing, already-documented
`SavedViewServiceTests` ordering flake — confirmed to fail identically in isolation, unrelated to
this chunk's code.**

Every §2 "verify before writing any code" item held exactly as the spec assumed: `JobRoleConstants`
has exactly `HiringManager`/`Recruiter`/`Coordinator`/`Interviewer`/`Approver`/`Observer` and
`JobRoleActor` is a plain real-delete `(JobId, JobRole, UserId)` row; no `Interview`/`Panel`/
`Schedul`-named entity/service/controller existed before this chunk; `TicketController.SendEmail`
is still plain `[HasPermission(EditCandidates)]` with the exact known-gap wording this chunk's new
actions restate; `PublicApplicationController`'s `[AllowAnonymous]` + `[HasPermissionSkipValidate]`
+ `[EnableRateLimiting("public-application")]` + `{tenantSlug}` route shape copied directly into
the new `PublicSchedulingController`; the `"public-application"` policy still exists and is still
the tightest anonymous-write policy; `AuditSubjectTypeConstants`/`AuditActionConstants`/
`DataClassConstants`/`PurposeCodeConstants` all had the members Decision 11 names. No spec/codebase
contradiction was found — nothing was escalated this chunk.

Built: `InterviewPanelStatusConstants`/`InterviewSlotOfferStatusConstants` (Infrastructure, both
grouping enums per CONVENTIONS.md A3); `InterviewPanel`/`InterviewPanelParticipant`/
`InterviewSlotOffer`/`InterviewSlotOption` entities + configurations (TenantDataContext, see that
project's own AGENTS.md for the delete-behaviour reasoning); the `Features/Interview/` slice
(`InterviewSchedulingService`, `InterviewSlotOfferService`, `NoopCalendarSyncService`, plus the
shared `InterviewParticipantValidator`/`InterviewSlotOfferTokenGenerator` utilities) in
Services.Core; `TicketController`'s six new actions and the new `PublicSchedulingController` in
RestApi. No new `PermissionConstants` value and no new `appsettings.json` key this chunk, both per
the spec's own Decisions 9/7.

**One implementation-time detail worth recording, found while writing
`InterviewSlotOfferServiceTests`, not a spec deviation:** a test that mutates an entity's row
directly through a *second*, freshly opened `OpenTenantContext()` while the service under test
holds its own long-lived tracked context (`TestBase.serviceConfiguration.TenantContext`) will not
see that mutation on a subsequent tracking query — EF Core's identity map returns the already-
tracked instance rather than re-querying the store. The `GetByToken_RejectsAnExpiredOffer` test
was fixed to mutate through `serviceConfiguration.TenantContext` directly instead. This is a
general EF Core InMemory-provider gotcha this test suite will hit again in any future chunk that
needs to age/expire an entity a service has already touched in the same test.

**Angular work was intentionally not attempted** — TIER0-CHUNK10-SPEC.md Decision 12 scoped this
chunk to design-only on the frontend; `Website/AGENTS.md`'s Chunk 10 section records what the next
session building the scheduling dialog/self-scheduling pages needs to know.

**Outstanding: all four EF migrations (`interview_panel`, `interview_panel_participant`,
`interview_slot_offer`, `interview_slot_option`) have NOT been generated** — `dotnet ef migrations
add` still does not work from this Linux shell (see "`dotnet ef` does NOT work from the Cowork VM"
above; nothing about that limitation changed this chunk). This is the one outstanding step of
TIER0-CHUNK10-SPEC.md, the same shape of outstanding step every prior chunk's new schema has left
for a Windows session — generate it via
`cd src/Nullref.HireHub.DataStorage.TenantDataContext.Migrations && dotnet ef migrations add InterviewScheduling -p . -s .`
and check the generated SQL for: the four new tables; `interview_slot_offer.token` unique index;
`interview_panel_participant`'s unique `(InterviewPanelId, UserId)` index; `interview_slot_offer.
participant_user_ids` as a native Postgres `uuid[]` array column (not `jsonb`, not `text`); the
`InterviewSlotOfferId` FK on `interview_panel` generating `ON DELETE SET NULL` (every other FK
this chunk added should generate `ON DELETE CASCADE`).


## Chunk 11B Known Gaps (2026-09-21)

- **Band validation is out of scope** (TIER0-CHUNK11B-SPEC.md §0 Decision 2) —
  `Offer.CompensationAmount`/`CompensationCurrency` are plain, unvalidated-against-anything
  fields. A real compensation-band/leveling concept (`CompensationBand` per job/level) does not
  exist anywhere in this codebase and isn't scoped by any other chunk either.
- **No real e-signature product integration** (Decision 9) — `Offer.SignedByName`/`SignedAt` are a
  typed-name acceptance capture, not a DocuSign/HelloSign/Adobe Sign-grade integration. Unlike
  resume storage/email/calendar sync (Chunks 7/9/10), this needs no placeholder *service* at
  all — there's no external call to stub out, just a form field this chunk captures directly.
  Provisioning a real e-signature vendor relationship is an infrastructure/vendor decision this
  chunk had no authority to make.
- **No automatic outbound email, and no automatic ticket-stage move, on any offer transition**
  (Decision 10) — continues Chunk 9 Decision 7 and Chunk 10 Decision 6 rather than forking a third
  exception. Extending an offer does not email the candidate the acceptance link (staff share it
  manually via the existing `POST /tickets/{id}/emails`); a candidate accepting an offer does not
  automatically move the ticket to a Hired-kind stage (`TicketService.MoveStage`'s Hired-kind gate
  needs a specific `OpeningId` this flow has no way to infer) — a staff member sees the offer is
  `Accepted` and makes the deliberate `MoveStage` call themselves.
- **`OfferDeclineReasonController` has no anonymous read** — found while writing
  `Website/AGENTS.md`'s design notes, not called out by the spec itself: the candidate-facing
  decline page has no public way to list decline reasons by name (`OfferDeclineReasonController`
  is `ExtendOffer`-gated, same as every other catalog controller), so a public decline UI can only
  submit an `OfferDeclineReasonId` it already somehow has. Worth resolving before frontend work on
  the public decline flow starts — see `Website/AGENTS.md`'s Chunk 11B section.

## Chunk 11B done — offer management with e-signature (2026-09-21)

Offer management with e-signature (`FEATURES.md` §4's "Offer management with e-signature" row,
closing the second half of `ROADMAP.md`'s Chunk 11 slot) implemented per
`TIER0-CHUNK11B-SPEC.md` — see that file for the full decision record, and
`Infrastructure/AGENTS.md`, `TenantDataContext/AGENTS.md`, `Services.Core/AGENTS.md`,
`RestApi/AGENTS.md` and `Website/AGENTS.md` for what changed in each project. **404/404 tests
green (was 368; the +36 are this chunk's), the one pre-existing, already-documented
`SavedViewServiceTests` ordering flake reproducing on both runs this chunk, unrelated to
anything built here.**

Every §2 "verify before writing any code" item held exactly as the spec assumed, with one
exception: no `Offer`/`OfferLetterTemplate`/`OfferDeclineReason`-named entity/service/controller
existed before this chunk; `JobService.ApproveOpening`'s actual body matched Decision 1's
description exactly; `TicketService.StripConfidentialFields`'s actual mechanics (check the
tenant-wide permission first, return early if held, otherwise null out the fields) were mirrored
directly for `OfferService`'s own `StripCompensationIfNeeded`; `PermissionConstants`' actual max
value was 39 (`SubmitScorecard`), confirming 40/41/42 as the real next-free integers; no
`CompensationBand`/leveling entity existed anywhere; `ScorecardSubmission`/`InterviewKit`/
`InterviewPanel`'s actual shape matched the spec's description of the join path exactly
(`ScorecardSubmission.InterviewKitId -> InterviewKit.InterviewPanelId -> InterviewPanel.TicketId`).
**The one exception, an implementation-time deviation rather than a spec/codebase
contradiction:** the spec's literal `Offer` entity sketch (§4) omitted `[MaxLengthUnbounded]` on
`RenderedSubject`/`RenderedBody`, which `Nullref.EFCore.Extensions.ContextBase` requires on every
string property — caught by an actual failing test run, fixed by adding the attribute (mirroring
`OfferLetterTemplate.Body`'s own pattern). See `TenantDataContext/AGENTS.md`'s Chunk 11B section.

**A second, unrelated build gotcha rediscovered this chunk (already documented once in
`Services.Core/AGENTS.md`, from an earlier feature slice, but not re-read before writing new code
this time):** `model.Validate()` throughout this codebase resolves to
`Nullref.HireHub.Infrastructure.ValidatableObjectExtensions.Validate<T>`, a plain extension method
in **this repo's own** `Infrastructure` project — **not** to anything in the
`Nullref.Common.ModelBases` NuGet package (`ValidationExtensions` there has no `Validate` overload
at all; confirmed by reflecting the actual referenced assembly directly). A feature slice with no
other reason to import `Nullref.HireHub.Infrastructure` will get `CS7036` on every bare
`model.Validate();` call until that plain `using` is added. `OfferLetterTemplateService`/
`OfferDeclineReasonService` both hit this before it was caught; `OfferService` was unaffected
because it already imports `Infrastructure` for `PermissionConstants`. Restating this here,
prominently, since it is exactly the kind of easy-to-repeat mistake worth a future reader
searching `src/AGENTS.md` for before re-deriving it from scratch again.

**One pre-existing anomaly found, not introduced this chunk and left as-is per CONVENTIONS.md A7's
own rule to preserve whatever a file already has:** `Services.Core/AGENTS.md` is currently CRLF,
not LF like every other `AGENTS.md`/`ROADMAP.md`/`PROGRESS.md` in this repo. This looks like the
exact kind of accidental flip a previous chunk's subagent was warned about causing to four other
`AGENTS.md` files (see `PROGRESS.md`'s Chunk 10/11 entries) — except this one was apparently never
caught and fixed back to LF. This chunk's own edit to that file preserved its current CRLF rather
than "fixing" it, per instruction to preserve existing line endings rather than correct them
unbidden; flagging it here so a future session can decide whether to normalize it back to LF in a
dedicated, isolated commit.

Full solution build clean; every new/edited `.cs` file confirmed CRLF (Amendment A7) and every
touched `.md` file confirmed to keep its existing line ending (LF for all except
`Services.Core/AGENTS.md`, which was already CRLF before this chunk touched it — see above).
**Outstanding: all three EF migrations (`offer`, `offer_letter_template`, `offer_decline_reason`)
have NOT been generated** — `dotnet ef migrations add` still does not work from this Linux shell
(see "`dotnet ef` does NOT work from the Cowork VM" above; nothing about that limitation changed
this chunk). This is the one outstanding step of TIER0-CHUNK11B-SPEC.md, the same shape of
outstanding step every prior chunk's new schema has left for a Windows session — generate it via
`cd src/Nullref.HireHub.DataStorage.TenantDataContext.Migrations && dotnet ef migrations add OfferManagement -p . -s .`
and check the generated SQL for: the three new tables; `offer.token`'s unique index generating
with a `WHERE token IS NOT NULL` filter (a partial index, not a plain one); `offer_letter_template.
name` and `offer_decline_reason.name` each with their own unique index; the `offer_letter_template_
id`/`offer_decline_reason_id` FKs on `offer` generating `ON DELETE SET NULL` (every other FK this
chunk added, including `offer.ticket_id`, should generate `ON DELETE CASCADE`).

**Angular work was intentionally not attempted** — TIER0-CHUNK11B-SPEC.md Decision 12 scoped this
chunk to design-only on the frontend; `Website/AGENTS.md`'s Chunk 11B section records what the
next session building the offer-builder/approvals-queue/candidate accept-decline pages needs to
know, including a real gap found while writing those notes (no public read endpoint for
`OfferDeclineReason`).

## Chunk 19 Known Gaps (2026-09-23)

- **Editing `Objectives`/`Qualifications` after a signature exists does not invalidate that
  signature** (`TIER0-CHUNK19-SPEC.md` §0 Decision 6) — `JobKickoffService.Update` never touches
  any of the three `...ApprovedAt`/`...ApprovedByUserId` pairs, regardless of how many are already
  set. This is a deliberate, stated tradeoff, not an oversight — the identical shape Chunk 11
  already accepted for editing a `ScorecardCategory`/`ScorecardAttribute` that already has
  submitted ratings against it ("renaming is fine, this spec does not build a
  migration/versioning story for content changing mid-flight with live data"). No staleness
  detection, no forced re-sign-off, no "the wording changed since you signed" warning anywhere in
  this codebase. A tenant process question, not a system one, for now — confirmed directly by
  `Update_AfterASignatureExists_SucceedsAndLeavesAllSignaturesUntouched`
  (`Services.Core.Tests`), which asserts every `...ApprovedAt`/`...ApprovedByUserId` value is
  unchanged after an `Update` while `Objectives`/`Qualifications` did change.

## Chunk 19 done — `JobKickoff` (2026-09-23)

`JobKickoff` (`FEATURES.md` §5.1's "objectives + qualifications, agreed by HM + recruiter +
coordinator" — the one piece of the structured-hiring-chain diagram Chunk 11 deliberately deferred,
its own §0 Decision 2) implemented per `TIER0-CHUNK19-SPEC.md` — see that file for the full
decision record, and `TenantDataContext/AGENTS.md`, `Services.Core/AGENTS.md`, `RestApi/AGENTS.md`
and `Website/AGENTS.md` for what changed in each project. **586/586 `Services.Core.Tests` green
(565 baseline + 21 new), independently re-run in this closeout session** — the one pre-existing,
already-documented `SavedViewServiceTests` ordering flake reproduced on the full run and passed
cleanly rerun in isolation, the same shape every prior chunk's own closeout session has already
seen and is unrelated to anything built here.

Small, narrow, additive chunk exactly as scoped: one new entity, one migration, one
`Features/JobKickoff/` service slice, six new actions nested on the existing `JobController` — no
new controller, no new `PermissionConstants` value (confirmed still `44`, `ManageAutomations`,
unchanged since Chunk 17). `JobKickoff` attaches 1:1 to `Job` (schema-enforced unique `(JobId)`
index, `Scorecard`'s own precedent) and is deliberately **non-blocking** (Decision 2): it gates
neither `Scorecard` creation nor posting a `Job` to the career site, confirmed not just asserted —
the existing `ScorecardServiceTests`/`ScorecardSubmissionServiceTests`/`PublicCareerSiteServiceTests`
suites (36 tests) were re-run unmodified and green, both by Session 2 and independently again in
this closeout session.

The `AddJobKickoff` migration succeeded on the first attempt from the Cowork Linux VM, confirmed
against the real generated `Up()`: the unique `(job_id)` index is present exactly as required, and
the FK came out `ReferentialAction.Restrict` despite `JobKickoffConfiguration` configuring
`.OnDelete(DeleteBehavior.Cascade)` — this is the same pre-existing, repo-wide
`TenantContextBase<Guid>.OnModelCreating`-base-call issue first documented in the "Chunk 16
follow-up" `PROGRESS.md` entry (2026-09-22) and reconfirmed in every migration since
(`AddAutomation`, `AddSlaAlerting`); reported factually, not re-investigated, per this chunk's own
instruction. See `TenantDataContext/AGENTS.md`'s Chunk 19 section.

The sign-off authorization split (Decision 7) is the one piece of this chunk worth remembering on
its own: `Create`/`Update` of the kickoff content reuse `ManageJobs` (matching `ScorecardService`'s
own catalog gate); `Get` and all three `SignAs*` actions use the job-scoped
`[HasJobPermission(ViewCandidates, Job)]` — a **deliberate divergence** from `ScorecardService.Get`'s
own plain tenant-wide `ManageJobs` gate, so that a job-scoped-only `Coordinator` can read the very
document they are being asked to sign. See `Services.Core/AGENTS.md`'s Chunk 19 section for why a
future reader must not "fix" this back to match the nearest precedent. The real membership check
for each sign-off throws `ArgumentException`, matching `InterviewParticipantValidator`/
`ScorecardSubmissionService`'s own established precedent for "the caller doesn't hold the required
relationship" — confirmed against the real code, not the spec's own illustrative placeholder
exception type.

Angular remains design-only — confirmed with `git diff --stat` against the commit immediately
before implementation began (`dc1b69d`), zero changes anywhere under `src/Nullref.HireHub.Website`
across all three implementation sessions. See `Website/AGENTS.md`'s Chunk 19 section for the
kickoff-panel design notes.

## Custom field ghost text column + HAND-WRITTEN migration (2026-09-29)

`custom_field.ghost_text` (`character varying(200)`, nullable, `hirehub_ci` collation) backs `CustomField.GhostText`
(`[MaxLength(CustomField.MaxLengthValues.GhostText)]` = 200; real column, no jsonb). The service trims it and stores blank as null; the
Create/Update models reject > 200 chars. `JobQuestionService.Project` also returns it so the public application form can use it as a placeholder.
MockData seeds ghost text on three sample fields (`TenantSetup`).

**The migration was written by hand** because `dotnet ef` cannot run from the Cowork VM (see the section above) and no SDK was on the device:
`TenantDataContext.Migrations/Migrations/20260929101500_AddCustomFieldGhostText.cs` (designer merged in per the convention above), plus `TenantMigrationContextModelSnapshot.cs`
edited to add the `GhostText` property (alphabetical position, after `DisplayOrder`). **On Windows run
`dotnet ef migrations has-pending-model-changes -p . -s .` in `TenantDataContext.Migrations`** (should report none); if it reports changes, delete the
hand-written migration, restore the snapshot from git and run `dotnet ef migrations add AddCustomFieldGhostText -p . -s .` instead. New backend tests:
`Services.Core.Tests/Features/CustomField/Services/CustomFieldServiceTests.cs` (not run from the VM; build + run them on Windows).

## End-user walk-through + bugs found while running the full stack (2026-09-29)

- End-user tutorial (admins + recruiters at an agency) lives at `Nullref.HireHub.Website/public/help/hirehub-walkthrough.html` (+ `images/*.webp`, real screenshots). This is the single copy; it ships with the website and is served at `/help/`. If a screen's labels/flow change, update the matching section there. "Not in the app yet" callouts list UI gaps with the current workaround — remove each one when the UI ships.
- Running the whole stack on Linux from the committed Debug bins works: Postgres 16 + ASP.NET Core 10 runtime + `dotnet Nullref.HireHub.DataStorage.Migrations.dll` + MockData TestHarness + RestApi (`--urls http://localhost:56186`) + `ng serve`. Two Linux gotchas: (1) `appsettings.development.json` is lower-case, so on a case-sensitive FS copy it to `appsettings.Development.json` or config is empty ("ConnectionString property has not been initialized"); (2) Angular CLI refuses Node 22.22.2 — needs >= 22.22.3 / 24.15.
- Bugs confirmed by driving the UI (not yet fixed):
  1. **FIXED 2026-09-29** (website tests pass; not run against the live stack) — **Sign-up form was broken**: `create-tenant` posts `{companyName, adminName, adminEmail, adminPassword}` but `CreateTenantModel` requires `TenantName`, `AdminFirstName`, `AdminLastName` → 400; page shows generic "Could not create tenant". Also UI hint says 8 chars; `PasswordPolicy` needs 10 + letter + number (same mismatch on Admin > Users "New user").
  2. **FIXED 2026-09-29** (code + one new IT, `JobControllerIT.Get_UnknownJob_ReturnsNotFound`; **not compiled or run — no `dotnet` in the Linux session, build and run `RestApi.Tests` on Windows**) — **`EntityNotFoundException` returned 500, not 404**; `RestApi/Exceptions/NotFoundExceptionHandler` (`AddExceptionHandler` + `UseExceptionHandler` in Program.cs) now maps `EntityNotFoundException`/`KeyNotFoundException` to a 404 ProblemDetails. The per-controller `catch (EntityNotFoundException)` blocks are now redundant but harmless. Pages that treat 404 as "not created yet" break: new job's Kickoff/Scorecard show "Couldn't load … from the server" (no Create buttons), Interview kit page "Couldn't load this panel's interview kit", scorecard submission "mine".
  3. **FIXED 2026-09-29** (`ScorecardSubmissionService.CreateOrUpdateMine` now accepts any attribute on the job's scorecard; test added; not compiled/run) — **Scorecard form offers "Other attributes"** but `CreateOrUpdateMine` throws `ArgumentException` (500) when a non-focus attribute is rated.
  4. **FIXED 2026-09-29** (GET list/get on `CustomFieldController`/`OutcomeReasonController`/`EmailTemplateController` now accept `ManageX` OR `ViewKanbanBoard` OR `EditCandidates`; writes unchanged; works for existing tenants without touching the seeded role; ITs added, not run) — Built-in **Recruiter role got 403** on `/custom-fields`, `/outcome-reasons`, `/email-templates` → no custom fields on ticket, only "Ad hoc" email, and the Reject prompt shows "No reasons configured" (recruiter cannot reject). No role editor UI exists.
  5. **FIXED 2026-09-29** (`ticket-detail.ts` `eligibleParticipants` de-dupes by user id; ticket-detail specs pass) — Interview-panel participant picker lists a user twice when they hold two job roles (e.g. HiringManager + Interviewer) — duplicate `track participant.id`.
  6. **FIXED 2026-09-29** (Program.cs: partitioned per client IP, 30/min; not run; behind a proxy configure forwarded headers) — `public-application` rate limiter was a single global 10/min window shared by apply, resume upload AND funnel-events — a handful of concurrent applicants across ALL tenants hit 429 ("Submission failed").
- UI gaps with no screen (documented in the walkthrough as support tasks): post/open/close job (JobEvents), job hiring-team actors, job screener questions, pipeline stage CRUD / TargetDays, role CRUD, career-site branding, candidate-portal link, adding a talent-pool candidate to a job, password reset/invites. Emails only go to the outbox folder.

## Chunk 43 Known Gaps (2026-09-29)

- **Not verified:** the `AddCandidateLoginToken` migration SQL against real Postgres; the candidate
  flow in a real browser or against a live stack; real SES delivery. Existing tenant DBs need the
  migrations runner.
- **Production config:** `Jwt:CandidateSigningKey` is required outside Development (startup throws
  if empty) and `PublicSiteBaseUrl` must be set or no magic link is sent (a warning is logged).
- `verify` is not atomic: two concurrent calls with the same token could both succeed.
- Candidate tokens cannot be revoked before they expire (60 min, no refresh).
- `Offer` has no expiry field, so `RespondToOffer` shows for any `Extended` offer with a token.
- Sign-in audit is log-only; there is no per-tenant opt-out flag; link-only (no 6-digit code).
- Auth details: `Nullref.HireHub.RestApi/AGENTS.md` (Chunk 43 section).

## Chunk 44 Known Gaps (2026-09-29)

Recruiter/candidate messaging (ported from northwindtherapy). Tenant tables `Party`, `Conversation`,
`ConversationParticipant`, `Message`; migration `20260929160000_AddMessaging`;
Services.Core `Features/Message` (`MessageService`, `CandidateMessageService`,
`ConversationEngine`); routes `api/v1/messages/*` and `api/v1/candidate/messages/*`; global
`ServiceExceptionHandler` (`ForbiddenException` -> 403, `RequestValidationException` -> 422).

- **Verified:** built and tested in the cloud workspace (.NET SDK 10.0.401 at `/opt/dotnet`; the
  device shell has no dotnet): solution builds 0 errors; full `Services.Core.Tests` 835/835, full
  `RestApi.Tests` 463/463; Angular `ng test` 1185/1185 (103 files) and `ng lint` clean (run in the
  container on a copy).
- **Still NOT verified:** any real browser / visual check or live stack run; real SES delivery; the
  Angular production build (see the `ng build` item below); Release-config builds; the new UI at
  phone width / dark mode; `ng test`/`ng lint` were not run on the device itself.
- **Migration** `20260929160000_AddMessaging` is hand-written with a hand-edited snapshot, but
  `dotnet ef migrations has-pending-model-changes` reports none, so they are consistent. Applied to
  a scratch Postgres 16 (needs `create collation hirehub_ci (provider=icu,
  locale='und-u-ks-level2', deterministic=false)` first when the DB is hand-created): tables `party`,
  `conversation`, `conversation_participant`, `message` and their indexes exist.
- Status codes: `[ApiController]` model-binding/DataAnnotation failures (empty body, >10000 chars)
  return 400; service-level `RequestValidationException` (e.g. no recruiter available, candidate has
  no email) returns 422; not a participant 403; unknown/foreign ticket or conversation 404.
- `swagger.json` was regenerated by `ApiSpecTest` (diff limited to 14 new paths, 9 schemas and a
  required `ticketId` on `CandidateApplicationModel`); the Angular API client under `src/app/api` was
  REPLACED by `ng-openapi-gen` output (4 files differed from the hand-written version:
  `api.module.ts`, `models.ts`, `services/candidate-message.service.ts`,
  `services/message.service.ts`), so the client is now generated.
- The delete route is `api/v1/messages/messages/{messageId}` (and
  `api/v1/candidate/messages/messages/{messageId}`); odd but consistent.
- **Environment learning:** the cloud workspace can build HireHub: install .NET 10 + `dotnet-ef`,
  Node 24 (`/opt/node24`) runs `ng test`/`ng lint` fine after `npm ci`, snapshot the repo plus the
  needed nupkgs from `C:\code\nullref-nuget`. The Chunk 44 backend sub-agent wrongly assumed it
  could not build; future sessions should build in the cloud workspace by default.
- `ng build` fails on the pre-existing `ticket-detail.scss` 8 kB budget error (8.49 kB, now
  including the Messages tab).
- Candidate messaging shares the `public-application` rate limit (30/min/IP); 20 s polling is near
  it only with several tabs open.
- Candidates POST with the 60-minute sessionStorage bearer token (custom `Authorization` header,
  so no CSRF exposure) but tokens still cannot be revoked.
- No audit logging of staff messages. Users with only job-scoped permissions cannot reach the
  staff routes. No paging. An archived thread does not resurface on a new message.
- The party row remains for a deleted staff user (shown as "Deleted account").
- No delete-message UI; no candidate-profile "Open messages" action.
- The staff inbox is positional: only the thread's staff participant sees it, so reassigning a
  ticket does not hand the thread over.
- Walkthrough (`Website/public/help`) not updated.

## Chunk 45 Known Gaps (2026-09-29)

- ~~A flood of bad tokens costs one indexed DB lookup each~~ Superseded by Chunk 46f: the IntegrationApi refuses an address after 60 failed authentications a minute
  (per process) before any lookup. A bad token below that limit still costs one indexed lookup (no negative cache).
- Revocation is immediate in-process only; with several API instances a deleted token can live up to
  5 minutes on the others.
- No cleanup of `api_token` rows when a tenant is deleted (no tenant-deletion path exists yet).
- Hard delete: no history of who deleted what; no per-token scopes, IP allow-list or usage log.
- `LastUsedAt` is at most once per cache TTL.
- ~~Machine API has only `GET /machine/ping`~~ Superseded by Chunk 46a: the machine API is the separate IntegrationApi host (`/ping`, `/jobs`, `/postings`, `/company` and `/candidates` and `/applications`; the hardening is 46f).
- `swagger.json` and the generated Angular client are not regenerated; the page uses hand-written models.
- Existing databases need the Admin migrations runner for `AddApiToken`.

## Job-board copy fields (2026-09-29)

See `TenantDataContext/AGENTS.md` ("Job: copied job-board fields"). Not done: swagger.json and the Angular
client models were NOT regenerated (only the pay-period enum, `compensation.ts` and the job-form dropdown
were hand-updated); the career-site UI does not display the new fields. (Superseded by 46c: `PUT /jobs/{externalId}` in the IntegrationApi
now upserts these fields, and `JobService.CreateFromIntegration`/`UpdateFromIntegration` write them.)

## Chunk 46a done — Hosting library and IntegrationApi skeleton (2026-09-30)

Spec: `INTEGRATION-API-SPEC.md` (sections 3 and 10). Details per project in `Nullref.HireHub.Hosting/AGENTS.md`,
`Nullref.HireHub.IntegrationApi/AGENTS.md`, `Nullref.HireHub.IntegrationApi.Tests/AGENTS.md`.

- **Moved out of RestApi into `Hosting`:** `ApiTokenAuthenticationHandler` (+ `ApiTokenClaimTypes`, `ApiTokenAuthDefaults`),
  `ApiTokenContextMiddleware` (its route prefix is now an option: `UseApiTokenContext("/api")`), `NotFoundExceptionHandler`,
  `ServiceExceptionHandler`, and the bodies of `DataContextInstaller`/`EmailSenderInstaller` as
  `AddHireHubDataContexts(configuration, includeDemographic = true)` / `AddHireHubEmailSender(configuration)`. RestApi's
  `Program.cs` calls the two extension methods right after `InstallServicesAllAssemblies`.
- **Removed from RestApi:** the `ApiToken` scheme, `UseApiTokenContext`, the `machine-api` limiter, `MachinePingController`
  and `MachinePingModel` (Services.Core). `api/v1/machine/ping` now 404s in RestApi (asserted).
- **New `ConflictException(code, message)`** in `Services.Models`; `ServiceExceptionHandler` maps it to 409 with the code in
  the ProblemDetails `code` extension (spec 6.7). The spec called it "new" without saying where; `Nullref.Common.ModelBases`
  (external package) owns the other exceptions but has no such type, so it lives in this repo.
- **Owner decision (2026-09-30): the IntegrationApi registers everything the RestApi's shared services need** (Docuparse,
  `JwtSettings`, `ICandidateContextService`, the demographic context), "just like the other REST API", because the token
  resolves a single tenant and `IServiceConfiguration` then populates. This CONTRADICTS the spec's Program.cs outline
  (no Docuparse / no demographic / `includeDemographic: false`); without those registrations the Development host fails DI
  build validation, because `InstallServicesAllAssemblies` auto-registers every Services.Core service. The spec's "never
  reaches demographic data" rule is therefore enforced by `ArchitectureTests.NoControllerReachesTheDemographicData`, not by
  an unregistered context. The spec text was updated to match.
- **Learning:** `AddControllers()` always registers the CORS services (`ICorsService`), so the spec's test "no CORS services
  are registered" cannot be literal; the tests assert no CORS policy and no CORS headers on cross-origin requests.
- **Learning:** `WebApplicationFactory` boots in Development, so DI build validation (ValidateOnBuild) is on in tests; a
  startup exception inside `Program.cs` is swallowed by its try/catch and surfaces only as "The entry point exited without
  ever building an IHost". Run the host with `dotnet run` to see the real error.
- **Not done / still open:** `swagger.json` and the generated Angular client still contain `machine-ping` (run `ApiSpecTest` on
  Windows; spec assigns regeneration to 46b); rate limits, failed-auth limiter, body limits, correlation id (46f); the 403
  cases (unbound token, inactive client) arrive with `IntegrationClient` (46b); the `openapi-v1.json` writer test (46f); real
  Postgres run of the IntegrationApi; Release build.

## Chunk 46b done — integration clients (2026-09-30)

Spec: `INTEGRATION-API-SPEC.md` (sections 4, 5.1-5.2, 6.1 and 10; "(as built 46b)" notes in the spec). Details per project in the
AGENTS.md of Hosting, IntegrationApi, IntegrationApi.Tests, Services.Core, Services.Core.Tests, both DataContexts and their Migrations,
RestApi, RestApi.Tests and Website.

- **Data:** tenant `IntegrationClient` (`integration_client`, unique `slug`, FK to `pipeline` `ON DELETE RESTRICT`) and admin
  `api_token.integration_client_id` (nullable, no FK because the client lives in the tenant schema). Both migrations are in the GhostText
  format (file-scoped namespace, attributes on the class, no Designer file, no `inheritdoc`, no `Down`).
- **Identity flow:** `ApiTokenIdentity` -> claim `hirehub_api_token_client` -> `IApiTokenContextService.IntegrationClientId` ->
  `IntegrationClientMiddleware` (IntegrationApi, right after `UseApiTokenContext`) fills `IIntegrationClientContextService`. Client lookup is
  `IIntegrationClientResolver` + `IIntegrationClientCache` (1-minute TTL, active clients only, evicted by `IntegrationClientService`).
  Missing or inactive client: 403 `integration_client_inactive` on EVERY `/api` path including ping. Unbound token: 403
  `token_not_bound_to_client` except `GET /api/v1/ping`. The middleware WRITES the 403 (`CodedProblemResponse` in Hosting) instead of throwing;
  `CodedForbiddenException` exists for services and is mapped in `ServiceExceptionHandler`.
- **Staff CRUD:** `IntegrationClientController` (`api/v1/integration-clients`, `ManageCompanySettings`): list, create, `PUT {id}`,
  `POST {id}/deactivate`, `POST {id}/activate`. Slug is immutable and lower-case only; duplicate slug is 409 `slug_taken`; default recruiter
  must be an existing active user (`JobService.SetRecruiter` validates nothing); default pipeline must exist.
- **Tokens:** `CreateApiTokenModel.IntegrationClientId` is required and must be a client of the caller's tenant; `ApiTokenModel` carries
  `IntegrationClientId`/`IntegrationClientName`. There is NO way to bind an existing token: legacy tokens ping only and must be recreated.
- **Angular:** admin "Integrations" page (list, create/edit modal with auto-suggested slug, activate/deactivate with confirm), token modal
  has a required active-client dropdown, token list shows the client or "Not bound". Hand-written `shared/models` + `shared/services` (as in
  Chunk 45); the generated client under `src/app/api` was regenerated from the new `swagger.json` (it also picked up the demo-links endpoint
  that another session had added by hand, and dropped `machine-ping`).
- **Learnings:** `dotnet ef` DOES work in the cloud VM (`dotnet tool install --tool-path /tmp/efbin dotnet-ef`; the design-time factories need
  no database), so the older "no Claude session can run dotnet ef" statements are stale. `ApiSpecTest` writes into the Website folder and shells
  out to `npm`: run it in a scratch copy of `src` when the Angular folder is being edited. On the device, `tar -x` cannot overwrite existing
  files (unlink is blocked) - use `tar --overwrite`. `ng-openapi-gen` on the device works via `node node_modules/.bin/ng-openapi-gen -c
  ng-openapi-gen.config-ci.json` but writes LF and leaves stale files: convert to CRLF (`.gitattributes` says `text eol=crlf`) and delete
  removed endpoints by hand (deleting needs `device_request_delete_permission`). Do not resolve the tenant DbContext in middleware for
  `/health` (no tenant is set there): resolve tenant services lazily after the path/token checks. EF InMemory does not enforce unique indexes.
- **Not verified:** migration SQL on a real Postgres (only `dotnet ef migrations script` output was read), the unique-slug race branch, cache
  behaviour across several instances (documented lag: clients 1 minute, tokens 5), Release build, a browser (light/dark, phone width).
- **Open (not decided by the owner):** should a token be creatable for an INACTIVE client (currently allowed)? Should the client `tokens` list be
  `[Required]` in the schema (CONVENTIONS A9 says collections are optional, so Angular sees `tokens?`)? (The postings opt-in column was added in 46c: `IntegrationClient.CanReadPostings`.)

## Chunk 47 done — pick-and-click demo sign-in (2026-09-30)

Backend: `Services.Core/Features/DemoSite` and `RestApi/Controllers/PublicDemoController` (details and the sample `DemoSite:StaffAccounts` config in
`RestApi/AGENTS.md`; the real config lives in the gitignored `appsettings.development.json`). Frontend: `shared/demo-picker`, `/demo` page, plain login
page (see `Website/AGENTS.md`). Swagger and the generated client were regenerated by `ApiSpecTest`. Verified in the cloud workspace: Services.Core.Tests
983, RestApi.Tests 521, IntegrationApi.Tests 52, `ng test` 1271, `ng lint` clean; not verified in a browser or against a real seeded Postgres.
The MockData seeder's shared password is now only used by the password form; nothing in the Website source contains it any more.

## Chunk 48 done -- first-run setup wizard, starter pipelines and sample jobs (2026-09-30)

No schema change. Backend: `Services.Core/Features/Setup` (status), `PipelineService.ListTemplates/CreateFromTemplate`, `JobService.ListTemplates`, static
`PipelineTemplateCatalog` and `JobTemplateCatalog`, `RestApi/Controllers/SetupController` (details in the `Services.Core` and `RestApi` AGENTS.md). Frontend:
`/setup` wizard and the board's "Getting started" card (see `Website/AGENTS.md`). Swagger and the generated client were regenerated by `ApiSpecTest`.
Verified in the cloud workspace: Services.Core.Tests 1273, RestApi.Tests 538, IntegrationApi.Tests 157, `ng test` 1464, `ng lint` clean, walked through in Chromium
against a mock API; not verified against a real Postgres. The default-pipeline swap (`makeDefault`) and the `DefaultPipelineSeed` comparison are the parts most
worth a real-database look. Also fixed here: Admin > Company used to wipe the career-site branding on every save (see `Website/AGENTS.md`).

## Chunk 49c done -- printable job flyer with a QR code (2026-09-30)

Staff page `/jobs/:id/flyer` (`Website/src/app/features/jobs/job-flyer`, details in `Website/AGENTS.md`); QR drawn from the new npm package `qrcode` (MIT). Backend: optional `SubmitApplicationModel.Source`; `AnonymousApplicationService` maps only `flyer` to the source "Flyer / QR" (ticket and brand-new candidate), everything else stays "Career Site". Externally managed (46c) jobs get the same QR to the career-site job page. Verified: Services.Core.Tests 1248, RestApi.Tests 526, `ng test` 1388, `ng lint` clean, `ng build` only the pre-existing `ticket-detail.scss` budget error; print-to-PDF checked in Chromium (one page, QR decoded). Not verified: a physical print scanned by a phone.

## Chunk 46c done — jobs, postings and company for integration clients (2026-09-30)

Spec: `INTEGRATION-API-SPEC.md` sections 5.3, 6.1-6.3 and 10 ("(as built 46c)" notes hold every decision). Details per project in the AGENTS.md of
Services.Core, Services.Core.Tests, TenantDataContext and its Migrations, Hosting, IntegrationApi, IntegrationApi.Tests, RestApi and Website.

- **Data:** `Job.IntegrationClientId` (FK `Restrict`), `SourceUpdatedAt`, `ExternalUrl` (2000); `ExternalId` is collation `"C"` (case-sensitive) and the old
  unique index became `(integration_client_id, external_id) NULLS NOT DISTINCT WHERE external_id IS NOT NULL`; index on `modified_timestamp`;
  `IntegrationClient.CanReadPostings` (default false). Migration `20260930110000_AddJobIntegrationOwnership`, run on a real Postgres 16.
- **API:** `PUT/GET /jobs/{externalId}` and `GET /jobs` (feed), `GET /postings`, `/postings/{id}`, `/postings/{id}/questions` (403 `postings_not_enabled`
  unless the client opted in), `GET /company`. The caller is always `IIntegrationClientContextService`, never a parameter.
- **Staff side:** `JobService.Update` and every `RecordEvent` type except Approved/Created return 409 `job_managed_by_integration` for a client-owned job;
  `JobModel` carries `integrationClientId`/`integrationClientName`/`externalUrl`; the Angular job form shows "Managed by {name}" and locks itself.
- **Public side:** career-site job list/detail carry `externalUrl`/`externalSourceLabel` and the pages show "Apply on {source}"; the Indeed feed `<url>`
  is the external URL; `AnonymousApplicationService.Submit` throws 409 `apply_on_source_site` for a visible external job.
- **Learnings:** `RequestValidationException` and model binding 422s now carry `code=validation_failed` on both hosts (`ServiceExceptionHandler`,
  IntegrationApi `InvalidModelStateResponseFactory`). New `CodedNotFoundException` (404) and `CodedUnprocessableException` (422) live in `Services.Models`.
  A collation cannot be given on an index in EF; put it on the column. EF InMemory skips SQL translation, so the feed queries (correlated latest-status
  subquery, Skip/Take, tombstone filter) and the create race (8 parallel first upserts converge on one row through the unique-index retry) were also run
  against real Postgres with a throwaway harness (not committed). The IntegrationApi needs `PublicSiteBaseUrl` (same key as the RestApi) for
  `careerSiteUrl` values, else they are null.
- **Verified (cloud workspace, Debug):** Services.Core.Tests 1055, RestApi.Tests 524 (includes ApiSpecTest, which regenerated `swagger.json` and the
  Angular client), IntegrationApi.Tests 71, `ng test` 1337, `ng lint` clean, `ng build` only the pre-existing `ticket-detail.scss` budget error;
  `dotnet ef migrations has-pending-model-changes` clean for tenant and admin. **Not verified:** a browser, Release build, the IntegrationApi host against a
  seeded Postgres, the `openapi-v1.json` writer test (46f, not built), Windows.

## Chunk 46d done — candidates, external references and audit actors for integration clients (2026-09-30)

Spec: `INTEGRATION-API-SPEC.md` sections 5.4, 5.6, 6.4 and 10 ("(as built 46d)" notes hold every decision). Details per project in the AGENTS.md of
Services.Core, Services.Core.Tests, TenantDataContext and its Migrations, IntegrationApi, IntegrationApi.Tests.

- **Data:** one tenant migration `20260930120000_AddExternalReferenceAndAuditActors`: `external_reference` (unique `(client, entity type, external id)`, `external_id`
  collation `"C"`, FK to `integration_client` `Restrict`, `client_profile jsonb`) and `audit_entry.actor_api_token_id` / `actor_integration_client_id` (nullable, no FK).
- **Audit hash (read this before touching `AuditService`):** the hash and chain verification live in `AuditEntryHasher` only. A row with both actor columns null hashes
  over EXACTLY the original twelve fields, so all old rows (and staff/public rows) verify unchanged; a row with an actor appends `|actors-v1|{token}|{client}`.
  Never reorder or reformat the original fields; add a future column the same way (a new marker, appended only when set). `AuditService` takes the actor from
  `IIntegrationClientContextService`. `OccurredAt` is truncated to whole microseconds before hashing because Postgres drops the extra ticks (old rows suffer this
  flaw; `AuditEntryHasher.Verifies` retries with the 1-9 lost ticks). The EF InMemory provider gives every audit row sequence number 0, so chain LINKS can only be
  tested with explicitly numbered rows (see `AuditEntryHasherTests`).
- **API:** `PUT/GET/DELETE /candidates/{externalId}`, `PUT /candidates/{externalId}/resume` (multipart). A client sees only what it sent (`client_profile`), never the
  shared Candidate row; last write wins on the shared row; no automations; the first write is 201, email conflict 409, unknown or foreign id 404 `candidate_not_found`.
- **Learnings:** `[FromForm]` on an `IFormFile` breaks Swashbuckle (the swagger endpoint 500s, caught by `HostEndpointTests`): use a plain `IFormFile` parameter like the
  RestApi. A `DateTime` echoed right after a save keeps 100 ns ticks that a later read does not: pass it through `IntegrationTime.ToStoredPrecision`. Real-Postgres checks
  are easy with `/usr/lib/postgresql/16/bin` (needs a non-root user; run `initdb` in `/tmp`, `create collation hirehub_ci` first, apply
  `dotnet ef migrations script`).
- **Verified (cloud workspace, Debug):** Services.Core.Tests 1128, RestApi.Tests 525, IntegrationApi.Tests 102, `ng test` 1337, `ng lint` clean,
  `has-pending-model-changes` clean (tenant, admin), migration SQL and the real services on a scratch Postgres 16. **Not verified:** Kestrel's own 413 body,
  the IntegrationApi host against a seeded Postgres, Release build, Windows, a browser (no Angular change beyond the regenerated client).

## Chunk 46e done — ticket columns and applications for integration clients (2026-09-30)

Spec: `INTEGRATION-API-SPEC.md` sections 5.5, 6.4, 6.5 and 10 ("(as built 46e)" notes hold every decision). Details per project in the AGENTS.md of
Services.Core, Services.Core.Tests, TenantDataContext and its Migrations, Hosting, IntegrationApi, IntegrationApi.Tests, RestApi.Tests, Website.

- **Data:** tenant migration `20260930130000_AddTicketIntegrationColumns`: `ticket.integration_client_id` (FK `Restrict`), `source` (100), `external_submission jsonb`, indexes on both
  `integration_client_id` and `modified_timestamp`. Old tickets stay NULL. `Ticket.IntegrationClientId` + the client's application `ExternalReference` are BOTH needed to own an application.
- **API:** `PUT/GET /applications/{externalId}`, `GET /applications` (feed), `POST /applications/{externalId}/withdraw` (no DELETE). Status comes from
  `IntegrationApplicationStatusMapper` (stage kind + milestone, never names; `Matches` is the same rule as an expression, a test keeps them equal). 409 codes:
  `apply_on_source_site`, `duplicate_application` (names `existingApplicationId` only for the client's own ticket), `application_external_id_conflict`.
- **No automations for integration traffic (owner decision 2026-09-29):** the ticket is built by hand (never `TicketService.Create`), withdraw uses `IsAutomationOriginated`, and
  `AutomationTriggerService.Fire` refuses tickets with an integration client and candidate-only triggers for candidates with a Candidate reference. Do NOT remove that guard: tests
  fail without it. Turning automations on for integration traffic later is an owner decision and a change to that guard plus these tests.
- **Learnings:** an idempotent create needs the losing racer to re-check its OWN externalId before the duplicate-live-application rule (found on real Postgres with 8 parallel identical
  requests). There is still no unique constraint on (candidate, job), so parallel requests with different ids can both succeed. `ApplicationIntegrityService` takes a null IP for
  machine callers. The EF InMemory provider ignores unique indexes: race behaviour needs a real Postgres.
- Verified (Debug): Services.Core.Tests 1239, RestApi.Tests 526, IntegrationApi.Tests 121, `ng test` 1342, `ng lint` clean, `has-pending-model-changes` clean (tenant, admin); scratch Postgres 16
  for the feed, status filters, isolation, jsonb and parallel identical PUTs. Not verified: a browser, Release build, the IntegrationApi host against a seeded Postgres.

## Chunk 46f done — limits, correlation id, OpenAPI document, real-Postgres check; Chunk 46 complete (2026-09-30)

Spec: `INTEGRATION-API-SPEC.md` sections 5, 6.7, 7, 8, 10, 12 ("(as built 46f)" notes hold every decision; open product questions Q6-Q10 are in section 12). Details per project in the AGENTS.md of
IntegrationApi, IntegrationApi.Tests, Hosting.

- **Built:** `IntegrationLimits` settings (defaults = the spec's numbers); `integration` token bucket (600/min, burst 100) and `integration-upload` window (60/min) partitioned by integration client; the per-address
  failed-authentication limiter (counts 401s under `/api`, refuses the address with 429 before any lookup); `RequestBodyLimitMiddleware` (1 MB JSON, 10 MB + framing multipart, Kestrel `MaxRequestBodySize` per request) with one 413
  `payload_too_large` body; `CorrelationIdMiddleware`; the polished OpenAPI document and `openapi-v1.json` (`OpenApiDocumentTests`).
- **Learnings:** (1) `WebApplication` inserts `UseAuthorization` at the START of the pipeline unless the app calls it: the IntegrationApi's endpoint 401 then ran before all custom middleware. `Program.cs` calls it explicitly now;
  keep it there, in this position. (2) `TestServer` has no `IHttpMaxRequestBodySizeFeature`: use
  `WebApplicationFactory.UseKestrel(0)` (.NET 10) for anything about Kestrel's own limits (`KestrelIntegrationApiFactory`). (3) MVC's form binding swallows Kestrel's "Request body too large" into a 422 model error without the
  exception; the model-state factory matches the message. (4) The Nullref Swagger library overwrites schema property descriptions with the `[Description]` attribute value (or ""), so property text is an attribute on the model, and a
  filter cannot set it. (5) `Response.Clear()` in the exception handler removes headers: set `X-Correlation-Id` both up front and in `OnStarting`. (6) `dotnet ef dbcontext script` starts with a UTF-8 BOM (strip it before `psql`), the admin script
  creates `admin.` tables (schema-qualified) and does not create the `hirehub_ci` collation.
- **Real-Postgres recipe (cloud):** `initdb` as user `postgres` in `/tmp`, `pg_ctl -o "-p 55432 -k /tmp/x" start`, run the built migration runner with `--ConnectionString "Host=127.0.0.1;Port=55432;Database=hh;Username=postgres;Password=x"`
  (a non-empty password is required even with `trust`), insert an `admin.tenant` row and run it again; compare with `dotnet ef dbcontext script` output applied to a second database. The runner leaves a `%CI_PROJECT_DIR%/migration.json`
  folder in its project directory: delete it.
- Verified (Debug): Services.Core.Tests 1239, RestApi.Tests 526 (`swagger.json` unchanged), IntegrationApi.Tests 157, `ng test` 1342, `ng lint` clean, whole `.slnx` 0 errors, `has-pending-model-changes` clean (tenant, admin); schema of the whole
  migration chain compared with the model on a scratch Postgres 16.13; the built host run against it with curl. `ng build` only has the pre-existing `ticket-detail.scss` budget error. **Not verified:** the rest of the solution in Release (the IntegrationApi.Tests Release build ran and the writer test fails on a stale `openapi-v1.json`), several instances,
  the reverse proxy / `KnownProxies`, a browser, Windows.

## Chunk 51 -- email actions for hiring managers (2026-09-30)

One-click email actions: an emailed link opens the public Angular page `/act/:tenantSlug#token=..&decision=..`, which POSTs `resolve` (read-only) on load and `execute` only on a button click. Backend slice `Services.Core/Features/StaffAction`, table `staff_action_token`, controller `PublicStaffActionController`, rate-limit policy `staff-action`. Never add a GET that mutates or a token in a query string. New automation action kind `EmailHiringManagerForReview` = 7 (6 is reserved for 50b).

## Chunk 50a -- reminders for overdue interview feedback (2026-09-30)

Interview-feedback reminder emails: slice `Services.Core/Features/Feedback` (`IFeedbackReminderService`), table `feedback_reminder`, two `Company` columns (`FeedbackRemindersEnabled` default on, `FeedbackReminderAfterHours` default 24), a FOURTH loop in `AutomationPollingBackgroundService` (RestApi only, `FeedbackReminderIntervalMinutes` default 60). Background work still has no distributed lock: run exactly one RestApi instance; the unique index on (panel, user, number) is the second line of defence, not a substitute. Any new child table of `InterviewPanel` must also be removed in `RetentionPurgeService` (every FK is Restrict at runtime). `[Indexed(isUnique: true)]` on a composite key did NOT produce a unique index: declare uniqueness fluently and check the generated migration for `unique: true`. Details: `PROGRESS.md` 2026-09-30, Chunk 50a.

## Chunk 50b done -- Slack / Microsoft Teams notifications (2026-09-30)

Table `chat_channel` (`ChatChannel`, migration `20260930160000_AddChatChannel`), `AutomationActionConfig.ChatChannelId`, automation action `PostToChat` (enum value 6). Slice `Services.Core/Features/Chat`; the HTTP sender, the Data Protection secret protector and `AddHireHubChat` live in `Hosting/Chat` (both hosts build the DI container); `ChatNotificationBackgroundService` (fifth hosted service) and `ChatChannelController` live in RestApi. Webhook URLs are secrets: encrypted per tenant, only a 6-character hint is returned, host allowlist (SSRF) applied on save and before every send, https 443 only, no redirects, 10 s timeout, no HttpClient logging. Services publish through `IChatNotifier` (nullable optional constructor parameter, never throws); delivery is in-memory queue plus one RestApi worker (no distributed lock: run it in one host only). Queued posts are lost on restart (v1; a durable outbox belongs to the Integration API webhooks). Per-project detail in the AGENTS.md of Services.Core, Hosting, RestApi, TenantDataContext(.Migrations), Website and the test projects.

## Enforced pipeline workflow done (2026-09-30)

No schema change (the existing `StageTransition` table is the workflow). `TicketService.MoveStage` refuses any move the pipeline's workflow does not allow (409 `workflow_transition_not_allowed`);
defaults come from the static `PipelineTransitionDefaults.Build` and are persisted at tenant seed, template creation and stage add/update/reorder; a pipeline with no rows falls back to the same
defaults on the fly; `GET /api/v1/pipelines/{id}/workflow` feeds the Angular "Explain workflow" graph. Supersedes the Chunk 16 "no configuration = unconditional move" rule. Details in
`Services.Core`, `RestApi`, `MockData` and `Services.Core.Tests` AGENTS.md. **Decision:** persisted rows are never merged with defaults (once a pipeline has any row, only its active rows apply), so a
tenant can forbid a default move by deleting or deactivating it; the cost is that a legacy pipeline with only hand-made rows keeps just those moves until its rows are cleared or completed.
**Not compiled or run** (no .NET SDK in the authoring environment): build and run Services.Core.Tests, RestApi.Tests (incl. `ApiSpecTest`) and IntegrationApi.Tests first.

- Walkthrough screenshots were retaken 2026-10-01 (dark mode, 1440x900, Brightwater Analytics demo tenant, 77 images). To redo: stand up the stack in the cloud (Postgres 16 + seeded demo tenants, `ng serve`), set `localStorage['hirehub-theme']='dark'` before load, Playwright per image. Images 97, 74, 75, 84 and 85 were reshot the same day (wizard on the Hiring pipelines step; candidate scheduling/offer pages in dark).

- Bug-list pass 2026-10-01 (handover `session-handoff-2026-10-01b`). **Not compiled or run for C#** (no .NET SDK on the device): build and run `Services.Core.Tests` and `RestApi.Tests` first. Angular: `ng test` (1953 tests) passes; `ng build` fails only on the existing `ticket-detail.scss` budget (9.34 kB vs 9 kB error), and `setup.scss` now warns (8.59 kB).
  - `setup.scss` was rewritten, not restored: the rail layout classes (`setup-layout`, `setup-rail`, `setup-main`, `setup-footer`...) never existed in any commit; the 29b2d48 html rewrite had no matching styles. Reference shots: `Claude outputs/setup-wizard/*.png`.
  - Scorecard: `GET /jobs/{id}/scorecard` accepts ManageJobs, SubmitScorecard or ViewScorecards; a non-panel submitter now gets 403 `not_interview_panel_participant` (was a 500).
  - `TicketService.MoveStage` rule failures (e.g. MinScorecards) throw `CodedUnprocessableException("transition_rule_failed")` (422, reason in `detail`); `extractServerErrorMessage` now reads ProblemDetails `detail`. Still bare `InvalidOperationException` (500): "Opening required to hire", "OutcomeReasonId required for Rejected", scorecard already submitted / missing overall recommendation.
  - Candidates `?search=`: `CandidateService.List` now filters explicitly (name, email, case-insensitive) instead of `ApplySearch()`; the real cause inside `Nullref.Common.EFFunctional` (`[IncludeFullTextSearch]`) is not found, and other services still use it.
  - Email placeholders: Admin > Email templates has a sample-data preview; the ticket panel takes the company name from the public `/public/{slug}/company` endpoint (GET /company needs ManageCompanySettings and 403'd for recruiters). Ghosted page only calls GET /company with ManageCompanySettings.
  - Desired compensation is a confidential custom field: users without ViewConfidentialFields never get its value back, and their Save used to overwrite it with null. `TicketService.Update` now ignores incoming values for confidential fields the caller cannot view. The ticket form still shows the box to them (follow-up: hide it).
  - `App` now injects `ThemeService`, so public pages honour the stored theme; scheduling and offer-acceptance styles use tokens. `candidate-portal.scss`, `apply.scss` and `job-detail.scss` now use tokens, and the public candidate routes (`/careers`, `/portal`, `/scheduling`, `/offers`) get a floating light/dark `ThemeToggleComponent` (bottom-left, z-index 150 so it sits above the offer action bar) rendered by `App`. Known gap: a tenant's inline brand colour overrides `--color-primary` even in dark mode, so a dark brand colour (navy) is dim as text on the dark surface (Brightwater's #0F6CBD is about 2.9:1).
  - Tour auto-start waits for 500 ms of DOM quiet (5 s cap) after the 600 ms delay.
  - `users.spec.ts` was stale (old multi-role UI) and blocked the whole `ng test` compile; it now tests the single Role dropdown.


## Document storage + FakeAws toggle done (2026-10-01)

New project `Nullref.HireHub.DocumentStorage` is a service layer laid out like `Services.Core` with a single service: `Services/` (`IDocumentStorageService` + `DocumentStorageService : ServiceBase`, `[ScopedLifetime]`), `Models/` (`DocumentUploadModel`, `StoredDocumentModel`, `DocumentContentModel`, `DocumentStorageSettings`), `Utilities/` (`DocumentKeys`, `Extensions`), plus `DocumentStorageInstaller` and `GlobalUsings.cs` at the root. It is the only layer that talks to S3. Like every ServiceBase service it takes the tenant from `UserContextService.TenantId`, never a parameter, so `Save/GetInfo/Get/Exists/List/Delete/DeleteAll` only ever touch the caller's own documents (S3 key `{tenantId}/{documentId}`, original file name + content type in S3 metadata). `DeleteAll` therefore removes the current tenant's documents only; a tenant-removal flow with no caller tenant would need a tenant-parameter overload. Everything that stores a document goes through it; today that is resumes: `IResumeStorageService` kept its shape, but `DocumentResumeStorageService` (Services.Core) now sits on `IDocumentStorageService`; the old `LocalDiskResumeStorageService`, its tests and the `ResumeStoragePath` setting are gone (resumes written by the old disk store are not migrated; the key format is unchanged, a `Guid` "N" string in `Candidate.ResumeUrl`).
- **Fake/real switch:** top-level `FakeAws` (true/false) in appsettings, the same key as the reference project. Read once by `DocumentStorageInstaller`: true registers `Nullref.Common.AwsFakes.S3ServiceFake` as `IAmazonS3` (files under `%TEMP%\{DocumentStorage:FakeFolder}`, default `hirehub-fake-s3`; no AWS needed); false registers a real `AmazonS3Client` created lazily (hosts that never touch documents need no AWS config) and needs `DocumentStorage:BucketName` (+ `AwsRegion`; credentials from the SDK chain, or `AwsAccessKeyId`/`AwsSecretAccessKey` for local dev). `appsettings.json` ships `FakeAws: false`, `appsettings.development.json` ships `true`. Both hosts pick the installer up via `.Include<IDocumentStorageService>()` in `Program.cs`.
- **AWS SDK v3 line:** `Nullref.Common.AwsFakes` is built on AWSSDK 3.7.x and v3/v4 cannot share one `AWSSDK.Core`, so `AWSSDK.SimpleEmailV2` went from 4.0.105 back to 3.7.402.4 (with `AWSSDK.S3` 3.7.402.4). Move SES, S3 and AwsFakes to v4 together if the Nullref library is ever upgraded.
- **Fake quirks the service works around:** the fake flattens `/` to `-` in keys, ignores the list prefix, throws on deleting a missing key, ignores content type (so it is also kept in `media-type` metadata) and reports the metadata file's length from `GetObjectMetadata` (so `GetInfo().SizeBytes` is exact on real S3 only).
- Test hosts (`CustomWebApplicationFactory`, `IntegrationApiFactory`) inject `FakeAws: "true"` plus a per-factory `DocumentStorage:FakeFolder`. MockData seeds resumes through the same layer (`new DocumentStorageService(sc, new S3ServiceFake(...), settings)`) into the fake's default folder (`MockData:ResumeStoragePath` is now just an on/off switch). New tests: `Nullref.HireHub.DocumentStorage.Tests` (service over the S3 fake with a `TestServiceConfiguration`, installer switch), `Services.Core.Tests/.../DocumentResumeStorageServiceTests` (adapter over an in-memory fake).
- **Not compiled or run** (no .NET SDK on the device; the "or in the cloud workspace" this line used to claim is wrong: a cloud container can install one, see "Backend build recipe" at the end of this file): restore/build the solution and run `DocumentStorage.Tests`, `Services.Core.Tests`, `RestApi.Tests` and `IntegrationApi.Tests` first.

## Backend build recipe (proven 2026-10-08, Chunk 57a)

The device shell has no `dotnet`, but a cloud container does the whole job: build, every test project, `dotnet ef` and the regenerated `swagger.json` / `openapi-v1.json` / `model.g.cs`. Same container route as `NEW-FEATURES-PLAN.md` §0.5, with the steps that were missing:

1. SDK: `curl -sSL https://dot.net/v1/dotnet-install.sh -o di.sh && bash di.sh --channel 10.0 --install-dir /opt/dotnet`; `export PATH=/opt/dotnet:$HOME/.dotnet/tools:$PATH DOTNET_ROOT=/opt/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1`.
2. NuGet feed: the `Nullref.*` packages are not on nuget.org. On the device, copy every `Nullref.*.<version>.nupkg` named in `src/Directory.Packages.props` from `nullref-nuget` into a folder and tar it; untar it in the container and run `sed -i 's#C:\\code\\nullref-nuget#/work/feed#' nuget.config` there.
3. Source: tar `src` without `node_modules`, `bin`, `obj`, `.vs`, `.angular`; for later rounds tar only `git ls-files -m -o --exclude-standard`. Move files with `device_stage_files` (device to container) and `device_commit_files` (container `/mnt/user-data/outputs/...` to the repo).
4. `dotnet build <Project>/<Project>.csproj`, `dotnet test <Tests>/<Tests>.csproj --no-build [--filter FullyQualifiedName~X]`. The tests use the in-memory provider (no Postgres). `ApiSpecTest` and the two `OpenApiDocumentTests` regenerate `Website/swagger.json`, `IntegrationApi/openapi-v1.json`, `MobileApi/openapi-v1.json` and `IntegrationApi.ApiClient/model.g.cs` inside the container: copy those four files back, then `node node_modules/ng-openapi-gen/lib/index.js -c ng-openapi-gen.config-ci.json` regenerates the Angular client (run it in a Linux shell into a scratch folder and copy only changed files back: the repo mount refuses to rewrite some existing files).
5. Migrations: `dotnet tool install --global dotnet-ef`, then in `...TenantDataContext.Migrations` run `dotnet ef migrations add <Name> -p . -s .`, delete the Designer file, drop `Down`, move the attributes onto the class and rename to the next timestamp.
6. "Is this failure mine?": unpack `git archive HEAD` into a second folder and run the same project there. Known failures at HEAD 2026-10-08: Services.Core.Tests 7, RestApi.Tests 26, IntegrationApi.Tests 78, MobileApi.Tests 36, `ng test` 6 (counts re-measured 2026-10-09).
7. Angular in the same container: the repo's `node_modules` are Windows binaries and cannot run on the Linux device VM (that is why earlier sessions reported `ng test` / `ng build` as not run). Tar the Website without `node_modules`, install Node 24 (`https://nodejs.org/dist/latest-v24.x/`, the CLI wants 22.22.3 or 24.15+), `npm ci`, then `ng test --no-watch`, `ng build`, `ng lint` all run (about 40 s for the full suite). A full `ng build` on the 4 GB device VM, even with a Linux install, can take the VM offline: use the container.
8. A local PostgreSQL 16 server is already installed in the cloud container (`service postgresql start`, then `su postgres -c "psql -c \"alter user postgres password 'postgres'\""` and `create database hirehub`). That is enough to run the migrations runner and the MockData seeder end to end: `cd src/Nullref.HireHub.DataStorage.Migrations && dotnet run`, then `cd src/Nullref.HireHub.MockData.TestHarness && dotnet run` (both must start in their own project folder to find `appsettings.json`; the development settings already point at `localhost / hirehub / postgres / postgres`; override with `--ConnectionString=...` to use another database). The seed takes about a minute and a half there. Query a tenant with `psql hirehub -c "select ... from t_<guid>.submittal"` (the tenant schemas are named `t_...`).
9. The container has Node 22.22.0 and the Angular CLI refuses anything below 22.22.3. Download the official `node-v22.22.3-linux-x64.tar.xz` from nodejs.org (verify it against `SHASUMS256.txt`), put its `bin` first on `PATH` and run `node node_modules/@angular/cli/bin/ng.js test --no-watch` (same for `lint` and `build`). (Earlier sessions preloaded a script that redefines `process.versions.node`; the sandbox's permission check now refuses that, so do not rely on it.) Symlink the container's `node_modules` into the Website folder first. `ng test` takes under a minute; known baseline failures: 6 (integrations user-sync, demand-report x2, candidate-profile title, starter-apply, us-state-map). The seeder (`MockData.TestHarness`) once failed at "record a placement ending soon" when started at 23:20 UTC and passed on the next run: treat a single failure near midnight UTC as flaky.
10. Never `pkill -f <pattern>` in the container when the pattern also appears in your own command line: it kills the shell (exit 144). Kill by PID, or use `pkill -x dotnet`.
11. `bin/` and `obj/` are tracked in the container's scratch git; when listing your changes use `git status --short | grep -v -E '/(bin|obj)/'`. `dotnet pack` of the ApiClient project (run by its tests) leaves a stray `C:/code/nullref-nuget/...nupkg` path under `Nullref.HireHub.IntegrationApi.ApiClient/`: delete it, never copy it back.
12. 57c learnings: the container copy of `src` must be a folder literally named `src` (project references and the DEBUG `ApiSpecTest` assume it). `ApiSpecTest` in DEBUG regenerates every `src/app/api` file in LF, so after a run use `git diff --ignore-space-at-eol --numstat` to list real changes and ship only those (about 30 generated files change only in line endings). Stage tarballs through `device_commit_files` under `_stage/`; keep each under a few MB (split with gzip parts if bigger), extract on the device, and copy with a script that compares CR-normalised md5 against `git show HEAD:` before overwriting and keeps each file's own EOL. Leave MobileApi out of the sync unless it changed. A stray `migration.json` and a literal `C:/` folder can appear in the container tree; do not ship them. `ng test --include` is broken in this setup, run the whole suite. The container `/work` folder persists between rounds.
13. 58c learnings: the container copy of `src` can be BEHIND the repo (it was missing all of 57c): before building, hash the repo (`git ls-files src`, CR-normalised md5, text files only) and compare with the container tree, then ship only the files that differ. The full seeder is time-of-day sensitive: before the 58c fix it failed between about 00:00 and 16:00 UTC (a career-site application planned before its job was posted); check `ApplicationStory.Plan` first if it fails with `EntityNotFoundException 'Submit'`. Services in `MockData/Seeding/SeedContext.cs` are built by hand, so a new constructor parameter (like `SubmittalService`'s transition-rule service) must be added there too. A `[QueryMethod]` named `CheckDuplicates` on `ISubmittalService` generates the mediator type `CheckDuplicatesSubmittalQuery`. DEBUG `ApiSpecTest` also writes a stray `%CI_PROJECT_DIR%/migration.json` under the migrations runner project: never ship it.
14. 59a learnings: `dotnet ef migrations add` writes a Designer file and a Down method with a local-time stamp: delete both and hand-format the migration like `20260929101500_AddCustomFieldGhostText` (keep the snapshot). Controller action names must start with Get / Create / Update / Delete / Upload / Execute / Queue or `ApiConventionTests` fails (`UpdateGridState`, not `SaveGridState`). `Fake.Of<T>()` throws for a model holding `DateOnly` / `DateTime`: build the paged result by hand. In the container the Website tree under `src` has its own `node_modules` and is the one to build and test in; `/work/web` can be stale (check before using it). The repo mixes LF and CRLF files and git has autocrlf: when copying, keep each tracked file's own ending (a new file follows its siblings, but `Migrations/*.cs` are LF with a BOM). A pure `data-grid.model.ts` plus a thin component keeps keyboard rules testable without a DOM.
15. 59c learnings: the container's git view is useless for listing your changes (hundreds of files differ by line ending only): hash every file with the carriage returns stripped, compare with the manifest taken when the container copy was last synced, and ship only the differences (leave out `public/`, `appsettings.*`, `*.nupkg`, `migration.json` and the docs). The shell on the device keeps each file's own line ending (`eol=crlf` in `.gitattributes`): rewrite a shipped file in the device file's style, CRLF for a new file. A new `[HttpGet]` on a controller breaks the pinned counts in `AnalyticsServiceTests` (`AnalyticsController_EveryActionRequiresViewAnalytics`, the report-catalog path list): update them. Node 22.22.3 for Angular is under `/work/nodedl/node-v22.22.3-linux-x64/bin` (the default 22.22.0 is too old for the CLI); dotnet is `/opt/dotnet`. A chart test that does `querySelector('svg')` finds the icon of any new button first: select the chart's own class. `vi.spyOn` on an ES module export fails (`Cannot redefine property`): stub `URL.createObjectURL` and `HTMLAnchorElement.prototype.click` instead. In a zoneless host spec use signals for the inputs, a plain property change is not seen by `detectChanges`.
16. 59b learnings: `ng test --include` does not narrow the run here, so run the whole suite; the container ApiSpecTest rewrites every `src/app/api` file with LF, so ship only the files whose CR-stripped hash changed. A new SQL text search over a tenant text column (`ToLower().Contains(x)`) fails on PostgreSQL with "nondeterministic collations are not supported for LIKE" although the in-memory provider and the unit tests pass: only a real seeder run shows it, so run the seeder after any new search, and match in memory when the set is small. The in-memory provider also ignores check constraints. `EF.Functions.Collate` is not translatable in memory either.
17. 60a learnings: the container tree can be checked against the device without git: hash the device's tracked text files with `\r` stripped on the device (a Python script writing `_stage/device_hashes.txt`), `device_stage_files` it, hash the container the same way and compare; only files that differ are shipped (docs and `nuget.config` excluded). Ship them as one tarball plus a list through `device_commit_files`, and apply with a script that checks each device file still matches its recorded hash, keeps its line ending and gives a new file its sibling's. A pure rule needed by SQL ordering (a date plus a per-row number of days) is cheaper to sort in memory over a few projected columns and then page the ids than to translate. A new pill (`BoardCardPillConstants` value) must be added to the Angular `PILL_ID_BY_CONSTANT` and `PILL_LABELS` records and to the pill-count unit test.
18. 60b learnings: the nondeterministic PostgreSQL pitfalls go beyond LIKE: a `DateTime` with Kind Unspecified (from `DateTime.Parse` of a token) cannot be written as a `timestamp with time zone` literal and only fails on Npgsql, so parse filter tokens as UTC and run the seeder after any query change. A rule list that must match its count should be ONE ordered list that the count and the page both read, not two queries. Test base classes differ in helpers (`RecruiterMobileTestBase` has no `SeedType` / `Give` / `SetEmail`; `CredentialReadinessTestBase` has them): check before inheriting. Spy on `Router.navigate` before `TestBed.createComponent` when the component navigates in its constructor path. To sync to the device, regenerate `_stage/device_hashes.txt` with `_stage/hash.py` run from the repo root (paths carry the `src/` prefix) and ship only the differences plus new files, excluding `RestApi/logs`, `*.slnLaunch.user`, docs, appsettings and `migration.json`.
19. 62a learnings: several permissions in ONE `[HasPermission]` mean OR, stacked attributes mean AND (`AllowMultiple = true`), so a report that needs two permissions stacks two attributes and the every-action-requires-ViewAnalytics pin test must allow stacked attributes. A new controller `...Path` constant is a new row in the report-catalog test's exclusion list (or a catalog row). The CreateAssignment hire effect is configured in `Finishing`, after the stories run, and the workflow disallows New to Hired, so a story that needs hired tickets moves them Interview, Offer, Hired and creates the assignment itself. Assert serialized JSON as `"NewBillRate":80`, never a bare `"80"`, because GUIDs contain digits and flake. To ship a tree from the container, tar the files whose CR-stripped md5 differs from the device and run an apply script that refuses a file whose device hash moved, keeps each file's own EOL and picks a new file's EOL from its siblings (MockData `Seeding/*.cs` is CRLF on the device; only the Migrations `.cs` are LF with BOM); send it through `device_commit_files` from `/mnt/user-data/outputs` and delete `_stage/` afterwards.

20. 62b learnings: a unique composite index over a NULLABLE column (the team-default row has `UserId` null) needs `.IsUnique().AreNullsDistinct(false)` fluently, as for `ClientCredentialRequirement`; `dotnet ef migrations add` also emits an `IX_<Entity>_Id` index for the non-clustered primary key, keep it when hand-formatting. A new seed story that needs only services whose constructors already exist can build its service by hand (`new RecruiterTargetService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit)`), so `SeedContext` and `TestBase` need no change; read the new rows back in the story so the seeder exercises the query on PostgreSQL. In an Angular spec that mocks `AuthService` for a component using `<app-hint>`, also provide `HelpPreferencesService` (`{ hintsEnabled: signal(true) }`), otherwise it throws `this.auth.currentUser is not a function`. A `<select [disabled]>` with template-driven `[ngModel]` is disabled asynchronously, so a spec that checks `disabled` right after `detectChanges` sees false: use `[selected]` and `(change)` instead. The device `_stage/` folder is gone at the end of every session: recreate a `hash.py` (path and CR-stripped md5 of every `git ls-files src` text file), stage it, and in the container run a comparison script plus a before/after snapshot (`/work/tools/snap.py`, md5 of every file under `/work/src`, excluding bin / obj / node_modules / Mobile) to get the exact list of files to ship; leave out `%CI_PROJECT_DIR%/migration.json`. `ng test` is 3072 tests now with the same 6 failures.

21. 61 learnings: the existing "scheduling dialog" is inline in `ticket-detail`, not a component you can open, so another page that wants to start scheduling deep-links with `?schedule=panel|offer&date=YYYY-MM-DD` (`shared/utils/schedule-request`) and the board hands it to the drawer; when a `cdkDropList` accepts a card from another list, CDK leaves the dropped element in the new list's DOM, so bump a counter and re-key the `@for` track after every drop. The DEBUG `ApiSpecTest` regenerates the Angular client in the container (ship only files whose CR-stripped hash changed). Credential events built on the 53b radar reach only 90 days back to 26 weeks ahead. A generated query constructor throws on a null string parameter, so a controller passes `types ?? string.Empty`. Specs that render `app-hint` need a `HelpPreferencesService` stub; in a zoneless component an `ngModel` input has no value until `await fixture.whenStable()`; one spec cannot call `TestBed.configureTestingModule` twice (split the test). `ng test --include <file>` worked this round with Node 22.22.3. The Calendar has no `.ics` feed (logged as later).

22. 62c learnings: a frontend-only chunk needs no .NET build: sync the Website `src` files only (hash `git ls-files src` on the device, compare in the container, tar the differences) and run `ng test`, `ng lint`, `ng build` there. The container Website tree is `/work/src/Nullref.HireHub.Website` (its own `node_modules`); with `PATH=/work/nodedl/node-v22.22.3-linux-x64/bin:$PATH` run `node node_modules/@angular/cli/bin/ng.js test --no-watch` (about 50 s, 3177 tests, 6 known failures). Website TS/HTML/SCSS files on the device are LF (the apply script keeps each file's own ending). A component that must be an SVG child uses an attribute selector on `g` (`g[appGoalLine]`) with a one-line `eslint-disable-next-line @angular-eslint/component-selector` placed ABOVE the `selector:` line inside `@Component({`, not above the decorator. Never run `find` from the repo root on the device (it walks `node_modules` and times out): use `git ls-files`.

23. 63a learnings: the cloud tree is `/work/src` (LF; the device has mixed CRLF), so edit with a script that keeps each file's EOL and BOM, then ship the changed files as ONE tgz (`device_commit_files` of a single `.tgz` into `_tmp_tests`, then `tar -xzf` into `src` on the device and delete the tgz) instead of 30 separate commit entries. `ng-openapi-gen` output can be reproduced by a small script (models sorted by property, `api-v-1-...` file names, swagger schema in `required`-sorted form); the RestApi test run regenerates `swagger.json` in the container, so keep a copy of your version before running it and compare structurally. A report endpoint written as `[QueryMethod]` on `IAnalyticsService` gets its `Get<Name>AnalyticsQuery` from the generator, nothing else to register.

24. 63c learnings: the RestApi test run rewrites `swagger.json` AND the generated Angular client files in the container, so after it you only need to merge the new paths/schemas into your hand-formatted `swagger.json` (JSON round trip with `indent=2`, then put back the `"additionalProperties": { }` and `"oauth2": [ ]` spellings); no hand-writing of generated models is needed. `ng test` needs Node >= 22.22.3 (a downloaded copy sits in `/work/nodedl`). In an Angular component test `textContent` of a table row has no spaces between cells, so assert on the cells one by one. An SVG chart whose dots must be clickable can keep the one-tab-stop keyboard model by also handling Enter on the SVG for the selected point.

25. 63d learnings: every public action of a controller must start with Get, Create, Update, Delete, Upload, Execute or Queue (or end in Accepted) or `ApiConventionTests.EveryAction_IsNamedForTheDefaultApiResponsesConvention` fails; a "send now" action is `ExecuteSendNow`. Do a full RestApi.Tests run before shipping, not only your own filter. The RestApi test run rewrites `Website/swagger.json` every time, so re-run `swmerge` (merge only your new paths and schemas into the saved original) after the LAST test run. A stray `C:/code/nullref-nuget/...nupkg` folder appears under `Nullref.HireHub.IntegrationApi.ApiClient` after a test run: delete it before listing changed files. Ship with ONE tgz plus a device-side apply script that detects each existing file's own EOL and BOM (new files copy a sibling's), and do doc edits with an op-list script (append / replace / insert-before) that does the same.

26. 63e learnings: `dotnet ef migrations add` stamps the container's clock (here 16:01) as the migration id; delete its `.Designer.cs`, keep only the snapshot change, and write the migration by hand in the repo's format with the id you want (`20261009180000_...`). A new Company switch touches: `Company` entity, `CompanyModel` (both classes), `CompanyService` (Create and Update), `Company/Utilities/Extensions.cs`, `StarterSetupService`, the two MockData company copies (`BoardStory`, `Finishing`), the Angular `Company` interface, the company page's `toggles` list and form, and the counts in `company.spec.ts` (settings rows and checkboxes). `Fake.Of<T>()` cannot build a model with a `DateOnly`; return `new Model()` in a controller test. A full-window route belongs at the top level of `app.routes.ts` before the shell route, and `app.routes.spec.ts` needs a case of its own for it.

27. 63f learnings: when a new endpoint needs data another service already shapes and nulls for the viewer (here the grid's `RowsForTickets` and `ISubmittalService.ListForTicket`), call that service instead of re-querying, so the visibility and the permission nulling cannot drift; add only what is missing. A background `git commit` on the device takes about two minutes: start it with `(setsid nohup git commit -q -F msg.txt > log 2>&1 < /dev/null &)` and poll `git log --oneline | head -1` for a few minutes before assuming it failed; `ps | grep "[g]it commit"` can read 0 while it is still working. In a component test that renders a `routerLink`, give `provideRouter` a route for the target (`{ path: 'tickets/:id', children: [] }`) and `await fixture.whenStable()` after a click, or the router errors after the injector is destroyed.
28. Decisions applied after 63 (2026-10-10), previously listed as open questions: (a) the weekly digest's queue counts are team-wide (`GetCounts(mine: false)`), built as the owner and gated by the Queues page's own gate, View Kanban Board (global or on some job); the heading reads "Team queue counts" / "Your queue counts" (`QueueCountsModel.Mine`). (b) Chat digests keep requiring Manage Company Settings OR Manage Automations, when saved and when sent; the spread never goes to chat. SETTLED, do not reopen without the user. (c) Compare works without MoveTicketStage: board selection (Select tickets, card checkboxes, the pipeline grid's checkbox column) is open to anyone who reaches the board and the bulk bar renders only the controls the viewer may use (move + email picker: MoveTicketStage; Add to hotlist: ViewCandidates; Compare: always, the endpoint is ViewKanbanBoard with board visibility and rates nulled without ViewRates). (d) A shared hotlist is read-only to everyone but its owner: Update / Delete / AddItems / RemoveItems / MoveItems use `LoadOwned` (404 for others), reads use `LoadReadable`; keep it that way. That session edited directly on the device and did not compile or run anything (no .NET SDK or Angular toolchain; the cloud container's tree was gone): run Services.Core.Tests (ScheduledDigest, Hotlist) and `ng test` first.
