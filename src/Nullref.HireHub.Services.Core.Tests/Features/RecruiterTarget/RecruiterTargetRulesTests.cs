using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterTarget;

/// <summary>Chunk 62b: the pure rules of recruiter targets: which row applies on a day (effective dating, personal over team default, 0 as "no target"), the target scaled to a range, percent of target and the row status.</summary>
public class RecruiterTargetRulesTests
{
    private static readonly Guid Ann = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Ben = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private const RecruiterTargetMetricConstants Subs = RecruiterTargetMetricConstants.Submittals;

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private static RecruiterTargetRules.TargetBook Book(params TargetRow[] rows) => new(rows);

    private static TargetRow Row(Guid? user, decimal perWeek, DateOnly from, RecruiterTargetMetricConstants metric = Subs) => new(user, metric, perWeek, from);

    // ---------- Resolve ----------

    [Fact]
    public void NoRows_MeansNoTarget_AndAnEmptyBook()
    {
        var book = Book();

        Assert.True(book.IsEmpty);
        Assert.Null(book.Resolve(Ann, Subs, D(10, 1)));
        Assert.Null(book.ForRange(Ann, Subs, D(9, 1), D(9, 30)));
    }

    [Fact]
    public void ARowAppliesFromItsFirstDay_NotBefore()
    {
        var book = Book(Row(null, 10, D(9, 15)));

        Assert.Null(book.Resolve(Ann, Subs, D(9, 14)));
        Assert.Equal(new ResolvedTarget(10, false), book.Resolve(Ann, Subs, D(9, 15)));
        Assert.Equal(new ResolvedTarget(10, false), book.Resolve(Ann, Subs, D(12, 31)));
    }

    [Fact]
    public void ALaterRowReplacesAnEarlierOne_AndAPastDayStillSeesTheOldTarget()
    {
        var book = Book(Row(null, 8, D(1, 1)), Row(null, 10, D(8, 1)), Row(null, 12, D(11, 1)));

        Assert.Equal(8m, book.Resolve(Ann, Subs, D(7, 31))!.Value.PerWeek);
        Assert.Equal(10m, book.Resolve(Ann, Subs, D(8, 1))!.Value.PerWeek);
        Assert.Equal(10m, book.Resolve(Ann, Subs, D(10, 31))!.Value.PerWeek);
        Assert.Equal(12m, book.Resolve(Ann, Subs, D(11, 1))!.Value.PerWeek);
    }

    [Fact]
    public void APersonalTargetOverridesTheTeamDefault_ForThatPersonAndMetricOnly()
    {
        var book = Book(
            Row(null, 10, D(1, 1)),
            Row(Ann, 14, D(3, 1)),
            Row(null, 5, D(1, 1), RecruiterTargetMetricConstants.Interviews));

        Assert.Equal(new ResolvedTarget(14, true), book.Resolve(Ann, Subs, D(6, 1)));
        Assert.Equal(new ResolvedTarget(10, false), book.Resolve(Ann, Subs, D(2, 28)));         // before her own row: the default
        Assert.Equal(new ResolvedTarget(10, false), book.Resolve(Ben, Subs, D(6, 1)));          // someone else: the default
        Assert.Equal(new ResolvedTarget(5, false), book.Resolve(Ann, RecruiterTargetMetricConstants.Interviews, D(6, 1)));   // another metric: untouched
        Assert.Equal(new ResolvedTarget(10, false), book.Resolve(null, Subs, D(6, 1)));
    }

    [Fact]
    public void APersonalTargetStaysEvenWhenTheTeamDefaultChangesLater()
    {
        var book = Book(Row(Ann, 14, D(1, 1)), Row(null, 20, D(6, 1)));

        Assert.Equal(new ResolvedTarget(14, true), book.Resolve(Ann, Subs, D(7, 1)));
        Assert.Equal(new ResolvedTarget(20, false), book.Resolve(Ben, Subs, D(7, 1)));
    }

    [Fact]
    public void AZeroRow_EndsTheTarget_AndAZeroPersonalRowExemptsAPersonFromTheDefault()
    {
        var ends = Book(Row(null, 10, D(1, 1)), Row(null, 0, D(6, 1)));
        Assert.NotNull(ends.Resolve(Ann, Subs, D(5, 31)));
        Assert.Null(ends.Resolve(Ann, Subs, D(6, 1)));

        var exempt = Book(Row(null, 10, D(1, 1)), Row(Ann, 0, D(2, 1)));
        Assert.Null(exempt.Resolve(Ann, Subs, D(3, 1)));
        Assert.Equal(new ResolvedTarget(10, false), exempt.Resolve(Ben, Subs, D(3, 1)));
    }

    // ---------- ForRange ----------

    [Fact]
    public void ARangeTarget_IsTheWeeklyTargetSpreadOverTheDays()
    {
        var book = Book(Row(null, 10, D(1, 1)));

        Assert.Equal(10m, book.ForRange(Ann, Subs, D(9, 7), D(9, 13))!.Value.Target);       // exactly one week
        Assert.Equal(42.86m, book.ForRange(Ann, Subs, D(9, 1), D(9, 30))!.Value.Target);    // 30 days = 300 / 7
        Assert.Equal(1.43m, book.ForRange(Ann, Subs, D(9, 1), D(9, 1))!.Value.Target);      // one day
    }

    [Fact]
    public void ARangeTarget_CountsEachPartAtTheRateInForceThatDay_AndFlagsAPersonalOne()
    {
        // 14 days: the first 7 at 7 a week, the last 7 at 14 a week = 7 + 14.
        var book = Book(Row(null, 7, D(1, 1)), Row(null, 14, D(9, 8)));
        var range = book.ForRange(Ann, Subs, D(9, 1), D(9, 14))!.Value;
        Assert.Equal(21m, range.Target);
        Assert.False(range.IsPersonal);

        var personal = Book(Row(null, 7, D(1, 1)), Row(Ann, 14, D(9, 8)));
        Assert.True(personal.ForRange(Ann, Subs, D(9, 1), D(9, 14))!.Value.IsPersonal);
        Assert.False(personal.ForRange(Ben, Subs, D(9, 1), D(9, 14))!.Value.IsPersonal);
    }

    [Fact]
    public void ARangeBeforeAnyTarget_HasNone()
    {
        var book = Book(Row(null, 10, D(10, 1)));

        Assert.Null(book.ForRange(Ann, Subs, D(9, 1), D(9, 30)));
        Assert.NotNull(book.ForRange(Ann, Subs, D(9, 25), D(10, 5)));
    }

    // ---------- percent, status, helpers ----------

    [Theory]
    [InlineData(7, 10, 70)]
    [InlineData(12, 10, 120)]
    [InlineData(0, 10, 0)]
    [InlineData(1, 3, 33)]
    [InlineData(2, 3, 67)]
    public void PercentOfTarget_IsAWholePercent_AndCanPassOneHundred(int actual, int target, int expected)
        => Assert.Equal(expected, RecruiterTargetRules.PercentOfTarget(actual, target));

    [Fact]
    public void PercentOfTarget_IsNullWithoutATarget()
    {
        Assert.Null(RecruiterTargetRules.PercentOfTarget(5, null));
        Assert.Null(RecruiterTargetRules.PercentOfTarget(5, 0));
    }

    [Fact]
    public void Statuses_MarkTheRowInForce_TheUpcomingOnes_AndTheReplacedOnes_PerPersonAndMetric()
    {
        var old = (Guid.NewGuid(), Row(null, 8, D(1, 1)));
        var current = (Guid.NewGuid(), Row(null, 10, D(8, 1)));
        var future = (Guid.NewGuid(), Row(null, 12, D(11, 1)));
        var personalFuture = (Guid.NewGuid(), Row(Ann, 14, D(11, 1)));
        var otherMetric = (Guid.NewGuid(), Row(null, 5, D(2, 1), RecruiterTargetMetricConstants.Interviews));

        var status = RecruiterTargetRules.Statuses([old, current, future, personalFuture, otherMetric], D(10, 1));

        Assert.Equal(RecruiterTargetStatusConstants.Replaced, status[old.Item1]);
        Assert.Equal(RecruiterTargetStatusConstants.InForce, status[current.Item1]);
        Assert.Equal(RecruiterTargetStatusConstants.Upcoming, status[future.Item1]);
        Assert.Equal(RecruiterTargetStatusConstants.Upcoming, status[personalFuture.Item1]);       // Ann has nothing in force yet, only an upcoming row
        Assert.Equal(RecruiterTargetStatusConstants.InForce, status[otherMetric.Item1]);
    }

    [Fact]
    public void TheCountedMetrics_ConvertToDeskMetricsByValue_AndSpreadHasNone()
    {
        foreach (var metric in new[] { DeskMetricConstants.Submittals, DeskMetricConstants.Interviews, DeskMetricConstants.Offers, DeskMetricConstants.Starts })
            Assert.Equal(metric, RecruiterTargetRules.AsDeskMetric(RecruiterTargetRules.FromDeskMetric(metric)));
        Assert.Null(RecruiterTargetRules.AsDeskMetric(RecruiterTargetMetricConstants.Spread));
        Assert.True(RecruiterTargetRules.IsMoney(RecruiterTargetMetricConstants.Spread));
        Assert.False(RecruiterTargetRules.IsMoney(Subs));
    }

    [Fact]
    public void Normalise_KeepsTwoDecimalsAwayFromZero()
    {
        Assert.Equal(2.35m, RecruiterTargetRules.Normalise(2.345m));
        Assert.Equal(10m, RecruiterTargetRules.Normalise(10.001m));
    }
}
