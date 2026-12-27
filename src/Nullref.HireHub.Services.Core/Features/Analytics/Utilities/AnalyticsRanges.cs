using Nullref.HireHub.Services.Core.Features.Analytics.Services;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>
/// The default date ranges of the day-based and week-based reports, in one place (they were private to the analytics controller until Chunk 59c, when the CSV export needed the same defaults): <see cref="Days"/> for the flow, yield and
/// recruiter-conversion reports (the trailing <see cref="AnalyticsService.DefaultWindowDays"/> days ending today), <see cref="Weeks"/> for the openings-flow report (whole weeks, <see cref="OpeningsFlowRules.DefaultWeeks"/> of them).
/// </summary>
public static class AnalyticsRanges
{
    public static (DateOnly From, DateOnly To) Days(DateOnly? from, DateOnly? to)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? end.AddDays(-(AnalyticsService.DefaultWindowDays - 1));
        return (start, end);
    }

    /// <summary>Chunk 67a: the default of the placement-outcome reports: from the first day of the month <paramref name="months"/> - 1 months before the month of the end (a missing end is today) to the end, so the trailing 12 months are whole calendar months and never more than 366 days.</summary>
    public static (DateOnly From, DateOnly To) Months(DateOnly? from, DateOnly? to, int months)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? new DateOnly(end.Year, end.Month, 1).AddMonths(-(months - 1));
        return (start, end);
    }

    public static (DateOnly From, DateOnly To) Weeks(DateOnly? from, DateOnly? to)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? OpeningsFlowRules.MondayOf(end).AddDays(-7 * (OpeningsFlowRules.DefaultWeeks - 1));
        return (start, end);
    }
}
