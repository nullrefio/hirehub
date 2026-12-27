using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>Covers TicketService.BulkMoveStage (TIER0-CHUNK14-SPEC.md §0 Decisions 3-6) — the
/// per-ticket authorization exception (Decision 4), partial-success/never-all-or-nothing shape
/// (Decision 5), the "-with-template" email-send half (Decision 3), and the flat batch-size cap
/// (Decision 6).</summary>
public class TicketServiceBulkMoveStageTests : TestBase
{
    private List<TenantEntity.PipelineStage> SeededStages()
    {
        using var context = OpenTenantContext();
        var defaultPipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        // Filtered to the default pipeline specifically: several tests in this file add a
        // second pipeline, and PipelineStage.Ordinal restarts at 0 per pipeline, so an
        // unfiltered query here would silently mix stages from different pipelines together.
        return context.PipelineStage.Where(x => x.PipelineId == defaultPipelineId).OrderBy(x => x.Ordinal).ToList();
    }

    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob(Guid pipelineId, string? candidateEmail = "ada@example.com")
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = candidateEmail };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    private void GrantRecruiter(Guid userId, Guid jobId)
    {
        using var context = OpenTenantContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Recruiter, UserId = userId });
        context.SaveChanges();
    }

    private async Task<Guid> CreateSecondPipelineWithOneStage()
    {
        var pipelineService = GetService<PipelineService>();
        var pipeline = await pipelineService.Create(new CreatePipelineModel { Name = $"second-{Guid.NewGuid():N}" });
        await pipelineService.AddStage(pipeline.Id, new CreatePipelineStageModel
        {
            Name = "New",
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Applied,
        });
        return pipeline.Id;
    }

    private async Task<Guid> CreateOutcomeReason(StageKindConstants stageKind)
    {
        var service = GetService<OutcomeReasonService>();
        var reason = await service.Create(new SaveOutcomeReasonModel { Name = $"reason-{Guid.NewGuid():N}", StageKind = stageKind });
        return reason.Id;
    }

    [Fact]
    public async Task BulkMoveStage_AllTicketsAuthorizedAndValid_AllSucceed()
    {
        var defaultPipelineId = OpenTenantContext().Pipeline.Single(x => x.IsDefault).Id;
        var callerId = SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();

        var ticketIds = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var (candidateId, jobId) = SeedCandidateAndJob(defaultPipelineId);
            var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
            ticketIds.Add(ticket.Id);
        }

        var results = (await ticketService.BulkMoveStage(new BulkMoveStageModel { TicketIds = ticketIds, ToStageId = SeededStages()[1].Id })).Items;

        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.Equal(3, results.Count);
        foreach (var ticketId in ticketIds)
        {
            var moved = await ticketService.Get(ticketId);
            Assert.Equal(SeededStages()[1].Id, moved.CurrentStageId);
        }
    }

    [Fact]
    public async Task BulkMoveStage_MixedBatch_UnauthorizedAndInvalidTransitionFailIndependently_SuccessfulOneStillCommits()
    {
        var defaultPipelineId = OpenTenantContext().Pipeline.Single(x => x.IsDefault).Id;
        var secondPipelineId = await CreateSecondPipelineWithOneStage();

        // No tenant-wide permission at all — only job-scoped grants (Decision 4's own case).
        var callerId = SignInAsUserWithPermissions();
        var ticketService = GetTicketService();

        var (candidate1, job1) = SeedCandidateAndJob(defaultPipelineId);
        GrantRecruiter(callerId, job1);
        var ticket1 = await ticketService.Create(new CreateTicketModel { Title = "authorized-and-valid", CandidateId = candidate1, JobId = job1 });

        // job2: caller has NO JobRoleActor grant here at all -> "not authorized".
        var (candidate2, job2) = SeedCandidateAndJob(defaultPipelineId);
        var ticket2 = await ticketService.Create(new CreateTicketModel { Title = "unauthorized", CandidateId = candidate2, JobId = job2 });

        // job3: authorized, but its pipeline doesn't have the target stage -> invalid transition.
        var (candidate3, job3) = SeedCandidateAndJob(secondPipelineId);
        GrantRecruiter(callerId, job3);
        var ticket3 = await ticketService.Create(new CreateTicketModel { Title = "authorized-but-invalid", CandidateId = candidate3, JobId = job3 });

        var results = (await ticketService.BulkMoveStage(new BulkMoveStageModel
        {
            TicketIds = [ticket1.Id, ticket2.Id, ticket3.Id],
            ToStageId = SeededStages()[1].Id, // belongs to the default pipeline only
        })).Items;

        Assert.Equal(3, results.Count);

        var succeeded = results.Where(r => r.Succeeded).ToList();
        var failed = results.Where(r => !r.Succeeded).ToList();

        Assert.Single(succeeded);
        Assert.Equal(ticket1.Id, succeeded[0].TicketId);
        Assert.Equal(2, failed.Count);

        var reasons = failed.Select(r => r.Error).ToList();
        Assert.Contains(reasons, r => r != null && r.Contains("authoriz", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(reasons, r => r != null && r.Contains("pipeline", StringComparison.OrdinalIgnoreCase));
        Assert.NotEqual(reasons[0], reasons[1]); // two distinct failure reasons

        // The successful move committed to the database despite the other two failing.
        var movedTicket1 = await ticketService.Get(ticket1.Id);
        Assert.Equal(SeededStages()[1].Id, movedTicket1.CurrentStageId);
    }

    [Fact]
    public async Task BulkMoveStage_EmailTemplateIdSupplied_SendFailure_StillReportsTheMoveAsHavingHappened()
    {
        var defaultPipelineId = OpenTenantContext().Pipeline.Single(x => x.IsDefault).Id;
        var callerId = SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage, PermissionConstants.EditCandidates);
        var ticketService = GetTicketService();

        // No email on file -> TicketEmailService.Send throws InvalidOperationException, but the
        // stage move itself must already have committed by the time that happens.
        var (candidateId, jobId) = SeedCandidateAndJob(defaultPipelineId, candidateEmail: null);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var emailTemplateService = GetService<EmailTemplateService>();
        var template = await emailTemplateService.Create(new SaveEmailTemplateModel { Name = "t", Subject = "Hi", Body = "Body" });

        var results = (await ticketService.BulkMoveStage(new BulkMoveStageModel
        {
            TicketIds = [ticket.Id],
            ToStageId = SeededStages()[1].Id,
            EmailTemplateId = template.Id,
        })).Items;

        var result = Assert.Single(results);
        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
        Assert.Contains("email failed", result.Error!, StringComparison.OrdinalIgnoreCase);

        var moved = await ticketService.Get(ticket.Id);
        Assert.Equal(SeededStages()[1].Id, moved.CurrentStageId);
    }

    [Fact]
    public async Task BulkMoveStage_EmailTemplateIdSupplied_WithoutEditCandidates_FailsWithoutMoving()
    {
        var defaultPipelineId = OpenTenantContext().Pipeline.Single(x => x.IsDefault).Id;
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();

        var (candidateId, jobId) = SeedCandidateAndJob(defaultPipelineId);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        var originalStageId = (await ticketService.Get(ticket.Id)).CurrentStageId;

        var emailTemplateService = GetService<EmailTemplateService>();
        var template = await emailTemplateService.Create(new SaveEmailTemplateModel { Name = "t", Subject = "Hi", Body = "Body" });

        var results = (await ticketService.BulkMoveStage(new BulkMoveStageModel
        {
            TicketIds = [ticket.Id],
            ToStageId = SeededStages()[1].Id,
            EmailTemplateId = template.Id,
        })).Items;

        var result = Assert.Single(results);
        Assert.False(result.Succeeded);
        Assert.Contains("email", result.Error!, StringComparison.OrdinalIgnoreCase);

        var unchanged = await ticketService.Get(ticket.Id);
        Assert.Equal(originalStageId, unchanged.CurrentStageId);
    }

    [Fact]
    public async Task BulkMoveStage_ExceedingBulkActionMaxItems_RejectedUpFront_NoPartialWrites()
    {
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();

        var tooMany = Enumerable.Range(0, TicketService.BulkActionMaxItems + 1).Select(_ => Guid.NewGuid()).ToList();

        await Assert.ThrowsAsync<ArgumentException>(
            () => ticketService.BulkMoveStage(new BulkMoveStageModel { TicketIds = tooMany, ToStageId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task BulkMoveStage_ToRejectedWithOutcomeReasonId_MovesAndRecordsTheReason()
    {
        var defaultPipelineId = OpenTenantContext().Pipeline.Single(x => x.IsDefault).Id;
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();
        var reasonId = await CreateOutcomeReason(StageKindConstants.Rejected);

        var (candidateId, jobId) = SeedCandidateAndJob(defaultPipelineId);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var results = (await ticketService.BulkMoveStage(new BulkMoveStageModel
        {
            TicketIds = [ticket.Id],
            ToStageId = SeededStages()[5].Id, // "Rejected", per TicketServiceOutcomeReasonGateTests' own documented seed order
            OutcomeReasonId = reasonId,
        })).Items;

        Assert.True(Assert.Single(results).Succeeded);

        var history = (await ticketService.GetHistory(ticket.Id)).Items;
        Assert.Equal(reasonId, history.Last().OutcomeReasonId);
    }
}
