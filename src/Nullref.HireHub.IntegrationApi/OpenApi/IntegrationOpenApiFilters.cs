using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Nullref.HireHub.IntegrationApi.OpenApi;

/// <summary>
/// Polishes the IntegrationApi's public OpenAPI document (Chunk 46f): documents the error responses every operation can return with
/// their stable codes, the <c>X-Correlation-Id</c> header both ways and the 429 <c>Retry-After</c>, describes the path and query parameters,
/// camel-cases the query parameter names the model binder would otherwise show PascalCase, and hides the query model's computed
/// <c>UpdatedSinceUtc</c>. The codes listed per controller are the ones the services throw (INTEGRATION-API-SPEC.md 6.7).
/// </summary>
public sealed class IntegrationOperationFilter : IOperationFilter
{
    private const string ProblemJson = "application/json";

    private static readonly Dictionary<string, string> ParameterDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["externalId"] = "Your own id for this resource: 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'. Compared case-sensitively.",
        ["id"] = "HireHub's id (a GUID) of the posting, as returned by GET /postings.",
        ["updatedSince"] = "Change feed cursor: only items changed at or after this UTC time (inclusive). Pass the previous page's nextUpdatedSince. Optional.",
        ["page"] = "1-based page number. Default 1.",
        ["pageSize"] = "Items per page, 1 to 200. Default 50. A larger value is rejected with 422, not clamped.",
        ["status"] = "Only items in this status.",
        ["isActive"] = "true returns only active accounts, false only inactive ones; leave it out for both.",
        ["jobExternalId"] = "Only applications for the job you know as this id.",
    };

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var controller = context.ApiDescription.ActionDescriptor.RouteValues.TryGetValue("controller", out var name) ? name ?? string.Empty : string.Empty;
        var hasBody = operation.RequestBody != null;
        var hasQuery = operation.Parameters.Any(x => x.In == ParameterLocation.Query);

        // The resume upload is multipart/form-data only: the controller-wide JSON media type must not be documented next to it (a generated client
        // would otherwise pick the JSON body and send the file as a JSON string instead of a FileParameter).
        if (hasBody && operation.RequestBody!.Content.ContainsKey("multipart/form-data"))
            operation.RequestBody.Content.Remove(ProblemJson);

        // Parameters: camelCase names, drop the computed one, add descriptions and the external id pattern.
        foreach (var computed in operation.Parameters.Where(x => x.Name == "UpdatedSinceUtc").ToList())
            operation.Parameters.Remove(computed);
        foreach (var parameter in operation.Parameters)
        {
            if (parameter.In == ParameterLocation.Query && parameter.Name.Length > 0 && char.IsUpper(parameter.Name[0]))
                parameter.Name = char.ToLowerInvariant(parameter.Name[0]) + parameter.Name[1..];
            if (ParameterDescriptions.TryGetValue(parameter.Name, out var description))
                parameter.Description = description;
            if (parameter.In == ParameterLocation.Path && parameter.Name == "externalId")
            {
                parameter.Schema.MinLength = 1;
                parameter.Schema.MaxLength = 100;
                parameter.Schema.Pattern = "^[A-Za-z0-9._:-]{1,100}$";
            }
        }

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-Correlation-Id",
            In = ParameterLocation.Header,
            Required = false,
            Description = "Optional. Your own id for this call (1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'); it is echoed on the response and written to HireHub's logs. Anything else is replaced by a generated id.",
            Schema = new OpenApiSchema { Type = "string", MinLength = 1, MaxLength = 100 },
        });

        // Error responses (the ProblemDetails shape with a stable code).
        Ensure(operation, context, "401", "The API token is missing, malformed, unknown, expired or revoked. The body is empty. (Repeated failures from one address are answered 429 too_many_failed_authentications.)", problem: false);
        Ensure(operation, context, "403", Forbidden(controller));
        if (hasBody)
            Ensure(operation, context, "413", "The request body is over the limit: 1 MB for JSON (8 MB on the :batch routes), 202 MB for the resume batch POST /candidates:resumes (up to 20 files of 10 MB). Code: payload_too_large. A single resume file over 10 MB inside a resume batch is not this response: it fails only its own item with the same code.");
        if (hasBody || hasQuery)
            Ensure(operation, context, "422", Unprocessable(controller));
        Ensure(operation, context, "429", "Rate limit reached for your integration client. Wait for the number of seconds in the Retry-After header. Code: rate_limit_exceeded.", retryAfter: true);

        if (operation.Responses.ContainsKey("404"))
            Ensure(operation, context, "404", NotFound(controller));
        if (operation.Responses.ContainsKey("409"))
            Ensure(operation, context, "409", Conflict(controller));

        foreach (var response in operation.Responses.Values)
        {
            response.Headers["X-Correlation-Id"] = new OpenApiHeader
            {
                Description = "The correlation id of the call: yours if you sent a valid one, else generated. Quote it in support requests.",
                Schema = new OpenApiSchema { Type = "string" },
            };
        }
    }

    private static void Ensure(OpenApiOperation operation, OperationFilterContext context, string status, string description, bool problem = true, bool retryAfter = false)
    {
        if (!operation.Responses.TryGetValue(status, out var response))
        {
            response = new OpenApiResponse();
            operation.Responses[status] = response;
        }

        response.Description = description;
        response.Content.Clear();
        if (problem)
        {
            response.Content[ProblemJson] = new OpenApiMediaType
            {
                Schema = context.SchemaGenerator.GenerateSchema(typeof(IntegrationProblem), context.SchemaRepository),
            };
        }

        if (retryAfter)
        {
            response.Headers["Retry-After"] = new OpenApiHeader
            {
                Description = "Seconds to wait before retrying.",
                Schema = new OpenApiSchema { Type = "integer", Format = "int32" },
            };
        }
    }

    private static string Forbidden(string controller)
    {
        var codes = new List<string> { "token_not_bound_to_client (the token was created without an integration client; only GET /ping works)", "integration_client_inactive (the client is deactivated)" };
        if (controller is "Posting")
            codes.Add("postings_not_enabled (the client has not been enabled to read postings)");
        if (controller is "User")
            codes.Add("users_not_enabled (a HireHub administrator has not enabled user management for the client)");
        if (controller is "Application")
            codes.AddRange(["blocked (the candidate's email or email domain is on the tenant's spam blocklist)", "postings_not_enabled (a postingId application needs the postings opt-in)"]);
        return "Refused. Code: " + string.Join("; ", codes) + ".";
    }

    private static string NotFound(string controller) => controller switch
    {
        "Job" => "No job with that id under your client. Code: job_not_found. Another client's job and an unknown id look identical.",
        "Candidate" => "No candidate with that id under your client. Code: candidate_not_found. Another client's candidate and an unknown id look identical.",
        "Posting" => "No publicly visible posting with that id. Code: job_not_found. Unknown, unposted, closed and confidential jobs look identical.",
        "Application" => "Code: application_not_found (no application with that id under your client; another client's looks identical), job_not_found (no such job or posting) or candidate_not_found (candidateExternalId is not known to your client).",
        "User" => "No user with that id under your client. Code: user_not_found. Another client's user, a HireHub-only user and an unknown id look identical.",
        _ => "Not found.",
    };

    private static string Conflict(string controller) => controller switch
    {
        "Candidate" => "Code: email_belongs_to_another_candidate (the new email is already another candidate's in HireHub; nothing was changed).",
        "Application" => "Code: duplicate_application (the candidate already has a live application for the job; existingApplicationId names it only when it is yours), application_external_id_conflict (that application id was already used for another candidate or job) or apply_on_source_site (the posting belongs to another client's own site).",
        "User" => "Code: email_belongs_to_non_integration_user (the email is already a HireHub user nobody linked to a client; nothing was changed), email_belongs_to_another_integration_user (the email belongs to a user an integration manages under another id), email_cannot_change (the email of an existing user cannot be changed), user_is_privileged (an administrator is never linked, changed or deactivated by an integration), user_disabled_in_hirehub (an administrator disabled the account; only they can switch it back on), user_inactive (the user is deactivated) or invites_disabled (invitation emails are off for your client).",
        _ => "Conflict.",
    };

    private static string Unprocessable(string controller)
    {
        var extra = controller switch
        {
            "Job" => "; compensation_required_for_posting (the company requires a pay range before a job is posted); openings_required (the company requires an opening before a new job goes Open); user_not_found or user_inactive (externalRecruiterUserId or externalActors names a user you never pushed, or a deactivated one)",
            "Application" => "; no_withdrawn_stage (the job's pipeline has no Withdrawn stage); withdraw_blocked (a pipeline rule refuses the move); user_not_found or user_inactive (externalAssigneeUserId names a user you never pushed, or a deactivated one)",
            "User" => "; role_not_mapped (an external role has no HireHub role mapped for your client); role_not_allowed_for_integration (the mapped role carries administrative permissions, which an integration can never grant); duplicate_in_batch (batch items only)",
            _ => string.Empty,
        };
        return "The request is well-formed but not acceptable. Code: validation_failed (with an errors member: field to messages)" + extra + ".";
    }
}

/// <summary>Document-level polish (Chunk 46f): an accurate <c>ApiToken</c> bearer security scheme in place of the Nullref library's JWT-worded
/// apiKey one, no placeholder license, tag descriptions, and no leftover unreferenced <c>ProblemDetails</c> schema.</summary>
public sealed class IntegrationDocumentFilter : IDocumentFilter
{
    public const string SecuritySchemeName = "ApiToken";

    private static readonly (string Name, string Description)[] Tags =
    [
        ("Ping", "Check that a token works and which integration client it acts as. The only route a token that is not yet bound to a client may call."),
        ("Company", "The company's public profile, for \"Posted by ...\" branding."),
        ("Job", "Jobs YOUR system owns. You create and replace them with POST /jobs:batch (one job is a batch of one; each job gets its own result); HireHub keeps the pipeline and the hiring workflow. There is no DELETE: end a job with status Cancelled or Closed."),
        ("Posting", "Read-only: the jobs HireHub itself publishes (and yours, while visible), with their screener questions, so your site can list them. Needs the postings opt-in on your client."),
        ("Candidate", "People your system knows. You write them in batches (POST /candidates:batch), upload their resumes in batches of up to 20 (POST /candidates:resumes) and unlink them in batches (POST /candidates:unlink). HireHub matches them by email; each client sees only what it sent itself."),
        ("User", "The staff users of YOUR company who manage the hiring pipeline in HireHub. Push them FIRST (before jobs, candidates and applications): each gets a HireHub account and an email to choose a password. You write users with POST /users:batch and change their state with POST /users:deactivate, /users:reactivate and /users:invite (one user is a batch of one); deactivating never deletes. Needs the user-management opt-in on your client."),
        ("Application", "A candidate applying to a job, and where it stands. Create-once with POST /applications:batch, poll the feed for status changes, withdraw with POST /applications:withdraw when the candidate withdraws on your site."),
        ("Assignment", "Read-only: where each of your hired candidates is placed and for how long (start and end date, Scheduled, Active, Completed, EndedEarly or Cancelled). HireHub creates a placement when your application reaches a Hired stage and recruiters keep it current; poll GET /assignments for changes. Never carries pay or bill rates."),
    ];

    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        document.Info.License = null;
        document.Info.Contact = new OpenApiContact { Name = "Nullref HireHub" };

        document.Components.SecuritySchemes.Clear();
        document.Components.SecuritySchemes[SecuritySchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "hh_ API token",
            Description = "An API token created for an integration client in HireHub (Admin > Integrations). Send it as `Authorization: Bearer hh_...`. It is shown once, when it is created.",
        };
        document.SecurityRequirements.Clear();
        document.SecurityRequirements.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = SecuritySchemeName } }] = [],
        });

        document.Tags = Tags.Select(x => new OpenApiTag { Name = x.Name, Description = x.Description }).ToList();

        if (!JsonContains(document, "#/components/schemas/ProblemDetails"))
            document.Components.Schemas.Remove("ProblemDetails");
    }

    private static bool JsonContains(OpenApiDocument document, string reference)
    {
        using var writer = new StringWriter();
        document.SerializeAsV3(new Microsoft.OpenApi.Writers.OpenApiJsonWriter(writer));
        return writer.ToString().Contains($"\"$ref\": \"{reference}\"", StringComparison.Ordinal);
    }
}
