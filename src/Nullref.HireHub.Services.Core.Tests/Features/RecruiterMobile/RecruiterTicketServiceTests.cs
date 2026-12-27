using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>POST recruiter/tickets/{id}/move and /reject (MOBILE-APP-PLAN.md sections 5.2 and 7.5): the mobile pre-checks, then the web's ticket service.</summary>
public class RecruiterTicketServiceTests : RecruiterMobileTestBase
{
    private (World World, Guid UserId) Recruiter()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage);
        AllowAnyMove(world.PipelineId);
        return (world, me);
    }

    [Fact]
    public async Task Move_ChangesTheStage_RecordsTheTransitionWithActorAndNote_AndReturnsTheRefreshedCard()
    {
        var (world, me) = Recruiter();
        var ticketId = SeedTicketAt(world, Now);

        var card = await BuildTickets().Move(ticketId, new MobileMoveTicketModel { StageId = world.NoTargetStageId, Note = "  Looks strong  " });

        Assert.Equal(world.NoTargetStageId, card.StageId);
        Assert.Equal("Review", card.StageName);
        using var context = OpenTenantContext();
        var transition = context.TicketStageTransition.Single(x => x.TicketId == ticketId && x.ToStageId == world.NoTargetStageId);
        Assert.Equal(me, transition.ActorUserId);
        Assert.Equal("Looks strong", transition.Note);
        Assert.Equal(world.NoTargetStageId, context.Ticket.Single(x => x.Id == ticketId).CurrentStageId);
    }

    [Fact]
    public async Task Move_ToAStageOfAnotherPipeline_Is422()
    {
        var (world, _) = Recruiter();
        var other = SeedWorld();
        var ticketId = SeedTicketAt(world, Now);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildTickets().Move(ticketId, new MobileMoveTicketModel { StageId = other.ActiveStageId }));
    }

    [Fact]
    public async Task Move_ToTheRejectedStage_IsRefused_ItNeedsTheRejectAction()
    {
        var (world, _) = Recruiter();
        var ticketId = SeedTicketAt(world, Now);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildTickets().Move(ticketId, new MobileMoveTicketModel { StageId = world.RejectedStageId }));
    }

    [Fact]
    public async Task Move_ToHired_WhenTheCompanyRequiresAnOpening_Is422WithoutOne()
    {
        var (world, _) = Recruiter();
        var ticketId = SeedTicketAt(world, Now);
        using (var context = OpenTenantContext())
        {
            var company = context.Company.FirstOrDefault();
            if (company == null)
                context.Company.Add(new TenantEntity.Company { Name = "Acme", RequireOpeningsForHires = true });
            else
                company.RequireOpeningsForHires = true;
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildTickets().Move(ticketId, new MobileMoveTicketModel { StageId = world.HiredStageId }));
    }

    [Fact]
    public async Task Move_UnknownTicket_Is404()
    {
        Recruiter();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildTickets().Move(Guid.NewGuid(), new MobileMoveTicketModel { StageId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task Move_ATicketOfAConfidentialJobTheCallerCannotSee_Is404()
    {
        var world = SeedWorld(confidentialJob: true);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        AllowAnyMove(world.PipelineId);
        var ticketId = SeedTicketAt(world, Now);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildTickets().Move(ticketId, new MobileMoveTicketModel { StageId = world.NoTargetStageId }));
    }

    [Fact]
    public async Task Move_TheEnforcingWorkflowRefusesAMoveItDoesNotAllow_With409_AndLeavesTheTicket()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        SetMilestone(world.ActiveStageId, StageMilestoneConstants.Screen);
        var ticketId = SeedTicketAt(world, Now);

        // Hiring is only possible from the Offer stage: the web's rule, not a mobile one.
        await Assert.ThrowsAsync<ConflictException>(() => BuildEnforcingTickets().Move(ticketId, new MobileMoveTicketModel { StageId = world.HiredStageId }));

        using var context = OpenTenantContext();
        Assert.Equal(world.ActiveStageId, context.Ticket.Single(x => x.Id == ticketId).CurrentStageId);
    }

    [Fact]
    public async Task GetTransitions_ListsTheOtherStagesOfThePipeline_ForABlockedTicketToo()
    {
        var (world, _) = Recruiter();
        var ticketId = SeedTicketAt(world, Now, blockedReason: "Waiting on licence");

        var transitions = await BuildTickets().GetTransitions(ticketId);

        Assert.NotEmpty(transitions.Items);
        Assert.Contains(transitions.Items, x => x.StageId == world.NoTargetStageId);
    }

    [Fact]
    public async Task GetTransitions_UnknownTicket_Is404()
    {
        Recruiter();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildTickets().GetTransitions(Guid.NewGuid()));
    }

    // ---------- reject ----------

    [Fact]
    public async Task Reject_MovesToTheRejectedStage_WithTheOutcomeReasonOnTheHistory()
    {
        var (world, me) = Recruiter();
        var reasonId = SeedOutcomeReason(StageKindConstants.Rejected, "Not qualified");
        var ticketId = SeedTicketAt(world, Now);

        var card = await BuildTickets().Reject(ticketId, new MobileRejectTicketModel { OutcomeReasonId = reasonId, Note = "No licence" });

        Assert.Equal(world.RejectedStageId, card.StageId);
        Assert.Equal(StageKindConstants.Rejected, card.StageKind);
        using var context = OpenTenantContext();
        var transition = context.TicketStageTransition.Single(x => x.TicketId == ticketId && x.ToStageId == world.RejectedStageId);
        Assert.Equal(reasonId, transition.OutcomeReasonId);
        Assert.Equal(me, transition.ActorUserId);
        Assert.Equal("No licence", transition.Note);
    }

    [Fact]
    public async Task Reject_WithoutAReason_AnUnknownReason_OrANonRejectionReason_Is422()
    {
        var (world, _) = Recruiter();
        var hiredReason = SeedOutcomeReason(StageKindConstants.Hired, "Great fit");
        var ticketId = SeedTicketAt(world, Now);

        Assert.ThrowsAny<Exception>(() => BuildTickets().Reject(ticketId, new MobileRejectTicketModel { OutcomeReasonId = Guid.Empty }).GetAwaiter().GetResult());
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildTickets().Reject(ticketId, new MobileRejectTicketModel { OutcomeReasonId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildTickets().Reject(ticketId, new MobileRejectTicketModel { OutcomeReasonId = hiredReason }));
        using var context = OpenTenantContext();
        Assert.Equal(world.ActiveStageId, context.Ticket.Single(x => x.Id == ticketId).CurrentStageId);
    }

    [Fact]
    public async Task Reject_UnknownTicket_Is404()
    {
        Recruiter();
        var reasonId = SeedOutcomeReason(StageKindConstants.Rejected, "Not qualified");

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildTickets().Reject(Guid.NewGuid(), new MobileRejectTicketModel { OutcomeReasonId = reasonId }));
    }
}
