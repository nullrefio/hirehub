# AGENTS.md — Nullref.HireHub.Hosting

Class library (`Microsoft.AspNetCore.App` framework reference, not a host) holding the web plumbing shared by the two API hosts,
`Nullref.HireHub.RestApi` and `Nullref.HireHub.IntegrationApi`. Created in Chunk 46a (`INTEGRATION-API-SPEC.md` section 3).

> Keep this file current (see `src/AGENTS.md`). Record progress in `ROADMAP.md`.

## Rule: extension methods, not `IServiceInstaller`s

Both hosts call `InstallServicesAllAssemblies`, which scans the assemblies they hand it and runs every installer it finds. An
installer in this library would therefore be picked up by whichever host scanned it, wanted or not. So everything here is a plain
extension method that each host's `Program.cs` calls explicitly. Do not add an `IServiceInstaller` to this project.

## Contents

| Folder | What |
|---|---|
| `Authentication/` | `ApiTokenAuthDefaults` (scheme name `"ApiToken"`), `ApiTokenClaimTypes` + `ApiTokenAuthenticationHandler` (opaque `Bearer hh_...` tokens validated by `IApiTokenValidationService`), `AddApiTokenAuthentication()` (registers ApiToken as the ONLY and default scheme, plus scoped `UserContextModel`/`IUserContextService`/`IApiTokenContextService` with `TryAdd`). RestApi must NOT call it |
| `Middleware/` | `ApiTokenContextMiddleware` + `UseApiTokenContext(prefix)`: under the prefix it authenticates the token (401 with no body on failure) and fills `IApiTokenContextService` and `IUserContextService.TenantId`; never sets `UserId`. Paths outside the prefix pass through. Place after `UseAuthentication` |
| `Exceptions/` | `NotFoundExceptionHandler` (`EntityNotFoundException`/`KeyNotFoundException` -> 404) and `ServiceExceptionHandler` (`ForbiddenException` -> 403, `RequestValidationException` -> 422 with field errors, `ConflictException` -> 409 with the ProblemDetails `code` extension). Bodies come from MVC's `ProblemDetailsFactory` |
| `Controllers/` | `DefaultApiResponses`: the ONE API convention type for every host (success + 401/403/404/422/429/default error responses per action-name prefix: Get, Create, Update, Upsert (200 or 201), Delete, Upload, Execute, Queue, ...Accepted). **Naming rule for IntegrationApi and MobileApi (every action starts with one of these, no `[ProducesResponseType]` on actions):** GET -> `Get...` (a list is `GetList...`), POST that creates -> `Create...` and returns 201 (`StatusCode(StatusCodes.Status201Created, ...)`, never `Ok`), PUT/PATCH replace -> `Update...`, create-or-replace -> `Upsert...`, DELETE -> `Delete...` (204), a command that returns a body -> `Execute...` (200), queued work -> `Queue...` (202), a 204 that is not a delete -> `UpdateNoReturn...`. The status an action really returns must equal the convention's for its prefix, because the generated clients throw on an undocumented status. All three hosts follow it and each has an architecture test (`EveryAction_IsNamedForTheDefaultApiResponsesConvention`) that calls `DefaultApiResponses.CheckControllerActions`. The Angular client is generated from path + HTTP method (no `operationId`), so renaming an action never renames an Angular function. A host opts in with `[assembly: ApiConventionType(typeof(DefaultApiResponses))]` in its Program.cs, and its controllers do NOT add `[ProducesResponseType]` per action (an action with its own attributes overrides the convention). `CheckControllerActions(assembly)` is the naming guard for an architecture test |
| `Exceptions/ValidationResponseModels.cs` | `ValidationResponseModel`, `UnprocessableEntityResponseModel`, `ErrorMessageResponseModel`: the documented error body types the convention points at (moved here from RestApi) |
| `DataContexts/` | `AddHireHubDataContexts(configuration, includeDemographic = true)`: Admin options singleton + scoped Admin context, per-tenant Tenant (and optionally Demographic) contexts built from a per-tenant options cache, and the `Func<Guid, DbContextOptions<TenantDataContext>>` factory. Throws on a missing `ConnectionString` |
| `Email/` | `AddHireHubEmailSender(configuration)`: `SesEmailSender` when `Email:FromAddress` is set, else `LoggingEmailSender` |

`ConflictException(code, message)` itself lives in `Nullref.HireHub.Services.Models` (services throw it; this library maps it).

## Notes and gotchas

- Tests swap the data contexts with `RemoveAll` in `ConfigureTestServices`; the registrations here stay as-is.
- `includeDemographic: false` exists but is not used: the IntegrationApi registers the demographic context too (owner decision
  2026-09-30, see `src/AGENTS.md` Chunk 46a). Keep the parameter for a host that truly must not have it.
- Verified only in the cloud workspace (Debug, .NET 10.0.401, in-memory databases). Not run against real Postgres.

## Chunk 46b additions (2026-09-30)

- `ApiTokenClaimTypes.IntegrationClient` (`hirehub_api_token_client`): `ApiTokenAuthenticationHandler` adds it only for a bound token, and
  `ApiTokenContextMiddleware` copies it into `IApiTokenContextService.IntegrationClientId` (null when absent). The IntegrationApi tests
  assert the exact claim set (5 claims for a bound token).
- `Exceptions/CodedProblemResponse.WriteAsync(...)`: the single writer of a ProblemDetails body with a `code` extension. Used by
  `ServiceExceptionHandler` for `ConflictException` (409) and the new `CodedForbiddenException` (403, `Services.Models`, next to
  `ConflictException`), and directly by the IntegrationApi's client middleware.
- Tested through the IntegrationApi test host (`ProbeController` `/forbidden`, `/conflict`), not in a project of its own.

## Chunk 46c additions (2026-09-30)

`ServiceExceptionHandler`: `CodedNotFoundException` -> 404 and `CodedUnprocessableException` -> 422 (both from `Services.Models`, both with a `code`);
`RequestValidationException`'s 422 now carries `Extensions["code"] = "validation_failed"` (`ServiceExceptionHandler.ValidationFailedCode`) on both hosts.
Covered by the IntegrationApi endpoint tests.

## Chunk 46e

`ConflictException` may carry extension members (`Extensions`); `ServiceExceptionHandler` copies them into the 409 ProblemDetails next to `code` (`CodedProblemResponse` builds the body),
e.g. `existingApplicationId` for `duplicate_application`.

## Chunk 46f

`ServiceExceptionHandler` maps Kestrel's "request body too large" (`BadHttpRequestException` with status 413, also when wrapped in inner exceptions; `ServiceExceptionHandler.IsRequestBodyTooLarge`) to 413 with the code
`payload_too_large` (`PayloadTooLargeCode`), so the IntegrationApi's 1 MB / 10 MB limits answer with the same ProblemDetails as its own checks. `CodedProblemResponse` now fills the reason phrase as `title` when MVC's factory has none
(429 has none). Covered by the IntegrationApi tests (`KestrelBodyLimitTests`, `RateLimitTests`); RestApi gets the 413 mapping too, unchanged otherwise.

## Chunk 50b -- Hosting/Chat (2026-09-30)

`AddHireHubChat(services, configuration)` registers the named HTTP client `chat-webhooks` (10 s timeout, `AllowAutoRedirect=false`, `RemoveAllLoggers()` because the URL path is the secret and appsettings logs `System.Net.Http.HttpClient` at Information; the repo's first `IHttpClientFactory` use), `ChatWebhookSender` (classifies responses; redirects are permanent failures; only a short plain error code from the body is kept), `DataProtectionSecretProtector` (purpose `Nullref.HireHub.ChatWebhookUrl.v1` plus the tenant id; returns null when it cannot decrypt) and ASP.NET Data Protection (application name `Nullref.HireHub`; `DataProtection:KeysPath` persists the key ring to disk, without it keys are per-process and stored webhook URLs stop decrypting after a restart). Both hosts call it because the scanned Services.Core chat services need `ISecretProtector` to resolve.

## M2 -- staff pieces moved here (2026-10-01)

From RestApi: `Middleware/{UserFederation,TenantIdContext,UserContext,CandidateContext}Middleware`, `Attributes/HasPermissionAttribute.cs` (`HasPermission`, `HasPermissionSkipValidate`, `HasJobPermission`, `HasJobListPermission`; `HasAudited` stays in RestApi) and `Authentication/JwtValidationParametersFactory` (+ `CandidateAuthDefaults`, Development signing keys). New `[RequireStaffContext]` (401 unless a federated user and tenant are present). M3: `[RequireSignedInParty]` (staff context or candidate context) with `SharedCandidateContextMiddleware` / `UseSharedCandidateContext(prefixes)` (fills the candidate context for a valid candidate token on shared routes, never answers 401), and `BackgroundServices/CandidateLinkBackgroundService` (moved from RestApi; both hosts register it). `UseUserFederation(params string[])` overrides the anonymous path segments (default `/api/v1/auth`, `/swagger`, `/favicon.ico`); MobileApi passes only swagger and favicon.

## M5 -- Hosting/Push (2026-10-01)

`IPushSender.Send(PushMessage, ct) -> PushSendOutcome` (Sent / InvalidToken / TransientFailure / PermanentFailure); `PushMessage` carries token, generic title and body, a data block of only `type`, `route`, `tenantSlug`, and the APNs badge. `FcmPushSender` uses FirebaseAdmin 3.7.0 (FCM HTTP v1; app created lazily under the name `hirehub-push` from `Firebase:ServiceAccountJson`; UNREGISTERED, INVALID_ARGUMENT and SENDER_ID_MISMATCH map to InvalidToken, UNAVAILABLE/INTERNAL/QUOTA to TransientFailure; never logs the token or text). `LoggingPushSender` is the fake used when no JSON is configured and in tests (records `Sent`, `Outcome`/`OutcomeFor` script the answer). `AddHireHubPush(configuration)` registers one of them as a singleton; call it only in the host that sends (RestApi). MobileApi must not.

## Distributed lock (2026-10-11)

`DistributedLock/PostgresDistributedLockService` implements `IDistributedLockService` with session-level `pg_try_advisory_lock` on one dedicated, unpooled `NpgsqlConnection` per lease (`Pooling=false`). The key is `KeyFor(name)`: first 8 bytes of SHA-256, big-endian int64. Dispose unlocks explicitly, then closes the connection. Registered as a singleton by `AddHireHubDistributedLock` (called in RestApi `Program.cs`). Not exercised against a real Postgres yet.
