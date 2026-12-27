# Nullref.HireHub.IntegrationApi.ApiClient

Typed C# client for the **HireHub Integration API**: push your jobs, candidates and applications into HireHub, read back application status, HireHub's public postings and the company profile. No hand-written HTTP or DTOs: the client is generated from the API's own OpenAPI document (`openapi-v1.json`), so it cannot drift from the API.

## Install

```
dotnet add package Nullref.HireHub.IntegrationApi.ApiClient
```

Targets `net10.0`. Runtime dependencies: `System.ComponentModel.Annotations`, `Microsoft.Extensions.Http` (only used by the DI extension). Nothing from HireHub itself.

## Get going

You need two things: the **base URL** (the host only; the API's paths already carry `/api/v1`) and an **API token** (`hh_...`) created for your integration client in HireHub under Admin > Integrations.

| Environment | Base URL |
|---|---|
| Production | `https://integration.hirehub.cc` |
| Local development | `http://localhost:56190` |

```csharp
using Nullref.HireHub.IntegrationApi.ApiClient;

using var hirehub = new HireHubIntegrationClient(new Uri("https://integration.hirehub.cc"), apiToken);

var me = await hirehub.Ping.PingAsync(null);                       // who am I? (null = no X-Correlation-Id)
// Every write is a batch (a single job is a batch of one); each item gets its own result.
var result = await hirehub.Jobs.UpsertBatchAsync(null, new BatchUpsertIntegrationJobsModel { Items = [new BatchIntegrationJobItemModel { ExternalId = "my-job-42", Title = "Travel PT" /* ... */ }] });
var job = result.Items.Single().Job;
var same = await hirehub.Jobs.GetAsync("my-job-42", null);
var page = await hirehub.Applications.ListAsync(status: null, updatedSince: lastCursor, page: 1, pageSize: 50, x_Correlation_Id: null);
```

`HireHubIntegrationClient` has one property per API tag: `Ping`, `Company`, `Jobs`, `Postings`, `Candidates`, `Users`, `Applications` (the generated `IPingClient`, `IJobClient`, ...). They are interfaces, so your own tests can fake them; `IHireHubIntegrationClient` is the interface of the whole facade.

### With dependency injection

```csharp
services.AddHireHubIntegrationClient(o =>
{
    o.BaseUrl = new Uri(configuration["HireHub:Url"]);
    o.ApiToken = configuration["HireHub:Token"];
});

// then inject IHireHubIntegrationClient (or HireHubIntegrationClient)
```

It uses `IHttpClientFactory` (named client `HireHubIntegrationClientOptions.HttpClientName`), so connections are pooled; the call returns the `IHttpClientBuilder` for your own handlers (for example a Polly retry policy).

## Methods

Writes are **batch-only**: there is no single-item PUT or DELETE (a single item is a batch of one), and every write answers `200` with one result per item. Methods that read take the resource id; every method takes an optional `x_Correlation_Id` (pass `null`, or your own id: it is echoed on the response and written to HireHub's logs, quote it in support requests; for the batch methods it comes first, before the body); each also has an overload with a `CancellationToken`.

| Client | Methods |
|---|---|
| `Ping` | `PingAsync` |
| `Company` | `GetAsync` |
| `Jobs` | `UpsertBatchAsync` (up to 250 jobs), `UpsertManyAsync` (any number, see below), `GetAsync(externalId, ...)`, `ListAsync(status, updatedSince, page, pageSize, ...)` |
| `Postings` | `ListAsync(updatedSince, page, pageSize, ...)`, `GetAsync(id, ...)`, `GetQuestionsAsync(id, ...)` |
| `Users` | `UpsertBatchAsync` (up to 100 users), `UpsertManyAsync` (any number), `GetAsync`, `ListAsync`, `DeactivateBatchAsync`, `ReactivateBatchAsync`, `InviteBatchAsync` (the three take up to 250 users named by external id). Push your users FIRST, then jobs, candidates and applications (they may refer to users by id: `externalRecruiterUserId`, `externalActors`, `externalAssigneeUserId`) |
| `Candidates` | `UpsertBatchAsync` (up to 250 candidates), `UpsertManyAsync` (any number), `GetAsync`, `UnlinkBatchAsync` (up to 250), `UploadResumesAsync(externalIds, files)` (up to 20 resumes), `UploadResumesManyAsync` (any number, see below) |
| `Applications` | `UpsertBatchAsync` (up to 250 applications), `UpsertManyAsync` (any number, see below), `GetAsync`, `ListAsync(status, updatedSince, page, pageSize, ...)`, `WithdrawBatchAsync` (up to 250) |

Timestamps are `DateTimeOffset` (UTC on the wire), dates are `DateOnly`; the `updatedSince` cursor is always sent as UTC.

Resume upload (PDF, DOC or DOCX, at most 10 MB each; the latest upload wins; up to 20 resumes per request, sent as one `multipart/form-data` body of repeated `externalIds` and `files` fields paired by position). `UploadResumesManyAsync` takes any number of `CandidateResumeFile`s (candidate id, stream or bytes, file name) and sends them 20 at a time:

```csharp
var result = await hirehub.Candidates.UploadResumesManyAsync(
[
    new CandidateResumeFile("cand-7", File.ReadAllBytes("resume.pdf"), "resume.pdf"),
    new CandidateResumeFile("cand-8", stream, "cv.docx"),
]);
foreach (var failed in result.Items.Where(x => x.Status == IntegrationBatchItemStatusConstants.Failed))
    Console.WriteLine($"{failed.ExternalId}: {failed.Error.Code}");   // candidate_not_found, payload_too_large (a file over 10 MB), ...

// or one request by hand:
await using var file = File.OpenRead("resume.pdf");
await hirehub.Candidates.UploadResumesAsync(x_Correlation_Id: null, externalIds: ["cand-7"], files: [new FileParameter(file, "resume.pdf", "application/pdf")]);
```

## Pushing many jobs

Never send thousands of jobs one request at a time: that costs one request and a dozen queries per job. `POST /jobs:batch` applies up to 250 jobs per call (8 MB body at most), read and written together. `UpsertManyAsync` does the splitting for you (sequential batches, honours the `CancellationToken`) and returns one combined result in the order sent:

```csharp
var items = boardJobs.Select(j => new BatchIntegrationJobItemModel { ExternalId = j.Id, Title = j.Title, Status = IntegrationJobStatusConstants.Open /* ... */ });
var result = await hirehub.Jobs.UpsertManyAsync(items, cancellationToken: ct);   // 30,000 jobs = 120 requests
Console.WriteLine($"{result.Succeeded} ok, {result.Failed} failed");
foreach (var failed in result.Items.Where(x => x.Status == IntegrationBatchItemStatusConstants.Failed))
    Console.WriteLine($"{failed.ExternalId}: {failed.Error.Code} {failed.Error.Message}");
```

- A batch is always answered `200`; each item has its own `Status` (`Created`, `Updated`, `Ignored` for a stale `sourceUpdatedAt`, or `Failed` with a code such as `validation_failed`, plus `duplicate_in_batch` for a repeated `ExternalId` in one batch). One bad job does not stop the others.
- A request that fails as a whole (`429`, `5xx`, `422` for an empty or oversized batch) throws `ApiException`; earlier batches are already saved and pushing again is safe. One batch request costs one rate-limit token however many jobs it holds.
- Push your users first (jobs refer to them), keep `ExternalId` unique within a call, and send the changes only (use `sourceUpdatedAt`) after the first full push.

## Pushing many applications

`POST /applications:batch` submits up to 250 applications per call (8 MB body at most), each create-once under its own `ExternalId`. `Applications.UpsertManyAsync` splits any number into sequential batches and returns one combined result in the order sent:

```csharp
var items = boardApplications.Select(a => new BatchIntegrationApplicationItemModel { ExternalId = a.Id, JobExternalId = a.JobId, CandidateExternalId = a.CandidateId /* ... */ });
var result = await hirehub.Applications.UpsertManyAsync(items, cancellationToken: ct);
Console.WriteLine($"{result.Succeeded} ok, {result.Failed} failed");
```

- A batch is always answered `200`; each item has its own `Status` (`Created`, `Ignored` for a replay of an earlier submission, or `Failed` with a code such as `job_not_found` or `duplicate_application`). One bad application does not stop the others. A request that fails as a whole (`429`, `5xx`, `422` for an empty or oversized batch) throws `ApiException`; earlier batches are already saved and pushing again is safe.
- Inline candidates are shared by the items of the same batch. Push your jobs and candidates first.
- A mass import from one email domain may set soft integrity flags on the tickets; they only flag, they never reject.

## Pushing many users and candidates

The same helpers exist for the other batch writes: `Users.UpsertManyAsync` (batches of at most 100 users) and `Candidates.UpsertManyAsync` (batches of at most 250 candidates). Each returns one combined result in the order sent. The state changes are plain batch calls: `Users.DeactivateBatchAsync` / `ReactivateBatchAsync` / `InviteBatchAsync` and `Candidates.UnlinkBatchAsync` take up to 250 items named by external id; an item with nothing to change (a user already inactive, say) comes back `Ignored`.

## Conventions worth knowing

- **Your ids.** Every resource you push has your own `externalId` (1 to 100 characters from `A-Z a-z 0-9 . _ : -`, case-sensitive), scoped to your client.
- **Writes are batches.** `POST /{resource}:batch` creates or updates every item (`Created` or `Updated` in its result) and always answers 200; sending the same call again is always safe. There is no single-item PUT or DELETE. A payload older than the stored `sourceUpdatedAt` is ignored and answered `applied: false`.
- **Change feeds.** List calls return `{ items, page, pageSize, totalItems, hasMore, nextUpdatedSince }`. Poll with the returned `nextUpdatedSince` as `updatedSince` (every 5 minutes is plenty); repeats are normal, so be idempotent.
- The full contract (fields, examples, error codes) is the API's OpenAPI document; every model property is documented in the generated XML comments.

## Errors

Non-success answers throw `ApiException` (`StatusCode`, `Response`, `Headers`); the ones with a body throw `ApiException<IntegrationProblem>`, whose `Result.Code` is a stable machine-readable code. Match on the code, never on the text.

```csharp
try
{
    await hirehub.Jobs.UpsertBatchAsync(null, batch);
}
catch (ApiException<IntegrationProblem> e) when (e.StatusCode == 422)
{
    Console.WriteLine($"{e.Result.Code}: {e.Result.Detail}");   // validation_failed: an empty or oversized batch (a bad ITEM does not throw: see its Status and Error)
}
catch (ApiException e) when (e.StatusCode == 401)
{
    // missing, malformed, unknown, expired or revoked token (the body is empty)
}
```

| Status | Codes |
|---|---|
| 401 | (no body) bad token |
| 403 | `token_not_bound_to_client`, `integration_client_inactive`, `postings_not_enabled`, `blocked` |
| 404 | `job_not_found`, `candidate_not_found`, `application_not_found`, `user_not_found` |
| 409 | `email_belongs_to_another_candidate`, `duplicate_application`, `application_external_id_conflict`, `apply_on_source_site`, `email_belongs_to_non_integration_user`, `email_belongs_to_another_integration_user`, `email_cannot_change`, `user_disabled_in_hirehub`, `user_is_privileged` |
| 413 | `payload_too_large` |
| 422 | `validation_failed`, `compensation_required_for_posting`, `openings_required`, `no_withdrawn_stage`, `withdraw_blocked` |
| 429 | `rate_limit_exceeded`, `too_many_failed_authentications` (both with `Retry-After`) |

## Limits

- **Rate:** 600 requests a minute per integration client (burst of 100), shared by all of its tokens; the resume upload has its own limit of 60 requests a minute (one request of up to 20 resumes uses one permit). Over the limit the API answers `429` with a `Retry-After` header (seconds); the client does not retry for you (`ApiException.Headers["Retry-After"]`).
- **Body size:** 1 MB for JSON (8 MB on the `:batch` routes), 202 MB for a resume batch (up to 20 files of at most 10 MB); over that is `413`. A single file over 10 MB inside a resume batch fails only its own item (`payload_too_large`).
- **Batch sizes:** users 100 per `:batch`; candidates, jobs and applications 250 per `:batch`; 250 items per `:deactivate`, `:reactivate`, `:invite`, `:unlink` and `:withdraw`; 20 resumes per `:resumes`. An empty or oversized list is `422`.

## For maintainers: regenerating the client

`model.g.cs` is generated and committed: never edit it by hand. It is produced from `src/Nullref.HireHub.IntegrationApi/openapi-v1.json` by `OpenApiDocumentTests.OutputApi` in `Nullref.HireHub.IntegrationApi.Tests` (Nullref's `ClientGenerator`, plus the post-processing in `ApiClientPostProcessor.cs` there: BCL date types and method names). Run those tests in **Debug** after changing the API and commit the regenerated `openapi-v1.json` and `model.g.cs`; a Release build fails when they are stale. Hand-written parts: `ClientBase.cs` (auth header, one partial per generated client), `HireHubIntegrationClient.cs`, `IHireHubIntegrationClient.cs`, `HireHubIntegrationClientOptions.cs`, `ServiceCollectionExtensions.cs`. Building the project produces the `.nupkg` and copies it to the local Nullref feed (`Directory.Build.props` / `.targets` in this folder).
