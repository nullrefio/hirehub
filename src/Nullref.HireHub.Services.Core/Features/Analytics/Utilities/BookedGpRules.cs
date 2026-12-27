using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One assignment as the booked-GP report reads it: its rate facts and whether it sits in the upside band.</summary>
public sealed record BookedGpSource(SpreadAssignment Assignment, bool InUpsideBand);

/// <summary>
/// The rules of the booked-GP report (Chunk 64a), pure so they are testable without a database.
///
/// <b>Horizon.</b> <c>weeks</c> Monday-to-Sunday weeks (1 to 26, default 13) from the Monday of today's week; week one is the current week in full, so it reads as a run-rate.
///
/// <b>Contracted.</b> For a week, the sum of <see cref="SpreadRules.SpreadIn"/> over the assignments that run in it (rates in force each day; a part week is pro-rated by days).
///
/// <b>Upside band.</b> A live assignment (no stored status), whose end date is today or later and inside the horizon, unless the newest redeploy outcome says the clinician is not interested or placed elsewhere ("extending" keeps it in).
/// Extension is not written until it happens, so every live assignment ending in the horizon counts, extended before or not. <b>Upside</b> is a synthetic four-week extension at the rates in force on the last day, run through
/// <see cref="SpreadRules.SpreadIn"/> per week and clipped to the horizon.
///
/// <b>Expected</b> = contracted + upside x the 12-month extension rate (<see cref="ExtensionRate"/>), rounded to cents; with no rate there is no expected line.
///
/// <b>Small N.</b> Fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments with usable rates reduces the report to its counts. Assignments without usable rates are counted, never guessed.
/// </summary>
public static class BookedGpRules
{
    public const int DefaultWeeks = 13;
    public const int MaxWeeks = 26;

    /// <summary>Length of the synthetic extension.</summary>
    public const int UpsideDays = 28;

    /// <summary>How far back "ended" assignments are looked at for the extension rate.</summary>
    public const int ExtensionLookbackDays = 365;

    public static int ValidateWeeks(int weeks)
        => weeks is >= 1 and <= MaxWeeks ? weeks : throw new RequestValidationException(nameof(weeks), $"weeks must be between 1 and {MaxWeeks}.");

    /// <summary>The weeks of the horizon, Monday to Sunday, from the Monday of <paramref name="today"/>.</summary>
    public static IReadOnlyList<(DateOnly Start, DateOnly End)> Horizon(DateOnly today, int weeks)
    {
        var first = OpeningsFlowRules.MondayOf(today);
        return Enumerable.Range(0, weeks).Select(i => (first.AddDays(7 * i), first.AddDays(7 * i + 6))).ToList();
    }

    /// <summary>True when the assignment adds upside: live (no stored status), ending today or later and no later than <paramref name="horizonEnd"/>, and its newest redeploy outcome is not NotInterested or PlacedElsewhere.</summary>
    public static bool InUpsideBand(DateOnly endDate, AssignmentStatusConstants? stored, RedeployOutcomeConstants? newestOutcome, DateOnly today, DateOnly horizonEnd)
        => stored == null
            && endDate >= today
            && endDate <= horizonEnd
            && newestOutcome is not (RedeployOutcomeConstants.NotInterested or RedeployOutcomeConstants.PlacedElsewhere);

    /// <summary>A four-week extension from the day after the end, at the rates in force on the last day, with no rate changes of its own.</summary>
    public static SpreadAssignment UpsideOf(SpreadAssignment a)
    {
        var rates = SpreadRules.RateOn(a, a.End);
        return new SpreadAssignment(a.Id, a.End.AddDays(1), a.End.AddDays(UpsideDays), rates.PayRate, rates.BillRate, a.Period, a.HoursPerWeek, []);
    }

    /// <summary>Extended share of the ended assignments, 0 to 1; null under the minimum sample size.</summary>
    public static decimal? ExtensionRate(int ended, int extended)
        => ended < AnalyticsSuppressionHelper.MinimumSampleSize ? null : Math.Round((decimal)extended / ended, 4, MidpointRounding.AwayFromZero);

    /// <summary><paramref name="applySmallN"/> is false only for the caller's own figures on My Desk, which (like the weekly spread tile) are shown whatever N.</summary>
    public static BookedGpReportModel Build(IEnumerable<BookedGpSource> sources, DateOnly today, int weeks, decimal? rate, int ended, int extended, bool ratesHidden, bool applySmallN = true)
    {
        var horizon = Horizon(today, weeks);
        var contracted = new decimal[weeks];
        var upside = new decimal[weeks];
        var contractedCount = new int[weeks];
        var endingCount = new int[weeks];
        int rated = 0, without = 0, ending = 0;

        foreach (var source in sources)
        {
            var any = false;
            for (var i = 0; i < weeks; i++)
            {
                var (spread, days) = SpreadRules.SpreadIn(source.Assignment, horizon[i].Start, horizon[i].End);
                if (days <= 0)
                    continue;

                contracted[i] += spread;
                contractedCount[i]++;
                any = true;
            }

            if (any)
                rated++;
            else if (source.Assignment.Start <= horizon[^1].End && source.Assignment.End >= horizon[0].Start)
                without++;

            if (!source.InUpsideBand)
                continue;

            var extension = UpsideOf(source.Assignment);
            var added = false;
            for (var i = 0; i < weeks; i++)
            {
                var (spread, days) = SpreadRules.SpreadIn(extension, horizon[i].Start, horizon[i].End);
                if (days <= 0)
                    continue;

                upside[i] += spread;
                endingCount[i]++;
                added = true;
            }

            if (added || any)
                ending++;
        }

        var suppressed = applySmallN && rated < AnalyticsSuppressionHelper.MinimumSampleSize;
        var hideMoney = ratesHidden || suppressed;
        var report = new BookedGpReportModel
        {
            ReportType = ReportTypeConstants.Snapshot,
            Today = today,
            WeekCount = weeks,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            RatesHidden = ratesHidden,
            IsSuppressed = suppressed,
            AssignmentCount = rated,
            AssignmentsWithoutRates = without,
            EndingCount = ending,
            ExtensionRate = rate,
            EndedCount = ended,
            ExtendedCount = extended,
        };

        decimal totalContracted = 0, totalUpside = 0, totalExpected = 0;
        for (var i = 0; i < weeks; i++)
        {
            var week = new BookedGpWeekModel { WeekStart = horizon[i].Start, WeekEnd = horizon[i].End, ContractedCount = contractedCount[i], EndingCount = endingCount[i] };
            if (!hideMoney)
            {
                week.Contracted = Round(contracted[i]);
                week.Upside = Round(upside[i]);
                if (rate is { } share)
                {
                    week.Expected = Round(contracted[i] + upside[i] * share);
                    totalExpected += week.Expected.Value;
                }

                totalContracted += week.Contracted.Value;
                totalUpside += week.Upside.Value;
            }

            report.Weeks.Add(week);
        }

        if (!hideMoney)
        {
            report.TotalContracted = Round(totalContracted);
            report.TotalUpside = Round(totalUpside);
            report.TotalExpected = rate == null ? null : Round(totalExpected);
        }

        return report;
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
