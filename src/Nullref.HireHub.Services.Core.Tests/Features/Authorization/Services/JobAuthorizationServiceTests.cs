using Nullref.HireHub.Services.Core.Features.Authorization.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Authorization.Services;

/// <summary>Covers the resource-scoped authorization rules from TIER0-CHUNK2-SPEC.md directly
/// against JobAuthorizationService, rather than only observing their effects through
/// JobService/TicketService.</summary>
public class JobAuthorizationServiceTests : TestBase
{
    private Guid SeedJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private Guid SeedTicketFor(Guid jobId, Guid? assignedToUserId = null)
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var stageId = context.PipelineStage.OrderBy(x => x.Ordinal).First().Id;
        context.Candidate.Add(candidate);
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = OpaqueTokenGenerator.Generate(),
            Title = "t",
            CandidateId = candidate.Id,
            JobId = jobId,
            CurrentStageId = stageId,
            CurrentStageEnteredAt = DateTime.UtcNow,
            AssignedToUserId = assignedToUserId,
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    [Fact]
    public async Task HasResourcePermission_TicketAssignedToCaller_GrantsViewCandidates_WithNoGrantsOrPermissions()
    {
        var jobId = SeedJob();
        var callerId = Guid.NewGuid();
        var ticketId = SeedTicketFor(jobId, assignedToUserId: callerId);
        var service = GetJobAuthorizationService();

        var granted = await service.HasResourcePermission(callerId, ticketId, JobResourceKind.Ticket, PermissionConstants.ViewCandidates);
        var deniedOtherPermission = await service.HasResourcePermission(callerId, ticketId, JobResourceKind.Ticket, PermissionConstants.MoveTicketStage);

        Assert.True(granted);
        Assert.False(deniedOtherPermission);
    }

    [Fact]
    public async Task HasResourcePermission_Ticket_ResolvesJobScopedGrantViaTheTicketsJob_NotADirectGrantOnTheTicket()
    {
        var jobId = SeedJob();
        var ticketId = SeedTicketFor(jobId);
        var callerId = Guid.NewGuid();
        var service = GetJobAuthorizationService();

        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Interviewer, UserId = callerId });
            context.SaveChanges();
        }

        var granted = await service.HasResourcePermission(callerId, ticketId, JobResourceKind.Ticket, PermissionConstants.ViewKanbanBoard);

        Assert.True(granted);
    }

    [Fact]
    public async Task HasResourcePermission_UnknownTicket_ReturnsFalse()
    {
        var service = GetJobAuthorizationService();

        var granted = await service.HasResourcePermission(Guid.NewGuid(), Guid.NewGuid(), JobResourceKind.Ticket, PermissionConstants.ViewCandidates);

        Assert.False(granted);
    }

    [Fact]
    public async Task CanViewConfidentialJob_TrueForTenantWidePermission_TrueForAnyActorGrant_FalseOtherwise()
    {
        var jobId = SeedJob();
        var service = GetJobAuthorizationService();

        var noGrantUserId = SignInAsUserWithPermissions();
        Assert.False(await service.CanViewConfidentialJob(noGrantUserId, jobId));

        var tenantWideUserId = SignInAsUserWithPermissions(PermissionConstants.ViewConfidentialJobs);
        Assert.True(await service.CanViewConfidentialJob(tenantWideUserId, jobId));

        var actorUserId = Guid.NewGuid();
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Observer, UserId = actorUserId });
            context.SaveChanges();
        }
        Assert.True(await service.CanViewConfidentialJob(actorUserId, jobId));
    }

    [Fact]
    public async Task GetAccessibleJobIds_OnlyReturnsJobsWhereTheGrantedRoleImpliesThePermission()
    {
        var jobWithBoardAccess = SeedJob();
        var jobWithoutBoardAccess = SeedJob();
        var callerId = Guid.NewGuid();
        var service = GetJobAuthorizationService();

        using (var context = OpenTenantContext())
        {
            // Interviewer implies ViewKanbanBoard.
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobWithBoardAccess, JobRole = JobRoleConstants.Interviewer, UserId = callerId });
            context.SaveChanges();
        }

        var accessible = await service.GetAccessibleJobIds(callerId, PermissionConstants.ViewKanbanBoard);

        Assert.Contains(jobWithBoardAccess, accessible);
        Assert.DoesNotContain(jobWithoutBoardAccess, accessible);
    }
}
