using Nullref.HireHub.Services.Core.Features.Summary.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Summary;

/// <summary>Chunk 57b: the pure rules behind the summary cards.</summary>
public class SummaryRulesTests
{
    private static readonly DateTime Now = new(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void OrderByFunnel_PutsClientSubmittedBetweenAssessmentAndInterview_MergesDuplicates_AndDropsZeros()
    {
        var ordered = SummaryRules.OrderByFunnel(
        [
            (StageMilestoneConstants.Interview, 2),
            (StageMilestoneConstants.ClientSubmitted, 3),
            (StageMilestoneConstants.Applied, 5),
            (StageMilestoneConstants.Interview, 1),
            (StageMilestoneConstants.Offer, 0),
            (StageMilestoneConstants.Assessment, 4),
        ]);

        Assert.Equal(
            [(StageMilestoneConstants.Applied, 5), (StageMilestoneConstants.Assessment, 4), (StageMilestoneConstants.ClientSubmitted, 3), (StageMilestoneConstants.Interview, 3)],
            ordered.Select(x => (x.Milestone, x.Count)));
    }

    [Fact]
    public void Latest_PicksTheLaterAndToleratesNulls()
    {
        Assert.Null(SummaryRules.Latest(null, null));
        Assert.Equal(Now, SummaryRules.Latest(Now, null));
        Assert.Equal(Now, SummaryRules.Latest(null, Now));
        Assert.Equal(Now, SummaryRules.Latest(Now.AddDays(-1), Now));
        Assert.Equal(Now, SummaryRules.Latest(Now, Now.AddDays(-1)));
    }
}
