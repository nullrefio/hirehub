using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>
/// The rules of the heads-on-billing report (Chunk 64a), pure so they are testable without a database. A week's heads are the distinct clinicians (<c>Assignment.CandidateId</c>) with a non-cancelled assignment covering at least one day of
/// the Monday-to-Sunday week; the caller passes only non-cancelled assignments (an early end already carries its last day worked as its end date). Weeks up to and including the current one are worked, later ones are booked. The default range is
/// <see cref="DefaultWeeksBack"/> weeks before the current week to <see cref="DefaultWeeksAhead"/> weeks after it; the longest is <see cref="MaxRangeDays"/> days. Fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> distinct clinicians in the whole
/// range reduces the report to that N. One person with two candidate records can count twice (a known gap).
/// </summary>
public static class HeadsOnBillingRules
{
    public const int MaxRangeDays = 371;
    public const int DefaultWeeksBack = 25;
    public const int DefaultWeeksAhead = 13;

    /// <summary>The Monday-to-Sunday range for the two optional dates (each widened to its week). A missing date takes the default; a start after the end, or more than <see cref="MaxRangeDays"/> days, is a 422.</summary>
    public static (DateOnly From, DateOnly To) Resolve(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var thisMonday = OpeningsFlowRules.MondayOf(today);
        var start = OpeningsFlowRules.MondayOf(from ?? thisMonday.AddDays(-7 * DefaultWeeksBack));
        var end = SundayOf(to ?? thisMonday.AddDays(7 * DefaultWeeksAhead));
        if (start > end)
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");

        if (end.DayNumber - start.DayNumber + 1 > MaxRangeDays)
            throw new RequestValidationException(nameof(to), $"The date range can be at most {MaxRangeDays} days.");

        return (start, end);
    }

    public static DateOnly SundayOf(DateOnly day) => OpeningsFlowRules.MondayOf(day).AddDays(6);

    public static HeadsOnBillingReportModel Build(IEnumerable<(Guid CandidateId, DateOnly Start, DateOnly End)> rows, DateOnly from, DateOnly to, DateOnly today)
    {
        var (start, end) = Resolve(from, to, today);
        var list = rows.Where(x => x.Start <= end && x.End >= start).ToList();
        var weekCount = (end.DayNumber - start.DayNumber + 1) / 7;
        var sets = Enumerable.Range(0, weekCount).Select(_ => new HashSet<Guid>()).ToArray();
        foreach (var row in list)
        {
            var first = Math.Max(0, (row.Start.DayNumber - start.DayNumber) / 7);
            var firstWeek = row.Start < start ? 0 : first;
            var lastWeek = Math.Min(weekCount - 1, (row.End.DayNumber - start.DayNumber) / 7);
            for (var i = firstWeek; i <= lastWeek; i++)
                sets[i].Add(row.CandidateId);
        }

        var distinct = list.Select(x => x.CandidateId).Distinct().Count();
        var suppressed = distinct < AnalyticsSuppressionHelper.MinimumSampleSize;
        var report = new HeadsOnBillingReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = start,
            To = end,
            Today = today,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            IsSuppressed = suppressed,
            CandidateCount = distinct,
        };

        for (var i = 0; i < weekCount; i++)
        {
            var weekStart = start.AddDays(7 * i);
            report.Weeks.Add(new HeadsOnBillingWeekModel
            {
                WeekStart = weekStart,
                WeekEnd = weekStart.AddDays(6),
                IsCurrent = weekStart <= today && today <= weekStart.AddDays(6),
                IsFuture = weekStart > today,
                Heads = suppressed ? null : sets[i].Count,
            });
        }

        return report;
    }
}
