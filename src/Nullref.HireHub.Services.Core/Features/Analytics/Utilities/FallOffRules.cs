using System.Globalization;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One assignment as the fall-off report reads it: its planned start, its stored status, who called it off and why, and the group it is credited to (a null key is the "Unassigned" / "Unknown" row).</summary>
public sealed record FallOffRow(
    Guid AssignmentId,
    DateOnly Start,
    AssignmentStatusConstants? Status,
    AssignmentCancelledByConstants? CancelledBy,
    Guid? ReasonId,
    string? ReasonName,
    string? GroupKey,
    string GroupLabel);

/// <summary>
/// The rules of the fall-off report (Chunk 67a), pure so they are testable without a database.
///
/// <b>Fall-off.</b> An assignment cancelled before it started (<c>Cancelled</c>) or ended early (<c>EndedEarly</c>): <see cref="AssignmentRules.IsFallOff"/>. Before or after the start comes from the status, never from <c>CancelledAt</c> against the start date.
/// <b>Denominator</b> ("due to start"): assignments whose planned start date is in the range and not after today, cancelled ones included, so a cancelled assignment counts once and a future Scheduled one not at all. A cancelled assignment counts in the
/// month of its planned start date. Rate = fall-offs over due to start, three decimal places.
/// <b>Party.</b> Who called it off, from <c>CancelledBy</c>; a row from before the chunk has none and is reported as "Unknown", as is a missing reason.
/// <b>Small N.</b> A month, group or whole report with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> due to start keeps that N and nothing else; a suppressed whole report also has no party rows.
/// </summary>
public static class FallOffRules
{
    public const int MaxRangeDays = 366;
    public const int TrendMonths = 12;
    public const string GroupByRecruiter = "recruiter";
    public const string GroupByClient = "client";
    public const string GroupBySpecialty = "specialty";
    public const string UnknownLabel = "Unknown";

    /// <summary>recruiter (the default), client or specialty, trimmed and case-insensitive; null for anything else.</summary>
    public static string? ParseGroupBy(string? groupBy)
    {
        var value = string.IsNullOrWhiteSpace(groupBy) ? GroupByRecruiter : groupBy.Trim().ToLowerInvariant();
        return value is GroupByRecruiter or GroupByClient or GroupBySpecialty ? value : null;
    }

    /// <summary>422 when the start is after the end or the range is longer than <see cref="MaxRangeDays"/> days.</summary>
    public static void ValidateRange(DateOnly from, DateOnly to)
    {
        if (from > to)
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");

        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
            throw new RequestValidationException(nameof(to), $"The date range can be at most {MaxRangeDays} days.");
    }

    /// <summary>The first day of the first of the <see cref="TrendMonths"/> months that end with the month of <paramref name="to"/>.</summary>
    public static DateOnly TrendStart(DateOnly to) => new DateOnly(to.Year, to.Month, 1).AddMonths(-(TrendMonths - 1));

    /// <summary>The last day of the month of <paramref name="to"/>.</summary>
    public static DateOnly TrendEnd(DateOnly to) => new DateOnly(to.Year, to.Month, 1).AddMonths(1).AddDays(-1);

    public static decimal? Rate(int fallOffs, int dueToStart)
        => dueToStart <= 0 ? null : Math.Round((decimal)fallOffs / dueToStart, 3, MidpointRounding.AwayFromZero);

    public static string PartyLabel(AssignmentCancelledByConstants? by) => by switch
    {
        AssignmentCancelledByConstants.Clinician => "Clinician",
        AssignmentCancelledByConstants.Facility => "Facility",
        AssignmentCancelledByConstants.Agency => "Agency",
        _ => UnknownLabel,
    };

    public static FallOffReportModel Build(IEnumerable<FallOffRow> rows, DateOnly from, DateOnly to, DateOnly today, string groupBy)
    {
        var minimum = AnalyticsSuppressionHelper.MinimumSampleSize;
        var due = rows.Where(x => x.Start <= today).ToList();
        var inRange = due.Where(x => x.Start >= from && x.Start <= to).ToList();
        var fallOffs = inRange.Where(x => AssignmentRules.IsFallOff(x.Status)).ToList();
        var suppressed = inRange.Count < minimum;

        var report = new FallOffReportModel
        {
            From = from,
            To = to,
            GroupBy = groupBy,
            MinimumSampleSize = minimum,
            IsSuppressed = suppressed,
            DueToStart = inRange.Count,
            Months = Months(due, to),
            Groups = Groups(inRange, minimum),
        };

        if (suppressed)
        {
            report.Summary = $"Fewer than {minimum} placements were due to start in this range ({inRange.Count}), so the fall-off rate is withheld.";
            return report;
        }

        var before = fallOffs.Count(x => AssignmentRules.FellOffBeforeStart(x.Status));
        report.FallOffs = fallOffs.Count;
        report.BeforeStart = before;
        report.AfterStart = fallOffs.Count - before;
        report.Rate = Rate(fallOffs.Count, inRange.Count);
        report.ByParty = Parties(fallOffs);
        report.Summary = Summary(report, fallOffs);
        return report;
    }

    /// <summary>The 12 calendar months ending with the month of <paramref name="to"/>, oldest first, whatever the report's own range is.</summary>
    public static List<FallOffMonthModel> Months(IReadOnlyCollection<FallOffRow> due, DateOnly to)
    {
        var minimum = AnalyticsSuppressionHelper.MinimumSampleSize;
        var first = TrendStart(to);
        var months = new List<FallOffMonthModel>();
        for (var i = 0; i < TrendMonths; i++)
        {
            var start = first.AddMonths(i);
            var inMonth = due.Where(x => x.Start.Year == start.Year && x.Start.Month == start.Month).ToList();
            var month = new FallOffMonthModel { MonthStart = start, DueToStart = inMonth.Count, IsSuppressed = inMonth.Count < minimum };
            if (!month.IsSuppressed)
            {
                var count = inMonth.Count(x => AssignmentRules.IsFallOff(x.Status));
                month.FallOffs = count;
                month.Rate = Rate(count, inMonth.Count);
            }

            months.Add(month);
        }

        return months;
    }

    /// <summary>One row per party and reason, biggest first; Unknown last within a tie.</summary>
    public static List<FallOffPartyRowModel> Parties(IEnumerable<FallOffRow> fallOffs)
        => fallOffs
            .GroupBy(x => (x.CancelledBy, x.ReasonId, ReasonName: string.IsNullOrWhiteSpace(x.ReasonName) ? UnknownLabel : x.ReasonName!))
            .Select(g => new FallOffPartyRowModel
            {
                CancelledBy = g.Key.CancelledBy,
                Label = PartyLabel(g.Key.CancelledBy),
                ReasonId = g.Key.ReasonId,
                ReasonName = g.Key.ReasonName,
                BeforeStart = g.Count(x => AssignmentRules.FellOffBeforeStart(x.Status)),
                AfterStart = g.Count(x => !AssignmentRules.FellOffBeforeStart(x.Status)),
            })
            .OrderByDescending(x => x.BeforeStart + x.AfterStart)
            .ThenBy(x => x.CancelledBy == null ? 1 : 0)
            .ThenBy(x => x.CancelledBy ?? AssignmentCancelledByConstants.Clinician)
            .ThenBy(x => x.ReasonName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static List<FallOffGroupRowModel> Groups(IReadOnlyCollection<FallOffRow> inRange, int minimum)
        => inRange
            .GroupBy(x => x.GroupKey)
            .Select(g =>
            {
                var list = g.ToList();
                var row = new FallOffGroupRowModel { Key = g.Key, Label = list[0].GroupLabel, DueToStart = list.Count, IsSuppressed = list.Count < minimum };
                if (!row.IsSuppressed)
                {
                    var fell = list.Where(x => AssignmentRules.IsFallOff(x.Status)).ToList();
                    var before = fell.Count(x => AssignmentRules.FellOffBeforeStart(x.Status));
                    row.BeforeStart = before;
                    row.AfterStart = fell.Count - before;
                    row.Rate = Rate(fell.Count, list.Count);
                }

                return row;
            })
            .OrderBy(x => x.Key == null)
            .ThenBy(x => x.IsSuppressed)
            .ThenByDescending(x => (x.BeforeStart ?? 0) + (x.AfterStart ?? 0))
            .ThenByDescending(x => x.DueToStart)
            .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .ToList();

    /// <summary>"12 of 140 placements due to start fell off (8.6%): 7 before the start, 5 during. Facilities called off the most (6)."</summary>
    public static string Summary(FallOffReportModel report, IReadOnlyCollection<FallOffRow> fallOffs)
    {
        var count = report.FallOffs ?? 0;
        if (count == 0)
            return $"None of the {report.DueToStart} placements due to start fell off.";

        var percent = ((report.Rate ?? 0m) * 100m).ToString("0.0", CultureInfo.InvariantCulture);
        var sentence = $"{count} of {report.DueToStart} placements due to start fell off ({percent}%): {report.BeforeStart} before the start, {report.AfterStart} during.";

        var top = fallOffs
            .GroupBy(x => x.CancelledBy)
            .Select(g => (By: g.Key, Count: g.Count()))
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.By == null ? 1 : 0)
            .ThenBy(x => x.By)
            .First();
        var party = top.By switch
        {
            AssignmentCancelledByConstants.Clinician => "Clinicians called off the most",
            AssignmentCancelledByConstants.Facility => "Facilities called off the most",
            AssignmentCancelledByConstants.Agency => "The agency called off the most",
            _ => "Who called it off was not recorded for the most",
        };
        return $"{sentence} {party} ({top.Count}).";
    }
}
