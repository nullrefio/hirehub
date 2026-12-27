using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Pipeline.Utilities;

/// <summary>PipelineTransitionDefaults.Build: the default hiring workflow, derived from Kind, Milestone and Ordinal only.</summary>
public class PipelineTransitionDefaultsTests
{
    private static PipelineStageModel Stage(string name, int ordinal, StageKindConstants kind, StageMilestoneConstants milestone)
        => new() { Id = Guid.NewGuid(), PipelineId = Guid.Empty, Name = name, Ordinal = ordinal, Kind = kind, Milestone = milestone };

    /// <summary>New, Screening, Interview, Offer, Hired, Rejected, Withdrawn.</summary>
    private static List<PipelineStageModel> Standard() =>
    [
        Stage("New", 0, StageKindConstants.Active, StageMilestoneConstants.Applied),
        Stage("Screening", 1, StageKindConstants.Active, StageMilestoneConstants.Screen),
        Stage("Interview", 2, StageKindConstants.Active, StageMilestoneConstants.Interview),
        Stage("Offer", 3, StageKindConstants.Active, StageMilestoneConstants.Offer),
        Stage("Hired", 4, StageKindConstants.Hired, StageMilestoneConstants.Hired),
        Stage("Rejected", 5, StageKindConstants.Rejected, StageMilestoneConstants.Archived),
        Stage("Withdrawn", 6, StageKindConstants.Withdrawn, StageMilestoneConstants.Archived),
    ];

    private static bool Has(IReadOnlyList<DefaultTransition> result, Guid? source, Guid to, string? name = null)
        => result.Any(x => x.FromStageId == source && x.ToStageId == to && (name == null || x.Name == name));

    [Fact]
    public void Build_StandardPipeline_AdvancesThroughEachActiveStage()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[0].Id, s[1].Id, PipelineTransitionDefaults.Advance));
        Assert.True(Has(result, s[1].Id, s[2].Id, PipelineTransitionDefaults.Advance));
    }

    [Fact]
    public void Build_StandardPipeline_ExtendOfferBeatsAdvanceForTheStageBeforeOffer()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[2].Id, s[3].Id, PipelineTransitionDefaults.ExtendOffer));
        Assert.Single(result, x => x.FromStageId == s[2].Id && x.ToStageId == s[3].Id);
    }

    [Fact]
    public void Build_StandardPipeline_HiredIsReachableOnlyFromOffer_AndIsTerminal()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[3].Id, s[4].Id, PipelineTransitionDefaults.AcceptOffer));
        Assert.Single(result, x => x.ToStageId == s[4].Id);
        Assert.DoesNotContain(result, x => x.FromStageId == s[4].Id);
    }

    [Fact]
    public void Build_StandardPipeline_SendsBackToThePreviousStage_ButNotFromTheFirst()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[1].Id, s[0].Id, PipelineTransitionDefaults.SendBack));
        Assert.True(Has(result, s[3].Id, s[2].Id));
        Assert.DoesNotContain(result, x => x.FromStageId == s[0].Id && x.ToStageId == s[0].Id);
    }

    [Fact]
    public void Build_StandardPipeline_RenegotiateGoesFromOfferBackToTheLastInterviewStage()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[3].Id, s[2].Id, PipelineTransitionDefaults.Renegotiate));
    }

    [Fact]
    public void Build_StandardPipeline_FastTrackFromFirstToInterview_AndFromScreenToLaterStagesButNeverIntoOffer()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[0].Id, s[2].Id, PipelineTransitionDefaults.FastTrack));
        Assert.False(Has(result, s[0].Id, s[3].Id));
        Assert.False(Has(result, s[1].Id, s[3].Id));
    }

    [Fact]
    public void Build_StandardPipeline_RejectAndWithdrawAreFromAnyActiveStage()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, null, s[5].Id, PipelineTransitionDefaults.Reject));
        Assert.True(Has(result, null, s[6].Id, PipelineTransitionDefaults.Withdraw));
        Assert.DoesNotContain(result, x => x.FromStageId != null && (x.ToStageId == s[5].Id && x.Name == PipelineTransitionDefaults.Reject));
    }

    [Fact]
    public void Build_StandardPipeline_ReopenReturnsARejectedOrWithdrawnCandidateToTheFirstStage_OrScreening()
    {
        var s = Standard();
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[5].Id, s[0].Id, PipelineTransitionDefaults.Reopen));
        Assert.True(Has(result, s[5].Id, s[1].Id, PipelineTransitionDefaults.ReopenAtScreening));
        Assert.True(Has(result, s[6].Id, s[0].Id, PipelineTransitionDefaults.Reopen));
    }

    [Fact]
    public void Build_WithAnOnHoldStage_AddsPutOnHoldResumeAndTheHoldExits()
    {
        var s = Standard();
        var hold = Stage("On hold", 7, StageKindConstants.OnHold, StageMilestoneConstants.Applied);
        s.Add(hold);
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, null, hold.Id, PipelineTransitionDefaults.PutOnHold));
        Assert.True(Has(result, hold.Id, s[0].Id, PipelineTransitionDefaults.Resume));
        Assert.True(Has(result, hold.Id, s[3].Id, PipelineTransitionDefaults.Resume));
        Assert.True(Has(result, hold.Id, s[5].Id, PipelineTransitionDefaults.Reject));
        Assert.True(Has(result, hold.Id, s[6].Id, PipelineTransitionDefaults.Withdraw));
    }

    [Fact]
    public void Build_ReadsKindMilestoneAndOrdinalOnly_NeverTheName()
    {
        var s = Standard();
        var renamed = Standard();
        for (var i = 0; i < renamed.Count; i++)
        {
            renamed[i].Id = s[i].Id;
            renamed[i].Name = $"Totally different {i}";
        }

        var a = PipelineTransitionDefaults.Build(s).Select(x => (x.Name, x.FromStageId, x.ToStageId)).ToList();
        var b = PipelineTransitionDefaults.Build(renamed).Select(x => (x.Name, x.FromStageId, x.ToStageId)).ToList();

        Assert.Equal(a, b);
    }

    [Fact]
    public void Build_IsIndependentOfTheOrderTheStagesAreSuppliedIn()
    {
        var s = Standard();
        var shuffled = s.AsEnumerable().Reverse().ToList();

        var a = PipelineTransitionDefaults.Build(s).Select(x => (x.FromStageId, x.ToStageId)).ToHashSet();
        var b = PipelineTransitionDefaults.Build(shuffled).Select(x => (x.FromStageId, x.ToStageId)).ToHashSet();

        Assert.Equal(a, b);
    }

    [Fact]
    public void Build_HasNoDuplicateFromToPairs_AndNoSelfMoves()
    {
        var s = Standard();
        s.Add(Stage("On hold", 7, StageKindConstants.OnHold, StageMilestoneConstants.Applied));
        var result = PipelineTransitionDefaults.Build(s);

        Assert.Equal(result.Count, result.Select(x => (x.FromStageId, x.ToStageId)).Distinct().Count());
        Assert.DoesNotContain(result, x => x.FromStageId == x.ToStageId);
    }

    [Fact]
    public void Build_NoOfferStage_HiresFromTheLastActiveStage()
    {
        var s = new List<PipelineStageModel>
        {
            Stage("Applied", 0, StageKindConstants.Active, StageMilestoneConstants.Applied),
            Stage("Trial shift", 1, StageKindConstants.Active, StageMilestoneConstants.Interview),
            Stage("Hired", 2, StageKindConstants.Hired, StageMilestoneConstants.Hired),
        };
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[1].Id, s[2].Id, PipelineTransitionDefaults.Hire));
        Assert.DoesNotContain(result, x => x.Name == PipelineTransitionDefaults.ExtendOffer || x.Name == PipelineTransitionDefaults.AcceptOffer);
    }

    [Fact]
    public void Build_NoRejectedNoHiredNoInterviewStages_SkipsThoseRulesAndStillYieldsAValidSet()
    {
        var s = new List<PipelineStageModel>
        {
            Stage("A", 0, StageKindConstants.Active, StageMilestoneConstants.Applied),
            Stage("B", 1, StageKindConstants.Active, StageMilestoneConstants.ApplicationReview),
        };
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[0].Id, s[1].Id, PipelineTransitionDefaults.Advance));
        Assert.True(Has(result, s[1].Id, s[0].Id, PipelineTransitionDefaults.SendBack));
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Build_EmptyPipeline_YieldsNothing()
    {
        Assert.Empty(PipelineTransitionDefaults.Build(new List<PipelineStageModel>()));
    }

    [Fact]
    public void Build_ASingleInterviewBeforeOffer_GetsExtendOfferAndAcceptOffer()
    {
        var s = new List<PipelineStageModel>
        {
            Stage("Applied", 0, StageKindConstants.Active, StageMilestoneConstants.Applied),
            Stage("Interview", 1, StageKindConstants.Active, StageMilestoneConstants.Interview),
            Stage("Offer", 2, StageKindConstants.Active, StageMilestoneConstants.Offer),
            Stage("Hired", 3, StageKindConstants.Hired, StageMilestoneConstants.Hired),
        };
        var result = PipelineTransitionDefaults.Build(s);

        Assert.True(Has(result, s[1].Id, s[2].Id, PipelineTransitionDefaults.ExtendOffer));
        Assert.True(Has(result, s[2].Id, s[3].Id, PipelineTransitionDefaults.AcceptOffer));
    }

    [Fact]
    public void Build_OnlyTheMovesIntoAHiredStage_CreateAnAssignment()
    {
        var s = Standard();
        var withOffer = PipelineTransitionDefaults.Build(s);
        var hired = s[4].Id;

        Assert.All(withOffer.Where(x => x.ToStageId == hired), x => Assert.True(x.CreatesAssignment));
        Assert.All(withOffer.Where(x => x.ToStageId != hired), x => Assert.False(x.CreatesAssignment));

        var noOffer = new List<PipelineStageModel>
        {
            Stage("Applied", 0, StageKindConstants.Active, StageMilestoneConstants.Applied),
            Stage("Trial shift", 1, StageKindConstants.Active, StageMilestoneConstants.Interview),
            Stage("Hired", 2, StageKindConstants.Hired, StageMilestoneConstants.Hired),
        };
        var result = PipelineTransitionDefaults.Build(noOffer);
        Assert.True(Assert.Single(result, x => x.Name == PipelineTransitionDefaults.Hire).CreatesAssignment);
        Assert.Single(result, x => x.CreatesAssignment);
    }
}
