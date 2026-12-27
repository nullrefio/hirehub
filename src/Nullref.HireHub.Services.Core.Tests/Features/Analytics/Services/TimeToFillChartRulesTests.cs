using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 63c: the pure rules of the time-to-fill control chart.</summary>
public class TimeToFillChartRulesTests
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly From = DateOnly.FromDateTime(Day0);
    private static readonly DateOnly To = From.AddDays(120);

    /// <summary>A hire applied <paramref name="days"/> days before it was hired, on day <paramref name="hireDay"/>.</summary>
    private static TimeToFillHire Hire(int hireDay, double days, double? submittedDaysBefore = null)
    {
        var hired = Day0.AddDays(hireDay).AddHours(12);
        return new TimeToFillHire(Guid.NewGuid(), hired.AddDays(-days), submittedDaysBefore is { } s ? hired.AddDays(-s) : null, hired);
    }

    private static List<TimeToFillHire> Series(params double[] days) => days.Select((d, i) => Hire(i + 20, d)).ToList();

    [Fact]
    public void FewerThanFiveHires_AreReducedToTheirCount()
    {
        var report = TimeToFillChartRules.Build(Series(10, 20, 30, 40), From, To, 5);

        Assert.True(report.IsSuppressed);
        Assert.Equal(4, report.HireCount);
        Assert.Empty(report.Points);
        Assert.Null(report.AverageDays);
        Assert.Null(report.StdDevDays);
        Assert.Equal(0, report.OutlierCount);
    }

    [Fact]
    public void NoHires_IsSuppressedWithAZeroCount()
    {
        var report = TimeToFillChartRules.Build([], From, To, 5);

        Assert.True(report.IsSuppressed);
        Assert.Equal(0, report.HireCount);
    }

    [Fact]
    public void FiveHires_AreShown_InHireOrder_WithTheMeanAndTheSampleStandardDeviation()
    {
        var hires = new List<TimeToFillHire> { Hire(30, 40), Hire(10, 10), Hire(20, 20), Hire(25, 30), Hire(15, 15) };

        var report = TimeToFillChartRules.Build(hires, From, To, 5);

        Assert.False(report.IsSuppressed);
        Assert.Equal([10d, 15d, 20d, 30d, 40d], report.Points.Select(x => x.Days));
        Assert.Equal(23, report.AverageDays);
        Assert.Equal(Math.Round(TimeToFillChartRules.SampleStdDev([10, 15, 20, 30, 40]), 2), report.StdDevDays);
        Assert.All(report.Points, x => Assert.Null(x.RollingAverageDays));
        Assert.All(report.Points, x => Assert.Equal("Applied", x.Basis));
    }

    [Fact]
    public void TheRollingAverageAndDeviation_StartAtTheTenthHire_AndSlideOverTheLastTen()
    {
        var days = Enumerable.Range(1, 12).Select(i => (double)i * 2).ToArray();

        var report = TimeToFillChartRules.Build(Series(days), From, To, 5);

        Assert.All(report.Points.Take(9), x => Assert.Null(x.RollingAverageDays));
        Assert.All(report.Points.Take(9), x => Assert.Null(x.RollingStdDevDays));
        Assert.Equal(11, report.Points[9].RollingAverageDays);   // mean of 2..20
        Assert.Equal(13, report.Points[10].RollingAverageDays);  // mean of 4..22
        Assert.Equal(Math.Round(TimeToFillChartRules.SampleStdDev(days.Skip(2).Take(10).ToList()), 2), report.Points[11].RollingStdDevDays);
    }

    [Fact]
    public void ADotFarBeyondTheQuartiles_IsAnOutlier_AndTheOthersAreNot()
    {
        var report = TimeToFillChartRules.Build(Series(20, 22, 24, 26, 28, 30, 200), From, To, 5);

        Assert.Equal(1, report.OutlierCount);
        Assert.True(report.Points.Single(x => x.Days == 200).IsOutlier);
        Assert.DoesNotContain(report.Points.Where(x => x.Days < 100), x => x.IsOutlier);
    }

    [Fact]
    public void WithoutSpread_NothingIsAnOutlier()
    {
        var report = TimeToFillChartRules.Build(Series(20, 20, 20, 20, 20, 20), From, To, 5);

        Assert.Equal(0, report.OutlierCount);
        Assert.Equal(0, report.StdDevDays);
    }

    [Fact]
    public void ATicketThatWentThroughSubmittedToClient_IsCountedFromTheSubmittal_TheOthersFromTheApplication()
    {
        var hires = new List<TimeToFillHire> { Hire(20, 60, submittedDaysBefore: 12), Hire(21, 30), Hire(22, 31), Hire(23, 32), Hire(24, 33) };

        var report = TimeToFillChartRules.Build(hires, From, To, 5);

        var submitted = report.Points.Single(x => x.Basis == "Submitted");
        Assert.Equal(12, submitted.Days);
        Assert.Equal(1, report.SubmittedBasisCount);
        Assert.Equal(4, report.Points.Count(x => x.Basis == "Applied"));
    }

    [Fact]
    public void ASubmittalAfterTheHire_IsIgnored_AndDaysNeverGoNegative()
    {
        var hired = Day0.AddDays(30);
        var odd = new TimeToFillHire(Guid.NewGuid(), hired.AddDays(1), hired.AddDays(2), hired);   // applied after hired: clock skew
        var hires = new List<TimeToFillHire> { odd, Hire(31, 5), Hire(32, 6), Hire(33, 7), Hire(34, 8) };

        var report = TimeToFillChartRules.Build(hires, From, To, 5);

        Assert.Equal(0, report.Points[0].Days);
        Assert.Equal("Applied", report.Points[0].Basis);
    }

    [Fact]
    public void Quantile_InterpolatesBetweenNeighbours()
    {
        Assert.Equal(2.5, TimeToFillChartRules.Quantile([1, 2, 3, 4], 0.5));
        Assert.Equal(1.75, TimeToFillChartRules.Quantile([1, 2, 3, 4], 0.25));
        Assert.Equal(0, TimeToFillChartRules.Quantile([], 0.5));
    }
}
