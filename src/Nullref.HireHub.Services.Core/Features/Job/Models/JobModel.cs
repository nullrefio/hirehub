using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Job.Models;

public class JobModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Title { get; set; } = string.Empty;
    [Required]
    public bool IsOpen { get; set; }

    /// <summary>Which pipeline this job's candidates move through.</summary>
    [Required]
    public Guid PipelineId { get; set; }

    /// <summary>Default-deny row-level confidentiality — see Job.IsConfidential's doc comment
    /// (TIER0-CHUNK2-SPEC.md). A caller who can see this model at all already passed the
    /// confidentiality check; this flag just tells the UI to badge it.</summary>
    [Required]
    public bool IsConfidential { get; set; }

    /// <summary>Current recruiter — denormalised cache of the newest JobRecruiterHistory row.
    /// Write only via JobService.SetRecruiter (TIER0-CHUNK4-SPEC.md §3.5).</summary>
    public Guid? RecruiterUserId { get; set; }

    /// <summary>Plain text, no rich text/HTML. Shown internally and, once Posted, on the public
    /// career site (TIER0-CHUNK6-SPEC.md).</summary>
    public string? Description { get; set; }

    /// <summary>Free text (e.g. "Austin, TX", "Remote — US"). TIER0-CHUNK6-SPEC.md §0 Decision 5.</summary>
    public string? Location { get; set; }

    /// <summary>Whether this Job is currently visible on the public career site/feed —
    /// independent of IsOpen. Write only via JobService.RecordEvent(Posted / Closed / Cancelled
    /// / Filled). TIER0-CHUNK6-SPEC.md §0 Decision 4.</summary>
    [Required]
    public bool IsPosted { get; set; }

    public DateTime? PostedAt { get; set; }

    /// <summary>Structured, always-optional compensation range (TIER0-CHUNK23-SPEC.md,
    /// FEATURES.md §8.5). All four set together or all null — never a partial range
    /// (Decision 6). No [Required] — genuinely optional data.</summary>
    public decimal? CompensationMin { get; set; }
    public decimal? CompensationMax { get; set; }
    public string? CompensationCurrency { get; set; }
    public CompensationPeriodConstants? CompensationPeriod { get; set; }

    /// <summary>Job-board data copied across from a child board (2026-09-29). All optional, all
    /// read-only here - written only by JobService.Create. See Job.ExternalId's doc comment.</summary>
    public string? ExternalId { get; set; }
    public string? Specialty { get; set; }
    /// <summary>The facility's name as text (kept for older clients; the same as the facility record's name once <see cref="FacilityId"/> is set).</summary>
    public string? Facility { get; set; }

    /// <summary>Chunk 57a: the facility record the job is at, or null for a job whose facility is only text.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>Chunk 57a: the facility's client. Filled by Get, List, Create and Update; null on the other responses that carry a job.</summary>
    public Guid? ClientId { get; set; }
    public string? ClientName { get; set; }
    public string? Summary { get; set; }
    public string? EmploymentType { get; set; }
    public DateTime? StartDate { get; set; }
    public int? DurationWeeks { get; set; }
    public string? Shift { get; set; }

    /// <summary>The job's colour on the board (Chunk 52d): a palette key, or null for none.</summary>
    public string? Color { get; set; }

    /// <summary>Chunk 46c: the integration client that owns this job's content, or null for a job HireHub
    /// created. When set the job form shows a "Managed by {IntegrationClientName}" badge and its client-owned
    /// fields read-only; JobService.Update and the status/posting events refuse a staff write with 409
    /// <c>job_managed_by_integration</c>. The name is filled by Get/List (the client's current name).</summary>
    public Guid? IntegrationClientId { get; set; }
    public string? IntegrationClientName { get; set; }

    /// <summary>Where a client-owned job is applied for on the client's own site (career site shows "Apply on
    /// {source}"). Null on a HireHub-native job.</summary>
    public string? ExternalUrl { get; set; }
}

/// <summary>Editable Job fields with no dedicated write path of their own (Title/Description/
/// Location) — everything else on Job (IsOpen/IsPosted/RecruiterUserId/...) is written only
/// through its own purpose-built method (RecordEvent/SetRecruiter/...), never through a generic
/// edit, so this model deliberately does not carry them. TIER0-CHUNK6-SPEC.md added
/// Description/Location with no existing way to set them after Create — this model and
/// JobService.Update close that gap.</summary>
public class UpdateJobModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Location { get; set; }

    public decimal? CompensationMin { get; set; }
    public decimal? CompensationMax { get; set; }
    public string? CompensationCurrency { get; set; }
    public CompensationPeriodConstants? CompensationPeriod { get; set; }

    /// <summary>The job's colour on the board (Chunk 52d): a palette key (violet, cyan, blue, slate, amber, teal, rose, green), or null for
    /// none. The job form always sends it; an update that omits it clears the colour (full replace, like the fields above).</summary>
    public string? Color { get; set; }

    /// <summary>Chunk 57a: the facility the job is at. Null leaves the job's facility as it is (an update from before facilities existed must not wipe it); use <see cref="ClearFacility"/> to remove it.
    /// A set value also rewrites the job's text <c>Facility</c> to the facility's name. 422 <c>facility_not_found</c> / <c>facility_inactive</c>.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>Chunk 57a: true removes the job's facility (the record and the text). Ignored when <see cref="FacilityId"/> is set.</summary>
    public bool ClearFacility { get; set; }

    /// <summary>TIER0-CHUNK23-SPEC.md §0 Decision 6 — all four compensation fields are set
    /// together or all left unset; a partial range is never accepted. Mirrors
    /// CreateJobModel.Validate exactly (duplicated, not shared, matching this codebase's
    /// existing per-model Validate() convention — see e.g. RejectOfferModel/RescindOfferModel).</summary>
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var anySet = CompensationMin.HasValue || CompensationMax.HasValue
            || CompensationCurrency != null || CompensationPeriod.HasValue;
        var allSet = CompensationMin.HasValue && CompensationMax.HasValue
            && CompensationCurrency != null && CompensationPeriod.HasValue;

        if (anySet && !allSet)
        {
            yield return new ValidationResult(
                "CompensationMin, CompensationMax, CompensationCurrency and CompensationPeriod must all be set together, or all left unset.",
                [nameof(CompensationMin), nameof(CompensationMax), nameof(CompensationCurrency), nameof(CompensationPeriod)]);
        }

        if (CompensationMin is < 0)
            yield return new ValidationResult("CompensationMin must not be negative.", [nameof(CompensationMin)]);

        if (CompensationMax is < 0)
            yield return new ValidationResult("CompensationMax must not be negative.", [nameof(CompensationMax)]);

        if (allSet && CompensationMin > CompensationMax)
            yield return new ValidationResult("CompensationMin must not be greater than CompensationMax.", [nameof(CompensationMin), nameof(CompensationMax)]);

        if (CompensationCurrency != null && CompensationCurrency.Length != 3)
            yield return new ValidationResult("CompensationCurrency must be exactly 3 characters.", [nameof(CompensationCurrency)]);

        if (!string.IsNullOrWhiteSpace(Color) && BoardColorPalette.Normalize(Color) == null)
            yield return new ValidationResult($"Color must be one of: {BoardColorPalette.ValidKeysText}.", [nameof(Color)]);
    }
}

/// <summary>One row of a Job's effective-dated recruiter history (TIER0-CHUNK4-SPEC.md §3.5).
/// ValidTo == null means "the current row."</summary>
public class JobRecruiterHistoryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid JobId { get; set; }
    public Guid? RecruiterUserId { get; set; }
    [Required]
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
}

public class SetJobRecruiterModel : AbstractValidatableModel, IModel
{
    public Guid? RecruiterUserId { get; set; }
}

/// <summary>A single authorised headcount slot on a Job (FEATURES.md §3.4,
/// TIER0-CHUNK4-SPEC.md).</summary>
public class OpeningModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid JobId { get; set; }
    [Required]
    public string OpeningCode { get; set; } = string.Empty;
    [Required]
    public OpeningApprovalStatusConstants ApprovalStatus { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? CloseReason { get; set; }
    public Guid? FilledByTicketId { get; set; }
}

/// <summary>No caller-supplied fields — OpeningCode is service-generated and every other column
/// starts at its default (Pending, unset timestamps). Kept as its own model, not a bare
/// parameterless call, so it can grow without a breaking route-signature change.</summary>
public class CreateOpeningModel : AbstractValidatableModel, IModel
{
}

public class RejectOpeningModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OpeningId { get; set; }
    public string? Reason { get; set; }
}

public class CloseOpeningModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OpeningId { get; set; }
    public string? CloseReason { get; set; }
}

/// <summary>Wraps ApproveOpening's OpeningId — the CommandQueryGenerator convention requires
/// every parameter after the first to be a model, never a bare value type.</summary>
public class ApproveOpeningJobModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OpeningId { get; set; }
}

public class DeleteActorJobModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid ActorId { get; set; }
}

public class RecordEventJobModel : AbstractValidatableModel, IModel
{
    [Required]
    public JobEventTypeConstants EventType { get; set; }
    public string? Note { get; set; }
}

public class CreateJobModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Title { get; set; } = string.Empty;

    /// <summary>Optional. Omitted or empty means the tenant's default pipeline.</summary>
    public Guid? PipelineId { get; set; }

    [Required]
    public bool IsConfidential { get; set; }

    public string? Description { get; set; }

    public string? Location { get; set; }

    public decimal? CompensationMin { get; set; }
    public decimal? CompensationMax { get; set; }
    public string? CompensationCurrency { get; set; }
    public CompensationPeriodConstants? CompensationPeriod { get; set; }

    /// <summary>Job-board data copied across from a child board (2026-09-29). All optional, all
    /// settable on create only - UpdateJobModel deliberately omits them, so the job form's full-replace update can never wipe them. See Job.ExternalId's doc comment.</summary>
    public string? ExternalId { get; set; }
    public string? Specialty { get; set; }
    public string? Facility { get; set; }

    /// <summary>Chunk 57a: the facility record the job is at. When set it wins over <see cref="Facility"/>: the job's text facility is written with the facility's name. 422 <c>facility_not_found</c> / <c>facility_inactive</c>.</summary>
    public Guid? FacilityId { get; set; }
    public string? Summary { get; set; }
    public string? EmploymentType { get; set; }
    public DateTime? StartDate { get; set; }
    public int? DurationWeeks { get; set; }
    public string? Shift { get; set; }

    /// <summary>The job's colour on the board (Chunk 52d): a palette key, or null for none.</summary>
    public string? Color { get; set; }

    /// <summary>TIER0-CHUNK23-SPEC.md §0 Decision 6 — all four compensation fields are set
    /// together or all left unset; a partial range is never accepted. Mirrors
    /// UpdateJobModel.Validate exactly (duplicated, not shared, matching this codebase's
    /// existing per-model Validate() convention — see e.g. RejectOfferModel/RescindOfferModel).</summary>
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var anySet = CompensationMin.HasValue || CompensationMax.HasValue
            || CompensationCurrency != null || CompensationPeriod.HasValue;
        var allSet = CompensationMin.HasValue && CompensationMax.HasValue
            && CompensationCurrency != null && CompensationPeriod.HasValue;

        if (anySet && !allSet)
        {
            yield return new ValidationResult(
                "CompensationMin, CompensationMax, CompensationCurrency and CompensationPeriod must all be set together, or all left unset.",
                [nameof(CompensationMin), nameof(CompensationMax), nameof(CompensationCurrency), nameof(CompensationPeriod)]);
        }

        if (CompensationMin is < 0)
            yield return new ValidationResult("CompensationMin must not be negative.", [nameof(CompensationMin)]);

        if (CompensationMax is < 0)
            yield return new ValidationResult("CompensationMax must not be negative.", [nameof(CompensationMax)]);

        if (allSet && CompensationMin > CompensationMax)
            yield return new ValidationResult("CompensationMin must not be greater than CompensationMax.", [nameof(CompensationMin), nameof(CompensationMax)]);

        if (CompensationCurrency != null && CompensationCurrency.Length != 3)
            yield return new ValidationResult("CompensationCurrency must be exactly 3 characters.", [nameof(CompensationCurrency)]);

        if (!string.IsNullOrWhiteSpace(Color) && BoardColorPalette.Normalize(Color) == null)
            yield return new ValidationResult($"Color must be one of: {BoardColorPalette.ValidKeysText}.", [nameof(Color)]);

        if (DurationWeeks is < 0)
            yield return new ValidationResult("DurationWeeks must not be negative.", [nameof(DurationWeeks)]);
    }
}

/// <summary>One row of JobService.ListActors — a person holding a role on this job
/// (TIER0-CHUNK2-SPEC.md).</summary>
public class JobRoleActorModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid JobId { get; set; }
    [Required]
    public JobRoleConstants JobRole { get; set; }
    [Required]
    public Guid UserId { get; set; }
}

public class CreateJobRoleActorModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid UserId { get; set; }
    [Required]
    public JobRoleConstants JobRole { get; set; }
}

/// <summary>One row of a job's lifecycle history.</summary>
public class JobEventModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public JobEventTypeConstants EventType { get; set; }
    [Required]
    public DateTime OccurredAt { get; set; }
    public Guid? ActorUserId { get; set; }
    public string? Note { get; set; }
}

/// <summary>One row of a Job's posting-content history (TIER0-CHUNK21-SPEC.md §0 Decision 17) —
/// a point-in-time capture of Title/Description/Location taken the moment a Posted JobEvent went
/// live. Written only by JobService.RecordEvent's Posted branch; read via
/// JobService.GetPostingHistory.</summary>
public class JobPostingSnapshotModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid JobId { get; set; }
    [Required]
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Location { get; set; }
    [Required]
    public DateTime CapturedAt { get; set; }

    /// <summary>Mirrors Job.CompensationMin/Max/Currency/Period at the moment this snapshot was
    /// captured (TIER0-CHUNK23-SPEC.md §0 Decision 12). Never a write target — no validation
    /// needed.</summary>
    public decimal? CompensationMin { get; set; }
    public decimal? CompensationMax { get; set; }
    public string? CompensationCurrency { get; set; }
    public CompensationPeriodConstants? CompensationPeriod { get; set; }
}
