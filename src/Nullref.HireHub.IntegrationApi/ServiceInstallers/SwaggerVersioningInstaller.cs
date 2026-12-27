using System.Reflection;
using Nullref.Common.SwaggerConfiguration;
using Nullref.HireHub.IntegrationApi.OpenApi;

namespace Nullref.HireHub.IntegrationApi.ServiceInstallers;

/// <summary>
/// Registers API versioning + Swagger for the IntegrationApi's OWN public OpenAPI document (it never
/// feeds the Angular client). Same shape as RestApi's installer, with its own title and the Chunk 46f
/// polish (<c>OpenApi/</c>: error responses, examples, descriptions, security scheme). The rate limits are
/// registered by <c>Limits/IntegrationRateLimitExtensions</c> from Program.cs, not here.
/// </summary>
public class SwaggerVersioningInstaller : IServiceInstaller
{
    public void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
        => InstallServices(services, configuration, assemblies);

    public void InstallServices(IServiceCollection services, IConfiguration configuration, params Assembly[] assemblies)
    {
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new Asp.Versioning.ApiVersion(1);
            options.AssumeDefaultVersionWhenUnspecified = true;
        }).AddApiExplorer(options =>
        {
            options.GroupNameFormat = "'v'VVV";
            options.SubstituteApiVersionInUrl = true;
        });

        services.AddEndpointsApiExplorer();

        services.Configure(new SwaggerInfo
        {
            Company = "Nullref",
            Title = "HireHub Integration API",
            Description = ApiDescription.ReplaceLineEndings("\n"),   // the document must not depend on the checkout's line endings
            AllowAuthorization = true,
            ApiVersion = "v1",
            AppVersion = AppVersionInfo.AssemblyInfoVersion,
            EnableAnnotationsForInheritance = true,
            EnableAnnotationsForPolymorphism = true,
            ForceDateTimeOffsetToUtc = true,
        });

        // Chunk 46f: the document is the public reference for a board's developers - error codes, examples, descriptions, the real security scheme.
        services.ConfigureSwaggerGen(options =>
        {
            options.OperationFilter<IntegrationOperationFilter>();
            options.SchemaFilter<IntegrationSchemaFilter>();
            options.DocumentFilter<IntegrationDocumentFilter>();
        });
    }

    private const string ApiDescription = """
Machine-to-machine API for job boards and third-party systems. Base URL: `https://integration.<domain>/api/v1`.

## Authentication
Send `Authorization: Bearer hh_...`, an API token created for your integration client in HireHub (Admin > Integrations). A missing, malformed, unknown, expired or revoked token is a bodiless `401`. A token that is not bound to a client can only call `GET /ping` (everything else is `403 token_not_bound_to_client`); a deactivated client gets `403 integration_client_inactive` everywhere. Revoking a token takes effect within 5 minutes and deactivating a client within 1 minute (each server caches them briefly). The API cannot be called from a browser (no CORS).

## What you can do
Push your company's **users** FIRST (they get a HireHub account and an email to choose a password, and can then manage the hiring pipeline in HireHub), then the **jobs** you own (which can name a recruiter and hiring team by your user ids), the **candidates** you know and their **applications** (which can name an assignee); read back **application status**, HireHub's public **postings** with their screener questions, and the **company** profile. You only ever see the data you pushed yourself, plus public postings. A person who applied through two boards is one HireHub candidate, but neither board sees the other's data.

## Conventions
- JSON, camelCase, enums as names, UTC ISO-8601 timestamps.
- **Your ids.** Every resource you push has your own `externalId` (1 to 100 characters from `A-Z a-z 0-9 . _ : -`, case-sensitive). Ids are scoped to your client.
- **Writes are batches.** There is no single-item `PUT` or `DELETE`: every write is a `POST` to `/{resource}:batch` (or an action such as `/users:deactivate`, `/candidates:unlink`, `/candidates:resumes`, `/applications:withdraw`), and one item is a batch of one. A batch is always answered `200` with one result per item, in the order sent: `Created`, `Updated`, `Ignored` (nothing to write: a stale `sourceUpdatedAt`, an application that already exists, or nothing to change) or `Failed` with an `error` (`code`, `status`, `message`). One failing item does not stop the others; an empty or oversized list is `422`. Sending the same request again is always safe.
- **Batch limits.** Users 100 items per request; candidates, jobs and applications 250; the action routes 250; resumes 20 files per request (`multipart/form-data`, repeated `externalIds` and `files`, paired by position). One request costs one rate-limit token however many items it holds.
- **Ordering.** A payload may carry `sourceUpdatedAt`. A write older than the stored one is ignored and answered `200` with `"applied": false`, so a late retry cannot roll newer data back.
- **Feeds.** `GET` list endpoints take `updatedSince` (inclusive), `page` (from 1) and `pageSize` (default 50, max 200) and return `{ items, page, pageSize, totalItems, hasMore, nextUpdatedSince }`. Poll with the returned `nextUpdatedSince` (every 5 minutes is plenty). Repeats are normal: be idempotent.

## Errors
Every error is an RFC 7807 problem (`application/json`) with a stable machine-readable `code`; match on `code`, never on the text. `401` has no body.

| Status | Codes |
|---|---|
| 403 | `token_not_bound_to_client`, `integration_client_inactive`, `postings_not_enabled`, `users_not_enabled`, `blocked` |
| 404 | `job_not_found`, `candidate_not_found`, `application_not_found`, `user_not_found` (another client's id looks exactly like an unknown one) |
| 409 | `email_belongs_to_another_candidate`, `duplicate_application`, `application_external_id_conflict`, `apply_on_source_site`, `email_belongs_to_non_integration_user`, `email_belongs_to_another_integration_user`, `email_cannot_change`, `user_is_privileged`, `user_disabled_in_hirehub` |
| 413 | `payload_too_large` |
| 422 | `validation_failed` (with `errors`), `compensation_required_for_posting`, `openings_required`, `no_withdrawn_stage`, `withdraw_blocked`, `role_not_mapped`, `role_not_allowed_for_integration`, `user_not_found`, `user_inactive` |
| 429 | `rate_limit_exceeded`, `too_many_failed_authentications` (both with `Retry-After`) |

## Limits
- **Rate:** 600 requests a minute per integration client (a burst of 100), shared by all of the client's tokens; the resume batch upload has its own limit of 60 requests a minute. Over the limit: `429` with `Retry-After` (seconds).
- **Failed authentications:** more than 60 a minute from one address are answered `429` for the rest of the minute, even with a valid token.
- **Body size:** 1 MB for JSON (8 MB on the `:batch` routes), 202 MB for a resume batch (up to 20 files of 10 MB each). Over: `413`. A single resume file over 10 MB fails only its own item (`payload_too_large`).

## Correlation
Send `X-Correlation-Id` (1 to 100 characters from `A-Z a-z 0-9 . _ : -`) to tag a call; it is returned on every response and written to HireHub's logs. Without one HireHub generates it. Quote it when you ask for support.
""";

    internal static class AppVersionInfo
    {
        public static string AssemblyInfoVersion =>
            typeof(AppVersionInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion?.Split('+').First() ?? "0";
    }
}
