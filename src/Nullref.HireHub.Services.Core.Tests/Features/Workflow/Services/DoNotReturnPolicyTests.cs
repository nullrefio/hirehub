using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Workflow.Services;

/// <summary>
/// Chunk 67b: Do Not Return is a company policy with no switch. <c>EvaluateCompanyPolicies</c> refuses a move into a ClientSubmitted, Offer or Hired milestone with the message, before the early return for other milestones, whatever the company switches say (this tenant
/// has no Company row at all). The three callers: MoveStage (422 <c>transition_rule_failed</c>), the available-transitions list (stage disabled with the reason) and the e-mail-link advance (the same evaluator, covered by the evaluator tests).
/// </summary>
public class DoNotReturnPolicyTests : BoardSignalsTestBase
{
    private (World World, Guid FacilityId, Guid TicketId) Seed()
    {
        var world = SeedWorld();
        var (_, facilityId) = SeedClientWithFacility("Mercy Health", "St. Mary's", world.JobId);
        return (world, facilityId, SeedTicket(world));
    }

    private Guid AddStage(World world, string name, int ordinal, StageMilestoneConstants milestone)
    {
        using var context = OpenTenantContext();
        var stage = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = name, Ordinal = ordinal, Kind = StageKindConstants.Active, Milestone = milestone };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    [Theory]
    [InlineData(StageMilestoneConstants.ClientSubmitted)]
    [InlineData(StageMilestoneConstants.Offer)]
    [InlineData(StageMilestoneConstants.Hired)]
    public async Task AMoveIntoSubmittedOfferOrHired_Fails_WithTheMessage_EvenWithNoCompanySwitches(StageMilestoneConstants milestone)
    {
        SignInAsAdmin();
        var (world, facilityId, ticketId) = Seed();
        SeedEvaluatedPlacement(world.CandidateId, facilityId);

        var result = await GetEnforcingTransitionRuleEvaluationService().EvaluateCompanyPolicies(ticketId, milestone);

        Assert.False(result.Passed);
        Assert.Equal("Do Not Return at St. Mary's (facility), set 2026-09-12.", Assert.Single(result.FailureMessages));
    }

    [Theory]
    [InlineData(StageMilestoneConstants.Applied)]
    [InlineData(StageMilestoneConstants.Screen)]
    [InlineData(StageMilestoneConstants.Interview)]
    public async Task AMoveIntoAnyOtherMilestone_Passes_BecauseAddingToThePipelineIsNotBlocked(StageMilestoneConstants milestone)
    {
        SignInAsAdmin();
        var (world, facilityId, ticketId) = Seed();
        SeedEvaluatedPlacement(world.CandidateId, facilityId);

        Assert.True((await GetEnforcingTransitionRuleEvaluationService().EvaluateCompanyPolicies(ticketId, milestone)).Passed);
    }

    [Fact]
    public async Task ACleared_OrOtherFacilitys_OrOtherClientsDoNotReturn_DoesNotFail_AndEveryMatchingOneIsListed()
    {
        SignInAsAdmin();
        var (world, facilityId, ticketId) = Seed();
        var (_, elsewhere) = SeedClientWithFacility("Sutter Health", "Sutter General");
        var evaluator = GetEnforcingTransitionRuleEvaluationService();
        SeedEvaluatedPlacement(world.CandidateId, facilityId, cleared: true);
        SeedEvaluatedPlacement(world.CandidateId, elsewhere);
        Assert.True((await evaluator.EvaluateCompanyPolicies(ticketId, StageMilestoneConstants.ClientSubmitted)).Passed);

        SeedEvaluatedPlacement(world.CandidateId, facilityId, setAt: new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc));
        SeedEvaluatedPlacement(world.CandidateId, facilityId, DoNotReturnScopeConstants.Client, setAt: new DateTime(2026, 9, 25, 0, 0, 0, DateTimeKind.Utc));
        var failed = await evaluator.EvaluateCompanyPolicies(ticketId, StageMilestoneConstants.Offer);

        Assert.False(failed.Passed);
        Assert.Equal(2, failed.FailureMessages.Count);
        Assert.Contains(failed.FailureMessages, x => x.Contains("any Mercy Health facility (client)"));
    }

    [Fact]
    public async Task MoveStage_IntoSubmittedToClient_Is422TransitionRuleFailed_AndTheTicketStays_ButAScreenStageIsFine()
    {
        SignInAsAdmin();
        var (world, facilityId, ticketId) = Seed();
        var submitted = AddStage(world, "Submitted to client", 12, StageMilestoneConstants.ClientSubmitted);
        var screen = AddStage(world, "Screen", 13, StageMilestoneConstants.Screen);
        SeedEvaluatedPlacement(world.CandidateId, facilityId);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetTicketService().MoveStage(ticketId, new MoveTicketStageModel { StageId = submitted }));

        Assert.Equal("transition_rule_failed", ex.Code);
        Assert.Contains("Do Not Return at St. Mary's (facility)", ex.Message);
        using (var context = OpenTenantContext())
            Assert.Equal(world.ActiveStageId, context.Ticket.Single(x => x.Id == ticketId).CurrentStageId);

        var moved = await GetTicketService().MoveStage(ticketId, new MoveTicketStageModel { StageId = screen });
        Assert.Equal(screen, moved.CurrentStageId);
    }

    [Fact]
    public async Task TheAvailableTransitions_ListTheSubmittedStageUnavailable_WithTheReason()
    {
        SignInAsAdmin();
        var (world, facilityId, _) = Seed();
        var siteVisit = AddStage(world, "Site visit", 10, StageMilestoneConstants.Onsite);
        var submitted = AddStage(world, "Submitted to client", 11, StageMilestoneConstants.ClientSubmitted);
        var ticketId = SeedTicket(world, stageId: siteVisit);
        SeedEvaluatedPlacement(world.CandidateId, facilityId);

        var items = (await GetTicketService().GetAvailableTransitions(ticketId)).Items;

        var blocked = items.Single(x => x.StageId == submitted);
        Assert.False(blocked.IsAvailable);
        Assert.Contains(blocked.DisabledReasons, x => x.StartsWith("Do Not Return at St. Mary's"));
    }

    [Fact]
    public async Task ATicketWhoseJobHasNoFacility_IsNeverBlocked()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, facilityId) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var ticketId = SeedTicket(world);
        SeedEvaluatedPlacement(world.CandidateId, facilityId, DoNotReturnScopeConstants.Client);

        Assert.True((await GetEnforcingTransitionRuleEvaluationService().EvaluateCompanyPolicies(ticketId, StageMilestoneConstants.Hired)).Passed);
    }
}
