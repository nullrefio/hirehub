using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Wallboard;

/// <summary>Chunk 63e: the pure wallboard rules: who is credited, the ranking with shared ranks, and the shortened name.</summary>
public class WallboardRulesTests
{
    private static WallboardLeaderModel Row(string name, int starts, int submittals, int interviews = 0, int offers = 0)
        => new() { Name = name, Starts = starts, Submittals = submittals, Interviews = interviews, Offers = offers };

    [Fact]
    public void CreditedTo_PrefersTheAssignedRecruiter_ThenTheJobs_ThenNobody()
    {
        var assigned = Guid.NewGuid();
        var job = Guid.NewGuid();

        Assert.Equal(assigned, WallboardRules.CreditedTo(assigned, job));
        Assert.Equal(job, WallboardRules.CreditedTo(null, job));
        Assert.Null(WallboardRules.CreditedTo(null, null));
    }

    [Theory]
    [InlineData("Maria", "Santos", "Maria S.")]
    [InlineData("  Maria ", " santos ", "Maria S.")]
    [InlineData("Maria", "", "Maria")]
    [InlineData("", "Santos", "Santos")]
    [InlineData("", "", "")]
    [InlineData(null, null, "")]
    public void ShortName_KeepsTheFirstNameAndTheLastInitial(string? first, string? last, string expected)
        => Assert.Equal(expected, WallboardRules.ShortName(first, last));

    [Fact]
    public void Rank_OrdersByStartsThenSubmittalsThenInterviewsThenOffersThenName()
    {
        var ranked = WallboardRules.Rank(
            [Row("Cy", 1, 5), Row("Ann", 2, 1), Row("Bo", 1, 5, interviews: 2), Row("Di", 1, 9)], 10);

        Assert.Equal(["Ann", "Di", "Bo", "Cy"], ranked.Select(x => x.Name));
    }

    [Fact]
    public void Rank_GivesPeopleLevelOnStartsAndSubmittalsTheSameRank_AndSkipsTheNext()
    {
        var ranked = WallboardRules.Rank([Row("Ann", 2, 4), Row("Bo", 2, 4, interviews: 1), Row("Cy", 1, 4)], 10);

        Assert.Equal([1, 1, 3], ranked.Select(x => x.Rank));
    }

    [Fact]
    public void Rank_TakesOnlyTheTopRows()
    {
        var ranked = WallboardRules.Rank(Enumerable.Range(1, 15).Select(i => Row($"R{i:00}", i, 0)), 10);

        Assert.Equal(10, ranked.Count);
        Assert.Equal("R15", ranked[0].Name);
    }

    [Fact]
    public void Rank_OfNobody_IsEmpty() => Assert.Empty(WallboardRules.Rank([], 10));
}
