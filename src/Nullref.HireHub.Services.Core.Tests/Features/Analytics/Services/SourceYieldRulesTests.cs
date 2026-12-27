using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 55c: the pure rules of the job-board yield report (reach, mapping onto the buckets, source naming, small-N), without a database.</summary>
public class SourceYieldRulesTests
{
    private static ReachedStage S(int ordinal, StageMilestoneConstants milestone, StageKindConstants kind = StageKindConstants.Active) => new(ordinal, kind, milestone);

    private static readonly ReachedStage Applied = S(0, StageMilestoneConstants.Applied);
    private static readonly ReachedStage Screen = S(1, StageMilestoneConstants.Screen);
    private static readonly ReachedStage Assessment = S(2, StageMilestoneConstants.Assessment);
    private static readonly ReachedStage Interview = S(3, StageMilestoneConstants.Interview);
    private static readonly ReachedStage Onsite = S(4, StageMilestoneConstants.Onsite);
    private static readonly ReachedStage Offer = S(5, StageMilestoneConstants.Offer);
    private static readonly ReachedStage Hired = S(6, StageMilestoneConstants.Hired, StageKindConstants.Hired);
    // Rejected and Withdrawn sit AFTER Hired on the board, the case the Chunk 36 bug was about.
    private static readonly ReachedStage Rejected = S(7, StageMilestoneConstants.Archived, StageKindConstants.Rejected);
    private static readonly ReachedStage Withdrawn = S(8, StageMilestoneConstants.Archived, StageKindConstants.Withdrawn);

    [Theory]
    [MemberData(nameof(Cases))]
    public void Classify_PutsATicketInTheBucketOfItsFurthestForwardStage(ReachedStage[] reached, StageKindConstants current, SourceYieldStageConstants expected)
        => Assert.Equal(expected, SourceYieldRules.Classify(reached, current));

    public static TheoryData<ReachedStage[], StageKindConstants, SourceYieldStageConstants> Cases() => new()
    {
        { [Applied], StageKindConstants.Active, SourceYieldStageConstants.AwaitingScreen },
        { [Applied], StageKindConstants.OnHold, SourceYieldStageConstants.AwaitingScreen },
        { [Applied, Screen], StageKindConstants.Active, SourceYieldStageConstants.Screened },
        { [Applied, Screen, Assessment], StageKindConstants.Active, SourceYieldStageConstants.Submitted },
        { [Applied, Screen, Interview], StageKindConstants.Active, SourceYieldStageConstants.Interviewed },
        { [Applied, Onsite], StageKindConstants.Active, SourceYieldStageConstants.Interviewed },
        { [Applied, Offer], StageKindConstants.Active, SourceYieldStageConstants.Offered },
        { [Applied, Offer, Hired], StageKindConstants.Hired, SourceYieldStageConstants.Placed },
        // A drop-out stage is not a rung: ordinal 7 or 8 never makes a ticket "further".
        { [Applied, Rejected], StageKindConstants.Rejected, SourceYieldStageConstants.RejectedEarly },
        { [Applied, Withdrawn], StageKindConstants.Withdrawn, SourceYieldStageConstants.RejectedEarly },
        { [Rejected], StageKindConstants.Rejected, SourceYieldStageConstants.RejectedEarly },
        { [Applied, Screen, Rejected], StageKindConstants.Rejected, SourceYieldStageConstants.Screened },
        { [Applied, Interview, Rejected], StageKindConstants.Rejected, SourceYieldStageConstants.Interviewed },
        { [Applied, Offer, Withdrawn], StageKindConstants.Withdrawn, SourceYieldStageConstants.Offered },
        // Placed once is placed, also if the ticket later sits in a drop-out stage.
        { [Applied, Hired, Withdrawn], StageKindConstants.Withdrawn, SourceYieldStageConstants.Placed },
        // Nothing recorded and not rejected: still waiting.
        { [], StageKindConstants.Active, SourceYieldStageConstants.AwaitingScreen },
        { [], StageKindConstants.Rejected, SourceYieldStageConstants.RejectedEarly },
        // The furthest is the highest ordinal, however the reached set is ordered.
        { [Interview, Applied, Screen], StageKindConstants.Active, SourceYieldStageConstants.Interviewed },
    };

    [Fact]
    public void Classify_AHiredKindStageWithAnOddMilestone_IsStillPlaced()
        => Assert.Equal(SourceYieldStageConstants.Placed, SourceYieldRules.Classify([Applied, S(9, StageMilestoneConstants.Archived, StageKindConstants.Hired)], StageKindConstants.Hired));

    [Fact]
    public void Classify_AnArchiveMilestoneStageThatIsNotHired_DoesNotCountAsReach()
        => Assert.Equal(SourceYieldStageConstants.Screened, SourceYieldRules.Classify([Applied, Screen, S(9, StageMilestoneConstants.Archived)], StageKindConstants.Active));

    [Fact]
    public void SourceName_PrefersTheClientName_ThenTheTicketSource_ThenManual()
    {
        Assert.Equal("Harborside Nursing", SourceYieldRules.SourceName("  Harborside Nursing ", "Harborside Nursing / Search"));
        Assert.Equal("Career Site", SourceYieldRules.SourceName(null, " Career Site "));
        Assert.Equal("Career Site", SourceYieldRules.SourceName("", "Career Site"));
        Assert.Equal(SourceYieldRules.ManualSourceName, SourceYieldRules.SourceName(null, null));
        Assert.Equal(SourceYieldRules.ManualSourceName, SourceYieldRules.SourceName(" ", " "));
    }

    [Fact]
    public void SourceKey_IgnoresCaseForTextSources_AndUsesTheIdForClients()
    {
        var id = Guid.NewGuid();
        Assert.Equal(SourceYieldRules.SourceKey(null, "Referral"), SourceYieldRules.SourceKey(null, "referral"));
        Assert.NotEqual(SourceYieldRules.SourceKey(id, "Board"), SourceYieldRules.SourceKey(Guid.NewGuid(), "Board"));
        Assert.Equal(SourceYieldRules.SourceKey(id, "Board"), SourceYieldRules.SourceKey(id, "Renamed board"));
    }

    private static IEnumerable<YieldTicket> Tickets(string name, int count, SourceYieldStageConstants stage, Guid? clientId = null)
        => Enumerable.Range(0, count).Select(_ => new YieldTicket(SourceYieldRules.SourceKey(clientId, name), name, clientId, stage));

    [Fact]
    public void Summarise_CountsPerBucket_PlacementsAndRate()
    {
        var rows = SourceYieldRules.Summarise(
            Tickets("Board", 2, SourceYieldStageConstants.Placed)
                .Concat(Tickets("Board", 1, SourceYieldStageConstants.Interviewed))
                .Concat(Tickets("Board", 2, SourceYieldStageConstants.RejectedEarly)));

        var row = Assert.Single(rows);
        Assert.Equal(5, row.TicketCount);
        Assert.False(row.IsSuppressed);
        Assert.Equal(new[] { 2, 0, 0, 0, 1, 0, 2 }, row.StageCounts);
        Assert.Equal(2, row.PlacedCount);
        Assert.Equal(0.4m, row.PlacementRate);
        Assert.Equal(SourceYieldRules.Stages.Length, row.StageCounts.Count);
    }

    [Fact]
    public void Summarise_BelowFiveTickets_KeepsOnlyN()
    {
        var rows = SourceYieldRules.Summarise(Tickets("Small", 4, SourceYieldStageConstants.Placed));

        var row = Assert.Single(rows);
        Assert.Equal(4, row.TicketCount);
        Assert.True(row.IsSuppressed);
        Assert.Empty(row.StageCounts);
        Assert.Null(row.PlacedCount);
        Assert.Null(row.PlacementRate);
    }

    [Fact]
    public void Summarise_SortsLargestFirst_ThenByName_AndMergesCasing()
    {
        var clientId = Guid.NewGuid();
        var rows = SourceYieldRules.Summarise(
            Tickets("Referral", 3, SourceYieldStageConstants.Screened)
                .Concat(Tickets("referral", 3, SourceYieldStageConstants.Screened))
                .Concat(Tickets("Board", 9, SourceYieldStageConstants.Screened, clientId))
                .Concat(Tickets("Alpha", 6, SourceYieldStageConstants.Screened)));

        Assert.Equal(new[] { "Board", "Alpha", "Referral" }, rows.Select(x => x.Name));
        Assert.Equal(new[] { 9, 6, 6 }, rows.Select(x => x.TicketCount));
        Assert.True(rows[0].IsIntegrationClient);
        Assert.Equal(clientId, rows[0].IntegrationClientId);
        Assert.False(rows[1].IsIntegrationClient);
    }
}
