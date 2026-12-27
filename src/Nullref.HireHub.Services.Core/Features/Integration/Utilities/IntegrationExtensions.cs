using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Job.Models;

namespace Nullref.HireHub.Services.Core.Features.Integration.Utilities;

/// <summary>Entity-to-wire conversions used by the Integration feature's services.</summary>
public static class IntegrationExtensions
{
    /// <summary>Empty or whitespace-only text becomes null; anything else is trimmed.</summary>
    public static string? TrimToNull(this string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static DateTime AsUtc(this DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>A stored midnight-UTC start date as a calendar date.</summary>
    public static DateOnly? ToDateOnly(this DateTime? value) => value.HasValue ? DateOnly.FromDateTime(value.Value) : null;

    public static DateTime? ToUtcMidnight(this DateOnly? value)
        => value.HasValue ? DateTime.SpecifyKind(value.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) : null;

    /// <summary>All four columns set together, or null.</summary>
    public static IntegrationCompensationModel? ToCompensation(
        decimal? min, decimal? max, string? currency, CompensationPeriodConstants? period)
        => min.HasValue && max.HasValue && currency != null && period.HasValue
            ? new IntegrationCompensationModel { Min = min, Max = max, Currency = currency, Period = period }
            : null;

    /// <summary>The push handed to JobService: trimmed, blanks nulled, the compensation flattened, UTC times.</summary>
    public static IntegrationJobPush ToPush(this UpsertIntegrationJobModel model, string externalId, string clientName) => new(
        ExternalId: externalId,
        ClientName: clientName,
        Title: model.Title.Trim(),
        Summary: model.Summary.TrimToNull(),
        Description: model.Description.TrimToNull(),
        Location: model.Location.TrimToNull(),
        Specialty: model.Specialty.TrimToNull(),
        Facility: model.Facility.TrimToNull(),
        FacilityExternalId: model.FacilityExternalId.TrimToNull(),
        EmploymentType: model.EmploymentType.TrimToNull(),
        StartDate: model.StartDate.ToUtcMidnight(),
        DurationWeeks: model.DurationWeeks,
        Shift: model.Shift.TrimToNull(),
        CompensationMin: model.Compensation?.Min,
        CompensationMax: model.Compensation?.Max,
        CompensationCurrency: model.Compensation?.Currency?.Trim().ToUpperInvariant(),
        CompensationPeriod: model.Compensation?.Period,
        ExternalUrl: model.ExternalUrl.TrimToNull(),
        Status: model.Status!.Value,
        PostToCareerSite: model.PostToCareerSite,
        SourceUpdatedAt: model.SourceUpdatedAt.HasValue ? IntegrationTime.ToUtc(model.SourceUpdatedAt.Value) : null);
}
