namespace Nullref.HireHub.Services.Core.Features.Job.Models;

/// <summary>
/// What an integration client pushed for one job it owns (Chunk 46c, INTEGRATION-API-SPEC.md 6.2), already validated
/// and normalised by the Integration feature and handed to <c>IJobService.CreateFromIntegration</c> /
/// <c>UpdateFromIntegration</c>. Deliberately not an <c>IModel</c>: it is an internal hand-over between two services,
/// never bound from a request and never part of an API document. It is a full replace of the client-owned fields (a
/// field left out arrives as null and clears the stored value), plus the lifecycle the client asks for.
/// </summary>
public sealed record IntegrationJobPush(
    string ExternalId,
    string ClientName,
    string Title,
    string? Summary,
    string? Description,
    string? Location,
    string? Specialty,
    string? Facility,
    string? FacilityExternalId,
    string? EmploymentType,
    DateTime? StartDate,
    int? DurationWeeks,
    string? Shift,
    decimal? CompensationMin,
    decimal? CompensationMax,
    string? CompensationCurrency,
    CompensationPeriodConstants? CompensationPeriod,
    string? ExternalUrl,
    IntegrationJobStatusConstants Status,
    bool PostToCareerSite,
    DateTime? SourceUpdatedAt)
{
    /// <summary>True when all four compensation fields are set (the shape a posting rule needs).</summary>
    public bool HasFullCompensationRange
        => CompensationMin.HasValue && CompensationMax.HasValue && CompensationCurrency != null && CompensationPeriod.HasValue;

    /// <summary>The job becomes (or stays) publicly visible only while it is Open AND the client asked for the career site.</summary>
    public bool WantsPosted => PostToCareerSite && Status == IntegrationJobStatusConstants.Open;
}
