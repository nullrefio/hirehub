# AGENTS.md — Nullref.HireHub.IntegrationApi

The machine-to-machine host: job boards and third-party systems push jobs, candidates and applications into HireHub and read back
postings, questions, application status and the company profile, authenticated by the Chunk 45 API tokens. Spec:
`INTEGRATION-API-SPEC.md` (repo root). Sub-chunks 46a-46f in `ROADMAP.md`.

> Keep this file current (see `src/AGENTS.md`). Record progress in `ROADMAP.md`.

## State: Chunk 46 complete: 46f (limits, correlation id, OpenAPI document) on 46e (applications), 46d (candidates), 46c (jobs, postings, company), the 46b clients and the 46a skeleton

Built: `GET /health` (anonymous), `GET /api/v1/ping` (token self-check: `{ clientName, clientSlug, tokenName, tokenExpiresAt }`; the client fields are null for a
legacy unbound token), `IntegrationClientMiddleware` (below), Swagger UI + `swagger/v1/swagger.json` in every environment (the docs are public, the data is not). Base URL in
production: `https://integration.<domain>/api/v1`; development port 56190.

## Rules of this host

- **ApiToken is the only and default authentication scheme.** No JwtBearer package, no staff/candidate scheme. Every controller
  derives from `IntegrationControllerBase` (class-level `[Authorize(AuthenticationSchemes = "ApiToken")]`, JSON only, API v1) and
  none may use `[AllowAnonymous]`, `[HasPermission]`-style filters or a policy/roles value. All routes are under `api/`, the prefix
  `UseApiTokenContext("/api")` guards (any path under `/api`, even one matching no endpoint, is 401 without a valid token).
- **`IntegrationClientMiddleware`** (`Middleware/`, registered by `UseIntegrationClientContext()` right after `UseApiTokenContext("/api")`):
  under `/api` an unbound token gets 403 `token_not_bound_to_client` except on `GET /api/v1/ping`; a missing or inactive client gets 403
  `integration_client_inactive` on every path including ping; otherwise it fills the scoped `IIntegrationClientContextService` (client,
  defaults, token id) that every Integration service must read the caller from. The body is ProblemDetails with a `code` (via
  `Hosting/CodedProblemResponse`; the middleware writes it rather than throws). The client lookup is `IIntegrationClientResolver`
  (tenant DB + 1-minute cache, active clients only, evicted by `IntegrationClientService`), resolved lazily via `RequestServices` only
  after the path/token checks, because the tenant DbContext must not be built for `/health`. Deactivation lags at most one minute
  on other instances.
- **No CORS policy, no hosted services.** Background work has no distributed lock and stays in RestApi. The host registers the chat sender (`AddHireHubChat`) only so the container builds; nothing drains the chat queue here, so it never posts to Slack or Teams (`IntegrationApplicationService` does not publish). (`AddControllers()` always
  registers the CORS *services*; the point is that no policy exists and no CORS middleware runs.)
- **Same services as the RestApi (owner decision 2026-09-30).** `Program.cs` registers Docuparse, `JwtSettings` (from the `Jwt`
  section, no scheme), `ICandidateContextService` and the demographic context in addition to the scan, so every Services.Core
  service can be constructed and DI build validation stays on. The spec's "no Docuparse / no demographic" outline was dropped for
  that reason. The machine API never touching EEO data is enforced by `ArchitectureTests.NoControllerReachesTheDemographicData`;
  do not weaken that test.
- **Controllers use `IMediator` only** (CONVENTIONS A8) once real endpoints exist; `PingController` reads `IApiTokenContextService`
  directly because it has nothing to query yet.
- **Forwarded headers** (`X-Forwarded-For/Proto/Host`) are trusted from loopback proxies only (default); add
  `KnownProxies`/`KnownNetworks` if the Lightsail proxy is not on the same host.
- Shared plumbing (handler, middleware, exception handlers, data contexts, email sender) is in `Nullref.HireHub.Hosting`.

## Config

`appsettings.json`: `ConnectionString` (same Postgres as the RestApi; this host runs no migrations), `FakeAws` + `DocumentStorage` (S3 document storage; `FakeAws: true` uses the Nullref S3 fake, see root AGENTS.md "Document storage") and
`EmailOutboxPath` (fail-fast placeholder read by a shared service), `Email`, `Jwt` (only to construct token services; leave the
keys empty), Serilog, and the optional `IntegrationLimits` section (Chunk 46f: request rates, failed-auth limit, body sizes; defaults are the spec's numbers). `appsettings.development.json` (gitignored like the RestApi's) points at local Postgres and `C:\temp` paths.

## Pipeline order (Program.cs, Chunk 46f) - keep it

`CorrelationIdMiddleware` -> `UseSerilogRequestLogging` -> `UseExceptionHandler` -> `UseForwardedHeaders` -> `RequestBodyLimitMiddleware` -> Swagger -> `FailedAuthenticationLimiterMiddleware` ->
`UseAuthentication` -> **`UseAuthorization` (explicit: without it `WebApplication` inserts it at the very START of the pipeline, and the endpoint's 401 then bypasses every middleware here)** ->
`UseApiTokenContext("/api")` -> `UseIntegrationClientContext()` -> `UseRateLimiter()` -> `/health` -> controllers. The rate limiter must stay after the client middleware (it partitions by client).

## Chunk 46f: limits, correlation id, OpenAPI (spec section 7 and 8, "(as built 46f)")

- **`IntegrationLimits` section** (`Limits/IntegrationLimitsOptions`; defaults are the spec's numbers, so nothing needs setting): `RequestsPerMinute` 600, `Burst` 100, `UploadsPerMinute` 60, `FailedAuthenticationsPerMinute` 60,
  `MaxJsonBodyBytes` 1 MB, `MaxBatchJsonBodyBytes` 8 MB (`/users:batch`, `/jobs:batch`, `/candidates:batch` and `/applications:batch`), `MaxMultipartBodyBytes` 11 MB (a multipart body anywhere but `:resumes`), `MaxBatchResumeBodyBytes` 202 MB (`POST /candidates:resumes`: 20 files of 10 MB plus 2 MB framing; the action's `RequestFormLimits` uses the same number as a constant). Tests override them with small values (`SmallLimitsFactory`).
- **Rate limits** (`Limits/IntegrationRateLimitExtensions`): policy `integration` (token bucket) on `IntegrationControllerBase`, `integration-upload` (fixed window) on `ExecuteUploadResumeBatch` (`POST /candidates:resumes`; one permit per request) (an action-level attribute REPLACES the class-level
  one). Partition = integration client (legacy unbound token: the token, then the address). 429 `rate_limit_exceeded` + `Retry-After`. An architecture test pins the attributes.
- **Failed-authentication limiter** (`Limits/FailedAuthenticationLimiter`, `Middleware/FailedAuthenticationLimiterMiddleware`): per address (after forwarded headers), one-minute window, counts responses that end 401 under `/api`, refuses the
  address with 429 `too_many_failed_authentications` (even for a valid token) before any lookup. In memory, per process; expired windows are swept; `TimeProvider` is injectable (tests use `ManualTimeProvider`).
- **Body limits** (`Middleware/RequestBodyLimitMiddleware`): sets Kestrel's per-request `MaxRequestBodySize` by Content-Type and path (multipart on a path ending in `:resumes`: `MaxBatchResumeBodyBytes`, other multipart: 11 MB; a path ending in `:batch`, case-insensitive: `MaxBatchJsonBodyBytes`; everything else, the action routes `:deactivate`/`:reactivate`/`:invite`/`:unlink`/`:withdraw` included: `MaxJsonBodyBytes` 1 MB) and refuses a declared Content-Length over it with 413 `payload_too_large`; Kestrel's own trip (chunked bodies)
  is mapped by `Hosting` `ServiceExceptionHandler`, and a multipart one by the model-state response factory in `Program.cs` (matches the message "Request body too large"). The resume action keeps its own 10 MB per-file check (a bigger file fails its own item with 413 `payload_too_large`, unread); the
  `[RequestSizeLimit]` it used to carry is gone. Kestrel's host default is 1 MB and the Server header is off.
- **Correlation id** (`Middleware/CorrelationIdMiddleware`): `X-Correlation-Id` in, echoed out on every response (set up front and in `OnStarting`), Serilog `CorrelationId` property; unsafe values are replaced.
- **OpenAPI** (`OpenApi/`): `IntegrationOperationFilter` (error responses with codes per controller, correlation and `Retry-After` headers, parameter texts, camelCase query names, hides `UpdatedSinceUtc`), `IntegrationSchemaFilter` (type descriptions and
  the JSON `Examples`, which a test deserialises into the models), `IntegrationDocumentFilter` (Bearer `ApiToken` scheme, tags, no license), `IntegrationProblem` (documentation-only error model), registered in `SwaggerVersioningInstaller`.
  **Property descriptions are `[System.ComponentModel.Description]` attributes on the models** (Nullref's Swagger library overwrites anything else), and must be public-facing wording: a test fails on chunk numbers or
  "owner decision" in the document and on any undescribed property. `openapi-v1.json` is written by `IntegrationApi.Tests` `OpenApiDocumentTests.OutputApi` (Debug rewrites it - commit the diff; Release fails if it is stale). It never feeds the Angular client.
- Operators: token revocation lags up to 5 minutes and client deactivation up to 1 minute across instances; the limiters are per process.

## Verification

Cloud workspace: builds clean; 157 tests in `Nullref.HireHub.IntegrationApi.Tests` (as of 46f; in-memory databases, and a real loopback Kestrel for the body-limit class). A bad-token request 500s when no Postgres is reachable (the token lookup hits the Admin DB).
In 46f the built host was also run against a scratch Postgres 16 (migrated by the runner) and driven with curl (when the API still had single-resource routes): ping with a bound token and a correlation id, a candidate write, 2 MB JSON 413, 12 MB upload 413, 9 MB upload accepted,
failed-auth 429 after the limit. NOT verified: a tenant with real data through every route on Postgres, the rest of the solution in Release (the tests project ran in Release), several instances, the reverse-proxy setup (`KnownProxies`).

## Chunk 46c: `/jobs`, `/postings`, `/company`

Controllers (all `IntegrationControllerBase`, ApiToken scheme): `JobController` (writes are batch-only: there is no `PUT jobs/{externalId}`; `POST jobs:batch` (`ExecuteUpsertBatch`, up to 250 items, set-based with one save per call and an item-by-item fallback, always 200 with per-item results; the generated client name `Jobs:batchAsync` is renamed to `UpsertBatchAsync` in `ApiClientPostProcessor`), `GET jobs/{externalId}`,
`GET jobs` feed; no PUT or DELETE), `PostingController` (`GET postings`, `postings/{id:guid}`, `postings/{id:guid}/questions`), `CompanyController` (`GET company`).
Each sends a mediator command/query generated from `Services.Core/Features/Integration` (`IIntegrationJobService`, `IIntegrationPostingService`,
`IIntegrationCompanyService`); the caller's client comes from `IIntegrationClientContextService`, never from a route or body value (an architecture test
enforces it). `Program.cs` turns model-binding errors into a 422 ValidationProblemDetails with `code=validation_failed`. The middleware also copies
`CanReadPostings` into the context. New setting `PublicSiteBaseUrl` (empty by default; `careerSiteUrl` fields are null without it). Errors: 403
`postings_not_enabled`, 404 `job_not_found` (identical for unknown, another client's and HireHub-created jobs), 422 `compensation_required_for_posting`,
`openings_required` and `validation_failed`. A job in a `jobs:batch` result carries `applied: false` for a stale `sourceUpdatedAt` (the item is `Ignored`). (Rate limits, body limits, the correlation id and the `openapi-v1.json` writer test came in 46f.)

## Chunk 46d: `/candidates`

`CandidateController` (`IntegrationControllerBase`, ApiToken scheme): batch-only writes (no single PUT, resume PUT or DELETE): `POST candidates:batch` (`ExecuteUpsertBatch`, up to 250 items, Created/Updated/Ignored/Failed per item), `GET candidates/{externalId}`, `POST candidates:unlink` (`ExecuteUnlinkBatch`, up to 250 `{ externalId }`, replaces the old DELETE),
and `POST candidates:resumes` (`ExecuteUploadResumeBatch`, `[Consumes("multipart/form-data")]`, repeated `externalIds` + `files` paired by position, 1 to 20; the controller builds `UploadIntegrationCandidateResumesModel` from them, checks the counts before reading any file (422) and marks a file over 10 MB `TooLarge` so its item fails with 413 `payload_too_large` without being read; the whole-body limit is `MaxBatchResumeBodyBytes`, the middleware's). The `:batch`, `:unlink` and `:resumes` paths are absolute (`~/api/v{version}/candidates:...`) constants on the controller; the generated client names `Candidates:batchAsync`, `Candidates:unlinkAsync` and `Candidates:resumesAsync` are renamed to `UpsertBatchAsync`, `UnlinkBatchAsync` and `UploadResumesAsync` in `ApiClientPostProcessor`.
Each sends a mediator command from `IIntegrationCandidateService`; the caller is `IIntegrationClientContextService`. The resume action's `[FromForm(Name = ...)]` list parameters document as an inline multipart schema (`externalIds`, `files`); the service-side `UploadIntegrationCandidateResumesModel` is not a swagger schema. (The earlier single-file action could not carry `[FromForm]` on its `IFormFile`: Swashbuckle failed and `/swagger/v1/swagger.json` 500ed; re-check the document after changing the signature.) Errors: 404 `candidate_not_found` (unknown and another client's ids look identical), 409 `email_belongs_to_another_candidate`,
422 `validation_failed` (bad body, external id, resume type/mismatch/empty/missing part). The API never fetches a resume URL and fires no automation. Audit entries written during
these requests carry the token and the client as actor. `GET` also returns this client's `applications` (46e). Since 46f: the body limit is `RequestBodyLimitMiddleware`'s (no `[RequestSizeLimit]` on the action) and the resume action has the `integration-upload` limiter.

## Chunk 46e: `/applications`

`ApplicationController`: batch-only writes (no single PUT and no `{externalId}/withdraw`): `GET applications/{externalId}`, `GET applications` (feed: `status`, `jobExternalId`,
`updatedSince` inclusive, `limit`, `nextUpdatedSince`) and `POST applications:withdraw` (`ExecuteWithdrawBatch`, up to 250 items `{ externalId, reason? }`, `WithdrawBatchPath` is absolute; the same result model as `:batch`, `Updated` / `Ignored` for an application already over / `Failed`; renamed to `WithdrawBatchAsync` in the client) and `POST applications:batch` (`ExecuteUpsertBatch`, `BatchPath` is absolute; up to 250 items, each independent and create-once, always 200 with per-item `created`/`ignored`/`failed`; empty or oversized is 422; inline candidates shared inside the batch, notifications summarized per job, integrity heuristics in order so a mass import from one email domain may set soft flags; the generated client name `Applications:batchAsync` is renamed to `UpsertBatchAsync` in `ApiClientPostProcessor`). No PUT or DELETE route (architecture tests). Each sends a
mediator command or query from `IIntegrationApplicationService`; the caller is `IIntegrationClientContextService`. Errors: 404 `application_not_found` / `job_not_found` /
`candidate_not_found` (foreign and unknown ids look identical), 403 `blocked` / `postings_not_enabled`, 409 `apply_on_source_site` / `duplicate_application` /
`application_external_id_conflict`, 422 `validation_failed` / `no_withdrawn_stage` / `withdraw_blocked`. An explicit `null` for `answers` / `supplementalAnswers` binds as empty
(model setters). No automation fires from any of these routes (tested end to end with every trigger configured).

## M20: `/users`

`UserController` (`IntegrationControllerBase`): batch-only writes (no `PUT users/{externalId}`, no `DELETE`): `POST users:batch` (up to 100 items; `BatchPath` is absolute, `~/api/v{version}/users:batch`; the generated client method name `Users:batchAsync` is renamed to `UpsertBatchAsync` in `ApiClientPostProcessor`), `GET users/{externalId}`, `GET users`, and the action batches `POST users:deactivate` (never deletes), `users:reactivate` and `users:invite` (`IntegrationUserActionBatchModel`, up to 250 `{ externalId }` each; renamed `DeactivateBatchAsync`, `ReactivateBatchAsync`, `InviteBatchAsync`). Commands/queries come from `IIntegrationUserService`; the caller is `IIntegrationClientContextService`. There are no token scopes: the gate is the client flag `CanManageUsers` (403 `users_not_enabled`), read FRESH from the database by the service (the middleware snapshot is cached a minute and only carries the flag for the context). Design and every error code: `INTEGRATION-API-SPEC.md` 6.8. Jobs and applications refer to users by external id through `IIntegrationUserResolver` (422 `user_not_found` / `user_inactive`). `ArchitectureTests` checks that every single-user service method is keyed by a string external id (the `*Batch` methods and `List` are not), and that no PUT, PATCH or DELETE route exists and every POST ends in `:batch`, `:unlink`, `:resumes`, `:withdraw`, `:deactivate`, `:reactivate` or `:invite`.

## Batch-only writes

The API writes ONLY through batch routes (a single item is a batch of one; always 200 with one `{ externalId, status, <resource>, error }` per item; an empty or oversized list, or mismatched resume counts, is 422 for the whole request): `users:batch` (100), `users:deactivate|reactivate|invite` (250), `jobs:batch` (250), `candidates:batch` (250), `candidates:unlink` (250), `candidates:resumes` (20, multipart), `applications:batch` (250), `applications:withdraw` (250). Full contract: `INTEGRATION-API-SPEC.md` 6.0. `IntegrationSchemaFilter.Examples` only holds schemas that exist in the document (the flattened `Batch*ItemModel` types, not their `Upsert*` base classes, which no route references any more); a test fails on an example for a schema that is not there.

## Chunk 54a: assignments feed (2026-10-03, not compiled or run)

`GET assignments` (`Controllers/AssignmentController`, tag "Assignment", read-only, GET only): `IntegrationAssignmentModel { ApplicationExternalId, CandidateExternalId?, JobExternalId?, Status, StartDate, EndDate, ExtensionCount, UpdatedAt }` in the usual `IntegrationFeedModel<T>`, optional `status` filter (derived status, translated to date expressions in the database). Only assignments on applications the client owns (the owned-application predicate: `Ticket.IntegrationClientId` plus an `Application` external reference). **Never rates, pay, bill, margin or reasons.** `IntegrationAssignmentService` (`IIntegrationAssignmentService.List`, `[QueryMethod]`). The "Assignment" tag is appended in `IntegrationOpenApiFilters`; descriptions in `IntegrationSchemaFilter`. `openapi-v1.json` / `model.g.cs` NOT regenerated and no `ApiClient` wrapper (follow-ups; regenerate with the `OutputApi` test in Debug, never hand-edit `model.g.cs`).

## Chunk 57a: facilities on pushed jobs (2026-10-08)

`UpsertIntegrationJobModel` gains optional `FacilityExternalId` (max 100, validated with the other length checks); `facility` is still accepted exactly as before. Both are resolved to a facility record by `FacilityLookup` (external id, then name case-insensitively, else a client of kind Other plus a facility is created); the job's `Facility` text becomes the record's name. See `INTEGRATION-API-SPEC.md` §6.2 ("as built 57a"). `openapi-v1.json`, `model.g.cs` (the ApiClient `UpsertIntegrationJobModel` gains `FacilityExternalId`) were regenerated by `OpenApiDocumentTests`. IntegrationApi.Tests: 248 total, 78 failing, the same set as at HEAD (79).

## Chunk 58a: the ClientSubmitted milestone (2026-10-08)

`StageMilestoneConstants` gained `ClientSubmitted` (10). It appears in `openapi-v1.json` and `model.g.cs` as an additional enum value of `StageMilestoneConstants` (the application and job-stage models that carry a milestone): additive, but an integrator that switches over the milestone names should treat an unknown one as "in review". The summary status (`IntegrationStatusMapper`) needs no change: a stage on that milestone reads as `InReview`. No submittal data is exposed through this API.
