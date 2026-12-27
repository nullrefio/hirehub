# AGENTS.md — Nullref.HireHub.IntegrationApi.Tests

xunit tests over the REAL `Nullref.HireHub.IntegrationApi` `Program` (`WebApplicationFactory<Program>`, real API-token authentication, real
mediator and services) against isolated in-memory Admin and Tenant databases. One factory (host, token cache, databases) per test class.

> Keep this file current (see `src/AGENTS.md`).

- References ONLY the IntegrationApi project, never RestApi: both hosts expose a global `Program`, and the architecture tests must see exactly
  the IntegrationApi's own controllers, schemes and services.
- `IntegrationApiFactory`: swaps the Npgsql contexts for in-memory ones, exposes `TenantId`, `AdminOptions`, `DefaultClientId` (an active client
  "board-a"/"Board A" that most tokens are bound to), `SeedClient(...)`, `SetClientActiveBehindTheCache(...)` (changes a client without evicting
  the cache), `InsertToken(..., integrationClientId)` (default = a legacy unbound token). Every tenant id maps to the SAME in-memory tenant DB
  here, so tenant isolation is not exercised in this project (Services.Core.Tests covers it). Adds this
  assembly as an application part so `ProbeController` (test-only, hidden from Swagger, under `/api/v1/probe`) can report the middleware's context
  and throw service exceptions for the shared handlers.
- `ArchitectureTests` (spec section 8): every controller has exactly `[Authorize(AuthenticationSchemes = "ApiToken")]` at class level and none is
  anonymous / uses a staff permission filter / a policy; all routes under `api/`; ApiToken is the only registered scheme and the default; no CORS
  policy; no HireHub hosted service; no controller's constructor graph reaches the demographic services and every controller can be constructed.
- `AuthTests`: missing / malformed / overlong / wrong-scheme / expired / revoked (Delete evicts the cache) / staff-JWT / candidate-JWT are all a
  bodiless 401; a valid bound token returns `{ clientName, clientSlug, tokenName, tokenExpiresAt }`; the middleware puts the token's tenant into the context with no user and
  only the API claim types (now including `hirehub_api_token_client`); any path under `/api` needs a token. Tokens are created through the real `IApiTokenService`.
- `HostEndpointTests`: `/health` and Swagger are public; the old machine route does not exist; no CORS headers; 404 and 409 (with `code`) through the
  shared exception handlers.
- `IntegrationClientTests` (46b): bound token pings as its client and fills the client context; unbound token pings with null client fields but
  gets 403 `token_not_bound_to_client` on every other route (and non-GET ping); inactive or missing client gets 403 `integration_client_inactive`
  everywhere including ping; deactivate then reactivate through the real service works at once (cache eviction), update shows the new name at once,
  a change made behind the cache is not seen until eviction (the documented lag), an inactive client is never cached; `/health` and Swagger untouched.
  `HostEndpointTests` also covers `CodedForbiddenException` -> 403 with its code.
- `JobAndPostingEndpointTests` (46c): PUT 201/200 and `Location`, stale payload `applied: false`, another client's job and an unknown id are the same 404 `job_not_found`,
  422 with `code=validation_failed` (empty title, bad status, bad id in the route, page size over 200), the feed envelope and client scoping, `careerSiteUrl`,
  unbound token 403, `/postings` 403 `postings_not_enabled` on every route without the opt-in, visibility (confidential hidden), `ownedByYou`, `/company`
  for any bound client. `ArchitectureTests` gained: the job and posting services take the caller from `IIntegrationClientContextService` and no model names a
  client id; `JobController` has no DELETE. The factory seeds an Admin tenant row (slug `acme`), sets `PublicSiteBaseUrl`, and `SeedClient(..., canReadPostings)`.
- `CandidateEndpointTests` (46d): PUT 201 with `Location` then 200, the response shape, source label on a new person, second client matching by email, stale `applied: false`, 409
  `email_belongs_to_another_candidate` (nothing changed), 422 bodies and route id, replay idempotence, GET shows only what that client sent and none of the recruiter-internal
  fields, another client's id is the same 404 as an unknown one on GET/resume/DELETE, resume (pdf stored under an opaque key, wrong type/mismatch/empty/missing part 422, over 10 MB 413,
  exactly 10 MB accepted, JSON body 415), DELETE 204 keeping the HireHub candidate, 401/403 cases, audit rows with the token and client as actor that verify, and the Swagger paths incl.
  the multipart resume. `ArchitectureTests` gained the candidate service in the client-context/no-client-id checks and "no automation dependency".
- `ApplicationEndpointTests` (46e): PUT 201/200 and the spec shape, stored source/submission/first automated transition, problem codes, inline candidate, blocklist 403, 409
  `apply_on_source_site` and the postings opt-in, GET with the candidate's `applications` array, feed envelope/scoping/status filter, withdraw (+ feed cursor, no Withdrawn stage
  422 on its own pipeline), another client's ids are 404 on every route, a shared person shows each client only its own, a recruiter's or career-site ticket is never visible,
  401/403, audit actors, no automation for an application or its withdrawal, Swagger documents the routes. `ArchitectureTests` gained the application service/models in the
  client-context checks, no automation dependency, and no DELETE route.
- `LimitsTests.cs` (46f): `CorrelationIdTests` (echo, generated, unsafe/overlong replaced, on 401/404/health/swagger/500), `RateLimitTests` (burst then 429 with `Retry-After` and the code, per client and shared by a
  client's tokens, upload window separate from the general bucket, health/swagger never limited, inactive client always 403, unbound token limited per token), `FailedAuthenticationLimiterTests` (only 401s count, valid token also
  refused while blocked, window does not extend, reopens after the window - `ManualTimeProvider`) + `FailedAuthenticationLimiterUnitTests`, `BodyLimitTests` (TestServer: declared Content-Length over 1 MB / 11 MB is 413 before auth), and
  `KestrelBodyLimitTests` on a REAL Kestrel (`KestrelIntegrationApiFactory` = `UseKestrel(0)`): declared and chunked JSON over 1 MB, chunked multipart over 11 MB, a 10 MB resume passes. `LimitsFactories.cs` holds `SmallLimitsFactory`
  (tiny `IntegrationLimits` and a manual clock) and the Kestrel factory; every test class has its own host, so its limiter state is its own. Tests that share a host and the "unknown" test address must not rely on a fresh failed-auth window
  (advance the clock).
- `OpenApiDocumentTests` (46f): `OutputApi` writes `src/Nullref.HireHub.IntegrationApi/openapi-v1.json` (Debug rewrites, Release fails when stale); the other tests check the Bearer scheme, error responses/headers per operation, parameter texts,
  a description on every property, no internal wording in the document, and that every example deserialises into and validates against its model. `ArchitectureTests` gained the rate-limit attribute test. Needs the
  `Nullref.Common.SwaggerGeneration` package reference. `ProbeController` has `/boom` (unhandled exception).
- Run: `dotnet test` (needs the NuGet feed like the other test projects). 157 tests, all passing as of 2026-09-30 (Debug, cloud workspace).

## Chunk 50b (2026-09-30)

`ChatNotificationsAreInertHere_BecauseNothingDrainsTheQueue` in `ArchitectureTests` proves the queue refuses posts in this host.

## ApiClient (2026-09-30)

- `ApiClientTests` (9): the generated client through the facade against the in-memory API: full round trip over all six clients (incl. resume `FileParameter`, withdraw), UTC cursor with a +14h offset, DI extension,
  401/422/404 as `ApiException` / `ApiException<IntegrationProblem>`, auth header on every client, facade one property per document tag, unique clear method names, no Nullref/NodaTime references. Uses the alias `Api`
  because the client's types share names with the server models.
- This project now references IntegrationApi and the ApiClient (which has no `Program`). `OpenApiDocumentTests.OutputApi` also regenerates `ApiClient/model.g.cs` (Debug and Release). 167 tests, all passing (Debug and Release).

## Batch-only writes (the routes of the 46c-46e bullets above were replaced)

The Integration API writes only through batch routes (`POST /users:batch`, `/users:deactivate|reactivate|invite`, `/jobs:batch`, `/candidates:batch|unlink|resumes`, `/applications:batch|withdraw`; a single item is a batch of one, always 200 with per-item results). Read the "PUT ..." / "DELETE ..." / "resume PUT" wording above as the corresponding batch item; the endpoint test classes were rewritten that way. What changed in the files that test the structure and the client:
- `ArchitectureTests`: the upload limiter is pinned to `CandidateController.ExecuteUploadResumeBatch`; "keyed by a string external id" skips `List` and every `*Batch` method of the user, candidate and application services; all batch/action/upload models are in the "no ClientId" list; `EveryWriteRoute_IsABatchPost_...` fails on any PUT, PATCH or DELETE and on a POST that does not end in `:batch`, `:unlink`, `:resumes`, `:withdraw`, `:deactivate`, `:reactivate` or `:invite`.
- `LimitsTests`: the 1 MB limit is shown on a non-batch JSON route (`POST /candidates:unlink`; `:deactivate`, `:reactivate`, `:invite`, `:withdraw` are a theory), the 8 MB limit on the four `:batch` routes (1.5 MB accepted while a non-batch route refuses), and the resume batch with `SmallResumeBatchFactory` / `SmallResumeBatchKestrelFactory` (`MaxBatchResumeBodyBytes` 15 MB): over the limit 413 for the whole request, a 10 MB file reaches the service (200, item `candidate_not_found`), a file over 10 MB fails only its own item (`payload_too_large`), a chunked over-limit body is 413 from Kestrel. `ResumeForms` builds the multipart (`externalIds` + `files`).
- `ApiClientTests`: round trip over the batch methods and `UploadResumesManyAsync`; users deactivate/reactivate/invite batches; the `UpsertManyAsync` helpers (users 100, candidates 250, resumes 20); the "authorization header on every client" guard only calls methods whose arguments are all strings or ids (a batch call needs a body); method names must not contain a colon.
- `ApiClientPostProcessor`: one rename rule per colon route (`Users:batchAsync` -> `UpsertBatchAsync`, `Users:deactivateAsync` -> `DeactivateBatchAsync`, `Candidates:resumesAsync` -> `UploadResumesAsync`, `Applications:withdrawAsync` -> `WithdrawBatchAsync`, ...) and `CandidatesAsync` -> `GetAsync` (the single GET on `/candidates/{externalId}` loses its verb). If `model.g.cs` does not compile after a regeneration, the generated name of a new route is missing here.
- `IntegrationSchemaFilter.Examples` holds only schemas that are in the document: the flattened `Batch*ItemModel` types (not the `Upsert*` base classes nothing references any more).

## Chunk 54a (2026-10-03, not compiled or run)

`AssignmentEndpointTests` (feed scope, owned-application filter, status filter, no rate fields), `OpenApiDocumentTests` tag list now includes "Assignment", `ArchitectureTests` lists the new service/models and has a read-only / no-rates test. `OpenApiDocumentTests` will fail against a stale `openapi-v1.json` until that is regenerated.
