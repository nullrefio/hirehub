# Nullref.HireHub.IntegrationApi — Specification

Status: **BUILT 2026-09-30** (Chunk 46a–46f; proposed 2026-09-29). **46f was built 2026-09-30** (rate limits per integration client, the failed-authentication limiter, request body limits verified on a real Kestrel, `X-Correlation-Id`, the polished public OpenAPI document and its `openapi-v1.json` writer test, and the real-Postgres migration check; differences are marked "(as built 46f)"). **46d was built 2026-09-30** (`ExternalReference` and the `AuditEntry` machine-actor columns with the hash-chain change in one tenant migration `20260930120000_AddExternalReferenceAndAuditActors`, `/candidates` PUT/GET/DELETE and the resume upload, tests; differences are marked "(as built 46d)"). **46c was built 2026-09-30** (`Job` client ownership, `ExternalUrl` and `SourceUpdatedAt` with the index swap migration `20260930110000_AddJobIntegrationOwnership`, `IntegrationClient.CanReadPostings`, `/jobs`, `/postings`, `/company`, the "Managed by" badge and staff guard, "Apply on {source}" on the career site, the 409 `apply_on_source_site`, and tests; differences are marked "(as built 46c)"). **46b was built 2026-09-30** (`IntegrationClient` entity and migration, `ApiToken.IntegrationClientId` and admin migration, `IntegrationClientMiddleware`, staff CRUD, the Angular Integrations page and token client dropdown, regenerated `swagger.json` and Angular client, tests; differences are marked "(as built 46b)"). **46a was built 2026-09-30** (Hosting library, RestApi machine auth removed, IntegrationApi skeleton with `/ping`, `/health` and Swagger, plus its tests); **46e was built 2026-09-30** (the ticket columns `integration_client_id`, `source`, `external_submission` in migration `20260930130000_AddTicketIntegrationColumns`, `/applications` PUT/GET/feed/withdraw, the status mapper, the guarantee that no automation fires for integration traffic, the `applications` array of `GET /candidates/{externalId}`, the ticket "Submitted via" block, and tests; differences are marked "(as built 46e)"). Where this spec and the 46a code differ, the differences are marked "(as built 46a)".
Builds on: Chunk 45 (API tokens) and the uncommitted "ExpandJobForBoardData" Job fields (session handoff 2026-09-29p).
Relationship to `BOARD-INTEGRATION-PLAN.md`: this spec **replaces that plan's "Integration API" section** (its hosting, auth and endpoint list). The rest of that plan still stands: the ownership rules, tenancy, stage mapping and the phase-2 webhooks. Where the two disagree, this spec wins. The differences are listed under "Decisions" at the end.
**Writes are batch-only (current state; supersedes the single-route wording of the "as built" notes below).** The API has no single-item `PUT`, `DELETE` or `POST /{resource}/{externalId}/...` route: every write is a `POST` to a collection-level custom method (`/users:batch`, `/jobs:batch`, `/candidates:batch`, `/candidates:unlink`, `/candidates:resumes`, `/applications:batch`, `/applications:withdraw`, `/users:deactivate`, `/users:reactivate`, `/users:invite`), a single item is a batch of one, and the answer is always 200 with one result per item (§6.0). Where an older note says "`PUT /x/{externalId}` returns 201 with `Location`", read it as "the item of `POST /x:batch` is `Created`"; "200" is `Updated`; "204" or "404" of a single route is the item `Updated` or `Failed` with `error.code`/`error.status`. The rules themselves (matching, ordering, validation, error codes) are unchanged and apply per item. `GET` routes, the change feeds, `/postings`, `/company` and `/ping` are unchanged.

---

## 1. What HireHub is, and what an outside system needs from it

HireHub is a multi-tenant applicant tracking system (ATS). One tenant is one hiring company, and each tenant has its own Postgres schema. Inside a tenant:

- A **Job** is a requisition. It has a pipeline, openings, a hiring team, screener questions and a lifecycle (Opened, Posted, OnHold, Closed, Filled, Cancelled, recorded as `JobEvent`s). A job is visible publicly (on the career site, the Indeed feed and the public API) only when `IsPosted && IsOpen && !IsConfidential`.
- A **Candidate** is one person: name, email, phone, resume, tags and source. Candidates are matched to each other by email.
- A **Ticket** is one candidate applying to one job. It moves through the job's **PipelineStages**. Each stage has a `StageKind` (Active, Hired, Rejected, Withdrawn, OnHold) and a `StageMilestone` (Sourced … Offer, Hired, Archived, and since Chunk 58a ClientSubmitted, "Submitted to client", which sits between Assessment and Interview in the funnel). A stage can also have a candidate-facing name.
- Around the ticket sit the recruiter tools: scorecards, interview kits, interview scheduling, offers, messaging, notes, automations, SLA alerts, analytics, audit, retention and legal hold, and an isolated EEO/demographic store.

A job board or third-party site is a **storefront**. Candidates search, sign up and apply on it. HireHub is where recruiters do the hiring. So the integration has to move three things **in**:

1. **Jobs** the board owns, such as a facility posting a locum assignment on the board.
2. **Candidates** the board has.
3. **Applications**, which link a candidate to a job. Without this, a candidate is just a talent-pool entry and nothing reaches a recruiter's pipeline. It is the most important of the three.

It has to move four things **out**:

4. **Postings**: the jobs HireHub publishes, so the board can list them (syndication).
5. **Screener questions** for those postings, so the board can collect answers when a candidate applies.
6. **Application status**, as the candidate is allowed to see it, so the board can show "where am I?" and send its own notifications.
7. **Company profile**: name, logo and career-site link, for "Posted by …" branding.

So the answer to "do they need anything other than jobs and candidates?" is **yes**. They need applications, application status, postings with their questions, and the company profile. Some needs are real but wait for phase 2: licences and credentials, client facilities, interview and offer actions, and push webhooks (§9).

### Never exposed through this API

- Demographic/EEO data. The IntegrationApi never resolves `IDemographicDataService`, and an architecture test enforces that (§8).
- Recruiter-internal data: notes, tags, scorecards, interview-kit content, integrity flags, the audit trail, internal stage names, hiring-team members, openings and approvals.
- Confidential jobs, and custom fields marked `IsConfidential`.
- Offer compensation.
- Outcome reasons, unless `Company.ShowOutcomeReasonToCandidates` is on. This is the same rule as the candidate hub.
- **Any other client's data.** A client reads only the jobs, candidates and applications it pushed itself, plus public postings. A person who applied through board A and board B is one HireHub Candidate, but board B never sees board A's applications or the profile fields board A sent.

---

## 2. Why a separate host

| | RestApi (existing) | IntegrationApi (new) |
|---|---|---|
| Callers | Angular staff app, career site, candidate hub | Job boards and third-party servers only |
| Auth | Staff JWT (default), CandidateBearer, anonymous public | **API token only**. No JWT handlers are registered at all |
| Permissions | `[HasPermission]` per action | None. The token is scoped to its integration client instead (§4) |
| CORS | Allow-any, for the dev server | **None**. The API is not callable from a browser |
| Swagger / client generation | Feeds the Angular client (`ApiSpecTest`) | Its own public OpenAPI document; never feeds the Angular client |
| Background services | Automation polling, candidate-link drain | **None**. All background work stays in RestApi, which has no distributed lock (§8) |
| Rate limits | Per IP | Per integration client |
| Deploy / scale | With the website | On its own subdomain (`integration.<domain>`), scaled separately |

Because the staff API and the machine API run in different processes, a bug in one can't expose the other's endpoints. Chunk 45's rule that an API token must never work on any existing API becomes structural: RestApi no longer registers the ApiToken scheme at all.

---

## 3. Solution layout

```
src/
  Nullref.HireHub.Hosting/                 NEW  shared web plumbing (class library, Microsoft.AspNetCore.App framework ref)
    Authentication/ApiTokenAuthenticationHandler.cs   (moved from RestApi, with ApiTokenClaimTypes)
    Authentication/ApiTokenAuthDefaults.cs            (moved from RestApi/AuthInstaller)
    Middleware/ApiTokenContextMiddleware.cs           (moved; RoutePrefix becomes an option)
    Exceptions/NotFoundExceptionHandler.cs            (moved)
    Exceptions/ServiceExceptionHandler.cs             (moved; gains ConflictException -> 409)
    DataContexts/DataContextRegistration.cs           (body of RestApi's DataContextInstaller, as an extension method)
    Email/EmailSenderRegistration.cs                  (body of EmailSenderInstaller, as an extension method)
    AGENTS.md, CLAUDE.md
  Nullref.HireHub.IntegrationApi/          NEW  Sdk.Web host
    Program.cs
    Controllers/ IntegrationControllerBase.cs, PingController.cs, CompanyController.cs,
                 JobController.cs, PostingController.cs, CandidateController.cs, ApplicationController.cs
    Middleware/ IntegrationClientMiddleware.cs
    ServiceInstallers/ (IntegrationApi-only installers: swagger doc, rate limits)
    appsettings.json, appsettings.development.json, Properties/launchSettings.json (port 56190)
    AGENTS.md, CLAUDE.md
  Nullref.HireHub.IntegrationApi.Tests/    NEW  xunit, WebApplicationFactory<IntegrationApi.Program>
  Nullref.HireHub.Services.Core/Features/Integration/   NEW feature slice (services + models)
  Nullref.HireHub.Services.Core/Features/IntegrationClient/  NEW (staff admin CRUD for clients)
```

**Shared code is registered with extension methods, not `IServiceInstaller`s.** Both hosts scan Services.Core. If `Hosting` held auto-discovered installers, whichever host scanned it would pick up registrations it doesn't want. So each host's Program.cs calls exactly what it needs:

```csharp
// IntegrationApi/Program.cs (outline, in order)
builder.Host.UseSerilog(...);
builder.Services.InstallServicesAllAssemblies(builder.Configuration,
    Assembly.GetExecutingAssembly().ToAssemblies()
        .Include<ITokenService>()            // Services.Core
        .Include<IServiceConfiguration>()    // Services.Models
        .Include<IEmailService>());          // Communication
builder.Services.AddHireHubDataContexts(builder.Configuration);   // as built 46a: includes the demographic context, like RestApi (owner decision 2026-09-30)
builder.Services.AddHireHubEmailSender(builder.Configuration);   // automations can send email
builder.Services.AddApiTokenAuthentication();                    // ApiToken as the ONLY and default scheme
builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();
builder.Services.AddExceptionHandler<ServiceExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddIntegrationRateLimits();   // §7
builder.Services.AddHealthChecks();
// NO AddCors options, NO AddHostedService, NO JwtBearer scheme.
// As built 46a (owner decision 2026-09-30, "should function just like the other REST API"): the host ALSO registers
// AddDocuparse(), JwtSettings (Jwt section, no scheme), ICandidateContextService and the demographic context, so that every
// Services.Core service that InstallServicesAllAssemblies auto-registers can be constructed and DI build validation
// (on in Development and under WebApplicationFactory) passes. "Never reaches demographic data" is enforced by the
// architecture test, not by leaving the context unregistered.

app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseForwardedHeaders();                // behind the proxy; RestApi lacks this too (known gap)
app.UseSwagger(); app.UseSwaggerUI();     // in every environment: the docs are public, the data is not
app.UseAuthentication();
app.UseApiTokenContext(prefix: "/api");  // sets IApiTokenContextService + IUserContextService.TenantId
app.UseIntegrationClientContext();       // §4: resolves the token's IntegrationClient, 403 if unbound or inactive
app.UseRateLimiter();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapControllers();
```

RestApi after the move:
- It references `Hosting` for the exception handlers, data contexts and email sender.
- It **removes** the ApiToken scheme, `UseApiTokenContext`, the `machine-api` limiter and `MachinePingController`.
- `ApiTokenController` (the staff admin CRUD) stays.
- `ApiTokenArchitectureTests` changes: RestApi asserts that no controller names the ApiToken scheme; IntegrationApi asserts that every controller does, except `/health`.

The DI scan's dependency chain stays Infrastructure ← DataContexts ← Services.Models ← Communication ← Services.Core ← {Hosting} ← {RestApi, IntegrationApi}.

---

## 4. Identity: integration clients

A Chunk-45 token resolves only to a tenant. That isn't enough, for three reasons:

- **External ids need a namespace.** Board A's job `4821` and board B's job `4821` are different jobs.
- **Rotation needs a stable identity.** During rotation, two tokens must act as the same client.
- **Attribution needs a name.** Recruiters must see which board an application came from.

### New tenant entity `IntegrationClient`

| Column | Type | Notes |
|---|---|---|
| Id | Guid | |
| Name | string(150), required | "Northwind Therapy Partners" |
| Slug | string(50), required, unique | `northwind-therapy`; lowercase, digits and `-` |
| SourceLabel | string(100), required | Written to `Candidate.Source` for new candidates and to `Ticket.Source` |
| IsActive | bool | When false, every request from its tokens gets 403 `integration_client_inactive`. This is the kill switch |
| DefaultPipelineId | Guid? FK Pipeline | Pipeline for jobs this client pushes. Null means the tenant default |
| DefaultRecruiterUserId | Guid? | Recruiter assigned to pushed jobs (through `JobService.SetRecruiter`) |
| Description | string(500)? | |
| CanReadPostings | bool | **(as built 46c)** Opt-in to `/postings`. Default false; when false every `/postings` route returns 403 `postings_not_enabled`. Staff set it on the Integrations page |

**(as built 46b)** The tenant migration is `20260930100000_AddIntegrationClient` (one table `integration_client`, unique index `ix_integration_client_slug`, index on `default_pipeline_id`, FK to `pipeline` with `ON DELETE RESTRICT`). The **slug is immutable after creation** (a deliberate decision so boards can key off it): it is on the create model only, and the update model has no slug. It must match `^[a-z0-9]+(-[a-z0-9]+)*$` (already lower-case; upper case is rejected, not lowered). A duplicate slug is **409 `slug_taken`**. `DefaultPipelineId` must exist and `DefaultRecruiterUserId` must be an existing, **active** `UserAccount` (`JobService.SetRecruiter` itself checks nothing, so this is stricter than the spec; a value left unchanged on update is not re-checked). `DefaultRecruiterUserId` is deliberately not a foreign key, like `Job.RecruiterUserId`. There is no delete: deactivate is the kill switch.

### Changes to `admin.api_token`

- Add **`IntegrationClientId Guid?`**. It holds no FK, because the client lives in the tenant schema.
- The IntegrationApi rejects a token with no client with **403 `token_not_bound_to_client`**. A Chunk-45 token that already exists keeps working for `/ping` only, so a board can test its connection before the token is bound.
- The token cache's `ApiTokenIdentity` gains `IntegrationClientId`.

**(as built 46b)** The admin migration is `20260930100100_AddApiTokenIntegrationClient` (one nullable column `admin.api_token.integration_client_id`). `ApiTokenIdentity`, the `hirehub_api_token_client` claim (present only for a bound token), `IApiTokenContextService.IntegrationClientId` and the token list model (`integrationClientId`, `integrationClientName`) all carry it. Creating a token now **requires** `integrationClientId`, and the client must exist in the caller's tenant schema (400 for an empty id, 422 for an unknown one; a client of another tenant is simply unknown). An inactive client may still get tokens. **There is deliberately no bind or re-bind endpoint for tokens that already exist** (the spec does not include one): a legacy Chunk 45 token stays valid and unbound and can only ping, so an operator replaces it with a new token created for a client and deletes the old one.

### `IntegrationClientMiddleware`

This runs after `ApiTokenContextMiddleware`. It loads the client from the tenant schema, with a 1-minute memory cache keyed by (tenant, client), evicted when the client is updated. It then:
- rejects the request if the client is missing or inactive;
- fills a new scoped **`IIntegrationClientContextService`** with `ClientId`, `Slug`, `SourceLabel`, `DefaultPipelineId`, `DefaultRecruiterUserId` and `TokenId`.

Every Integration service reads the caller from this service, never from the request body (the same rule as `UserContextService.UserId`).

**(as built 46b)**
- The middleware guards every path under `/api` (even one matching no endpoint). Order: an unbound token gets 403 `token_not_bound_to_client`, except `GET /api/v1/ping` (matched case-insensitively, trailing slash tolerated; `POST`/`DELETE` on ping are not exempt), where the context service is left empty. A missing or inactive client gets 403 `integration_client_inactive` on **every** path including `/ping`. Paths outside `/api` are untouched.
- The 403 body is the same ProblemDetails shape the 404/409 handlers give (`type`, `title`, `status`, `detail`, `traceId`, `code`). The middleware writes it through `CodedProblemResponse` (Hosting) instead of throwing, so a blocked client does not produce an unhandled-exception log line per request; `ServiceExceptionHandler` also maps the new `CodedForbiddenException(code, message)` (next to `ConflictException`) to 403 with the same shape.
- The cache (`IIntegrationClientCache`, singleton, 1-minute absolute TTL, key (tenant, client)) stores **active clients only**. `IntegrationClientService.Update`, `Deactivate` and `Activate` evict the entry, so the kill switch is instant in the process that made the change and lags **at most one minute** on other instances (the token cache lags up to five).
- `IIntegrationClientContextService` also exposes `Name` and `HasClient`.

### Staff admin

- New `api/v1/integration-clients` endpoints in RestApi: list, create, update and deactivate. They are gated by `ManageCompanySettings`, the same permission as the tokens.
- **(as built 46b)** Five endpoints: `GET` list, `POST` create, `PUT {id}` update, `POST {id}/deactivate`, and `POST {id}/activate` (added: without it a deactivated client could never be switched back on). Deactivate and activate are idempotent and return the client. Every response is an `IntegrationClientModel { id, name, slug, sourceLabel, isActive, defaultPipelineId?, defaultPipelineName?, defaultRecruiterUserId?, defaultRecruiterName?, description?, createdAt, lastSeenAt?, tokens: [{ id, name, expiresAt?, lastUsedAt?, isExpired }] }`; `lastSeenAt` is the latest `LastUsedAt` of the client's tokens (Admin DB, written at most once per token-cache TTL, so it is accurate to roughly five minutes). Create returns 200 like the other creates in the codebase. Slug errors are 400 (model validation), a duplicate slug 409, an unknown pipeline or recruiter 422, an unknown id 404. In the OpenAPI schema `tokens` is optional (collections are not `[Required]`, CONVENTIONS A9) but is always present.
- Angular changes:
  - A new "Integrations" admin page lists the clients. Each row shows a "last seen" time (the latest `LastUsedAt` across its tokens) and the client's tokens.
  - The existing API-token create modal gains a **required** client dropdown.

---

## 5. Data model changes

All changes are tenant schema unless marked. There is one tenant migration and one admin migration, both reformatted to the GhostText convention.

1. **`IntegrationClient`**: the new table from §4.
2. **Admin `ApiToken.IntegrationClientId`**: the new column from §4.
3. **`Job`**:
   - Add `IntegrationClientId Guid?` (FK). Null means HireHub created the job; non-null means the client owns it.
   - Add `SourceUpdatedAt DateTime?`.
   - **Replace** the filtered unique index on `ExternalId` with a unique index on `(integration_client_id, external_id) NULLS NOT DISTINCT WHERE external_id IS NOT NULL`. This needs Postgres 15 or later; the project runs 16. It is fluent in `JobConfiguration`, like the current index.
   - Add an index on `modified_timestamp` for the feeds.
   - **(as built 46c)** Also add `ExternalUrl string(2000)?`: where a candidate applies for a client-owned job that is posted to the HireHub career site (owner decision 2026-09-29; the payload field `externalUrl` is required when `postToCareerSite` is true). Any job with an `ExternalUrl` is applied for on that URL, never through HireHub's form.
   - **(as built 46c)** The migration is `20260930110000_AddJobIntegrationOwnership`. The FK to `integration_client` is `ON DELETE RESTRICT`. `external_id` is now collation `"C"` (case-sensitive), so `ABC` and `abc` are different ids, as §6 requires; the unique index is `ix_job_integration_client_id_external_id` (`NULLS NOT DISTINCT WHERE external_id IS NOT NULL`). Native jobs (client null) keep the old "one native job per external id" rule through the same index. Also added to `integration_client`: `can_read_postings boolean NOT NULL DEFAULT false` (owner decision 2026-09-29, see §12 Q5). The SQL was run on a real Postgres 16 (scratch instance): duplicate native id refused, lower/upper variants both accepted, same id under two clients accepted, same id twice under one client refused, several null ids accepted, FK enforced, default false.
4. **`ExternalReference`** (new). It maps a client's ids for candidates and applications:
   - Columns: `Id`, `IntegrationClientId`, `EntityType` (`ExternalEntityTypeConstants`: Candidate=0, Application=1), `ExternalId` string(100), `LocalId` Guid, `SourceUpdatedAt DateTime?`.
   - Unique on (IntegrationClientId, EntityType, ExternalId). Indexed on (EntityType, LocalId).
   - Jobs don't use this table. A job has exactly one owner, so its id lives on the Job.
   - Candidates need it because one person can be referenced by many clients.
   - **(as built 46d)** The tenant migration is `20260930120000_AddExternalReferenceAndAuditActors` (also adds the two `audit_entry` columns of item 6). Table `external_reference`, unique index `ix_external_reference_client_type_external_id`, index `ix_external_reference_entity_type_local_id`, FK to `integration_client` with `ON DELETE RESTRICT`, and `external_id` has collation `"C"` (case-sensitive, like `job.external_id`). `LocalId` is not a foreign key (it points at a different table per `EntityType`). One column was added to the spec's list: **`client_profile jsonb`**, what THIS client last sent (name, email, phone) and the file name of the resume it uploaded. `GET /candidates/{externalId}` and every response read it instead of the shared Candidate row, because that row is last-write-wins across clients and recruiter-editable, and "Never exposed" says board B never sees the profile fields board A sent (this is the conservative reading of "the profile HireHub holds" in 6.4). The `Application` entity type value exists in the constants but nothing writes it until 46e.
5. **`Ticket`**:
   - Add `IntegrationClientId Guid?` (FK) and `Source string(100)?`. This fixes the known gap that source was only recorded per person. Existing flows set `Source`: the career site writes "Career Site", and a staff create leaves it null.
   - Add `ExternalSubmission` as jsonb via `PropertyJson`, nullable: `{ coverLetter, supplementalAnswers: [{ question, answer }], submittedAt }`. It holds whatever the board collected with its own form. The ticket shows it read-only as "Submitted via {client.Name}".
   - Add an index on `modified_timestamp`.
   - **(as built 46e)** Migration `20260930130000_AddTicketIntegrationColumns`: `ticket.integration_client_id` (FK to `integration_client`, `ON DELETE RESTRICT`), `ticket.source` varchar(100), `ticket.external_submission` jsonb, indexes on `integration_client_id` and `modified_timestamp`. Existing rows get NULL (they are not back-filled). `Source` is "Career Site" for the public apply and "{SourceLabel}" or "{SourceLabel} / {source}" for an API application (a longer value is refused, not cut). A staff-created ticket leaves `Source` null. `Ticket.IntegrationClientId` is the ownership key of an application, together with the client's `ExternalReference`; a ticket without it is indistinguishable from an unknown id for every client. The ticket model carries `integrationClientId`, `integrationClientName`, `source` and `externalSubmission`.
6. **`AuditEntry`**:
   - Add `ActorApiTokenId Guid?` and `ActorIntegrationClientId Guid?`.
   - **Both must be added to the hash input for new rows.** Existing rows keep their old hash. The chain verifier treats the added fields as null for rows written before the migration. Verify this against `AuditService`'s hash code before building.
   - Without these columns, machine writes look anonymous in the audit trail.
   - **(as built 46d)** Verified against `AuditService`'s old hash code (`SHA-256` over twelve pipe-joined fields: `SequenceNumber|ActorUserId|SubjectType|SubjectId|Action|DataClass|PurposeCode|OccurredAt("O")|RequestId|IpAddress|Result|PreviousHash`). The one definition of the hash and of chain verification is now `AuditEntryHasher` (Services.Core `Features/Audit/Utilities`). **Versioning rule, append-only:** a row whose `ActorApiTokenId` and `ActorIntegrationClientId` are BOTH null hashes over exactly the original twelve fields, byte for byte, so every row written before the migration (the columns read back as null) and every later staff or public row keeps the hash it has; a row with either set appends `|actors-v1|{tokenId}|{clientId}` (a missing one is empty). The two shapes cannot be confused (12 fields against 15; no field contains a pipe). No data migration and no re-hash: the columns are nullable and the chain links (`PreviousHash`) are untouched. Editing, adding or removing an actor on any row breaks the chain at that row (tests prove it, and that an old chain, and a chain mixing old and new rows, verify in full). `AuditService` fills the actors from `IIntegrationClientContextService` (`ClientId` and `TokenId` when the request carries a bound client), so every audit entry written during a machine request is attributed, including entries written by shared services such as `CandidateService`; staff and public requests are unchanged. `AuditSubjectTypeConstants.ExternalReference = 8` was added (link and unlink events; `SubjectId` is the reference id).
   - **(as built 46d) A latent pre-existing flaw, found on real Postgres:** `AuditService` hashed `OccurredAt` as held in memory (100 ns ticks), but Postgres `timestamptz` keeps microseconds, so re-reading a row gave a time up to 9 ticks earlier and the stored hash could not be reproduced from the stored column (about 9 rows in 10 are affected). New rows now truncate `OccurredAt` to whole microseconds before hashing. `AuditEntryHasher.Verifies` tolerates the flaw for old rows by retrying with the 1 to 9 lost ticks added back (nine extra hash evaluations; every other field must still match), so the existing chain verifies in full. There is still no verifier endpoint or job in the product; `AuditEntryHasher.FindFirstBreak` is the verifier for whoever adds one.
7. `CreatedBy`/`ModifiedBy` stamping stays `""` for machine writes. That is the known behaviour for no-user callers, and it doesn't change here.
8. New constants in `Domain.Types/Constants.cs`:
   - `ExternalEntityTypeConstants`
   - `IntegrationJobStatusConstants`: Open=0, OnHold=1, Closed=2, Filled=3, Cancelled=4
   - `IntegrationApplicationStatusConstants`: InReview=0, Interviewing=1, Offered=2, Hired=3, NotSelected=4, Withdrawn=5, OnHold=6. §6.5 gives the mapping.

---

**(as built 46f) Migration check on real Postgres.** The whole chain (admin, then tenant and demographic for one tenant row) was applied by the migration runner to a scratch Postgres 16.13, and the schema was compared with what `dotnet ef dbcontext script` produces from the EF model (columns, types, nullability, collations, defaults, every index definition, every constraint): the admin schema is identical; the tenant schema is identical except for eleven columns that the migrations add with a backfill default (`DEFAULT false` on ten booleans of `company`, `integration_client`, `ticket`, and `portal_token DEFAULT ''`), which the model does not declare. That is how EF adds a non-null column to a table with rows and is not new in 46. `dotnet ef migrations has-pending-model-changes` is clean for both contexts.

## 6. The API (v1)

Base URL: `https://integration.<domain>/api/v1`.

| Aspect | Rule |
|---|---|
| Auth | `Authorization: Bearer hh_…` |
| Wire format | JSON, camelCase, enums as names, UTC ISO-8601 timestamps |
| Errors | RFC 7807 ProblemDetails with a stable machine-readable `code` extension (§6.7) |
| Paging | `PaginatedResponseModel<T>` with `page` (starting at 1) and `pageSize` (default 50, max 200). Change feeds take `updatedSince`, and the response returns `nextUpdatedSince` (the max `updatedAt` in the page) to pass on the next poll |
| Writes | **Batch-only** (§6.0): `POST /{resource}:batch` creates or updates every item (item status `Created` or `Updated`) and always answers 200. A single item is a batch of one. Sending the same request again is always safe |
| Ordering | A payload may carry `sourceUpdatedAt`. A write older than the stored `SourceUpdatedAt` is ignored and returns **200 with `"applied": false`**, so a late retry can't roll newer data back |
| External ids | 1–100 characters from `[A-Za-z0-9._:-]`, compared case-sensitively |

Controllers follow CONVENTIONS A8:
- `ControllerMainPath` constants and `[SwaggerOperation]`;
- `[FromX, Required]` on parameters;
- `IMediator` only;
- `[CommandMethod]`/`[QueryMethod]` services in `Features/Integration`.

They derive from `IntegrationControllerBase`, which carries `[Authorize(AuthenticationSchemes = "ApiToken")]` and `[EnableRateLimiting("integration")]`.

### 6.0 Writes are batch-only (as built)

There is no route that writes one resource by id. A board writes by sending `items`, even for one record, so there is one code path, one set of limits and one result shape.

| Route | Body | Max items | Answer |
|---|---|---|---|
| `POST /users:batch` | `{ "items": [ { "externalId", "email", "firstName", "lastName", ... } ] }` | 100 | `IntegrationUserBatchResultModel` |
| `POST /users:deactivate`, `/users:reactivate`, `/users:invite` | `{ "items": [ { "externalId" } ] }` | 250 | `IntegrationUserBatchResultModel` |
| `POST /jobs:batch` | `{ "items": [ { "externalId", "title", "status", ... } ] }` | 250 | `IntegrationJobBatchResultModel` |
| `POST /candidates:batch` | `{ "items": [ { "externalId", "firstName", "lastName", "email", ... } ] }` | 250 | `IntegrationCandidateBatchResultModel` |
| `POST /candidates:unlink` | `{ "items": [ { "externalId" } ] }` | 250 | `IntegrationCandidateBatchResultModel` |
| `POST /candidates:resumes` | `multipart/form-data`: repeated `externalIds` (text) and `files` (PDF, DOC or DOCX, at most 10 MB each), paired by position | 20 | `IntegrationCandidateBatchResultModel` |
| `POST /applications:batch` | `{ "items": [ { "externalId", "candidateExternalId" or "candidate", "jobExternalId" or "postingId", ... } ] }` | 250 | `IntegrationApplicationBatchResultModel` |
| `POST /applications:withdraw` | `{ "items": [ { "externalId", "reason" } ] }` | 250 | `IntegrationApplicationBatchResultModel` |

Common rules:
- **Envelope.** An empty list, more than the maximum, a `null` item, or (resumes) a count of `externalIds` different from the count of `files` is **422** for the whole request. Anything else is judged per item.
- **Always 200, one result per item, in the order sent**, plus `succeeded` and `failed`. An item result is `{ externalId, status, <the resource>, error }`: `status` is `Created`, `Updated`, `Ignored` or `Failed`; `error` is `{ code, status, message }` for a failed item (the HTTP status the failure carries: 404, 409, 413, 422, ...; the call itself still answers 200). Items are independent: one that fails does not stop or undo the others.
- **`Ignored` means "nothing was written"**: a `sourceUpdatedAt` older than the stored one (users, jobs, candidates; the stored record comes back with `applied: false`), an application that already exists under this id (`applications:batch`), or nothing to change on an action batch (a user already inactive or already active, a user who needs no invite, an application already hired, rejected or withdrawn). `Updated` on an action batch means the change was made (a user switched off or on, an invite sent, a candidate unlinked, an application moved to its Withdrawn stage, a resume stored).
- **`duplicate_in_batch` (422, item)**: an `externalId` repeated inside one request fails every later occurrence; only the first is applied. Resume batches are keyed the same way.
- **Whole-request refusals** are the usual ones: 401, 403 (`users_not_enabled` for every `/users` route, `token_not_bound_to_client`, ...), 413 (body over the route's limit), 422 (envelope), 429.
- **Limits per route.** Body: 1 MB for the action routes (`:deactivate`, `:reactivate`, `:invite`, `:unlink`, `:withdraw`); 8 MB for every `:batch` route (`MaxBatchJsonBodyBytes`); `POST /candidates:resumes` takes `MaxBatchResumeBodyBytes` (20 files of 10 MB plus 2 MB of framing, 202 MB), and any other multipart body keeps 11 MB. Rate: one request spends one `integration` token however many items it holds; `/candidates:resumes` spends one `integration-upload` permit (60 a minute) per request, not per file.
- **Resumes.** A file over 10 MB fails only its own item (413 `payload_too_large` in `error`, the file is never read into memory); a wrong type or empty file is `validation_failed` (422), an unknown or another client's candidate `candidate_not_found` (404); the others are stored (`Updated`, with the candidate view). The latest upload wins and nothing is parsed or fetched.
- **Set-based.** The services read what a request needs once and save once (a few queries per request); if that save is refused the service falls back to applying the items one by one, so the outcome is the same.
- **Reading is unchanged:** `GET /{resource}/{externalId}` and the change feeds. The generated client names the writes `UpsertBatchAsync`, `DeactivateBatchAsync`, `ReactivateBatchAsync`, `InviteBatchAsync`, `UnlinkBatchAsync`, `UploadResumesAsync`, `WithdrawBatchAsync`, with `UpsertManyAsync` / `UploadResumesManyAsync` helpers that split any number of items into requests.

### 6.1 Meta

| Method and path | Returns |
|---|---|
| `GET /ping` | `{ clientName, clientSlug, tokenName, tokenExpiresAt }`. Moved from RestApi's `machine/ping`. (as built 46b) `clientName` and `clientSlug` are null for a legacy token bound to no client; an inactive client gets 403 here too |
| `GET /company` | `{ name, website, logoUrl, primaryColorHex, headline, careerSiteUrl }` (the public career-site model). **(as built 46c)** Open to every bound, active client (no `CanReadPostings` needed, it is public information). `careerSiteUrl` is `{PublicSiteBaseUrl}/careers/{tenant slug}`, and null when the deployment has no `PublicSiteBaseUrl` (a new IntegrationApi setting, same key as the RestApi) |

### 6.2 Jobs the client owns: `/jobs`

A job this client owns is written as an item of `POST /jobs:batch` (§6.0; there is no single-job route, and one job is a batch of one). The item is the body below plus a required `externalId`.

```json
{
  "title": "Travel Physical Therapist",            // required, ≤300
  "summary": "13-week outpatient ortho contract",  // ≤400
  "description": "Plain text…",                    // plain text only, like Job.Description
  "location": "Austin, TX",                        // ≤200
  "specialty": "Outpatient Orthopedics",           // ≤200
  "facility": "St. David's Medical Center",        // ≤250, kept; matched to a HireHub facility by name (see "as built 57a")
  "facilityExternalId": "SDMC-AUS",                // ≤100, optional: the board's own id for the facility
  "employmentType": "Travel",                      // ≤100
  "startDate": "2026-11-02",
  "durationWeeks": 13,                             // 0 = permanent
  "shift": "Days, 4x10",                           // ≤200
  "compensation": { "min": 2100, "max": 2400, "currency": "USD", "period": "Weekly" },  // all or nothing
  "status": "Open",                                // Open | OnHold | Closed | Filled | Cancelled
  "postToCareerSite": true,                        // also list on the tenant's HireHub career site
  "sourceUpdatedAt": "2026-09-29T14:02:11Z"
}
```

Create:
- Calls `JobService` with `IntegrationClientId` and `ExternalId`.
- Pipeline is `client.DefaultPipelineId`, else the tenant default. There is no way to pick a pipeline from the payload.
- `IsConfidential` is false. If `client.DefaultRecruiterUserId` is set, the job's recruiter is set to it.
- Writes a `Created` JobEvent.

Update:
- A full replace of the fields above. A field left out is cleared.
- This needs a new internal `JobService.UpdateFromIntegration`, because `UpdateJobModel` deliberately leaves out the board fields and is a full replace for staff.
- It never touches the pipeline, openings, hiring team, confidentiality, screener questions or recruiter.

Status is applied through `JobService.RecordEvent`, and only when it differs from the current state:

| Payload status | Events recorded |
|---|---|
| `Open` | `Opened` or `Reopened` |
| `OnHold` | `OnHold` |
| `Closed` | `Closed` |
| `Filled` | `Filled` |
| `Cancelled` | `Cancelled` |

`postToCareerSite: true` on an open job records `Posted`, and a change to posting-relevant content re-snapshots it. Company rules still apply: `RequireCompensationRangeForPosting` returns 422 `compensation_required_for_posting`, and `RequireOpeningsForJobs` on Open returns 422 `openings_required`. Recruiters create openings in HireHub.

**(as built 46c)** The rules (written for the single `PUT /jobs/{externalId}`, which no longer exists; they apply to every item of `POST /jobs:batch`):
- New payload field `externalUrl` (absolute http or https URL, at most 2000 characters): required when `postToCareerSite` is true, and where the career site sends candidates ("Apply on {source}"). `status` is required (422 when missing or not one of the five names). `externalId` in the route is 1 to 100 characters of `A-Z a-z 0-9 . _ : -`, case-sensitive. Text fields over their limit, and a partial or inverted compensation block, are 422 `validation_failed`.
- A new job is `Created` and a replace `Updated` (the single-route 201 with `Location` and 200 of the first build became the item status). The job in the result carries `created` (true only for a new job) and `status`, and does not echo `postToCareerSite` (`isPosted` says what happened).
- `sourceUpdatedAt` older than the stored value: nothing is written and the stored job comes back with `applied: false` (200). Equal or newer applies, and a payload without it always applies (a replay is a harmless rewrite).
- Events: a new job records `Created`, then `Opened` when the status is Open (a new job pushed as `Closed` and so on records that event instead, no `Opened`). Later pushes record an event only when the status differs; Open after another status is `Reopened`. `Posted` (with its snapshot) is recorded when the job becomes posted or posting-relevant content changes. Every event has a null actor (`ActorUserId`), because a machine wrote it.
- `postToCareerSite: false` on a job that is still posted sets `IsPosted` to false directly; there is no "Unposted" event type. A job that is not Open is never publicly visible whatever the flag says.
- Company rules run before anything is written (a refused push leaves no trace). `openings_required` applies only to a NEW job going Open, mirroring `RecordEvent`, which only checks openings on `Opened`; so a board that must work with `RequireOpeningsForJobs` pushes `OnHold` first and staff create the opening, then the board pushes `Open` (recorded as `Reopened`). `compensation_required_for_posting` applies only when a `Posted` event will be recorded. Both come back as a coded 422 (`CodedUnprocessableException`).
- **(as built 57a)** Facilities. HireHub now has client, facility and contact records, and a job points at a facility. A board does not have to know that: the bare `facility` string is still accepted exactly as before and is resolved to a facility record. New optional field `facilityExternalId` (at most 100 characters, 422 `facilityExternalId` validation error when longer). Resolution, per item: a `facilityExternalId` that matches a facility's external id wins; otherwise `facility` is matched to a facility by name, ignoring case, across the whole tenant (an active facility before a retired one, the oldest first); otherwise a facility is created under a new client of kind `Other` with the same name (an existing client of that name is reused), so the first push of "St. David's Medical Center" creates that client and facility once and every later push, in the same batch or a later one, finds it. A facility first matched by name adopts the `facilityExternalId` the board later sends. `Job.Facility` (the text) is then written with the facility's name, so a name that differs only in case is stored as the facility record spells it. Neither field sent clears the job's facility, as for every other field (full replace). A push that the company rules refuse creates nothing. Boards never see client, facility or contact records: they are staff-managed and there is no feed for them. The public career-site and mobile models keep the `facility` string.
- Pipeline and recruiter come from the client defaults; a recruiter default also writes the `JobRecruiterHistory` row.
- Feeds: `updatedSince` is inclusive (`>=`), ordered by `modifiedTimestamp` then `id`; `page` starts at 1, default `pageSize` 50, and a `pageSize` over 200 (or under 1) is rejected with 422 rather than clamped. The response is `{ items, page, pageSize, totalItems, hasMore, nextUpdatedSince }` (`nextUpdatedSince` is the largest `updatedAt` on the page, or the request's `updatedSince` when the page is empty; pass it back as `updatedSince`). Overlap with the previous page's last item is expected and safe because pushes are idempotent. `status` filters on the latest status event.
- `applicationCount` counts tickets in an Active or OnHold stage; question edits and new applications do not move the job's `updatedAt`.
- `careerSiteUrl` is `{PublicSiteBaseUrl}/careers/{slug}` when the job is publicly visible and the base URL is configured, else null.
- Staff guard: on a client-owned job `JobService.Update` and every `RecordEvent` type except `Approved` and `Created` return 409 `job_managed_by_integration`. Openings, hiring team, questions, recruiter and the ticket workflow stay editable. The Angular form shows the badge and locks its fields.
- Public side: `PublicJobModel` and `PublicJobDetailModel` carry `externalUrl` and `externalSourceLabel` (the client's `SourceLabel`); the Indeed feed's `<url>` is the external URL for such jobs; `POST .../apply` returns 409 `apply_on_source_site` for a visible job with an `externalUrl` (an invisible one stays 404). Rejecting applications to external jobs on the board side is 46e.

Response (200 or 201): `IntegrationJobModel`, which is the fields above plus:
- `id` (HireHub Guid), `externalId`, `isPosted`, `postedAt`;
- `careerSiteUrl`, null unless publicly visible;
- `applicationCount`: live tickets only, no names;
- `createdAt`, `updatedAt`, `applied`.

Other job endpoints:

| Method and path | Purpose |
|---|---|
| `GET /jobs/{externalId}` | One job this client owns. 404 for any other client's id |
| `GET /jobs?updatedSince=&status=&page=&pageSize=` | This client's jobs, as a change feed |
| `POST /jobs:batch` | The only way to write jobs: up to 250 `items` (each the job fields above plus `externalId`). Always 200 with `items[]` (`status` Created/Updated/Ignored/Failed, `job` or `error {code, status, message}`) and `succeeded`/`failed`. See §6.0 and below |

**`POST /jobs:batch` (as built, batch).** The way to push, update or backfill jobs, one or thousands; send them in batches of up to 250 (30,000 jobs is about 120 requests). Body `{ "items": [ { "externalId": ..., <the job fields> } ] }`; an empty envelope or more than 250 items is 422. The body limit on `:batch` routes is 8 MB (`MaxBatchJsonBodyBytes`; every other JSON route keeps 1 MB). **Rate limit:** one request spends one rate-limit token however many items it holds. **Semantics:** the answer is always 200 with one result per item in the order sent; items are independent (one that fails does not stop or undo the others) and each follows the rules above, with the error codes in `error.code`/`error.status`, plus `duplicate_in_batch` (422) for an `externalId` repeated inside one batch (only its first item is applied). It is set-based: the client's existing jobs, the statuses, the people (users referenced by id) and the company policy are read once per call and everything is saved ONCE per call; if that save is refused, the call falls back to applying the items one by one, so the result is the same as applying the items one by one. A `sourceUpdatedAt` older than the stored one is `Ignored` (the stored job is returned, `applied: false`). People that an item refers to (`externalRecruiterUserId`, `externalActors`) are resolved at push time: an unknown or inactive user fails that item only (`user_not_found` / `user_inactive`).

There is no DELETE. A board ends a job with `Cancelled` or `Closed`. HireHub keeps the requisition and its applicants, because retention and legal hold apply to them.

**Staff UI:** fields the client owns are shown read-only on the HireHub job form, with a "Managed by {client}" badge, because the next push would overwrite them anyway. Staff can still manage the pipeline, hiring team, questions, openings and the ticket workflow.

### 6.3 Postings (HireHub-published jobs, read-only): `/postings`

The client can see every job that is publicly visible (`IsPosted && IsOpen && !IsConfidential`), including jobs HireHub created. This is the same set the career site and the Indeed feed show.

| Method and path | Purpose |
|---|---|
| `GET /postings?updatedSince=&page=&pageSize=` | Feed for syndication |
| `GET /postings/{id:guid}` | One posting with its description |
| `GET /postings/{id:guid}/questions` | The job's screener questions |

`GET /postings` returns `IntegrationPostingModel`:
- `id`, `title`, `summary`, `description` (only on the single-posting endpoint), `location`, `specialty`, `facility`, `employmentType`, `startDate`, `durationWeeks`, `shift`, `compensation`, `postedAt`, `updatedAt`, `careerSiteUrl`, `hasQuestions`;
- `isAvailable`, described below;
- `ownedByYou` plus `externalId`, when this client owns the posting.

**`isAvailable`:** when `updatedSince` is given, the feed also returns jobs updated since then that are *no longer* visible, with `isAvailable: false` and only `id` filled in. That is how a board learns to take a listing down. Confidential jobs never appear, not even as tombstones.

**(as built 46c)**
- Every route returns 403 `postings_not_enabled` unless `IntegrationClient.CanReadPostings` is on (owner decision: opt-in per client; when on, the client sees every public job).
- Without `updatedSince` the feed is the publicly visible jobs. With it, the feed is every non-confidential job modified since then that was ever posted (`PostedAt` is not null), visible or not. The ones no longer visible are tombstones: `id`, `isAvailable: false`, `updatedAt`, and `ownedByYou` / `externalId` only for the caller's own jobs; nothing else is filled. A job that was never posted is not in the feed.
- Single-posting and questions requests for a job that is not visible (unknown, unposted, closed, confidential) are 404 `job_not_found`, identical for all.
- `ownedByYou` is true only for the caller's own jobs, and `externalId` is filled only then. `hasQuestions` is on the feed and single posting; `description` only on the single posting; the client's own jobs also carry `externalUrl`.
- Question `id` is the custom field id (the key of an application's answers in 46e). `type` is the name of `CustomFieldTypeConstants` as it exists (Text, Multiline, Date, ...), and the endpoint returns a bare array.

**`GET /postings/{id}/questions`** returns `[{ id, label, type, isRequired, ghostText, displayOrder }]`:
- `type` is Text, Multiline, Date, DateTime or Numeric.
- It follows the same rules as the public `questions` endpoint (`IsRequiredOverride ?? IsRequired`).
- Fields marked `IsConfidential` are left out.

### 6.4 Candidates: `/candidates`

A candidate is written as an item of `POST /candidates:batch` (§6.0; one candidate is a batch of one). The item is the body below plus a required `externalId`:

```json
{
  "firstName": "Dana", "lastName": "Reyes",     // required, ≤100
  "email": "dana@example.com",                  // required for integration (see matching), ≤300
  "phone": "+15125550100",                      // ≤40
  "sourceUpdatedAt": "2026-09-29T14:02:11Z"
}
```

Matching, when this client has no `ExternalReference` for the id yet:
1. The **normalised email** (trimmed, lowercase) matches an existing Candidate: link to it and set `matchedExisting: true`.
2. Otherwise create a Candidate with `Source = client.SourceLabel` (through `CandidateService.SetSource`) and fire the `CandidateCreated` automation trigger.
3. Near-matches on name or phone never merge (this follows the board plan).

`email` is required here, although staff-created candidates may have none. Without an email a candidate can't be matched to another board's record or reached from the candidate hub.

Updates:
- They overwrite `firstName`, `lastName` and `phone`, last writer wins across clients.
- Changing the **email** is allowed unless another Candidate already has the new email. In that case the API returns 409 `email_belongs_to_another_candidate` and changes nothing; recruiters merge by hand.
- The API never touches tags, notes, referral or identity verification.

Response: `{ candidateId, externalId, matchedExisting, created, applied, hasResume, resumeFileName, updatedAt }`.

Other candidate endpoints:

| Method and path | Purpose |
|---|---|
| `GET /candidates/{externalId}` | The profile HireHub holds (name, email, phone, resume file name) plus this client's applications, summarised as in §6.5 |
| `POST /candidates:batch` | The only way to write candidates: up to 250 `items` (the profile above plus `externalId`). Always 200 with one result per item (`Created`, `Updated`, `Ignored` for a stale `sourceUpdatedAt`, or `Failed` with `email_belongs_to_another_candidate`, `validation_failed` or `duplicate_in_batch`) |
| `POST /candidates:resumes` | Upload or replace the resumes of up to 20 candidates in one multipart request (below) |
| `POST /candidates:unlink` | Unlink up to 250 candidates (below) |

**Resume upload (`POST /candidates:resumes`):**
- `multipart/form-data` with the repeated text field `externalIds` and the repeated file field `files`, paired by position (the n-th id with the n-th file); up to 20 pairs, and the two counts must match (422 otherwise). Each file: PDF, DOC or DOCX, at most 10 MB (`ResumeUploadConstraints`); a file over the limit fails only its own item (413 `payload_too_large`).
- It is stored through the existing `IResumeStorageService`, which sets `Candidate.ResumeUrl` and `ResumeFileName`. The latest upload wins.
- There is no parsing and no autofill, because the board already has structured data.
- **The API never takes a resume URL to fetch.** Fetching one would open a server-side request forgery (SSRF) hole.

**Unlink (`POST /candidates:unlink`, items `{ externalId }`)** removes this client's `ExternalReference` and writes an audit entry; the item is `Updated` (without a candidate), or `Failed` with `candidate_not_found`. HireHub keeps the Candidate and their tickets: there is no erase path in HireHub yet, and retention or legal hold may apply. A real "right to erasure" is phase 2 (§9).

**(as built 46d)** Decisions where the text above is ambiguous (all the conservative reading; written for the single PUT, resume PUT and DELETE routes that were replaced by the batch routes: read "PUT" as "an item of `POST /candidates:batch`", "resume PUT" as "an item of `POST /candidates:resumes`", "DELETE" as "an item of `POST /candidates:unlink`", and the HTTP statuses as the item's `status` / `error`):
- **What a client sees.** Every candidate in a result (batch item, resume item, GET) is built from the client's own `ExternalReference` (`clientProfile`), never from the shared Candidate row: `{ candidateId, externalId, firstName, lastName, email, phone, matchedExisting, created, applied, hasResume, resumeFileName, updatedAt }`. `hasResume` and `resumeFileName` mean the resume THIS client uploaded. `GET` returns `matchedExisting: false`, `created: false`, `applied: true`. The `applications` array of `GET` is added in 46e (no application exists to list yet; `Ticket.IntegrationClientId` is a 46e column). **(as built 46e)** `GET` now fills `applications`: this client's applications for the person (`Ticket.IntegrationClientId` equals the caller and `CandidateId` is the referenced candidate), oldest first, in the same shape as `GET /applications/{externalId}`. The PUT and resume responses leave it out (`null`). Another client's, a recruiter's and the career site's applications for the same person are never listed.
- **Status codes.** A first write for the client's id (new person or matched) is **201 with a `Location` header** and `created: true` (`matchedExisting` says which); a write to an existing reference is 200 with `created: false`. A stale `sourceUpdatedAt` is 200 `applied: false` with the client's current view. Equal or newer applies; a payload without it always applies and keeps the stored value.
- **Matching.** The normalised email (trimmed, lower-case) is compared with `lower(email)`; if several candidates share an email (staff can create duplicates) the OLDEST is linked. A match also applies the payload (last write wins, so a replay ends in the same state as the first call). A matched candidate keeps its `Source`; only a newly created candidate gets `Source = client.SourceLabel`, through `CandidateService.SetSource`.
- **Overwrite rules.** `firstName` and `lastName` are overwritten. **A phone the payload leaves out does NOT clear the number HireHub holds** (the row is shared with recruiters and other clients); it is recorded as absent in the client's own view. Email is stored as sent (trimmed), and only changed on the shared row when it differs from the current one ignoring case.
- **Email conflict** is checked against every OTHER candidate's email (case-insensitive) and changes nothing at all: 409 `email_belongs_to_another_candidate`.
- **No automations** (owner decision): the service writes the Candidate directly and never calls `CandidateService.Create`, so `CandidateCreated` does not fire; it has no automation dependency (an architecture test checks). `SetSource` fires nothing.
- **Audit.** Create: a Candidate `Create` (new person), or a Candidate `Update` when a matched candidate's fields changed, plus an `ExternalReference` `Create`. Update: a Candidate `Update` only when a shared value changed (an identical replay writes nothing, because a board replays its whole catalogue and the audit log is a serialised hash chain). Resume: a Candidate `Update`. Delete: an `ExternalReference` `Delete` (subject id is the reference id). All carry `ActorApiTokenId` and `ActorIntegrationClientId`.
- **Resume.** Multipart with one part named `file`. The extension must be `.pdf`, `.doc` or `.docx` AND the part's content type must be the matching one (`application/pdf`, `application/msword`, the OOXML type); a mismatch, another type, a missing part or an empty file is 422 `validation_failed`. Over 10 MB (`ResumeUploadConstraints.MaxBytes`) is 413 `payload_too_large` (the action also has a `RequestSizeLimit` of 11 MB for the multipart framing; Kestrel's own 413 body is a 46f item). The stored file name is the base name only (directories and control characters dropped, 300 characters at most). Stored through `IResumeStorageService` under a server-generated key; nothing is parsed or auto-filled and no URL is ever fetched. The latest upload wins and replaces `Candidate.ResumeUrl`/`ResumeFileName` on the shared row.
- **Unlink**: a second unlink of the same id, or another client's id, is a failed item with `candidate_not_found` (404). Sending the candidate in a `:batch` afterwards links the same person again by email (`matchedExisting: true`).
- **Races.** Two concurrent first writes of the same id: the unique index refuses one (the new Candidate and its reference are saved together), which then continues as an update of the winner's row. Checked on a real Postgres 16 with 8 parallel writers.

### 6.5 Applications: `/applications`

An application is submitted as an item of `POST /applications:batch` (§6.0; one application is a batch of one) and is create-once; the item is the body below plus a required `externalId`:

```json
{
  "candidateExternalId": "c-99812",          // either this…
  "candidate": { …same item as POST /candidates:batch… , "externalId": "c-99812" },  // …or inline (upserted first)
  "jobExternalId": "4821",                   // exactly one of jobExternalId (own job) / postingId (HireHub posting)
  "postingId": null,
  "answers": { "<customFieldId>": "5 years" },   // only for postingId jobs; keys from GET /postings/{id}/questions
  "coverLetter": "…",                             // ≤10,000
  "supplementalAnswers": [ { "question": "Compact licence?", "answer": "Yes" } ],  // ≤50 items, board's own form
  "source": "Indeed",                             // optional sub-source, stored as "{SourceLabel} / {source}" in Ticket.Source
  "appliedAt": "2026-09-29T13:58:00Z"
}
```

Rules, in order:
1. The job must be this client's own job (any status except Cancelled), or a posting that is visible right now. Anything else returns 404 `job_not_found`.
2. Required questions must be answered. Answer keys that aren't questions on that job return 422, unlike the public form, which drops them silently.
3. The **spam blocklist** (Email and EmailDomain entries) still applies and returns 403 `blocked`. The IpAddress entries and the Tier-2 **IP-velocity** heuristic are **skipped**, because every request from a board comes from the board's server IP. The email-domain, cross-job and phone-reuse heuristics still run, and they flag the ticket; they never block it.
4. If the same `externalId` is sent again with the same candidate and job, the API returns the existing application with 200. With a different candidate or job it returns 409 `application_external_id_conflict`.
5. If the candidate already has a live ticket (Active or OnHold) on the job under a different reference, the API returns 409 `duplicate_application` with `existingApplicationId`. It links nothing.
6. The API creates the Ticket on the pipeline's first stage, the same as the public apply. It sets `IntegrationClientId`, `Source`, `ExternalSubmission`, `CustomFieldValues` from `answers`, and the `PortalToken`. It writes the initial transition with `IsAutomated=true` and no actor.
7. It fires the **`TicketCreated`** automation trigger. The public career-site apply does not fire it, so this is a difference; see open question Q1.
8. It writes audit entries with `ActorApiTokenId` and `ActorIntegrationClientId`.

Response (201 or 200): `IntegrationApplicationModel`:

```json
{
  "id": "6b0e…", "externalId": "a-5531", "candidateExternalId": "c-99812",
  "jobExternalId": "4821", "postingId": null,
  "status": "InReview",
  "stageLabel": "Application review",     // CandidateFacingName, or a Kind-based fallback; never the internal name
  "stageKind": "Active", "milestone": "ApplicationReview",
  "enteredStageAt": "…", "appliedAt": "…",
  "outcomeReason": null,                  // only when Company.ShowOutcomeReasonToCandidates
  "pendingActions": [ { "kind": "ScheduleInterview", "url": "https://…/portal/…" } ],
  "portalUrl": "https://…/careers/{slug}/portal/{portalToken}",
  "updatedAt": "…"
}
```

`status` is a stable summary a board can act on. It comes from the stage kind and milestone:

| Kind | Milestone | `status` |
|---|---|---|
| Active | Sourced, Applied, ApplicationReview, Screen, Assessment, ClientSubmitted | InReview |
| Active | Interview, Onsite | Interviewing |
| Active | Offer | Offered |
| Hired | any | Hired |
| Rejected | any | NotSelected |
| Withdrawn | any | Withdrawn |
| OnHold | any | OnHold |

`stageKind` and `milestone` are included too, for boards that want the finer mapping in `BOARD-INTEGRATION-PLAN.md`. `pendingActions` and `portalUrl` reuse `CandidateFacingStatusBuilder` (currently `internal` in Services.Core, which is fine because the Integration services live there too) and the existing portal and scheduling pages. In v1 the candidate completes an interview booking or an offer response on HireHub's candidate pages. Relaying those actions through the board is phase 2.

Other application endpoints:

| Method and path | Purpose |
|---|---|
| `GET /applications/{externalId}` | Current status |
| `GET /applications?updatedSince=&status=&page=&pageSize=` | Change feed of this client's applications. A board polls it (suggested every 5 minutes) to keep its status copies current |
| `POST /applications:withdraw` | The candidates withdrew on the board: up to 250 `items` `{ externalId, reason }` (below) |
| `POST /applications:batch` | The only way to submit applications: up to 250 `items` (the fields above plus a required `externalId`). Always 200 with `items[]` (`status` Created/Ignored/Failed, `application` or `error {code, status, message}`) and `succeeded`/`failed`. See §6.0 and below |

**`POST /applications:batch` (as built, batch).** The way to submit applications, one or thousands; send them in batches of up to 250 (30,000 applications is about 120 requests). Body `{ "items": [ { "externalId": ..., <the fields above> } ] }`; an empty envelope or more than 250 items is 422. The body limit is the 8 MB of every `:batch` route and one request spends one rate-limit token however many items it holds. **Semantics:** the answer is always 200 with one result per item in the order sent. Items are independent (one that fails does not stop or undo the others) and each follows the rules above, with the error codes in `error.code`/`error.status`. Applications are create-once: the item is `Created` for a new application, and `Ignored` (the stored application is returned, nothing written) for a replay of an earlier submission of the same externalId. An inline `candidate` is upserted once and shared by every item of the same batch that names the same candidate. Notifications are summarized per job in bulk (one per job, not one per application). The integrity heuristics are evaluated in order, item by item, so a mass import from one email domain may set soft integrity flags (they only flag the ticket). No automation fires.

`POST /applications:withdraw` takes `{ "items": [ { "externalId": "a-5531", "reason": "Accepted another offer" } ] }` (up to 250, each independent; the answer is the same `IntegrationApplicationBatchResultModel` as `:batch`; an `externalId` repeated in one request fails its later items with `duplicate_in_batch`).
- It moves the ticket to the pipeline's lowest-ordinal Withdrawn-kind stage through `TicketService.MoveStage`, with no actor. `reason` goes into the transition Note.
- The OutcomeReason is the tenant's first Withdrawn-kind reason, if one exists. `MoveStage` allows none for Withdrawn.
- If the ticket is already terminal (hired, rejected or withdrawn), the item is `Ignored` (the stored application comes back) and nothing is written; a moved ticket is `Updated`.
- If the pipeline has no Withdrawn stage, the item fails with 422 `no_withdrawn_stage`.

For the feeds to work, a ticket's `modified_timestamp` must move on every stage transition. `MoveStage` updates `CurrentStageId`, so it should. Add a test that proves it.

**(as built 46e)** Decisions where the spec was open, all the most conservative reading (written for the single PUT and withdraw routes that were replaced by `POST /applications:batch` and `:withdraw`; the rules and codes apply per item, and a single-route status such as 200, 201 or 404 is the item's `status` / `error`):
- **Ownership.** A lookup needs the client's own application `ExternalReference` AND `Ticket.IntegrationClientId` equal to the caller. Anything else (unknown, another client's, a recruiter's or the career site's ticket) is 404 `application_not_found`, and 404 `application_not_found` also applies to withdraw.
- **Replay before rules.** An externalId already accepted returns the stored application (200, nothing written, not even an inline candidate) before the job, the answers and the blocklist are asked again. The same id for another candidate or job is 409 `application_external_id_conflict`. A reference whose ticket staff deleted stays taken (the same 409, no more detail).
- **Rules, in order.** (1) The job: the client's own (any status except Cancelled) or, with `CanReadPostings`, a HireHub posting visible now (`postingId`); a client's own job through `postingId`, or `jobExternalId` for a posting, is 422; another client's external job is 409 `apply_on_source_site`; unknown or not visible is 404; a posting without `CanReadPostings` is 403 `postings_not_enabled`. (2) `answers` are keyed by the posting's question (custom field) ids, unknown keys are 422, required ones must be answered, and a client-owned job takes no `answers` (its own form goes in `supplementalAnswers`). (3) The email blocklist (email and domain) is 403 `blocked`. (4) The candidate is an inline one (upserted exactly as `PUT /candidates`, last write wins) or `candidateExternalId` (404 `candidate_not_found` if unknown to this client). (5) One live application (Active or OnHold stage) per candidate and job, whoever created the other one: 409 `duplicate_application`, with `existingApplicationId` only when the live one is this client's own. (6) The ticket goes to the pipeline's first stage in ONE save with its first transition and the reference.
- **IP address.** Never used: every request comes from the board's server, so the blocklist's IpAddress entries and the IP-velocity heuristic are skipped. The other integrity heuristics only flag the ticket, as on the career site.
- **Concurrency.** There is no unique constraint on (candidate, job), so two parallel requests with DIFFERENT externalIds for the same candidate and job can both succeed. Parallel identical requests are safe: the unique index on the reference key decides, and the loser continues as a replay of the winner.
- **No automations, proven.** The ticket is built by hand (never through `TicketService.Create`), the withdraw move is automation-originated, and `AutomationTriggerService.Fire` refuses any ticket with an integration client and any candidate-only trigger for a candidate that has a Candidate reference. Tests count zero automation runs for create, replay, withdraw and a stage move by staff, and fail if the guard is removed.
- **Status.** `IntegrationApplicationStatusMapper` maps by kind and milestone, never by name; an Active stage on a milestone the table does not name (Hired, Archived) is InReview. `stage` is the candidate-facing name or, without one, a kind fallback ("In Progress", ...); `pendingActions` and `outcomeReason` come from `CandidateFacingStatusBuilder`, and internal notes and stage names are never sent.
- **Feed.** Filtered by client, ordered by `modified_timestamp` then id, `updatedSince` inclusive, `nextUpdatedSince` is the last row's timestamp, `status` and `jobExternalId` filters run in the database. Any ticket change moves `updatedAt` (stage moves, tags, edits), which is why the cursor is inclusive and clients must be idempotent.
- **Withdraw.** The `reason` is optional. An application that is already Hired, Rejected or Withdrawn is an `Ignored` item, unchanged, and writes nothing. A pipeline transition rule that refuses is 422 `withdraw_blocked` with a generic message (the rule text is internal). The first Withdrawn-kind reason of the tenant is the OutcomeReason. There is no DELETE route and no single withdraw route.
- **Nulls.** An explicit `null` for `answers` or `supplementalAnswers` is read as empty.

### 6.6 Visibility summary

| Data | Which client can read it |
|---|---|
| A Job with `IntegrationClientId = X` | Client X (through `/jobs`). Every client, through `/postings`, while it is publicly visible |
| A Job HireHub created | Every client, through `/postings`, while it is publicly visible |
| A Candidate | Only clients holding an `ExternalReference` to it. Each such client sees profile fields and its own applications only |
| A Ticket | Only the client in `Ticket.IntegrationClientId`. Tickets a recruiter or the career site created are never visible |

Every query in `Features/Integration` filters by `IIntegrationClientContextService.ClientId`. Tests check each endpoint with a second client (§8).

### 6.7 Errors

| HTTP | `code` examples | When |
|---|---|---|
| 401 | `invalid_token` | The token is missing, malformed, expired or revoked. The body is empty, as today |
| 403 | `token_not_bound_to_client`, `integration_client_inactive`, `blocked`, `postings_not_enabled` | **(as built 46c)** `postings_not_enabled` is thrown by the service as `CodedForbiddenException` |
| 404 | `job_not_found`, `candidate_not_found` (**as built 46d**), `application_not_found` (**as built 46c:** `CodedNotFoundException`) | The id doesn't exist, or it belongs to another client. The two cases look the same |
| 409 | `apply_on_source_site` and `job_managed_by_integration` (**as built 46c**, RestApi callers), `duplicate_application`, `application_external_id_conflict`, `email_belongs_to_another_candidate` | A new `ConflictException` maps to 409 |
| 413 | `payload_too_large` (**as built 46d**, resume upload; **as built 46f**, every request) | JSON body over 1 MB, or upload over 10 MB. **(as built 46f)** The same ProblemDetails body whether the middleware refuses a declared Content-Length, Kestrel's own limit trips on a chunked body, or the resume action finds the file over 10 MB |
| 422 | `validation_failed` (with field errors; **(as built 46c)** also produced by model binding and by `RequestValidationException`, on both hosts, as `code` in the ProblemDetails), `compensation_required_for_posting`, `openings_required`, `no_withdrawn_stage` | Uses the existing `RequestValidationException` shape |
| 429 | **(as built 46f)** `rate_limit_exceeded`, `too_many_failed_authentications` | Rate limit or failed-authentication limit; carries a `Retry-After` header (whole seconds, at least 1) |

**Batch writes (§6.0).** Every code above except 401, 403 `token_not_bound_to_client` / `integration_client_inactive` / `users_not_enabled`, 413 on the body, 422 on the envelope and 429 is reported PER ITEM, as `error { code, status, message }` of a `Failed` item, while the call answers 200. An item's `error.status` is the HTTP status the failure carries (404, 409, 413 for a resume over 10 MB, 422); `duplicate_in_batch` (422) is item-only.

### 6.8 Users: `/users` (M20)

**Order of onboarding: users first, then jobs, then candidates and applications.** The board pushes its user list once and keeps it in sync; its own people (recruiters, hiring managers, coordinators) then sign in to HireHub and manage the pipeline of the jobs and applications the board pushes. Jobs and applications refer to users by the board's own id, resolved at push time.

The pattern is the one of candidates (6.4): the client's id lives on an `ExternalReference` of the new entity type `User` (`EntityType = 2`, unique per `(integrationClientId, entityType, externalId)`, `LocalId` = the HireHub `UserAccount.UserId`, `ClientProfile` = what THIS client last sent: phone, title, external roles, plus the internal `DeactivatedByIntegration` marker). A client reaches a user only through its own reference, so another client's id is a 404 `user_not_found`, the same as an unknown one. The account is the normal staff account (`UserAccount` + the Admin-DB `UserMapping`, created through `TenantUserProvisioning`), so web and mobile sign-in, permissions and job grants work unchanged. Nothing about the account is stored in new `UserAccount` columns.

**Opt-in, not scopes.** The API has no token scopes in v1; the equivalent is the per-client switch (like `CanReadPostings`): `IntegrationClient.CanManageUsers` (default false, ticked by staff on the client). Without it every `/users` route answers 403 `users_not_enabled`.

| Route | Behaviour |
|---|---|
| `POST /users:batch` | Creates or updates up to 100 `items` in order (the only way to write users; one user is a batch of one). Each item: `externalId`, `email`, `firstName`, `lastName` (required), `phone`, `title`, `externalRoles` (max 10), `isActive` (omitted = unchanged, true on create), `sourceUpdatedAt` (an older write is `Ignored`, `applied: false`). Always 200 with `items[]` (`status` Created/Updated/Ignored/Failed, `user` or `error {code, status, message}`) and `succeeded`/`failed`. A repeated id inside one batch fails with `duplicate_in_batch`. 403 `users_not_enabled` refuses the whole request; an empty or oversized envelope is 422. |
| `GET /users/{externalId}` | The user as this client sent it, plus the account state. |
| `GET /users` | Change feed like the others: `updatedSince` (inclusive), `isActive`, `page`, `pageSize` (default 50, max 200). |
| `POST /users:deactivate` | **Deactivates** up to 250 users named by `items[].externalId` (never a hard delete). `Updated` when switched off, `Ignored` when already inactive; `user_not_found` and `user_is_privileged` fail their item. |
| `POST /users:reactivate` | Switches back on up to 250 accounts this integration deactivated (`Updated`; `Ignored` when already active; 409 `user_disabled_in_hirehub` fails the item for an account a HireHub administrator disabled). |
| `POST /users:invite` | Re-sends the set-password email to up to 250 users while they have no password (`Updated` when sent, `Ignored` when no link was needed; `invites_disabled` and `user_inactive` fail the item). |

There is no single-user write route. The action routes take the body `{ "items": [ { "externalId": "u-1001" } ] }`, apply the items in order, and answer with the same `IntegrationUserBatchResultModel` as `:batch`.

**Fields of the response:** `userId`, `externalId`, `email`, `firstName`, `lastName`, `phone`, `title`, `externalRoles`, `roles[{roleId,name}]`, `isActive`, `hasPassword`, `inviteSent`, `matchedExisting`, `created`, `applied`, `updatedAt`.

**Matching on a first write (by email, never duplicating).** (1) No account with the email: create one, active, **without a password**. (2) The account is already linked to ANOTHER client: 409 `email_belongs_to_another_integration_user`. (3) The account is native (not created by an integration), or the email is registered in another tenant: 409 `email_belongs_to_non_integration_user`, nothing changes. If staff ticked `LinkExistingUsers` on the client, case (3, same tenant) links the native account instead: roles are only added (never removed), the password, name and state are untouched; an account holding a privileged permission is never linked (409 `user_is_privileged`). The email is the sign-in name and the web federation key, so it cannot change afterwards (409 `email_cannot_change`).

**Roles.** `IntegrationClient.UserRoleMapping` maps the client's role keys (case-insensitive) to HireHub roles. A key that is not mapped: 422 `role_not_mapped`. A mapping to a role that carries a privileged permission (`ManageUsers`, `ManageRoles`, `ManageCompanySettings`, `ManagePipelines`, `ManageCustomFields`, `ManageAutomations`, `ManageRecordRetention`, `ManageApplicationIntegrity`, `ManageOutcomeReasons`, `ViewAuditLog`, `ViewDemographicAggregates`, `ViewConfidentialJobs`, `ViewConfidentialFields`) is refused when staff save it AND again at push time: 422 `role_not_allowed_for_integration`, so an integration can never escalate to an administrator. No roles sent: the client's `DefaultUserRoleId`, else the seeded non-editable `Manager` role (view candidates, kanban board, move stage), else none. On an update `externalRoles` omitted leaves the roles alone; a list replaces only the "managed" roles (every mapped role plus the default), so roles an administrator gave by hand are kept. The integration never renames, re-roles or deactivates a user that holds a privileged permission (409 `user_is_privileged`).

**State.** Deactivation sets `UserAccount.IsActive = false` and revokes every mobile session (reason `AccountDisabled`) and push registration; web access ends within the federation cache window (one minute). It reassigns nothing: tickets, job roles and grants stay with the user. Reactivation is allowed only for an account the integration itself deactivated (marker in the reference profile); an account a HireHub administrator disabled answers 409 `user_disabled_in_hirehub` (a failed item), for `isActive: true` in `/users:batch` as well. An omitted `isActive` never reactivates, so a replay of an old payload cannot switch someone back on.

**Sign-in for users with no password (invite / set-password).** HireHub had no staff invite or reset flow, so M20 built one on the existing `StaffActionToken` (new purpose `SetPassword`): a new user is emailed `{PublicSiteBaseUrl}/set-password/{tenantSlug}#token=...` (7 days, single use, the token in the fragment) unless staff switched `SendUserInvites` off for the client. No email is sent when `PublicSiteBaseUrl` is empty (the demo and local setting; use the invite route or the outbox then). The page calls the anonymous endpoints `POST /api/v1/public/{tenantSlug}/staff-password/resolve`, `/set` and `/request-reset` (rate limited as `staff-action`, `Cache-Control: no-store`); `request-reset` always answers the same and throttles one email per person per 2 minutes, so it doubles as "forgot password" for these accounts. Choosing a password revokes the person's other mobile sessions (`PasswordChanged`). Sign-in itself is the unchanged web and mobile staff login.

**People on jobs and applications.** Resolved at push time, before anything is written; an unknown id (or another client's) is 422 `user_not_found`, a deactivated user 422 `user_inactive`.
- A job item of `POST /jobs:batch` has `externalRecruiterUserId` (sets the recruiter and the Recruiter role actor; omitted leaves it unchanged; a new job otherwise keeps the client's default recruiter) and `externalActors[{externalUserId, role}]` (max 50; `HiringManager`, `Coordinator`, `Interviewer`, `Approver`, `Observer`; the recruiter has its own field). A list reconciles ONLY actors that are this client's linked users, so natively added actors are never removed. Job responses echo both.
- An application item of `POST /applications:batch` has `externalAssigneeUserId`, applied on create only (a replay changes nothing), which sets the ticket's assignee. Responses echo it.

**Audit.** Create, real update, link and deactivate/reactivate write an `AuditSubjectType.UserAccount` entry (`Administrative` data class, `RoutineRecruiting` purpose, actor = the API token and client) plus the reference's own entry; an unchanged replay writes nothing.

**Error codes added:** 403 `users_not_enabled`; 404 `user_not_found`; 409 `email_belongs_to_non_integration_user`, `email_belongs_to_another_integration_user`, `email_cannot_change`, `user_disabled_in_hirehub`, `user_is_privileged`, `invites_disabled`, `user_inactive` (invite route); 422 `role_not_mapped`, `role_not_allowed_for_integration`, `user_not_found`, `user_inactive` (on jobs and applications), `duplicate_in_batch` (batch item only).

**Staff side.** The integration client form gains: can manage users, send invitation emails, link existing users, the default role and the role mapping (external key -> HireHub role); the API (`/api/v1/integration-clients`) already carries them (`canManageUsers`, `sendUserInvites`, `linkExistingUsers`, `defaultUserRoleId/Name`, `userRoleMapping`). Migration `20261002150000_AddIntegrationUserSupport`. ApiClient: `hirehub.Users` (`UpsertBatchAsync`, `UpsertManyAsync`, `GetAsync`, `ListAsync`, `DeactivateBatchAsync`, `ReactivateBatchAsync`, `InviteBatchAsync`).

---

## 7. Operational rules

- **Rate limits, partitioned by `IntegrationClientId`** rather than by IP:
  - `integration`: token bucket of 600 requests per minute, bursts up to 100.
  - `integration-upload`: 60 per minute, on `POST /candidates:resumes` (one permit per request, whatever the number of files).
  - A future backfill mode can raise these for one client.
- **Token lookups are unauthenticated work.** A flood of bad tokens is currently one indexed DB lookup each. For v1, add a per-IP fixed-window limiter (60/min) that counts **failed** authentications only, which also covers the Chunk-45 known gap. Put it before `UseAuthentication`.
- **Request limits:** 1 MB for JSON (8 MB on the `:batch` routes), and 202 MB for the resume batch `POST /candidates:resumes` (20 files of 10 MB plus 2 MB of framing); any other multipart body keeps 11 MB. Set with Kestrel `MaxRequestBodySize` per request.
- **Correlation:** `X-Correlation-Id` is read from the request or generated. It is echoed on the response and added to the Serilog log context.
- **Revocation:** it still lags up to 5 minutes across instances (the token cache). Deactivating the client lags at most 1 minute. Document both for operators.
- **Deploy:** a separate process on its own port (`56190` in development) and subdomain, sharing the Postgres connection string. It runs no background services and no migrations.

**(as built 46f)** All of §7 is built; the decisions where the text is open, all the most conservative reading:
- **Configuration.** Every number below is a default of `IntegrationLimitsOptions`, read from the `IntegrationLimits` section (`RequestsPerMinute` 600, `Burst` 100, `UploadsPerMinute` 60, `FailedAuthenticationsPerMinute` 60, `MaxJsonBodyBytes` 1 MB, `MaxBatchJsonBodyBytes` 8 MB, `MaxMultipartBodyBytes` 11 MB, `MaxBatchResumeBodyBytes` 202 MB), so production needs no setting; tests use small values. Nothing is per client yet (the "future backfill mode" is not built).
- **Rate limits.** `integration` is a token bucket (bucket size = burst 100, one token every 100 ms = 600 a minute) on `IntegrationControllerBase`; `integration-upload` is a fixed window of 60 a minute on `POST /candidates:resumes`. The partition is the integration client (`client:{id}`), so a client's tokens share one allowance and rotating a token does not double it; a legacy token bound to no client (ping only) is partitioned by token, and by address as a last resort. The limiter runs after the client middleware: a 401 or a 403 never spends a client's allowance. An action-level `EnableRateLimiting` replaces the controller-level one, so an upload spends only the upload window. `/health` and Swagger have no policy and are never limited. A rejected request is **429 `rate_limit_exceeded`** (ProblemDetails, `Retry-After` in whole seconds, at least 1).
- **Failed-authentication limiter.** A fixed one-minute window per client address (`RemoteIpAddress` after `UseForwardedHeaders`), in memory and per process, in front of `UseAuthentication`. It counts every response to a path under `/api` that ends as **401** (no token, malformed, unknown, expired, revoked: a missing header counts too). An address that has used up the window is answered **429 `too_many_failed_authentications`** before any token lookup, for EVERY request under `/api` until the window ends, even with a valid token (the alternative, letting known-good tokens through, would need the lookup this limiter exists to avoid); refused requests do not extend the window; a successful request neither counts nor resets. Memory is bounded (expired windows are swept; over 100,000 tracked addresses new ones are not tracked). With several instances the limit is per instance.
- **Body limits.** `RequestBodyLimitMiddleware` (before authentication) sets Kestrel's per-request `MaxRequestBodySize` from the Content-Type and the path (a multipart body on `:resumes` gets `MaxBatchResumeBodyBytes`, any other multipart 10 MB of file plus 1 MB of framing; JSON on a `:batch` route 8 MB, everything else 1 MB; Kestrel's host-wide default is also 1 MB) and refuses a declared Content-Length over it with 413 `payload_too_large` before anything reads the body. A chunked body or one that lies about its length hits Kestrel's own limit, which throws while the body is read: `ServiceExceptionHandler` (Hosting) maps that `BadHttpRequestException` (413) to the same body, and for a multipart upload, whose form binding swallows it into a model error ("Failed to read the request form. Request body too large..."), the model-state response factory maps it (by that message, which is fragile: the Kestrel tests would fail if the framework wording changed). The 10 MB check per file in the resume action stays (a bigger file fails its own item without being read into memory); the old `[RequestSizeLimit]` on it is gone (the middleware owns the limit). **Verified on a real Kestrel server** in `KestrelBodyLimitTests` (`WebApplicationFactory.UseKestrel`, a loopback port; TestServer has no request-size feature) and by hand with curl on the built host against a scratch Postgres 16.
- **Correlation id.** `CorrelationIdMiddleware` is the outermost middleware. A supplied `X-Correlation-Id` is trusted only when it is 1 to 100 characters from `[A-Za-z0-9._:-]`, otherwise a new 32-character hex id replaces it (never rejected: an unsafe value could inject a header or a log line). It is set on the response at once and again in `OnStarting` (the exception handler clears headers), so it is on every response including 401, 429 and error bodies, and it is pushed into Serilog's `LogContext` as `CorrelationId`, so the request-completion line and any logged exception carry it.
- **A pipeline finding.** `WebApplication` adds `UseAuthorization` itself at the START of the pipeline when the app does not call it, so the endpoint's `[Authorize(ApiToken)]` challenge (the 401 for a bad token) ran before every middleware Program.cs registered, and the 401 bodiless response had no correlation id and could not be seen by the failed-authentication limiter. `Program.cs` now calls `UseAuthorization()` explicitly right after `UseAuthentication()`. (RestApi already calls it explicitly.)
- **Revocation** lags are unchanged and now documented in the OpenAPI description (token cache 5 minutes, client cache 1 minute).

---

## 8. Tests

**`IntegrationApi.Tests`** uses a WebApplicationFactory over the real `Program`, following RestApi.Tests' real-auth factories: in-memory databases and a real mediator.

- **Architecture tests:**
  - Every controller has `[Authorize(AuthenticationSchemes="ApiToken")]` at class level, and none has `[AllowAnonymous]`, `[HasPermission]` or a Policy/Roles value.
  - No JwtBearer or CandidateBearer scheme is registered, and the default scheme is ApiToken.
  - No CORS policy is configured and cross-origin requests get no CORS headers (as built 46a: `AddControllers()` always registers the CORS services, so "no CORS services" cannot be literal).
  - No `IHostedService` is registered.
  - No controller's constructor graph reaches `IDemographicDataService`, `DemographicDataService` or `DemographicDataContext`, and every controller can be constructed by the host's container (as built 46a, the context IS registered; this test is the guarantee).
- **Auth:**
  - Staff JWTs and candidate JWTs get 401.
  - A token with no client gets 403, except on `/ping`.
  - An inactive client gets 403.
  - Expired and revoked tokens get 401.
- **Isolation:** for every read and write endpoint, client B using client A's ids gets 404. A shared Candidate shows each client only its own applications. **(as built 46d)** `/candidates` is covered for GET, `:resumes` and `:unlink` (B gets the same 404, as a failed item, as for an unknown id), for two clients sharing one person (each sees only what it sent), and for a second tenant; the `applications` part is 46e. **(as built 46e)** `/applications` is covered for GET, withdraw and the feed (B gets 404 or an empty feed for A's applications, a recruiter's or career-site ticket of the same job, and a second tenant), a shared person shows each client only its own applications, and a duplicate of another client's live application never names that client's id.
- **Behaviour:**
  - Batch upsert create and update (a single item is a batch of one); replaying a request gives the same result; a stale `sourceUpdatedAt` is `Ignored`; per-item failures leave the other items applied.
  - Architecture: no `PUT`, `PATCH` or `DELETE` route exists, and every `POST` ends in a custom method (`:batch`, `:unlink`, `:resumes`, `:withdraw`, `:deactivate`, `:reactivate`, `:invite`).
  - Job status mapping to JobEvents, and the posting rules returning 422.
  - Postings feed tombstones.
  - Email matching, and the email-change conflict.
  - Resume type and size validation.
  - Application rules 1–8.
  - Withdraw.
  - The status mapping table.
  - Stage transitions move `updatedAt` in the application feed.
- **`ApiSpecTest`-style test:** writes `src/Nullref.HireHub.IntegrationApi/openapi-v1.json`. It **does not** regenerate the Angular client, and it fails in Release if the spec changed. **(as built 46f)** `OpenApiDocumentTests.OutputApi` (Nullref `JsonGenerator`, the real host with the test-only probe controller hidden); in Debug it rewrites the file, in Release it fails when the committed file differs. The same class checks the polish: the `ApiToken` bearer scheme (the Nullref library's JWT-worded `oauth2` apiKey scheme is replaced), the documented error responses with their codes and `X-Correlation-Id`/`Retry-After` headers, described and camel-cased parameters, a description on every property, no internal wording (chunk numbers, decisions) in the document, and that every example deserialises into and validates against the model it documents. Property descriptions are `[Description]` attributes on the models (the library overwrites schema-filter descriptions with the attribute's value or an empty string); type descriptions, examples, error responses, tags and the info text are the filters in `IntegrationApi/OpenApi/`. Also added (46f): `CorrelationIdTests`, `RateLimitTests`, `FailedAuthenticationLimiterTests` (+ unit tests), `BodyLimitTests`, `KestrelBodyLimitTests` and an architecture test for the rate-limit attributes. **(2026-09-30)** The same test also regenerates the C# client `Nullref.HireHub.IntegrationApi.ApiClient/model.g.cs`; boards should use the NuGet package `Nullref.HireHub.IntegrationApi.ApiClient` (README in its folder: base URL such as `https://integration.hirehub.cc` plus an API token) rather than hand-written HTTP. The resume operation documents only `multipart/form-data`.

**RestApi.Tests:** the architecture test is inverted (no ApiToken scheme anywhere). The integration-client admin CRUD gets its own tests.

**Services.Core.Tests:** each `Features/Integration` service is unit-tested with two tenants and two clients.

---

## 9. Phase 2 (not in v1)

1. **Webhooks.** `IntegrationClient.WebhookUrl` plus a signing secret, a transactional `IntegrationOutbox` and `IntegrationDispatchBackgroundService`, running **in RestApi only**. The envelope and signing follow `BOARD-INTEGRATION-PLAN.md`. v1 boards poll the change feeds instead.
2. **Credentials.** `CandidateCredential` (licences, certifications: type, state, number, expiry, verified-at, document URL) written through a batch route like every other write (for example `POST /candidates/credentials:batch`), plus expiry alerts.
3. **Facilities.** (as built 57a) `Job.FacilityId` exists and a pushed `facility` / `facilityExternalId` is resolved to a record. Still Phase 2: facilities written by the board through `POST /facilities:batch`, and a facility feed.
4. **Board-relayed candidate actions.** Selecting an interview slot and accepting or declining an offer, with an `Idempotency-Key` header, so candidates never leave the board.
5. **Board-relayed facility-user actions.** Advance and reject, with `X-Acting-User` attribution.
6. **Scopes on tokens**, such as a read-only analytics token. v1 deliberately keeps Chunk 45's "no granular permissions".
7. **Per-client syndication rules**, so a job can be chosen to go to specific boards only, instead of "every public posting".
8. **Right to erasure.** An anonymise path for Candidates, driven by `DELETE` when no client or ticket still references the person.
9. **Canonical `ProviderType` and specialty taxonomy.** Specialty stays free text in v1.
10. **Bulk and backfill.** Every write is a batch (6.0), so bulk is built. Still open: a reconcile endpoint (a board sends its full list of ids and HireHub reports what is missing or stale) and a separate, higher per-client rate limit for backfills.

---

## 10. Build plan

| Chunk | Scope | Done when |
|---|---|---|
| 46a | `Hosting` project; move the auth handler, middleware, exception handlers, data-context and email registration; strip machine auth from RestApi; IntegrationApi skeleton with `/ping`, `/health`, Swagger; `IntegrationApi.Tests` with architecture and auth tests | RestApi.Tests and Services.Core.Tests stay green; the new tests are green |
| 46b | `IntegrationClient` entity and migration; `ApiToken.IntegrationClientId` and admin migration; `IntegrationClientMiddleware`; staff CRUD; Angular Integrations page and the client dropdown on tokens; swagger and Angular client regenerated | A bound token pings as its client, and an unbound token gets 403 |
| 46c | **Built 2026-09-30.** Job changes and migration (client FK, index swap, `SourceUpdatedAt`, `ExternalUrl`); `CanReadPostings`; `/jobs` PUT/GET/feed; `/postings` and questions; `/company`; "Managed by" badge on the job form and the staff guard; career site "Apply on {source}" and 409 `apply_on_source_site`. Not built here: the `openapi-v1.json` writer test (46f) | Job tests from §8 pass |
| 46d | **Built 2026-09-30.** `ExternalReference` (+ `client_profile`); `/candidates` PUT/GET/DELETE and resume upload; `AuditEntry` actor columns with the append-only hash change and `AuditEntryHasher`; one tenant migration | Candidate and isolation tests pass |
| 46e | Ticket columns; `/applications` PUT/GET/feed/withdraw; status mapping; automations; ticket UI "Submitted via" | Application tests pass (built 2026-09-30) |
| 46f | **Built 2026-09-30.** Rate limits and failed-auth limiter, body limits, correlation id; OpenAPI doc polish (examples, descriptions); ROADMAP/PROGRESS/AGENTS updates; `BOARD-INTEGRATION-PLAN.md` API section marked superseded | Full test run; migration SQL checked on real Postgres (built 2026-09-30: the whole admin, tenant and demographic chain applied to a scratch Postgres 16 and compared with the EF model) |

---

The chunks above built single-resource `PUT`/`DELETE` routes first; a later change made the API batch-only for writes (§6.0) and removed them. The table is kept as the history of the build.

## 11. Decisions made in this spec

1. **Separate host, same token table.** It reuses Chunk 45's tokens and handler, and doesn't add the `IntegrationBearer` scheme the board plan proposed.
2. **An `IntegrationClient` layer** sits between tokens and data. The board plan's `Board` entity becomes this, generalised to any third party.
3. **No scopes in v1.** This keeps Chunk 45's explicit "no granular permissions".
4. **Polling feeds in v1; webhooks in phase 2.** No outbox exists yet, and polling needs no board-side endpoint.
5. **Jobs keep `Job.ExternalId`**, namespaced by client. Candidates and applications use `ExternalReference`.
6. **Board-pushed job content is owned by the board**; the pipeline and workflow are owned by HireHub.
7. **Applications from integrations skip the IP-based integrity checks** but keep the email and domain blocklist.
8. **No resume fetch by URL.**
9. **Batch-only writes.** One write path (`POST ...:batch` or an action like `:unlink`), one result shape (per-item status and error, always 200), one set of limits; a single item is a batch of one. No single-item `PUT`, `DELETE` or `POST /{resource}/{externalId}/...`.

## 12. Open questions

- **Q1.** Should integration applications fire `TicketCreated` and `CandidateCreated` automations? Those automations may email the candidate, and the board may email them too. Proposed: yes, and add an `IntegrationClient.SuppressAutomationEmails` flag if boards complain. Related: career-site applies don't fire these triggers today. Is that intended? **Resolved 2026-09-29 (owner): no automations for integration traffic for now.**
- **Q2.** Should board-pushed jobs be allowed onto the tenant's own HireHub career site (`postToCareerSite`), or should HireHub stay a back office for board jobs? **Resolved 2026-09-29 (owner): yes, as an external job with a required `externalUrl`; built in 46c.**
- **Q3.** Should candidate name and phone be last-writer-wins across clients, or should the first client that linked the candidate own the profile? **Resolved 2026-09-29 (owner): last write wins.**
- **Q4.** Hosting: a subdomain on the same Lightsail host, or somewhere else? This decides whether `UseForwardedHeaders` needs known-proxy configuration.
- **Q5.** Should postings be offered to every client (v1 as specced), or does a job need to be opted in per client before any board can syndicate it? **Resolved 2026-09-29 (owner): opt-in per client (`IntegrationClient.CanReadPostings`, default off); when on the client sees every public job; built in 46c.**

### Open product questions carried out of Chunk 46 (collected in 46f; NOT decided, not built)

The 46b to 46e reports each ended with a question for the owner. The spec assigned none of them to 46f and each is a product decision, so 46f built none of them. Current behaviour in brackets.

- **Q6 (46b).** Should a token be creatable for an INACTIVE integration client? [Yes: it is allowed, the client's requests are refused with 403 until it is activated.] Should the client's `tokens` array be `[Required]` in the OpenAPI schema (it is always present, but optional in the schema by CONVENTIONS A9)? [Optional.]
- **Q7 (46c).** Should staff be able to detach a job from its client (un-manage it)? [No: a client-owned job stays managed until the client's payload stops; there is no detach.] Should `ExternalUrl` be restricted to a per-client allow-list of domains? [Any absolute http(s) URL.] Should `applicationCount` include terminal tickets? [No: Active and OnHold only.] Should `PublicSiteBaseUrl` be the same value on both hosts in production? [It is a setting on each host, empty by default: `careerSiteUrl` is null without it.]
- **Q8 (46d).** Should the product get an audit-chain verification job or endpoint? [Only `AuditEntryHasher.FindFirstBreak` exists; nothing calls it.] Should staff see the machine actor on audit entries? [There is no staff audit page.] Should `DELETE /candidates/{externalId}` also drop the resume the client uploaded from the shared candidate? [No: it only removes the client's reference.]
- **Q9 (46e).** Should a (candidate, job) live application get a unique index? [No: the check is in the service, so two parallel PUTs with different externalIds for one candidate and job can both succeed.] Should staff be able to see or edit a ticket's `externalSubmission`? [Read-only display on the ticket as "Submitted via"; no edit.] Should a client be told when a recruiter merges or deletes its candidate? [No: there are no webhooks in v1 and the feed does not carry candidate merges.]
- **Q10 (46f).** Should the failed-authentication window let an address with a known-good cached token through while it is blocked? [No; see section 7.] Should the limits be settable per client (the "backfill mode")? [No: one set of numbers per deployment.] Should the failed-authentication limiter be shared across instances (it is per process)? [No.]
