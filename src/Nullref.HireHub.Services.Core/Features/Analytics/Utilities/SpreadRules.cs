using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>A rate change recorded at an extension (Chunk 62a): from <see cref="AppliesFrom"/> (the day after the end date the assignment had) the new rates are in force.</summary>
public readonly record struct SpreadRateChange(DateOnly AppliesFrom, decimal? PreviousPayRate, decimal? PreviousBillRate, decimal? NewPayRate, decimal? NewBillRate);

/// <summary>An assignment reduced to what the spread needs. <see cref="PayRate"/> and <see cref="BillRate"/> are the rates now (after every extension); <see cref="Changes"/> is the history of changes, any order.</summary>
public sealed record SpreadAssignment(
    Guid Id,
    DateOnly Start,
    DateOnly End,
    decimal? PayRate,
    decimal? BillRate,
    AssignmentRatePeriodConstants? Period,
    decimal? HoursPerWeek,
    IReadOnlyList<SpreadRateChange> Changes);

/// <summary>The group a day of an assignment is credited to (a client, a facility or a recruiter). <see cref="Key"/> is stable (an id, or empty for "none").</summary>
public readonly record struct SpreadGroup(string Key, string Name, bool IsUnassigned);

/// <summary>The rates in force on one day.</summary>
public readonly record struct DayRates(decimal? PayRate, decimal? BillRate);

/// <summary>
/// The rules of the gross-profit roll-up (Chunk 62a), pure so they are testable without a database.
///
/// <b>Spread.</b> The margin of an assignment's week is <see cref="AssignmentRules.WeeklyMargin"/> (bill minus pay, times the guaranteed hours per week for an hourly rate; bill minus pay for a weekly one), which is
/// <see cref="AssignmentRules.Margin"/> over one week. The spread of a range is the sum over every <i>active day</i> of that day's weekly margin divided by seven, so a full Monday-to-Sunday week of a running assignment
/// is exactly its weekly margin, and a week in which it starts or ends is pro-rated. An active day is a day from the start date to the end date inclusive; a cancelled assignment never ran and is not passed in; one ended
/// early counts to its last day worked. It is an estimate from guaranteed hours and the rates on record, not from timesheets or invoices.
///
/// <b>Rate in force.</b> A day before a rate change uses the "previous" rates of the first change that comes after it; a day after the last change (or any day when there was none) uses the assignment's own rates, so editing
/// the current rates changes the latest period only. A change applies from the day after the end date the assignment had when it was extended. Each day uses the rates in force on that day, so an extension that raised the bill rate lifts only the weeks after the old end date.
///
/// <b>Margin band.</b> The margin as a share of the bill rate: below <see cref="ThinBelow"/> is Thin, from <see cref="StrongFrom"/> is Strong, between is Healthy. The share does not depend on the rate period or the hours.
/// An assignment without a bill rate (or with a bill rate of zero) has no band.
///
/// <b>Small N.</b> A group with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments is reduced to that N (one person's margin would otherwise be on show), and so is the whole report.
/// </summary>
public static class SpreadRules
{
    /// <summary>Longest range a request may ask for (a year, like the other activity reports).</summary>
    public const int MaxRangeDays = 366;

    /// <summary>A margin below this share of the bill rate is thin.</summary>
    public const decimal ThinBelow = 0.15m;

    /// <summary>A margin of at least this share of the bill rate is strong.</summary>
    public const decimal StrongFrom = 0.25m;

    public static readonly MarginBandConstants[] Bands = [MarginBandConstants.Thin, MarginBandConstants.Healthy, MarginBandConstants.Strong];

    public const string GroupByClient = "client";
    public const string GroupByFacility = "facility";
    public const string GroupByRecruiter = "recruiter";

    /// <summary>Parses the grouping: null or empty is "client". Returns null with an error message for anything but client, facility or recruiter.</summary>
    public static string? ParseGroupBy(string? value, out string? error)
    {
        error = null;
        var key = string.IsNullOrWhiteSpace(value) ? GroupByClient : value.Trim().ToLowerInvariant();
        if (key is GroupByClient or GroupByFacility or GroupByRecruiter)
            return key;

        error = "groupBy must be client, facility or recruiter.";
        return null;
    }

    /// <summary>The rates in force on <paramref name="day"/>. Changes apply from their <see cref="SpreadRateChange.AppliesFrom"/>; before the first one the "previous" rates of the first change are in force.</summary>
    public static DayRates RateOn(SpreadAssignment assignment, DateOnly day)
    {
        // The rates in force are those "before" the first change that has not happened yet; after the last change they are the assignment's own (so an edit of the current rates reaches the latest period).
        var next = assignment.Changes.Where(x => x.AppliesFrom > day).OrderBy(x => x.AppliesFrom).Cast<SpreadRateChange?>().FirstOrDefault();
        return next is { } change ? new DayRates(change.PreviousPayRate, change.PreviousBillRate) : new DayRates(assignment.PayRate, assignment.BillRate);
    }

    /// <summary>Margin as a share of the bill rate, 0 to 1 (it can be negative when pay is above bill); null without both rates or with a bill rate of zero.</summary>
    public static decimal? MarginShare(decimal? payRate, decimal? billRate)
        => payRate is { } pay && billRate is { } bill && bill > 0 ? (bill - pay) / bill : null;

    public static MarginBandConstants BandOf(decimal share) => share < ThinBelow ? MarginBandConstants.Thin : share >= StrongFrom ? MarginBandConstants.Strong : MarginBandConstants.Healthy;

    /// <summary>The band of rates, null without a bill rate.</summary>
    public static MarginBandConstants? BandOf(decimal? payRate, decimal? billRate) => MarginShare(payRate, billRate) is { } share ? BandOf(share) : null;

    /// <summary>The band an assignment is in on the day closest to <paramref name="today"/> within its dates (today, else its first or last day), from the rates in force that day. Null when the rates give no band.</summary>
    public static MarginBandConstants? BandAround(SpreadAssignment assignment, DateOnly today)
    {
        var day = today < assignment.Start ? assignment.Start : today > assignment.End ? assignment.End : today;
        var rates = RateOn(assignment, day);
        return BandOf(rates.PayRate, rates.BillRate);
    }

    public static string BandName(MarginBandConstants band) => band switch
    {
        MarginBandConstants.Thin => "Thin",
        MarginBandConstants.Healthy => "Healthy",
        _ => "Strong",
    };

    public static string BandDescription(MarginBandConstants band) => band switch
    {
        MarginBandConstants.Thin => $"Margin below {ThinBelow:P0} of the bill rate",
        MarginBandConstants.Healthy => $"Margin from {ThinBelow:P0} up to {StrongFrom:P0} of the bill rate",
        _ => $"Margin of {StrongFrom:P0} of the bill rate or more",
    };

    /// <summary>The spread of one assignment inside a range: the sum of the daily shares of its weekly margin, and how many days that was. Days whose rates give no weekly margin (no rates, or an hourly rate without hours) add nothing.</summary>
    public static (decimal Spread, int Days) SpreadIn(SpreadAssignment assignment, DateOnly from, DateOnly to)
    {
        var total = 0m;
        var days = 0;
        foreach (var day in ActiveDays(assignment, from, to))
        {
            var rates = RateOn(assignment, day);
            if (AssignmentRules.WeeklyMargin(rates.PayRate, rates.BillRate, assignment.Period, assignment.HoursPerWeek) is not { } weekly)
                continue;

            total += weekly / 7m;
            days++;
        }

        return (Math.Round(total, 2, MidpointRounding.AwayFromZero), days);
    }

    /// <summary>Unrounded totals over a range (Chunk 65a): <see cref="Spread"/> and <see cref="Days"/> as <see cref="SpreadIn"/> but unrounded, and, over only the days that also have guaranteed hours above zero, their <see cref="HourDaysSpread"/> and <see cref="Hours"/>.</summary>
    public readonly record struct DayTotals(decimal Spread, int Days, decimal HourDaysSpread, decimal Hours);

    /// <summary>One pass over the active days of the range for the client scorecard: the unrounded spread (so a sum over assignments equals <see cref="Build"/>'s total), and the spread and guaranteed hours of the days that have hours.</summary>
    public static DayTotals TotalsIn(SpreadAssignment assignment, DateOnly from, DateOnly to)
    {
        decimal spread = 0m, hourSpread = 0m, hours = 0m;
        var days = 0;
        foreach (var day in ActiveDays(assignment, from, to))
        {
            var rates = RateOn(assignment, day);
            if (AssignmentRules.WeeklyMargin(rates.PayRate, rates.BillRate, assignment.Period, assignment.HoursPerWeek) is not { } weekly)
                continue;

            spread += weekly / 7m;
            days++;
            if (assignment.HoursPerWeek is > 0)
            {
                hourSpread += weekly / 7m;
                hours += assignment.HoursPerWeek.Value / 7m;
            }
        }

        return new DayTotals(spread, days, hourSpread, hours);
    }

    /// <summary>The guaranteed hours of a range: the sum of HoursPerWeek / 7 over the active days that have a weekly margin (and hours above zero). The denominator of GP per hour.</summary>
    public static decimal HoursIn(SpreadAssignment assignment, DateOnly from, DateOnly to) => TotalsIn(assignment, from, to).Hours;

    private static IEnumerable<DateOnly> ActiveDays(SpreadAssignment assignment, DateOnly from, DateOnly to)
    {
        var first = assignment.Start > from ? assignment.Start : from;
        var last = assignment.End < to ? assignment.End : to;
        for (var day = first; day <= last; day = day.AddDays(1))
            yield return day;
    }

    private sealed class Accumulator
    {
        public SpreadGroup Group { get; init; }
        public decimal Spread { get; set; }
        public decimal BillWeeks { get; set; }
        public decimal[] BandSpread { get; } = new decimal[3];
        public int[] BandCount { get; } = new int[3];
        public HashSet<Guid> Assignments { get; } = [];
    }

    /// <summary>
    /// Builds the report rows. <paramref name="groupOf"/> says which group a day of an assignment is credited to (constant for a client or facility, the recruiter on the job that day for the recruiter grouping).
    /// Assignments that gave no margin on any day (no rates, no hours for an hourly rate) are counted in <see cref="SpreadReportModel.AssignmentsWithoutRates"/> and are in no row.
    /// </summary>
    public static SpreadReportModel Build(IEnumerable<SpreadAssignment> assignments, DateOnly from, DateOnly to, string groupBy, Func<SpreadAssignment, DateOnly, SpreadGroup> groupOf)
    {
        var minimum = AnalyticsSuppressionHelper.MinimumSampleSize;
        var rangeWeeks = (to.DayNumber - from.DayNumber + 1) / 7m;
        var groups = new Dictionary<string, Accumulator>();
        var counted = new HashSet<Guid>();
        var bandCounts = new int[3];
        var withoutRates = 0;
        decimal totalSpread = 0, totalBill = 0;

        foreach (var assignment in assignments)
        {
            var touched = new Dictionary<string, MarginBandConstants>();
            foreach (var day in ActiveDays(assignment, from, to))
            {
                var rates = RateOn(assignment, day);
                if (AssignmentRules.WeeklyMargin(rates.PayRate, rates.BillRate, assignment.Period, assignment.HoursPerWeek) is not { } weekly)
                    continue;

                var share = MarginShare(rates.PayRate, rates.BillRate);
                var band = share is { } s ? BandOf(s) : MarginBandConstants.Thin;
                var group = groupOf(assignment, day);
                if (!groups.TryGetValue(group.Key, out var acc))
                    groups[group.Key] = acc = new Accumulator { Group = group };

                var daily = weekly / 7m;
                acc.Spread += daily;
                acc.BandSpread[(int)band] += daily;
                acc.BillWeeks += (AssignmentRules.WeeklyBill(rates.BillRate, assignment.Period, assignment.HoursPerWeek) ?? 0m) / 7m;
                acc.Assignments.Add(assignment.Id);
                touched[group.Key] = band;
                totalSpread += daily;
                totalBill += (AssignmentRules.WeeklyBill(rates.BillRate, assignment.Period, assignment.HoursPerWeek) ?? 0m) / 7m;
            }

            if (touched.Count == 0)
            {
                // Only an assignment that overlaps the range at all can be "without rates".
                if (assignment.End >= from && assignment.Start <= to)
                    withoutRates++;
                continue;
            }

            counted.Add(assignment.Id);
            foreach (var (key, band) in touched)
                groups[key].BandCount[(int)band]++;
            bandCounts[(int)touched.Values.Last()]++;
        }

        var rows = groups.Values.Select(acc =>
        {
            var suppressed = acc.Assignments.Count < minimum;
            var row = new SpreadRowModel
            {
                Key = acc.Group.Key,
                Name = acc.Group.Name,
                IsUnassigned = acc.Group.IsUnassigned,
                AssignmentCount = acc.Assignments.Count,
                IsSuppressed = suppressed,
            };

            if (!suppressed)
            {
                row.Spread = Round2(acc.Spread);
                row.SpreadPerWeek = rangeWeeks > 0 ? Round2(acc.Spread / rangeWeeks) : null;
                row.MarginShare = acc.BillWeeks > 0 ? Math.Round(acc.Spread / acc.BillWeeks, 3, MidpointRounding.AwayFromZero) : null;
                row.BandCounts = acc.BandCount.ToList();
                row.BandSpreadPerWeek = acc.BandSpread.Select(x => rangeWeeks > 0 ? Round2(x / rangeWeeks) : 0m).ToList();
            }

            return row;
        })
        .OrderBy(x => x.IsUnassigned)
        .ThenBy(x => x.IsSuppressed)
        .ThenByDescending(x => x.Spread ?? 0m)
        .ThenByDescending(x => x.AssignmentCount)
        .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
        .ThenBy(x => x.Key, StringComparer.Ordinal)
        .ToList();

        var report = new SpreadReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = from,
            To = to,
            GroupBy = groupBy,
            MinimumSampleSize = minimum,
            ThinBelow = ThinBelow,
            StrongFrom = StrongFrom,
            Bands = Bands.Select(x => new SpreadBandModel { Band = x, Name = BandName(x), Description = BandDescription(x) }).ToList(),
            AssignmentCount = counted.Count,
            AssignmentsWithoutRates = withoutRates,
            IsSuppressed = counted.Count < minimum,
            Rows = rows,
        };

        if (!report.IsSuppressed)
        {
            report.TotalSpread = Round2(totalSpread);
            report.TotalSpreadPerWeek = rangeWeeks > 0 ? Round2(totalSpread / rangeWeeks) : null;
            report.TotalMarginShare = totalBill > 0 ? Math.Round(totalSpread / totalBill, 3, MidpointRounding.AwayFromZero) : null;
            report.BandCounts = bandCounts.ToList();
        }

        return report;
    }

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
