using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One hire, as the service hands it to <see cref="TimeToFillChartRules.Build"/>. <c>SubmittedAt</c> is the first time the ticket reached a Submitted-to-client stage before the hire, null when the pipeline has no such stage or the ticket never went through it.</summary>
public readonly record struct TimeToFillHire(Guid TicketId, DateTime AppliedAt, DateTime? SubmittedAt, DateTime HiredAt);

/// <summary>
/// Chunk 63c: the pure rules of the time-to-fill control chart. One dot per hire: x is the hire day, y is the days from the application to the hire, or from the submittal to the client to the hire when the ticket's pipeline has a
/// Submitted-to-client stage and the ticket went through it (each point says which, so a chart can show the two apart). The rolling average and the sample standard deviation use the same 10-hire window as the time-in-stage chart. An outlier is
/// outside the Tukey fences (quartile minus or plus 1.5 interquartile ranges) of the report's own hires; the fences need at least 4 hires, which the small-N rule guarantees. A report with fewer than the minimum number of hires is reduced to its N.
/// </summary>
public static class TimeToFillChartRules
{
    public const int MaxRangeDays = 366;
    public const string AppliedBasis = "Applied";
    public const string SubmittedBasis = "Submitted";

    /// <summary>The mean of each value and the <paramref name="window"/> - 1 before it, as a sample standard deviation (n - 1); null while fewer than <paramref name="window"/> values exist.</summary>
    public static List<double?> RollingStdDev(IReadOnlyList<double> values, int window = StageFlowReplay.RollingWindow)
    {
        var result = new List<double?>(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            result.Add(i + 1 >= window ? SampleStdDev(values.Skip(i + 1 - window).Take(window).ToList()) : null);
        }

        return result;
    }

    public static double SampleStdDev(IReadOnlyList<double> values)
    {
        if (values.Count < 2)
        {
            return 0;
        }

        var mean = values.Average();
        return Math.Sqrt(values.Sum(x => (x - mean) * (x - mean)) / (values.Count - 1));
    }

    /// <summary>The value at the fraction <paramref name="p"/> (0..1) of a sorted list, interpolating between neighbours.</summary>
    public static double Quantile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0)
        {
            return 0;
        }

        var position = p * (sorted.Count - 1);
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
    }

    /// <summary>The Tukey fences of a set of values: anything below the first or above the second is an outlier.</summary>
    public static (double Lower, double Upper) Fences(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        var q1 = Quantile(sorted, 0.25);
        var q3 = Quantile(sorted, 0.75);
        var iqr = q3 - q1;
        return (q1 - 1.5 * iqr, q3 + 1.5 * iqr);
    }

    public static TimeToFillChartReportModel Build(IReadOnlyCollection<TimeToFillHire> hires, DateOnly from, DateOnly to, int minimum)
    {
        var report = new TimeToFillChartReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = from,
            To = to,
            HireCount = hires.Count,
            IsSuppressed = hires.Count < minimum,
            MinimumSampleSize = minimum,
            RollingWindow = StageFlowReplay.RollingWindow,
        };

        if (report.IsSuppressed)
        {
            return report;
        }

        var ordered = hires.OrderBy(x => x.HiredAt).ThenBy(x => x.TicketId).ToList();
        var basis = ordered.Select(x => x.SubmittedAt is { } submitted && submitted <= x.HiredAt ? SubmittedBasis : AppliedBasis).ToList();
        var days = ordered
            .Select((x, i) => Math.Round(Math.Max(0, (x.HiredAt - (basis[i] == SubmittedBasis ? x.SubmittedAt!.Value : x.AppliedAt)).TotalDays), 2))
            .ToList();
        var rolling = StageFlowReplay.RollingAverage(days);
        var spread = RollingStdDev(days);
        var (lower, upper) = Fences(days);

        for (var i = 0; i < ordered.Count; i++)
        {
            var outlier = days[i] < lower || days[i] > upper;
            report.Points.Add(new TimeToFillChartPointModel
            {
                TicketId = ordered[i].TicketId,
                HireDate = DateOnly.FromDateTime(ordered[i].HiredAt),
                Days = days[i],
                Basis = basis[i],
                IsOutlier = outlier,
                RollingAverageDays = rolling[i] is { } r ? Math.Round(r, 2) : null,
                RollingStdDevDays = spread[i] is { } s ? Math.Round(s, 2) : null,
            });
        }

        report.AverageDays = Math.Round(days.Average(), 2);
        report.StdDevDays = Math.Round(SampleStdDev(days), 2);
        report.OutlierCount = report.Points.Count(x => x.IsOutlier);
        report.SubmittedBasisCount = basis.Count(x => x == SubmittedBasis);
        return report;
    }
}
