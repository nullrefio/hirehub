using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Summary.Models;
using Nullref.HireHub.Services.Core.Features.Summary.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Summary;

/// <summary>
/// Chunk 57b: the client and job Summary. One builder serves both scopes. The clock is the board-signals clock (2026-09-30 12:00 UTC). Counts follow the caller's visibility: a confidential job the caller cannot see is
/// left out of every number, and for a job summary it is a 404.
/// </summary>
public class SummaryServiceTests : BoardSignalsTestBase
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    private sealed class FixedClockSummaryService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
        : SummaryService(serviceConfiguration, jobAuthorizationService)
    {
        protected override DateOnly Today() => SummaryServiceTests.Today;

        protected override DateTime NowUtc() => Now;
    }

    private SummaryService Service() => GetService<FixedClockSummaryService>(GetJobAuthorizationService());

    private void SetMilestone(Guid stageId, StageMilestoneConstants milestone)
    {
        using var context = OpenTenantContext();
        context.PipelineStage.Single(x => x.Id == stageId).Milestone = milestone;
        context.SaveChanges();
    }

    private Guid SeedSubmittal(Guid ticketId, SubmittalStatusConstants status, double hoursAgo, double? answeredHoursAgo = null)
    {
        using var context = OpenTenantContext();
        var submittal = new TenantEntity.Submittal
        {
            TicketId = ticketId,
            SubmittedAt = Now.AddHours(-hoursAgo),
            SubmittedByUserId = Guid.NewGuid(),
            Status = status,
            ClientRespondedAt = answeredHoursAgo is { } a ? Now.AddHours(-a) : null,
        };
        context.Submittal.Add(submittal);
        context.SaveChanges();
        return submittal.Id;
    }

    private Guid SeedOpeningFor(Guid jobId, OpeningApprovalStatusConstants status = OpeningApprovalStatusConstants.Approved, bool closed = false, bool filled = false)
    {
        using var context = OpenTenantContext();
        var opening = new TenantEntity.Opening
        {
            JobId = jobId, OpeningCode = $"OPN-{Guid.NewGuid():N}"[..12], ApprovalStatus = status, OpenedAt = Now.AddDays(-9),
            ClosedAt = closed ? Now.AddDays(-1) : null, FilledByTicketId = filled ? Guid.NewGuid() : null,
        };
        context.Opening.Add(opening);
        context.SaveChanges();
        return opening.Id;
    }

    private void Require(Guid jobId, string typeName, bool required = true)
    {
        using var context = OpenTenantContext();
        var type = context.CredentialType.FirstOrDefault(x => x.Name == typeName);
        if (type == null)
        {
            type = new TenantEntity.CredentialType { Name = typeName };
            context.CredentialType.Add(type);
            context.SaveChanges();
        }

        context.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = jobId, CredentialTypeId = type.Id, IsRequired = required });
        context.SaveChanges();
    }

    private void RequireFromClient(Guid clientId, Guid? facilityId, string typeName, bool required = true)
    {
        using var context = OpenTenantContext();
        var type = context.CredentialType.FirstOrDefault(x => x.Name == typeName);
        if (type == null)
        {
            type = new TenantEntity.CredentialType { Name = typeName };
            context.CredentialType.Add(type);
            context.SaveChanges();
        }

        context.ClientCredentialRequirement.Add(new TenantEntity.ClientCredentialRequirement { ClientId = clientId, FacilityId = facilityId, CredentialTypeId = type.Id, IsRequired = required });
        context.SaveChanges();
    }

    private void CloseJob(Guid jobId)
    {
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).IsOpen = false;
        context.SaveChanges();
    }

    private Guid SeedPlaced(World world, Guid jobId, string first, int startOffset, int endOffset, AssignmentStatusConstants? stored = null, Guid? facilityId = null)
    {
        var ticket = SeedTicket(world, world.HiredStageId, jobId: jobId, candidateId: SeedCandidate(first, "Nurse"));
        var assignment = SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored);
        if (facilityId != null)
        {
            using var context = OpenTenantContext();
            context.Assignment.Single(x => x.Id == assignment).FacilityId = facilityId;
            context.SaveChanges();
        }

        return assignment;
    }

    // ---- client

    [Fact]
    public async Task Client_CountsOpenJobs_Openings_AndLiveCandidatesByMilestoneInFunnelOrder()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var second = SeedJob(world, title: "Second job");
        var closed = SeedJob(world, title: "Closed job");
        var elsewhere = SeedJob(world, title: "Elsewhere");
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, world.JobId, second, closed);
        SeedClientWithFacility("Other Health", null, elsewhere);
        CloseJob(closed);
        SetMilestone(world.ActiveStageId, StageMilestoneConstants.Screen);
        SetMilestone(world.NoTargetStageId, StageMilestoneConstants.ClientSubmitted);
        SetMilestone(world.OnHoldStageId, StageMilestoneConstants.Interview);
        SeedTicket(world, world.NoTargetStageId);
        SeedTicket(world, world.ActiveStageId);
        SeedTicket(world, world.ActiveStageId, jobId: second);
        SeedTicket(world, world.OnHoldStageId);          // on hold: not live
        SeedTicket(world, world.HiredStageId);           // hired: not live
        SeedTicket(world, world.ActiveStageId, jobId: closed); // closed job: its candidates are not counted
        SeedTicket(world, world.ActiveStageId, jobId: elsewhere);
        SeedOpeningFor(world.JobId);
        SeedOpeningFor(second);
        SeedOpeningFor(second, OpeningApprovalStatusConstants.Pending);
        SeedOpeningFor(second, closed: true);
        SeedOpeningFor(second, filled: true);
        SeedOpeningFor(closed);
        SeedOpeningFor(elsewhere);

        var summary = await Service().GetClient(clientId);

        Assert.Equal(SummaryScopeConstants.Client, summary.Scope);
        Assert.Equal("Mercy Health", summary.Name);
        Assert.Equal(2, summary.OpenJobCount);
        Assert.Equal(2, summary.OpenOpeningCount);
        Assert.Equal(3, summary.ActiveCandidateCount);
        Assert.Equal([(StageMilestoneConstants.Screen, 2), (StageMilestoneConstants.ClientSubmitted, 1)], summary.CandidatesByStage.Select(x => (x.Milestone, x.Count)));
        Assert.Equal(["Second job", "Staff Nurse"], summary.Jobs.Select(x => x.Title));
        Assert.Equal(1, summary.Jobs.Single(x => x.JobId == second).ActiveCandidateCount);
        Assert.Equal(1, summary.Jobs.Single(x => x.JobId == second).OpenOpeningCount);
        Assert.All(summary.Jobs, x => Assert.Equal("Mercy Health General", x.FacilityName));
    }

    [Fact]
    public async Task Client_Placements_CountRunningOnes_AndEndingSoonUsesTheTwentyEightDayWindowInclusive()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", null, world.JobId);
        var (_, otherFacility) = SeedClientWithFacility("Other Health");
        SeedPlaced(world, world.JobId, "Today", -10, 0, facilityId: facilityId);          // last day today: still running, ending soon
        SeedPlaced(world, world.JobId, "Edge28", -10, 28, facilityId: facilityId);        // exactly 28 days: ending soon
        SeedPlaced(world, world.JobId, "Edge29", -10, 29, facilityId: facilityId);        // 29 days: running, not ending soon
        SeedPlaced(world, world.JobId, "Future", 5, 90, facilityId: facilityId);          // not started
        SeedPlaced(world, world.JobId, "Over", -40, -1, facilityId: facilityId);          // finished yesterday
        SeedPlaced(world, world.JobId, "Cut", -40, 10, AssignmentStatusConstants.EndedEarly, facilityId);
        SeedPlaced(world, world.JobId, "Elsewhere", -10, 5, facilityId: otherFacility);   // another client's facility
        SeedPlaced(world, world.JobId, "NoFacility", -10, 5);                              // text-only assignment: not at any client

        var summary = await Service().GetClient(clientId);

        Assert.Equal(3, summary.ActivePlacementCount);
        Assert.Equal(2, summary.EndingSoonCount);
        Assert.Equal(28, summary.EndingSoonDays);
        Assert.Equal(["Today Nurse", "Edge28 Nurse", "Edge29 Nurse"], summary.Placements.Select(x => x.CandidateName));
        Assert.Equal([0, 28, 29], summary.Placements.Select(x => x.DaysLeft));
        Assert.False(summary.PlacementsTruncated);
    }

    [Fact]
    public async Task Client_Submittals_AwaitingCountsSentAndReviewing_AndNoReplyIsMoreThanFortyEightHours()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, world.JobId);
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 49);              // no reply
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.ClientReviewing, hoursAgo: 120);  // no reply
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 48);              // exactly 48 h: not yet
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 2);
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.InterviewRequested, hoursAgo: 200, answeredHoursAgo: 150);
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.Withdrawn, hoursAgo: 200);
        var elsewhere = SeedJob(world, title: "Elsewhere");
        SeedSubmittal(SeedTicket(world, jobId: elsewhere), SubmittalStatusConstants.Sent, hoursAgo: 300);

        var summary = await Service().GetClient(clientId);

        Assert.Equal(4, summary.SubmittalsAwaitingCount);
        Assert.Equal(2, summary.SubmittalsNoReplyCount);
        Assert.Equal(48, summary.NoReplyAfterHours);
    }

    [Fact]
    public async Task Client_Submittals_NoReplyUsesTheCompanysFeedbackHours()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, world.JobId);
        using (var context = OpenTenantContext())
        {
            context.Company.Add(new TenantEntity.Company { Name = "Acme", SubmittalFeedbackHours = 24 });
            context.SaveChanges();
        }

        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 25);   // late under 24 h
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 24);   // exactly 24 h: not yet
        SeedSubmittal(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 30);   // late

        var summary = await Service().GetClient(clientId);

        Assert.Equal(3, summary.SubmittalsAwaitingCount);
        Assert.Equal(2, summary.SubmittalsNoReplyCount);
        Assert.Equal(24, summary.NoReplyAfterHours);
    }

    [Fact]
    public async Task Client_LastActivity_IsTheLatestOfAStageMoveASubmittalAndAnAnswer_AndNullWhenNothingHappened()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, world.JobId);
        Assert.Null((await Service().GetClient(clientId)).LastActivityAt);

        var ticket = SeedTicket(world, daysInStage: 6);
        Assert.Equal(Now.AddDays(-6), (await Service().GetClient(clientId)).LastActivityAt);

        SeedSubmittal(ticket, SubmittalStatusConstants.InterviewRequested, hoursAgo: 100, answeredHoursAgo: 20);
        Assert.Equal(Now.AddHours(-20), (await Service().GetClient(clientId)).LastActivityAt);
    }

    [Fact]
    public async Task Client_RequiredCredentials_AreDistinctRequiredTypesOfTheOpenJobs()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var second = SeedJob(world, title: "Second");
        var closed = SeedJob(world, title: "Closed");
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, world.JobId, second, closed);
        CloseJob(closed);
        Require(world.JobId, "BLS");
        Require(world.JobId, "ACLS");
        Require(second, "BLS");                  // same type on a second job counts once
        Require(second, "TB test", required: false);
        Require(closed, "NIHSS");                // closed job

        Assert.Equal(2, (await Service().GetClient(clientId)).RequiredCredentialCount);
    }

    [Fact]
    public async Task Client_RequiredCredentials_AlsoCountTheClientsAndItsFacilitiesRequirements()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", null, world.JobId);
        Require(world.JobId, "BLS");
        RequireFromClient(clientId, null, "BLS");                  // also asked for by the job: counts once
        RequireFromClient(clientId, null, "Consent");              // client-wide
        RequireFromClient(clientId, facilityId, "Orientation");    // one facility
        RequireFromClient(clientId, null, "Flu shot", required: false);

        Assert.Equal(3, (await Service().GetClient(clientId)).RequiredCredentialCount);
    }

    [Fact]
    public async Task Client_RequiredCredentials_CountTheClientsRequirementsEvenWithNoOpenJob()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, world.JobId);
        CloseJob(world.JobId);
        RequireFromClient(clientId, null, "Consent");

        Assert.Equal(1, (await Service().GetClient(clientId)).RequiredCredentialCount);
    }

    [Fact]
    public async Task Job_RequiredCredentials_MergeTheJobsOwnWithItsFacilitysAndClients_TheJobsRowWinning()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", null, world.JobId);
        var (otherClient, otherFacility) = SeedClientWithFacility("Other Health");
        Require(world.JobId, "BLS");
        Require(world.JobId, "TB test", required: false);          // the job overrides the client's requirement
        RequireFromClient(clientId, null, "TB test");
        RequireFromClient(clientId, null, "Consent");
        RequireFromClient(clientId, facilityId, "Orientation");
        RequireFromClient(clientId, facilityId, "Consent", required: false);   // the facility overrides the client's requirement
        RequireFromClient(otherClient, otherFacility, "Elsewhere");            // another client: never counted

        Assert.Equal(2, (await Service().GetJob(world.JobId)).RequiredCredentialCount);   // BLS + Orientation
    }

    [Fact]
    public async Task Job_RequiredCredentials_AJobWithoutAFacilityCountsItsOwnOnly_AndAClosedJobCountsNone()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var closed = SeedJob(world, title: "Closed");
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, closed);
        Require(world.JobId, "BLS");
        Require(closed, "BLS");
        RequireFromClient(clientId, null, "Consent");
        CloseJob(closed);

        Assert.Equal(1, (await Service().GetJob(world.JobId)).RequiredCredentialCount);
        Assert.Equal(0, (await Service().GetJob(closed)).RequiredCredentialCount);
    }

    [Fact]
    public async Task Client_ANewClientWithNothing_IsAllZero()
    {
        SignInAsAdmin();
        var (clientId, _) = SeedClientWithFacility("Empty Health");

        var summary = await Service().GetClient(clientId);

        Assert.Equal(0, summary.OpenJobCount);
        Assert.Equal(0, summary.ActiveCandidateCount);
        Assert.Empty(summary.CandidatesByStage);
        Assert.Empty(summary.Jobs);
        Assert.Empty(summary.Placements);
        Assert.Equal(0, summary.SubmittalsAwaitingCount);
    }

    [Fact]
    public async Task Client_Unknown_Is404()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetClient(Guid.NewGuid()));
    }

    // ---- confidential jobs

    [Fact]
    public async Task Client_NeverCountsAConfidentialJobTheCallerCannotSee_ButAdminSeesIt()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", null, world.JobId, secret);
        SeedTicket(world);
        var secretTicket = SeedTicket(world, jobId: secret);
        SeedOpeningFor(secret);
        Require(secret, "Secret credential");
        SeedSubmittal(secretTicket, SubmittalStatusConstants.Sent, hoursAgo: 100);
        SeedPlaced(world, secret, "Hidden", -10, 5, facilityId: facilityId);

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        var restricted = await Service().GetClient(clientId);
        SignInAsAdmin();
        var admin = await Service().GetClient(clientId);

        Assert.Equal(1, restricted.OpenJobCount);
        Assert.Equal(1, restricted.ActiveCandidateCount);
        Assert.Equal(0, restricted.OpenOpeningCount);
        Assert.Equal(0, restricted.RequiredCredentialCount);
        Assert.Equal(0, restricted.SubmittalsAwaitingCount);
        Assert.Equal(0, restricted.ActivePlacementCount);
        Assert.Empty(restricted.Placements);
        Assert.DoesNotContain(restricted.Jobs, x => x.JobId == secret);

        Assert.Equal(2, admin.OpenJobCount);
        Assert.Equal(2, admin.ActiveCandidateCount);
        Assert.Equal(1, admin.OpenOpeningCount);
        Assert.Equal(1, admin.RequiredCredentialCount);
        Assert.Equal(1, admin.SubmittalsAwaitingCount);
        Assert.Equal(1, admin.ActivePlacementCount);
    }

    [Fact]
    public async Task Client_AGrantedConfidentialJob_IsCountedForTheGrantee()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, secret);
        SeedTicket(world, jobId: secret);
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        Assert.Equal(0, (await Service().GetClient(clientId)).OpenJobCount);

        GrantJobRole(secret, me);

        var granted = await Service().GetClient(clientId);
        Assert.Equal(1, granted.OpenJobCount);
        Assert.Equal(1, granted.ActiveCandidateCount);
    }

    // ---- job

    [Fact]
    public async Task Job_UsesTheSameBuilder_ForOneJob()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var other = SeedJob(world, title: "Other job at the same client");
        var (_, facilityId) = SeedClientWithFacility("Mercy Health", null, world.JobId, other);
        SetMilestone(world.ActiveStageId, StageMilestoneConstants.Screen);
        SeedTicket(world);
        SeedTicket(world);
        SeedTicket(world, jobId: other);
        SeedOpeningFor(world.JobId);
        Require(world.JobId, "BLS");
        SeedSubmittal(SeedTicket(world, world.HiredStageId), SubmittalStatusConstants.Sent, hoursAgo: 60);
        SeedPlaced(world, world.JobId, "Here", -10, 20, facilityId: facilityId);
        SeedPlaced(world, other, "There", -10, 20, facilityId: facilityId);

        var summary = await Service().GetJob(world.JobId);

        Assert.Equal(SummaryScopeConstants.Job, summary.Scope);
        Assert.Equal(world.JobId, summary.ScopeId);
        Assert.Equal("Staff Nurse", summary.Name);
        Assert.Equal(1, summary.OpenJobCount);
        Assert.Equal(1, summary.OpenOpeningCount);
        Assert.Equal(2, summary.ActiveCandidateCount);
        Assert.Equal([(StageMilestoneConstants.Screen, 2)], summary.CandidatesByStage.Select(x => (x.Milestone, x.Count)));
        Assert.Equal(1, summary.RequiredCredentialCount);
        Assert.Equal(1, summary.SubmittalsAwaitingCount);
        Assert.Equal(1, summary.SubmittalsNoReplyCount);
        Assert.Equal(1, summary.ActivePlacementCount);
        Assert.Equal(1, summary.EndingSoonCount);
        Assert.Equal("Here Nurse", Assert.Single(summary.Placements).CandidateName);
        Assert.Equal(world.JobId, Assert.Single(summary.Jobs).JobId);
    }

    [Fact]
    public async Task Job_AClosedJob_StillShowsItsCandidatesButNoOpenJob()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world);
        CloseJob(world.JobId);

        var summary = await Service().GetJob(world.JobId);

        Assert.Equal(0, summary.OpenJobCount);
        Assert.Equal(1, summary.ActiveCandidateCount);
        Assert.False(Assert.Single(summary.Jobs).IsOpen);
    }

    [Fact]
    public async Task Job_AConfidentialJobTheCallerCannotSee_IsA404_AndUnknownIsA404()
    {
        var world = SeedWorld(confidentialJob: true);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetJob(world.JobId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetJob(Guid.NewGuid()));

        SignInAsAdmin();
        Assert.Equal("Staff Nurse", (await Service().GetJob(world.JobId)).Name);
    }
}
