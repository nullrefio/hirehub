using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>GET recruiter/jobs and recruiter/jobs/{jobId}/board (MOBILE-APP-PLAN.md section 5.2).</summary>
public class RecruiterJobServiceTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] RecruiterPermissions =
        [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage];

    private (World World, Guid UserId) RecruiterOnJob()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        SetRecruiter(world.JobId, me);
        return (world, me);
    }

    [Fact]
    public async Task List_ReturnsMyOpenJobs_ThroughRecruiterOrAnyRole_WithCountsPerStage()
    {
        var (world, me) = RecruiterOnJob();
        var coordinated = SeedJob(world, title: "Coordinated");
        var closed = SeedJob(world, title: "Closed");
        var notMine = SeedJob(world, title: "Not mine");
        Grant(me, coordinated, JobRoleConstants.Coordinator);
        SetRecruiter(closed, me);
        SetJobOpen(closed, false);
        SeedTicketAt(world, Now);
        SeedTicketAt(world, Now);
        SeedTicketAt(world, Now, stageId: world.NoTargetStageId);
        SeedTicketAt(world, Now, jobId: coordinated);
        SeedTicketAt(world, Now, jobId: notMine);

        var jobs = (await BuildJobs().List()).Items;

        Assert.Equal(["Coordinated", "Staff Nurse"], jobs.Select(x => x.Title));
        var mine = jobs.Single(x => x.JobId == world.JobId);
        Assert.True(mine.IsOwner);
        Assert.Equal(3, mine.ActiveCount);
        Assert.Equal(2, mine.Stages.Single(x => x.StageId == world.ActiveStageId).Count);
        Assert.Equal(1, mine.Stages.Single(x => x.StageId == world.NoTargetStageId).Count);
        Assert.Equal(5, mine.Stages.Count);
        var other = jobs.Single(x => x.JobId == coordinated);
        Assert.False(other.IsOwner);
        Assert.Equal([JobRoleConstants.Coordinator], other.MyRoles);
        Assert.Equal(1, other.ActiveCount);
    }

    [Fact]
    public async Task List_IsEmptyForAUserWithNoJobs()
    {
        SeedWorld();
        SignInAsUserWithPermissions(RecruiterPermissions);

        Assert.Empty((await BuildJobs().List()).Items);
    }

    [Fact]
    public async Task List_CountsOnlyTicketsTheCallerMaySee_HiddenClosedCardsAreLeftOut()
    {
        var (world, _) = RecruiterOnJob();
        SeedTicketAt(world, Now);
        SeedTicketAt(world, Now.AddDays(-60), stageId: world.HiredStageId, enteredAt: DateTime.UtcNow.AddDays(-60));
        SeedTicketAt(world, Now, stageId: world.HiredStageId, enteredAt: DateTime.UtcNow);

        var job = Assert.Single((await BuildJobs().List()).Items);

        Assert.Equal(1, job.Stages.Single(x => x.StageId == world.ActiveStageId).Count);
        Assert.Equal(1, job.Stages.Single(x => x.StageId == world.HiredStageId).Count);
    }

    [Fact]
    public async Task List_HidesAConfidentialJobWithoutAGrantOrViewConfidentialJobs_ButShowsItWithEither()
    {
        var world = SeedWorld(confidentialJob: true);
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        SetRecruiter(world.JobId, me);
        Assert.Empty((await BuildJobs().List()).Items);

        Grant(me, world.JobId, JobRoleConstants.HiringManager);
        Assert.Single((await BuildJobs().List()).Items);

        var other = SeedWorld(confidentialJob: true);
        var viewer = SignInAsUserWithPermissions([.. RecruiterPermissions, PermissionConstants.ViewConfidentialJobs]);
        SetRecruiter(other.JobId, viewer);
        Assert.Single((await BuildJobs().List()).Items);
    }

    // ---------- board ----------

    [Fact]
    public async Task Board_DefaultsToTheFirstActiveStage_OldestInStageFirst_WithCountsForEveryStage()
    {
        var (world, _) = RecruiterOnJob();
        var newer = SeedTicketAt(world, Now, enteredAt: Now.AddDays(-1));
        var older = SeedTicketAt(world, Now, enteredAt: Now.AddDays(-6));
        SeedTicketAt(world, Now, stageId: world.NoTargetStageId);

        var board = await BuildJobs().GetBoardAt(Now, world.JobId, null, 1);

        Assert.Equal(world.ActiveStageId, board.SelectedStageId);
        Assert.Equal([older, newer], board.Cards.Select(x => x.TicketId));
        Assert.True(board.Cards[0].IsStalled);
        Assert.False(board.Cards[1].IsStalled);
        Assert.Equal(6, board.Cards[0].DaysInStage);
        Assert.Equal([2, 1, 0, 0, 0], board.Stages.Select(x => x.Count));
        Assert.False(board.HasMore);
        Assert.Equal(25, board.PageSize);
    }

    [Fact]
    public async Task Board_PagesAt25_AndHasMoreIsAccurate()
    {
        var (world, _) = RecruiterOnJob();
        for (var i = 0; i < 30; i++)
            SeedTicketAt(world, Now, enteredAt: Now.AddHours(-i));

        var first = await BuildJobs().GetBoardAt(Now, world.JobId, world.ActiveStageId, 1);
        var second = await BuildJobs().GetBoardAt(Now, world.JobId, world.ActiveStageId, 2);

        Assert.Equal(25, first.Cards.Count);
        Assert.True(first.HasMore);
        Assert.Equal(5, second.Cards.Count);
        Assert.False(second.HasMore);
        Assert.Empty(first.Cards.Select(x => x.TicketId).Intersect(second.Cards.Select(x => x.TicketId)));
        Assert.Equal(30, first.Stages.Single(x => x.StageId == world.ActiveStageId).Count);
    }

    [Fact]
    public async Task Board_ShowsRejectReasons_AndBlockedReasonOnTheCard()
    {
        var (world, _) = RecruiterOnJob();
        SeedOutcomeReason(StageKindConstants.Rejected, "Not qualified");
        SeedOutcomeReason(StageKindConstants.Hired, "Not a reject reason");
        SeedTicketAt(world, Now, blockedReason: "Waiting on licence");

        var board = await BuildJobs().GetBoardAt(Now, world.JobId, null, 1);

        Assert.Equal(["Not qualified"], board.RejectReasons.Select(x => x.Name));
        Assert.Equal("Waiting on licence", Assert.Single(board.Cards).BlockedReason);
    }

    [Fact]
    public async Task Board_UnknownJob_UnknownStageAndAStageOfAnotherPipeline_Are404()
    {
        var (world, _) = RecruiterOnJob();
        var other = SeedWorld();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildJobs().GetBoardAt(Now, Guid.NewGuid(), null, 1));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildJobs().GetBoardAt(Now, world.JobId, Guid.NewGuid(), 1));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildJobs().GetBoardAt(Now, world.JobId, other.ActiveStageId, 1));
    }

    [Fact]
    public async Task Board_AConfidentialJobIsA404WithoutAccess_AndOpensWithAnActorGrant()
    {
        var world = SeedWorld(confidentialJob: true);
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        SeedTicketAt(world, Now);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildJobs().GetBoardAt(Now, world.JobId, null, 1));

        Grant(me, world.JobId, JobRoleConstants.Recruiter);
        Assert.Single((await BuildJobs().GetBoardAt(Now, world.JobId, null, 1)).Cards);
    }

    [Fact]
    public async Task Board_ForAUserWithOnlyAJobGrant_SeesThatJobsTickets_AndNothingOnAJobWithoutOne()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        var granted = SeedJob(world, title: "Granted");
        Grant(me, granted, JobRoleConstants.Recruiter);
        SeedTicketAt(world, Now, jobId: granted);
        SeedTicketAt(world, Now);

        Assert.Single((await BuildJobs().GetBoardAt(Now, granted, null, 1)).Cards);
        Assert.Empty((await BuildJobs().GetBoardAt(Now, world.JobId, null, 1)).Cards);
    }

    [Fact]
    public async Task Board_PageBelowOne_IsTreatedAsPageOne()
    {
        var (world, _) = RecruiterOnJob();
        SeedTicketAt(world, Now);

        var board = await BuildJobs().GetBoardAt(Now, world.JobId, null, 0);

        Assert.Equal(1, board.Page);
        Assert.Single(board.Cards);
    }

    [Fact]
    public async Task List_CarriesTheFacilityAndClientIds_BesideTheFacilityText()
    {
        var (world, me) = RecruiterOnJob();
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        var textOnly = SeedJob(world, title: "Text only");
        SetRecruiter(textOnly, me);

        var jobs = (await BuildJobs().List()).Items;

        var linked = jobs.Single(x => x.JobId == world.JobId);
        Assert.Equal("Mercy North", linked.Facility);
        Assert.Equal(facilityId, linked.FacilityId);
        Assert.Equal(clientId, linked.ClientId);
        var bare = jobs.Single(x => x.JobId == textOnly);
        Assert.Null(bare.FacilityId);
        Assert.Null(bare.ClientId);
    }
}
