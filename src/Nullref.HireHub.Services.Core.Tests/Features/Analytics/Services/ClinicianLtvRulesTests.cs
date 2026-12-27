using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 67c: the pure rules of the clinician lifetime table: one row per person, weeks to one decimal, GP ranking only with rates, a flag for unrated days.</summary>
public class ClinicianLtvRulesTests
{
    private static readonly DateOnly Today = new(2026, 9, 30);

    private static LtvAssignment A(string person, string name, DateOnly start, DateOnly end, Guid? id = null, Guid? candidate = null)
        => new(id ?? Guid.NewGuid(), person, candidate ?? Guid.NewGuid(), name, start, end);

    [Fact]
    public void WeeksWorked_IsDaysToDateOverSeven_ToOneDecimal_AFutureAssignmentIsLeftOut_AndTheEndIsCappedAtToday()
    {
        var done = A("a", "Ann", new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31)); // 90 days
        var running = A("a", "Ann", new DateOnly(2026, 9, 1), new DateOnly(2026, 12, 31)); // 30 days to date
        var future = A("a", "Ann", new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31));

        var row = Assert.Single(ClinicianLtvRules.Build([done, running, future], null, Today, 20).Rows);

        Assert.Equal(2, row.Assignments);
        Assert.Equal(17.1m, row.WeeksWorked); // 120 / 7
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), (row.FirstStart, row.LastEnd));
    }

    [Fact]
    public void WithoutRates_RowsRankByWeeks_GrossProfitIsNull_AndNothingIsFlagged()
    {
        var list = new List<LtvAssignment>
        {
            A("short", "Short", new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30)),
            A("long", "Long", new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)),
            A("mid", "Mid", new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 30)),
        };

        var report = ClinicianLtvRules.Build(list, null, Today, 20);

        Assert.False(report.CanViewRates);
        Assert.Equal(["Long", "Mid", "Short"], report.Rows.Select(x => x.Name));
        Assert.All(report.Rows, x => { Assert.Null(x.GrossProfit); Assert.False(x.HasUnratedAssignments); });
        Assert.Contains("View Rates", report.Summary);
    }

    [Fact]
    public void WithRates_RowsRankByGrossProfit_AndAnAssignmentWithUnratedDaysFlagsItsRow()
    {
        var rich = A("rich", "Rich", new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30)); // 30 days
        var longer = A("long", "Longer", new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)); // 181 days, but cheap
        var unrated = A("long", "Longer", new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)); // no rates at all
        var spreads = new Dictionary<Guid, LtvSpread>
        {
            [rich.AssignmentId] = new(9000m, 30),
            [longer.AssignmentId] = new(1000m, 181),
        };

        var report = ClinicianLtvRules.Build([rich, longer, unrated], spreads, Today, 20);

        Assert.True(report.CanViewRates);
        Assert.Equal(["Rich", "Longer"], report.Rows.Select(x => x.Name));
        Assert.Equal((9000m, false), (report.Rows[0].GrossProfit, report.Rows[0].HasUnratedAssignments));
        Assert.Equal((1000m, true), (report.Rows[1].GrossProfit, report.Rows[1].HasUnratedAssignments));
    }

    [Fact]
    public void TopCutsTheList_AndOneRowPerPerson_ShowsTheLatestCandidateRow()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var list = new List<LtvAssignment>
        {
            A("same@x.test", "Old Name", new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), candidate: first),
            A("same@x.test", "New Name", new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1), candidate: second),
        };
        for (var i = 0; i < 6; i++)
            list.Add(A($"p{i}", $"P{i}", new DateOnly(2026, 5, 1).AddDays(i), new DateOnly(2026, 6, 1)));

        var report = ClinicianLtvRules.Build(list, null, Today, 5);

        Assert.Equal(5, report.Rows.Count);
        var merged = report.Rows.Single(x => x.Name == "New Name");
        Assert.Equal((second, 2), (merged.CandidateId, merged.Assignments));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(100, false)]
    [InlineData(101, true)]
    public void TopIsFiveToOneHundred(int top, bool fails)
    {
        if (!fails)
        {
            ClinicianLtvRules.ValidateTop(top);
            return;
        }

        Assert.Equal("invalid_top", Assert.Throws<CodedUnprocessableException>(() => ClinicianLtvRules.ValidateTop(top)).Code);
    }
}
