using System.Text.Json;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Nullref.HireHub.IntegrationApi.OpenApi;

/// <summary>
/// Adds a description and an example to the model schemas of the public OpenAPI document (Chunk 46f). Property descriptions are
/// <c>[System.ComponentModel.Description]</c> attributes on the models themselves: that is the only way the Nullref Swagger library keeps them (its
/// schema filter stamps every property with the attribute's text, or an empty string, after ours has run), and the models' XML comments carry
/// internal notes (chunk numbers, decisions) that do not belong in a public document, so XML documentation is not switched on. A test checks
/// that every example is accepted by the model it documents (it deserialises, validates and names only members that exist), so an example
/// cannot drift from the code.
/// </summary>
public sealed class IntegrationSchemaFilter : ISchemaFilter
{
    /// <summary>Type name to example JSON (camelCase, enums by name), as it appears on the wire.</summary>
    public static readonly IReadOnlyDictionary<string, string> Examples = new Dictionary<string, string>
    {
        ["IntegrationJobModel"] = """
            {
              "id": "6b0e3c1a-52d4-4c53-9d3e-0a3f2f7a1b10",
              "externalId": "4821",
              "title": "Travel Physical Therapist",
              "summary": "13-week outpatient ortho contract",
              "location": "Austin, TX",
              "specialty": "Outpatient Orthopedics",
              "facility": "St. David's Medical Center",
              "employmentType": "Travel",
              "startDate": "2026-11-02",
              "durationWeeks": 13,
              "shift": "Days, 4x10",
              "compensation": { "min": 2100, "max": 2400, "currency": "USD", "period": "Weekly" },
              "status": "Open",
              "externalUrl": "https://board.example/jobs/4821",
              "sourceUpdatedAt": "2026-09-29T14:02:11Z",
              "isPosted": true,
              "postedAt": "2026-09-29T14:02:12Z",
              "careerSiteUrl": "https://careers.example/careers/acme/jobs/6b0e3c1a-52d4-4c53-9d3e-0a3f2f7a1b10",
              "applicationCount": 3,
              "createdAt": "2026-09-29T14:02:12Z",
              "updatedAt": "2026-09-29T14:02:12Z",
              "applied": true,
              "created": true
            }
            """,
        ["IntegrationCandidateModel"] = """
            {
              "candidateId": "0d5b1f52-8c9e-4a51-b7a4-7f0c6f1e2a33",
              "externalId": "c-99812",
              "firstName": "Dana",
              "lastName": "Reyes",
              "email": "dana@example.com",
              "phone": "+15125550100",
              "matchedExisting": false,
              "created": true,
              "applied": true,
              "hasResume": false,
              "resumeFileName": null,
              "updatedAt": "2026-09-29T14:02:12Z"
            }
            """,
        ["BatchUpsertIntegrationCandidatesModel"] = """
            {
              "items": [
                { "externalId": "c-99812", "firstName": "Dana", "lastName": "Reyes", "email": "dana@example.com", "phone": "+15125550100", "sourceUpdatedAt": "2026-09-29T14:02:11Z" },
                { "externalId": "c-99813", "firstName": "Sam", "lastName": "Ortiz", "email": "sam.ortiz@example.com" }
              ]
            }
            """,
        ["BatchIntegrationCandidateItemModel"] = """
            {
              "externalId": "c-99812",
              "firstName": "Dana",
              "lastName": "Reyes",
              "email": "dana@example.com",
              "phone": "+15125550100",
              "sourceUpdatedAt": "2026-09-29T14:02:11Z"
            }
            """,
        ["IntegrationCandidateActionBatchModel"] = """
            {
              "items": [ { "externalId": "c-99812" }, { "externalId": "c-99813" } ]
            }
            """,
        ["IntegrationCandidateActionItemModel"] = """
            { "externalId": "c-99812" }
            """,
        ["IntegrationCandidateBatchResultModel"] = """
            {
              "items": [
                {
                  "externalId": "c-99812",
                  "status": "Created",
                  "candidate": { "candidateId": "0d5b1f52-8c9e-4a51-b7a4-7f0c6f1e2a33", "externalId": "c-99812", "firstName": "Dana", "lastName": "Reyes", "email": "dana@example.com", "phone": "+15125550100", "matchedExisting": false, "created": true, "applied": true, "hasResume": false, "resumeFileName": null, "updatedAt": "2026-09-29T14:02:12Z" }
                },
                {
                  "externalId": "c-99813",
                  "status": "Failed",
                  "error": { "code": "email_belongs_to_another_candidate", "status": 409, "message": "This email address already belongs to another candidate." }
                }
              ],
              "succeeded": 1,
              "failed": 1
            }
            """,
        ["IntegrationCandidateBatchItemResultModel"] = """
            {
              "externalId": "c-99813",
              "status": "Failed",
              "error": { "code": "candidate_not_found", "status": 404, "message": "No candidate was found for this external id." }
            }
            """,
        ["IntegrationApplicationModel"] = """
            {
              "id": "9a4c7a20-3e17-4e0f-8f4e-5f0a1c2b3d44",
              "externalId": "a-5531",
              "candidateExternalId": "c-99812",
              "jobExternalId": "4821",
              "postingId": null,
              "status": "InReview",
              "stageLabel": "Application review",
              "stageKind": "Active",
              "milestone": "ApplicationReview",
              "enteredStageAt": "2026-09-29T13:58:01Z",
              "appliedAt": "2026-09-29T13:58:00Z",
              "outcomeReason": null,
              "pendingActions": [],
              "portalUrl": "https://careers.example/careers/acme/portal/Zm9v",
              "updatedAt": "2026-09-29T13:58:01Z",
              "created": true
            }
            """,
        ["IntegrationPostingModel"] = """
            {
              "id": "3f2504e0-4f89-41d3-9a0c-0305e82c3301",
              "isAvailable": true,
              "title": "Registered Nurse, ICU",
              "summary": "Night shift, 36 hours",
              "description": "Care for critically ill adults in a 24-bed ICU.",
              "location": "Denver, CO",
              "specialty": "Critical Care",
              "facility": "Mercy Hospital",
              "employmentType": "Travel",
              "startDate": "2026-11-16",
              "durationWeeks": 13,
              "shift": "Nights, 3x12",
              "compensation": { "min": 2300, "max": 2600, "currency": "USD", "period": "Weekly" },
              "postedAt": "2026-09-20T09:00:00Z",
              "updatedAt": "2026-09-28T16:30:00Z",
              "careerSiteUrl": "https://careers.example/careers/acme/jobs/3f2504e0-4f89-41d3-9a0c-0305e82c3301",
              "hasQuestions": true,
              "ownedByYou": false
            }
            """,
        ["IntegrationQuestionModel"] = """
            {
              "id": "c0a80101-0000-4000-8000-000000000001",
              "label": "How many years of ICU experience do you have?",
              "type": "Numeric",
              "isRequired": true,
              "ghostText": "e.g. 5",
              "displayOrder": 1
            }
            """,
        ["IntegrationUserModel"] = """
            {
              "userId": "0c9f6b1e-3a55-4d7c-8c0f-6a1b2d3e4f50",
              "externalId": "u-1001",
              "email": "dana.reyes@board.example",
              "firstName": "Dana",
              "lastName": "Reyes",
              "phone": "+15125550100",
              "title": "Senior Recruiter",
              "externalRoles": ["recruiter"],
              "roles": [{ "roleId": "5d2a9c7e-1b34-4e0a-9f6d-2c8b7a1e3d40", "name": "Recruiter" }],
              "isActive": true,
              "hasPassword": false,
              "inviteSent": true,
              "matchedExisting": false,
              "created": true,
              "applied": true,
              "updatedAt": "2026-09-29T14:02:12Z"
            }
            """,
        ["BatchIntegrationUserItemModel"] = """
            {
              "externalId": "u-1001",
              "email": "dana.reyes@board.example",
              "firstName": "Dana",
              "lastName": "Reyes",
              "phone": "+15125550100",
              "title": "Senior Recruiter",
              "externalRoles": ["recruiter"],
              "isActive": true,
              "sourceUpdatedAt": "2026-09-29T14:02:11Z"
            }
            """,
        ["BatchUpsertIntegrationUsersModel"] = """
            {
              "items": [
                { "externalId": "u-1001", "email": "dana.reyes@board.example", "firstName": "Dana", "lastName": "Reyes", "externalRoles": ["recruiter"] },
                { "externalId": "u-1002", "email": "sam.ortiz@board.example", "firstName": "Sam", "lastName": "Ortiz", "title": "Hiring Manager" }
              ]
            }
            """,
        ["IntegrationUserActionBatchModel"] = """
            {
              "items": [ { "externalId": "u-1001" }, { "externalId": "u-1002" } ]
            }
            """,
        ["IntegrationUserActionItemModel"] = """
            { "externalId": "u-1001" }
            """,
        ["IntegrationUserBatchResultModel"] = """
            {
              "items": [
                {
                  "externalId": "u-1001",
                  "status": "Updated",
                  "user": { "userId": "0c9f6b1e-3a55-4d7c-8c0f-6a1b2d3e4f50", "externalId": "u-1001", "email": "dana.reyes@board.example", "firstName": "Dana", "lastName": "Reyes", "externalRoles": ["recruiter"], "roles": [{ "roleId": "5d2a9c7e-1b34-4e0a-9f6d-2c8b7a1e3d40", "name": "Recruiter" }], "isActive": false, "hasPassword": true, "inviteSent": false, "matchedExisting": false, "created": false, "applied": true, "updatedAt": "2026-09-29T14:02:12Z" }
                },
                {
                  "externalId": "u-1002",
                  "status": "Failed",
                  "error": { "code": "user_not_found", "status": 404, "message": "No user was found for this external id." }
                }
              ],
              "succeeded": 1,
              "failed": 1
            }
            """,
        ["IntegrationUserBatchItemResultModel"] = """
            {
              "externalId": "u-1002",
              "status": "Ignored",
              "user": { "userId": "7e1d2c3b-4a5f-4608-9a7b-8c9d0e1f2a3b", "externalId": "u-1002", "email": "sam.ortiz@board.example", "firstName": "Sam", "lastName": "Ortiz", "externalRoles": [], "roles": [], "isActive": false, "hasPassword": true, "inviteSent": false, "matchedExisting": false, "created": false, "applied": true, "updatedAt": "2026-09-28T09:00:00Z" }
            }
            """,
        ["BatchUpsertIntegrationJobsModel"] = """
            {
              "items": [
                { "externalId": "4821", "title": "Travel Physical Therapist", "location": "Austin, TX", "specialty": "Outpatient Orthopedics", "employmentType": "Travel", "durationWeeks": 13, "compensation": { "min": 2100, "max": 2400, "currency": "USD", "period": "Weekly" }, "status": "Open", "postToCareerSite": true, "sourceUpdatedAt": "2026-09-29T14:02:11Z" },
                { "externalId": "4822", "title": "ICU Registered Nurse", "location": "Denver, CO", "specialty": "Critical Care", "employmentType": "Travel", "durationWeeks": 13, "status": "OnHold", "sourceUpdatedAt": "2026-09-29T14:02:11Z" }
              ]
            }
            """,
        ["BatchIntegrationJobItemModel"] = """
            {
              "externalId": "4821",
              "title": "Travel Physical Therapist",
              "summary": "13-week outpatient ortho contract",
              "description": "Evaluate and treat outpatient orthopedic patients in a busy clinic.",
              "location": "Austin, TX",
              "specialty": "Outpatient Orthopedics",
              "facility": "St. David's Medical Center",
              "employmentType": "Travel",
              "startDate": "2026-11-02",
              "durationWeeks": 13,
              "shift": "Days, 4x10",
              "compensation": { "min": 2100, "max": 2400, "currency": "USD", "period": "Weekly" },
              "status": "Open",
              "postToCareerSite": true,
              "externalUrl": "https://board.example/jobs/4821",
              "sourceUpdatedAt": "2026-09-29T14:02:11Z"
            }
            """,
        ["IntegrationJobBatchResultModel"] = """
            {
              "items": [
                {
                  "externalId": "4821",
                  "status": "Created",
                  "job": { "id": "6b0e3c1a-52d4-4c53-9d3e-0a3f2f7a1b10", "externalId": "4821", "title": "Travel Physical Therapist", "status": "Open", "isPosted": true, "applicationCount": 0, "createdAt": "2026-09-29T14:02:12Z", "updatedAt": "2026-09-29T14:02:12Z", "applied": true, "created": true }
                },
                {
                  "externalId": "4822",
                  "status": "Failed",
                  "error": { "code": "validation_failed", "status": 422, "message": "title is required." }
                }
              ],
              "succeeded": 1,
              "failed": 1
            }
            """,
        ["IntegrationJobBatchItemResultModel"] = """
            {
              "externalId": "4822",
              "status": "Failed",
              "error": { "code": "duplicate_in_batch", "status": 422, "message": "The external id '4822' appears more than once in this batch; only its first item was applied." }
            }
            """,
        ["BatchUpsertIntegrationApplicationsModel"] = """
            {
              "items": [
                { "externalId": "a-5531", "candidate": { "externalId": "c-99812", "firstName": "Dana", "lastName": "Reyes", "email": "dana@example.com", "phone": "+15125550100" }, "jobExternalId": "4821", "coverLetter": "I have five years of outpatient orthopedic experience.", "source": "Indeed", "appliedAt": "2026-09-29T13:58:00Z" },
                { "externalId": "a-5532", "candidateExternalId": "c-99813", "jobExternalId": "4822", "source": "Indeed", "appliedAt": "2026-09-29T14:01:00Z" }
              ]
            }
            """,
        ["BatchIntegrationApplicationItemModel"] = """
            {
              "externalId": "a-5531",
              "candidate": { "externalId": "c-99812", "firstName": "Dana", "lastName": "Reyes", "email": "dana@example.com", "phone": "+15125550100" },
              "jobExternalId": "4821",
              "coverLetter": "I have five years of outpatient orthopedic experience.",
              "supplementalAnswers": [ { "question": "Compact licence?", "answer": "Yes" } ],
              "source": "Indeed",
              "appliedAt": "2026-09-29T13:58:00Z"
            }
            """,
        ["IntegrationApplicationBatchResultModel"] = """
            {
              "items": [
                {
                  "externalId": "a-5531",
                  "status": "Created",
                  "application": { "id": "9a4c7a20-3e17-4e0f-8f4e-5f0a1c2b3d44", "externalId": "a-5531", "candidateExternalId": "c-99812", "jobExternalId": "4821", "postingId": null, "status": "InReview", "stageLabel": "Application review", "stageKind": "Active", "milestone": "ApplicationReview", "enteredStageAt": "2026-09-29T13:58:01Z", "appliedAt": "2026-09-29T13:58:00Z", "outcomeReason": null, "pendingActions": [], "portalUrl": "https://careers.example/careers/acme/portal/Zm9v", "updatedAt": "2026-09-29T13:58:01Z", "created": true }
                },
                {
                  "externalId": "a-5532",
                  "status": "Failed",
                  "error": { "code": "duplicate_application", "status": 409, "message": "This candidate already has a live application for this job." }
                }
              ],
              "succeeded": 1,
              "failed": 1
            }
            """,
        ["IntegrationApplicationBatchItemResultModel"] = """
            {
              "externalId": "a-5532",
              "status": "Failed",
              "error": { "code": "job_not_found", "status": 404, "message": "No job is available to apply to with this id." }
            }
            """,
        ["IntegrationApplicationWithdrawBatchModel"] = """
            {
              "items": [
                { "externalId": "a-5531", "reason": "Accepted another offer" },
                { "externalId": "a-5532" }
              ]
            }
            """,
        ["IntegrationApplicationWithdrawItemModel"] = """
            { "externalId": "a-5531", "reason": "Accepted another offer" }
            """,
        ["IntegrationCompanyModel"] = """
            {
              "name": "Acme Health Staffing",
              "website": "https://acme.example",
              "logoUrl": "https://acme.example/logo.png",
              "primaryColorHex": "#1d4ed8",
              "headline": "Careers that care.",
              "careerSiteUrl": "https://careers.example/careers/acme"
            }
            """,
        ["PingModel"] = """
            {
              "clientName": "Northwind Therapy Partners",
              "clientSlug": "northwind-therapy",
              "tokenName": "Production",
              "tokenExpiresAt": null
            }
            """,
    };

    private static readonly Dictionary<string, string> Descriptions = new()
    {
        ["IntegrationJobModel"] = "A job your client owns, as HireHub holds it.",
        ["BatchUpsertIntegrationJobsModel"] = "Up to 250 jobs, read and written together (the only way to write jobs; a single job is a batch of one). Each job replaces the stored one completely: a field you leave out is cleared (except sourceUpdatedAt, which is then kept).",
        ["BatchIntegrationJobItemModel"] = "One job of a batch: your externalId plus the job's fields. The job replaces the stored one completely: a field you leave out is cleared (except sourceUpdatedAt, which is then kept).",
        ["IntegrationJobBatchResultModel"] = "One result per job of the batch, in the order sent, plus the totals. Always 200 once the batch itself is valid.",
        ["IntegrationJobBatchItemResultModel"] = "What happened to one job of the batch: Created, Updated, Ignored (stale sourceUpdatedAt) or Failed with a code (such as validation_failed or duplicate_in_batch).",
        ["IntegrationUserModel"] = "A user as your client sent it, plus the HireHub account's state: roles, whether it is active and whether the person has chosen a password yet.",
        ["BatchUpsertIntegrationUsersModel"] = "Up to 100 staff users, applied in order (the only way to create or change users; a single user is a batch of one). Matched by email the first time an id is sent; each user's profile fields are replaced, while isActive and sourceUpdatedAt are kept when left out. The email cannot be changed once the user exists.",
        ["BatchIntegrationUserItemModel"] = "One user of a batch: your externalId plus the user's fields. Matched by email the first time an id is sent. The profile fields are replaced; isActive and sourceUpdatedAt are kept when left out. The email cannot be changed once the user exists.",
        ["IntegrationUserActionBatchModel"] = "Up to 250 users named by your external id, for POST /users:deactivate, /users:reactivate and /users:invite. A single user is a batch of one.",
        ["IntegrationUserActionItemModel"] = "One user named by your external id.",
        ["IntegrationUserBatchResultModel"] = "One result per user of the request, in the order sent, plus the totals. Always 200 once the request itself is valid. Updated means the change was made; Ignored means there was nothing to change (already inactive, already active, or no invite needed).",
        ["IntegrationUserBatchItemResultModel"] = "What happened to one user of the request: Created, Updated, Ignored (stale sourceUpdatedAt, or nothing to change) or Failed with a code and status (such as user_not_found or user_is_privileged).",
        ["BatchUpsertIntegrationCandidatesModel"] = "Up to 250 candidates, read and written together (the only way to write candidates; a single candidate is a batch of one). A first write is matched to an existing HireHub candidate by email; last write wins across clients, and a phone left out does not clear the number HireHub holds.",
        ["BatchIntegrationCandidateItemModel"] = "One candidate of a batch: your externalId plus the profile fields. Matched to an existing HireHub candidate by email the first time an id is sent.",
        ["IntegrationCandidateActionBatchModel"] = "Up to 250 candidates named by your external id, for POST /candidates:unlink. A single candidate is a batch of one.",
        ["IntegrationCandidateActionItemModel"] = "One candidate named by your external id.",
        ["IntegrationCandidateBatchResultModel"] = "One result per item of the request (a candidates:batch item, an unlinked candidate or an uploaded resume), in the order sent, plus the totals. Always 200 once the request itself is valid.",
        ["IntegrationCandidateBatchItemResultModel"] = "What happened to one item: Created, Updated (an update, an unlink or a stored resume), Ignored (stale sourceUpdatedAt) or Failed with a code (such as candidate_not_found, email_belongs_to_another_candidate, validation_failed, duplicate_in_batch or payload_too_large).",
        ["IntegrationCandidateModel"] = "What your client sent for this person, plus HireHub's id. You never see fields another client sent.",
        ["BatchUpsertIntegrationApplicationsModel"] = "Up to 250 applications, applied in order but read and written together (the only way to submit applications; a single application is a batch of one). Each is create-once under its own externalId.",
        ["BatchIntegrationApplicationItemModel"] = "One application of a batch: your externalId for it plus the application's fields. Give the candidate as candidateExternalId OR inline, and the job as jobExternalId (yours) OR postingId (a HireHub posting), never both. An inline candidate can be shared by several items of the same batch.",
        ["IntegrationApplicationBatchResultModel"] = "One result per application of the request (a submission or a withdrawal), in the order sent, plus the totals. Always 200 once the request itself is valid.",
        ["IntegrationApplicationBatchItemResultModel"] = "What happened to one application: for applications:batch Created, Ignored (the application already existed under this id: the stored one is returned) or Failed; for applications:withdraw Updated, Ignored (already hired, rejected or withdrawn) or Failed, with a code (such as application_not_found or duplicate_in_batch).",
        ["IntegrationApplicationWithdrawBatchModel"] = "Up to 250 applications to withdraw, each moved to its pipeline's first Withdrawn stage, applied in order. A single withdrawal is a batch of one.",
        ["IntegrationApplicationWithdrawItemModel"] = "One application to withdraw: your externalId for it and an optional reason, kept on the stage transition and never shown to the candidate.",
        ["IntegrationApplicationModel"] = "An application and where it stands, as far as the candidate is allowed to see: never internal stage names, notes, scorecards or offer figures.",
        ["IntegrationAssignmentModel"] = "Where one of your hired candidates is placed and for how long: dates and status only. Never pay or bill rates, facility or shift.",
        ["IntegrationPostingModel"] = "A job HireHub publishes. With updatedSince the feed also returns taken-down postings as tombstones: isAvailable false, only id (and updatedAt) filled.",
    };

    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        // Only the model's own schema in components/schemas. The same filter also runs for a property whose type is a $ref (MemberInfo is set), and the
        // Nullref Swagger library already writes that property's description (from its [Description] attribute) as a "description" key of its own: a
        // second one made the document carry a duplicate key that Swagger UI refuses to parse ("duplicated mapping key").
        if (context.MemberInfo is not null)
            return;

        var typeName = SchemaTypeName(context.Type);

        if (Descriptions.TryGetValue(typeName, out var description) && string.IsNullOrEmpty(schema.Description))
            schema.Description = description;

        if (Examples.TryGetValue(typeName, out var json))
            schema.Example = ToOpenApi(JsonDocument.Parse(json).RootElement);
    }

    private static string SchemaTypeName(Type type) => type.Name;

    /// <summary>Converts JSON text to the OpenAPI example object model.</summary>
    public static IOpenApiAny ToOpenApi(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => ToObject(element),
        JsonValueKind.Array => ToArray(element),
        JsonValueKind.String => new OpenApiString(element.GetString()),
        JsonValueKind.Number when element.TryGetInt64(out var integer) => new OpenApiLong(integer),
        JsonValueKind.Number => new OpenApiDouble(element.GetDouble()),
        JsonValueKind.True => new OpenApiBoolean(true),
        JsonValueKind.False => new OpenApiBoolean(false),
        _ => new OpenApiNull(),
    };

    private static OpenApiObject ToObject(JsonElement element)
    {
        var result = new OpenApiObject();
        foreach (var property in element.EnumerateObject())
            result[property.Name] = ToOpenApi(property.Value);
        return result;
    }

    private static OpenApiArray ToArray(JsonElement element)
    {
        var result = new OpenApiArray();
        foreach (var item in element.EnumerateArray())
            result.Add(ToOpenApi(item));
        return result;
    }
}
