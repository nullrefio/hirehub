using Nullref.Common.ModelBases.Exceptions;
using System.Text.RegularExpressions;

namespace Nullref.HireHub.Services.Core.Features.Integration.Models;

/// <summary>A pay range on the wire. All four members are set together or the whole object is omitted; the owning
/// request validates that (with prefixed member names), so this type carries no rules of its own and MVC's own
/// recursive validation cannot report a problem twice.</summary>
public class IntegrationCompensationModel
{
    [System.ComponentModel.Description("The low end of the pay range.")]
    public decimal? Min { get; set; }
    [System.ComponentModel.Description("The high end of the pay range.")]
    public decimal? Max { get; set; }
    /// <summary>Three characters, e.g. "USD".</summary>
    [System.ComponentModel.Description("Three characters, e.g. USD.")]
    public string? Currency { get; set; }
    [System.ComponentModel.Description("What the amounts are per (Annual, Hourly, ...).")]
    public CompensationPeriodConstants? Period { get; set; }
}

/// <summary>The rules for a client's own ids (INTEGRATION-API-SPEC.md section 6): 1-100 characters from
/// <c>[A-Za-z0-9._:-]</c>, compared case-sensitively.</summary>
public static class IntegrationExternalId
{
    public const int MaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.ExternalId;

    private static readonly Regex Pattern = new("^[A-Za-z0-9._:-]+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static bool IsValid(string? value)
        => !string.IsNullOrEmpty(value) && value.Length <= MaxLength && Pattern.IsMatch(value);

    /// <summary>Throws the 422 <c>validation_failed</c> exception for a route id that breaks the rule.</summary>
    public static void EnsureValid(string? value, string field = "externalId")
    {
        if (!IsValid(value))
            throw new RequestValidationException(field, $"{field} must be 1 to {MaxLength} characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.");
    }
}

/// <summary>One person on a job's hiring team, named by the external id the client gave the user through <c>PUT /users/{externalId}</c> (M20).</summary>
public class IntegrationJobActorModel
{
    [Required]
    [System.ComponentModel.Description("Your id for a user you pushed with PUT /users/{externalId} (1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-').")]
    public string ExternalUserId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("HiringManager, Coordinator, Interviewer, Approver or Observer. The job's recruiter has its own field (externalRecruiterUserId).")]
    public JobRoleConstants Role { get; set; }
}

/// <summary>
/// One job of <c>POST /jobs:batch</c> (INTEGRATION-API-SPEC.md 6.2; the item adds the external id): a FULL replace of the fields the client
/// owns (a field left out is cleared), except <see cref="Status"/>, which is required, and
/// <see cref="SourceUpdatedAt"/>, which is kept when omitted. There is no pipeline, confidentiality, recruiter or
/// openings here: those stay with HireHub. <see cref="ExternalUrl"/> is required when
/// <see cref="PostToCareerSite"/> is true (owner decision 2026-09-29): the career site then shows
/// "Apply on {source}" and the public apply endpoints refuse the job with 409 <c>apply_on_source_site</c>.
/// </summary>
public class UpsertIntegrationJobModel : AbstractValidatableModel, IModel
{
    public const int TitleMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.Title;
    public const int SummaryMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.Summary;
    public const int LocationMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.Location;
    public const int SpecialtyMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.Specialty;
    public const int FacilityMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.Facility;
    public const int FacilityExternalIdMaxLength = DataStorage.TenantDataContext.Entity.Facility.MaxLengthValues.ExternalId;
    public const int EmploymentTypeMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.EmploymentType;
    public const int ShiftMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.Shift;
    public const int ExternalUrlMaxLength = DataStorage.TenantDataContext.Entity.Job.MaxLengthValues.ExternalUrl;
    public const int MaxExternalActors = 50;

    [Required]
    [System.ComponentModel.Description("Required, up to 300 characters.")]
    public string Title { get; set; } = string.Empty;
    [System.ComponentModel.Description("Up to 400 characters.")]
    public string? Summary { get; set; }
    /// <summary>Plain text only, like Job.Description: it is rendered on the anonymous career site.</summary>
    [System.ComponentModel.Description("Plain text only (it is shown on the public career site).")]
    public string? Description { get; set; }
    [System.ComponentModel.Description("Up to 200 characters.")]
    public string? Location { get; set; }
    [System.ComponentModel.Description("Free text, up to 200 characters.")]
    public string? Specialty { get; set; }
    [System.ComponentModel.Description("Up to 250 characters. HireHub matches it (case-insensitively) to a facility, or creates the facility.")]
    public string? Facility { get; set; }
    /// <summary>Your own id for the facility (optional). When it matches a facility HireHub already knows, that facility is used whatever the name says; otherwise it is stored on the facility created for <see cref="Facility"/>.</summary>
    [System.ComponentModel.Description("Your own id for the facility (optional, up to 100 characters). A facility HireHub already knows by this id is used whatever the name says; otherwise the id is stored on the facility created for 'facility'.")]
    public string? FacilityExternalId { get; set; }
    [System.ComponentModel.Description("Up to 100 characters.")]
    public string? EmploymentType { get; set; }
    [System.ComponentModel.Description("Date, no time.")]
    public DateOnly? StartDate { get; set; }
    /// <summary>0 = permanent.</summary>
    [System.ComponentModel.Description("0 means permanent.")]
    public int? DurationWeeks { get; set; }
    [System.ComponentModel.Description("Up to 200 characters.")]
    public string? Shift { get; set; }
    /// <summary>All of min, max, currency and period, or omit the object.</summary>
    [System.ComponentModel.Description("All four members, or omit the object.")]
    public IntegrationCompensationModel? Compensation { get; set; }
    /// <summary>Required (a full replace must not silently reopen a closed job): Open, OnHold, Closed, Filled or Cancelled.</summary>
    [System.ComponentModel.Description("Required. Open, OnHold, Closed, Filled or Cancelled. HireHub records the matching job event only when the status differs from the current one.")]
    public IntegrationJobStatusConstants? Status { get; set; }
    /// <summary>Also list the job on the tenant's HireHub career site (while Open). Needs <see cref="ExternalUrl"/>.</summary>
    [System.ComponentModel.Description("Also list the job (while Open) on the company's HireHub career site as an external job. Requires externalUrl.")]
    public bool PostToCareerSite { get; set; }
    /// <summary>Where the job is applied for on the client's own site; absolute http(s) URL.</summary>
    [System.ComponentModel.Description("Where candidates apply on your own site: an absolute http(s) URL, up to 2000 characters. Required when postToCareerSite is true.")]
    public string? ExternalUrl { get; set; }
    /// <summary>The job's recruiter (its owner in HireHub), by the client's own user id. Omitted means unchanged (a new job gets the client's default recruiter).</summary>
    [System.ComponentModel.Description("Your id for the job's recruiter (its owner in HireHub), a user you pushed with PUT /users/{externalId}. Leave it out to keep the current recruiter (a new job gets the client's default recruiter). 422 user_not_found when you never pushed that user, user_inactive when the user is deactivated.")]
    public string? ExternalRecruiterUserId { get; set; }
    /// <summary>The hiring team of the client's own users. Null means unchanged; a list makes the client's users on the team exactly these (people HireHub staff added by hand are not touched).</summary>
    [System.ComponentModel.Description("The hiring team, as your own user ids with a role each (at most 50). Leave it out to keep the team as it is. A list makes YOUR users on the team exactly these; people a HireHub recruiter added by hand are never removed. 422 user_not_found or user_inactive for an unknown or deactivated user.")]
    public List<IntegrationJobActorModel>? ExternalActors { get; set; }
    /// <summary>The client's own last-modified time. A push older than the stored value is ignored
    /// (200, <c>applied: false</c>).</summary>
    [System.ComponentModel.Description("When the job last changed in YOUR system (UTC). A push older than the stored value is ignored and answered 200 with applied: false, so a late retry cannot roll newer data back.")]
    public DateTime? SourceUpdatedAt { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // [Required] (base) reports a missing/whitespace-only Title.
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if ((Title?.Trim().Length ?? 0) > TitleMaxLength)
            yield return Length(nameof(Title), TitleMaxLength);
        if ((Summary?.Trim().Length ?? 0) > SummaryMaxLength)
            yield return Length(nameof(Summary), SummaryMaxLength);
        if ((Location?.Trim().Length ?? 0) > LocationMaxLength)
            yield return Length(nameof(Location), LocationMaxLength);
        if ((Specialty?.Trim().Length ?? 0) > SpecialtyMaxLength)
            yield return Length(nameof(Specialty), SpecialtyMaxLength);
        if ((Facility?.Trim().Length ?? 0) > FacilityMaxLength)
            yield return Length(nameof(Facility), FacilityMaxLength);

        if ((FacilityExternalId?.Trim().Length ?? 0) > FacilityExternalIdMaxLength)
            yield return Length(nameof(FacilityExternalId), FacilityExternalIdMaxLength);
        if ((EmploymentType?.Trim().Length ?? 0) > EmploymentTypeMaxLength)
            yield return Length(nameof(EmploymentType), EmploymentTypeMaxLength);
        if ((Shift?.Trim().Length ?? 0) > ShiftMaxLength)
            yield return Length(nameof(Shift), ShiftMaxLength);

        if (DurationWeeks is < 0)
            yield return new ValidationResult("durationWeeks must not be negative (0 means permanent).", [nameof(DurationWeeks)]);

        if (Status == null)
            yield return new ValidationResult("status is required (Open, OnHold, Closed, Filled or Cancelled).", [nameof(Status)]);

        if (Compensation != null)
        {
            var c = Compensation;
            var anySet = c.Min.HasValue || c.Max.HasValue || !string.IsNullOrWhiteSpace(c.Currency) || c.Period.HasValue;
            var allSet = c.Min.HasValue && c.Max.HasValue && !string.IsNullOrWhiteSpace(c.Currency) && c.Period.HasValue;
            if (anySet && !allSet)
                yield return new ValidationResult("compensation must have min, max, currency and period together, or be omitted.", ["Compensation"]);
            if (c.Min is < 0)
                yield return new ValidationResult("compensation.min must not be negative.", ["Compensation.Min"]);
            if (c.Max is < 0)
                yield return new ValidationResult("compensation.max must not be negative.", ["Compensation.Max"]);
            if (allSet && c.Min > c.Max)
                yield return new ValidationResult("compensation.min must not be greater than compensation.max.", ["Compensation.Min", "Compensation.Max"]);
            if (!string.IsNullOrWhiteSpace(c.Currency) && c.Currency.Trim().Length != 3)
                yield return new ValidationResult("compensation.currency must be exactly 3 characters.", ["Compensation.Currency"]);
        }

        if (ExternalRecruiterUserId != null && !IntegrationExternalId.IsValid(ExternalRecruiterUserId.Trim()))
            yield return new ValidationResult($"externalRecruiterUserId must be 1 to {IntegrationExternalId.MaxLength} characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.", [nameof(ExternalRecruiterUserId)]);

        if (ExternalActors != null)
        {
            if (ExternalActors.Count > MaxExternalActors)
                yield return new ValidationResult($"externalActors may hold at most {MaxExternalActors} people.", [nameof(ExternalActors)]);

            foreach (var actor in ExternalActors)
            {
                if (actor == null || !IntegrationExternalId.IsValid(actor.ExternalUserId?.Trim()))
                {
                    yield return new ValidationResult($"each externalActors item needs an externalUserId of 1 to {IntegrationExternalId.MaxLength} characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.", [nameof(ExternalActors)]);
                    break;
                }

                if (!Enum.IsDefined(actor.Role) || actor.Role == JobRoleConstants.Recruiter)
                {
                    yield return new ValidationResult("each externalActors role must be HiringManager, Coordinator, Interviewer, Approver or Observer (the recruiter has its own field).", [nameof(ExternalActors)]);
                    break;
                }
            }
        }

        var externalUrl = ExternalUrl?.Trim();
        if (!string.IsNullOrEmpty(externalUrl))
        {
            if (externalUrl.Length > ExternalUrlMaxLength)
                yield return Length(nameof(ExternalUrl), ExternalUrlMaxLength);
            else if (!Uri.TryCreate(externalUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                yield return new ValidationResult("externalUrl must be an absolute http or https URL.", [nameof(ExternalUrl)]);
        }
        else if (PostToCareerSite)
        {
            yield return new ValidationResult("externalUrl is required when postToCareerSite is true: candidates apply on the client's own site.", [nameof(ExternalUrl)]);
        }
    }

    private static ValidationResult Length(string member, int max)
        => new($"{member} must be {max} characters or fewer.", [member]);
}

/// <summary>A job a client owns, as the IntegrationApi returns it (INTEGRATION-API-SPEC.md 6.2): the writable fields
/// plus what HireHub adds. There is no <c>postToCareerSite</c> here: <see cref="IsPosted"/> is the effective state
/// (a job that is not Open is never posted whatever was asked).</summary>
public class IntegrationJobModel : AbstractValidatableModel, IModel
{
    /// <summary>HireHub's id for the job.</summary>
    [Required]
    [System.ComponentModel.Description("HireHub's id for the job.")]
    public Guid Id { get; set; }
    [Required]
    [System.ComponentModel.Description("Your id for the job.")]
    public string ExternalId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("The job title.")]
    public string Title { get; set; } = string.Empty;
    [System.ComponentModel.Description("Up to 400 characters.")]
    public string? Summary { get; set; }
    [System.ComponentModel.Description("Plain text.")]
    public string? Description { get; set; }
    [System.ComponentModel.Description("Up to 200 characters.")]
    public string? Location { get; set; }
    [System.ComponentModel.Description("Free text, up to 200 characters.")]
    public string? Specialty { get; set; }
    [System.ComponentModel.Description("Up to 250 characters.")]
    public string? Facility { get; set; }
    [System.ComponentModel.Description("Up to 100 characters.")]
    public string? EmploymentType { get; set; }
    [System.ComponentModel.Description("Date, no time.")]
    public DateOnly? StartDate { get; set; }
    [System.ComponentModel.Description("0 means permanent.")]
    public int? DurationWeeks { get; set; }
    [System.ComponentModel.Description("Up to 200 characters.")]
    public string? Shift { get; set; }
    [System.ComponentModel.Description("All four members, or omit the object.")]
    public IntegrationCompensationModel? Compensation { get; set; }
    [Required]
    [System.ComponentModel.Description("Open, OnHold, Closed, Filled or Cancelled.")]
    public IntegrationJobStatusConstants Status { get; set; }
    [System.ComponentModel.Description("Where candidates apply on your own site.")]
    public string? ExternalUrl { get; set; }
    [System.ComponentModel.Description("The value you last pushed (UTC).")]
    public DateTime? SourceUpdatedAt { get; set; }
    [System.ComponentModel.Description("Your id for the job's recruiter when that person is one of your users; null when the job has no recruiter or the recruiter is a HireHub-only user.")]
    public string? ExternalRecruiterUserId { get; set; }
    [Required]
    [System.ComponentModel.Description("The members of the hiring team that are your users, with their roles. HireHub-only members are not listed.")]
    public List<IntegrationJobActorModel> ExternalActors { get; set; } = [];

    /// <summary>Whether the job is on the HireHub career site right now.</summary>
    [Required]
    [System.ComponentModel.Description("Whether the job is currently listed on the HireHub career site. A job that is not Open is never listed, whatever was asked.")]
    public bool IsPosted { get; set; }
    [System.ComponentModel.Description("When it was last posted.")]
    public DateTime? PostedAt { get; set; }
    /// <summary>The job's page on the HireHub career site; null unless it is publicly visible (or when the
    /// deployment has no <c>PublicSiteBaseUrl</c>).</summary>
    [System.ComponentModel.Description("The job's page on the HireHub career site; null unless it is publicly visible (or the deployment has no career site address).")]
    public string? CareerSiteUrl { get; set; }
    /// <summary>Live applications only (Active or OnHold stage), no names.</summary>
    [Required]
    [System.ComponentModel.Description("Applications in an active or on-hold stage, HireHub-side and yours together. No names.")]
    public int ApplicationCount { get; set; }
    [Required]
    [System.ComponentModel.Description("UTC.")]
    public DateTime CreatedAt { get; set; }
    /// <summary>The feed cursor: when HireHub last changed the job row.</summary>
    [Required]
    [System.ComponentModel.Description("UTC. The change feed is ordered by this.")]
    public DateTime UpdatedAt { get; set; }

    /// <summary>False only when a pushed job was ignored because its <c>sourceUpdatedAt</c> is older than the stored one;
    /// true everywhere else (including GETs).</summary>
    [Required]
    [System.ComponentModel.Description("False when the push was ignored because its sourceUpdatedAt was older than the stored one; the response is then the stored job.")]
    public bool Applied { get; set; } = true;
    /// <summary>True when this push created the job.</summary>
    [Required]
    [System.ComponentModel.Description("True only on the 201 response.")]
    public bool Created { get; set; }
}

public class ListIntegrationJobsModel : IntegrationFeedQueryModel, IModel
{
    /// <summary>Only jobs whose current status is this one.</summary>
    public IntegrationJobStatusConstants? Status { get; set; }
}

/// <summary>One item of <c>POST /jobs:batch</c>: the job's own external id and the same fields as <see cref="UpsertIntegrationJobModel"/>.</summary>
public class BatchIntegrationJobItemModel : UpsertIntegrationJobModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the job: 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-', case-sensitive.")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>The body of <c>POST /jobs:batch</c>: up to <see cref="MaxItems"/> jobs, each a create-or-full-replace under its own external id, looked up
/// and written together instead of one transaction each (the only way to write jobs: there is no single-job write route).</summary>
public class BatchUpsertIntegrationJobsModel : AbstractValidatableModel, IModel
{
    public const int MaxItems = 250;

    [Required]
    [System.ComponentModel.Description("1 to 250 jobs. Items are independent: one that fails does not stop or undo the others.")]
    public List<BatchIntegrationJobItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Only the envelope is validated here; every item is validated on its own so that one bad item cannot refuse the whole batch.
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("items must hold at least one job.", [nameof(Items)]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"items may hold at most {MaxItems} jobs.", [nameof(Items)]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("items must not contain null.", [nameof(Items)]);
    }
}

/// <summary>The outcome of one <c>POST /jobs:batch</c> item.</summary>
public class IntegrationJobBatchItemResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("The external id of the item (as sent; empty when the item had none).")]
    public string ExternalId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("Created, Updated, Ignored (a sourceUpdatedAt older than the stored one) or Failed.")]
    public IntegrationBatchItemStatusConstants Status { get; set; }
    [System.ComponentModel.Description("The job after the write (the stored job for an ignored item); left out for a failed item.")]
    public IntegrationJobModel? Job { get; set; }
    [System.ComponentModel.Description("Why the item failed; left out otherwise.")]
    public IntegrationBatchErrorModel? Error { get; set; }
}

/// <summary>The answer of <c>POST /jobs:batch</c>: always 200 once the envelope is valid, one result per item in the order sent.</summary>
public class IntegrationJobBatchResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("One result per item, in the order sent.")]
    public List<IntegrationJobBatchItemResultModel> Items { get; set; } = [];
    [Required]
    [System.ComponentModel.Description("How many items were created, updated or ignored as stale.")]
    public int Succeeded { get; set; }
    [Required]
    [System.ComponentModel.Description("How many items failed.")]
    public int Failed { get; set; }
}
