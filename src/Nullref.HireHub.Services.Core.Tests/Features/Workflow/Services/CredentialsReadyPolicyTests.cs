using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Workflow.Services;

/// <summary>
/// Chunk 53a -- <c>Company.BlockSubmitWhenCredentialsMissing</c> turns the board's "credentials are missing" warning into a refusal by the workflow engine: a move into an
/// Offer-milestone stage fails with the same 422 <c>transition_rule_failed</c> as a failed transition rule, naming what is missing. Off (the default) it changes nothing.
/// MoveStage checks credentials on the real date, so these tests seed expiry dates relative to today and not to the board-signals clock.
/// </summary>
public class CredentialsReadyPolicyTests : CredentialReadinessTestBase
{
    private static DateOnly RealToday => DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed record Stages(Guid SiteVisit, Guid Offer);

    /// <summary>An Onsite-milestone stage followed by an Offer-milestone stage (the default workflow allows "Extend offer" between them).</summary>
    private Stages SeedOfferStages(World world)
    {
        using var context = OpenTenantContext();
        var siteVisit = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = "Site visit", Ordinal = 10, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Onsite };
        var offer = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = "Offer", Ordinal = 11, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Offer };
        context.PipelineStage.AddRange(siteVisit, offer);
        context.SaveChanges();
        return new Stages(siteVisit.Id, offer.Id);
    }

    private void SetBlockSwitch(bool on)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        company.BlockSubmitWhenCredentialsMissing = on;
        context.SaveChanges();
    }

    /// <summary>A ticket waiting at the site visit for a job that requires BLS and a TB test; the candidate holds a valid, verified BLS only when <paramref name="withBls"/>.</summary>
    private (Guid TicketId, Guid TbTypeId) SeedTicketAtSiteVisit(World world, Stages stages, bool withBls, bool withTb = false)
    {
        var (_, jobId, candidateId) = SeedReadyTicket(world);
        var bls = SeedType("BLS", 0);
        var tb = SeedType("TB test", 1);
        Require(jobId, bls);
        Require(jobId, tb);
        if (withBls)
            Give(AdaEmail, bls, expiresOn: RealToday.AddDays(400));
        if (withTb)
            Give(AdaEmail, tb, expiresOn: RealToday.AddDays(400));
        return (SeedTicket(world, stages.SiteVisit, jobId: jobId, candidateId: candidateId), tb);
    }

    [Fact]
    public async Task SwitchOff_MovingIntoOfferWithMissingCredentials_IsAllowed()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        var (ticket, _) = SeedTicketAtSiteVisit(world, stages, withBls: false);

        var moved = await GetTicketService().MoveStage(ticket, new MoveTicketStageModel { StageId = stages.Offer });

        Assert.Equal(stages.Offer, moved.CurrentStageId);
    }

    [Fact]
    public async Task SwitchOn_MovingIntoOfferWithMissingCredentials_IsRefusedNamingWhatIsMissing_AndTheTicketStaysPut()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        SetBlockSwitch(true);
        var (ticket, _) = SeedTicketAtSiteVisit(world, stages, withBls: true);
        var service = GetTicketService();

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => service.MoveStage(ticket, new MoveTicketStageModel { StageId = stages.Offer }));

        Assert.Equal("transition_rule_failed", ex.Code);
        Assert.Contains("TB test (missing)", ex.Message);
        Assert.DoesNotContain("BLS", ex.Message);
        Assert.Equal(stages.SiteVisit, (await service.Get(ticket)).CurrentStageId);
    }

    [Fact]
    public async Task SwitchOn_WithEveryRequiredCredentialReady_AllowsTheMove()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        SetBlockSwitch(true);
        var (ticket, _) = SeedTicketAtSiteVisit(world, stages, withBls: true, withTb: true);

        var moved = await GetTicketService().MoveStage(ticket, new MoveTicketStageModel { StageId = stages.Offer });

        Assert.Equal(stages.Offer, moved.CurrentStageId);
    }

    [Fact]
    public async Task SwitchOn_AnUnverifiedCredential_StillBlocks()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        SetBlockSwitch(true);
        var (ticket, tb) = SeedTicketAtSiteVisit(world, stages, withBls: true);
        Give(AdaEmail, tb, CandidateCredentialStatusConstants.Submitted, RealToday.AddDays(400));

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetTicketService().MoveStage(ticket, new MoveTicketStageModel { StageId = stages.Offer }));

        Assert.Contains("TB test (not yet verified)", ex.Message);
    }

    [Fact]
    public async Task SwitchOn_OnlyTheOfferMilestoneIsGuarded()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        SetBlockSwitch(true);
        var (ticket, _) = SeedTicketAtSiteVisit(world, stages, withBls: false);

        var moved = await GetTicketService().MoveStage(ticket, new MoveTicketStageModel { StageId = world.NoTargetStageId });

        Assert.Equal(world.NoTargetStageId, moved.CurrentStageId);
    }

    [Fact]
    public async Task SwitchOn_AJobWithNoRequiredCredentials_IsNeverBlocked()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        SetBlockSwitch(true);
        var (_, jobId, candidateId) = SeedReadyTicket(world);
        var ticket = SeedTicket(world, stages.SiteVisit, jobId: jobId, candidateId: candidateId);

        var moved = await GetTicketService().MoveStage(ticket, new MoveTicketStageModel { StageId = stages.Offer });

        Assert.Equal(stages.Offer, moved.CurrentStageId);
    }

    [Fact]
    public async Task SwitchOn_MovingIntoTheSubmittedToClientStage_IsGuardedLikeTheOffer_AndTheEvaluatorSaysSo()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        Guid submitted;
        using (var context = OpenTenantContext())
        {
            var stage = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = "Submitted to client", Ordinal = 12, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.ClientSubmitted };
            context.PipelineStage.Add(stage);
            context.SaveChanges();
            submitted = stage.Id;
        }

        SetBlockSwitch(true);
        var (ticket, _) = SeedTicketAtSiteVisit(world, stages, withBls: true);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetTicketService().MoveStage(ticket, new MoveTicketStageModel { StageId = submitted }));
        Assert.Equal("transition_rule_failed", ex.Code);
        Assert.Contains("TB test (missing)", ex.Message);

        var evaluator = GetEnforcingTransitionRuleEvaluationService();
        Assert.False((await evaluator.EvaluateCompanyPolicies(ticket, StageMilestoneConstants.ClientSubmitted)).Passed);
        SetBlockSwitch(false);
        Assert.True((await evaluator.EvaluateCompanyPolicies(ticket, StageMilestoneConstants.ClientSubmitted)).Passed);
    }

    [Fact]
    public async Task TheEvaluator_ReportsThePolicyFailure_OnlyForTheOfferMilestoneAndOnlyWithTheSwitchOn()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        var (ticket, _) = SeedTicketAtSiteVisit(world, stages, withBls: false);
        var evaluator = GetEnforcingTransitionRuleEvaluationService();

        SetBlockSwitch(false);
        Assert.True((await evaluator.EvaluateCompanyPolicies(ticket, StageMilestoneConstants.Offer)).Passed);

        SetBlockSwitch(true);
        var offer = await evaluator.EvaluateCompanyPolicies(ticket, StageMilestoneConstants.Offer);
        Assert.False(offer.Passed);
        Assert.Contains("BLS (missing), TB test (missing)", Assert.Single(offer.FailureMessages));
        Assert.True((await evaluator.EvaluateCompanyPolicies(ticket, StageMilestoneConstants.Screen)).Passed);
        Assert.True((await evaluator.EvaluateCompanyPolicies(ticket, StageMilestoneConstants.Hired)).Passed);
    }

    [Fact]
    public async Task AvailableTransitions_ListsTheOfferStageUnavailableWithTheReason_OnlyWhileTheSwitchIsOn()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stages = SeedOfferStages(world);
        var (ticket, _) = SeedTicketAtSiteVisit(world, stages, withBls: true);
        var service = GetTicketService();

        SetBlockSwitch(false);
        var off = (await service.GetAvailableTransitions(ticket)).Items.Single(x => x.StageId == stages.Offer);
        Assert.True(off.IsAvailable);

        SetBlockSwitch(true);
        var on = (await service.GetAvailableTransitions(ticket)).Items.Single(x => x.StageId == stages.Offer);
        Assert.False(on.IsAvailable);
        Assert.Contains(on.DisabledReasons, x => x.Contains("TB test (missing)"));
    }
}
