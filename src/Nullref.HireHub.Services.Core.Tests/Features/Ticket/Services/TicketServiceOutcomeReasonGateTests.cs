using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>
/// Covers TicketService.MoveStage's OutcomeReason gate (TIER0-CHUNK9-SPEC.md §0 Decision 2/§7) —
/// the counterpart to TicketServiceOpeningGateTests' coverage of the Hired-kind Opening gate.
/// Stage index 5 ("Rejected") comes from the six stages TenantSeedDataService seeds: New(0)
/// Screening(1) Interview(2) Offer(3) Hired(4) Rejected(5) — same list TicketServiceTests.
/// SeededStages documents. No Withdrawn-kind stage is seeded by default, so these tests add one
/// via PipelineService.AddStage where needed.
/// </summary>
public class TicketServiceOutcomeReasonGateTests : TestBase
{
    private List<TenantEntity.PipelineStage> SeededStages()
    {
        using var context = OpenTenantContext();
        return context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
    }

    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    private async Task<Guid> AddWithdrawnStage(Guid pipelineId)
    {
        var pipelineService = GetService<PipelineService>();
        var stage = await pipelineService.AddStage(pipelineId, new CreatePipelineStageModel
        {
            Name = "Withdrawn",
            Kind = StageKindConstants.Withdrawn,
            Milestone = StageMilestoneConstants.Archived,
        });
        return stage.Id;
    }

    private async Task<Guid> CreateOutcomeReason(StageKindConstants stageKind)
    {
        var service = GetService<OutcomeReasonService>();
        var reason = await service.Create(new SaveOutcomeReasonModel { Name = $"reason-{Guid.NewGuid():N}", StageKind = stageKind });
        return reason.Id;
    }

    [Fact]
    public async Task MoveStage_ToRejected_ThrowsWhenOutcomeReasonIdIsMissing()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[5].Id }));
    }

    [Fact]
    public async Task MoveStage_ToRejected_ThrowsWhenOutcomeReasonHasWrongStageKind()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var withdrawnReasonId = await CreateOutcomeReason(StageKindConstants.Withdrawn);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[5].Id, OutcomeReasonId = withdrawnReasonId }));
    }

    [Fact]
    public async Task MoveStage_ToRejected_ThrowsWhenOutcomeReasonDoesNotExist()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[5].Id, OutcomeReasonId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task MoveStage_ToRejected_SucceedsAndRecordsTheReason_WhenValid()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var reasonId = await CreateOutcomeReason(StageKindConstants.Rejected);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[5].Id, OutcomeReasonId = reasonId });

        Assert.Equal(SeededStages()[5].Id, moved.CurrentStageId);

        var history = (await service.GetHistory(ticket.Id)).Items;
        var last = history.Last();
        Assert.Equal(reasonId, last.OutcomeReasonId);
    }

    [Fact]
    public async Task MoveStage_ToWithdrawn_SucceedsWithNoOutcomeReasonId()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var job = OpenTenantContext().Job.Single(x => x.Id == jobId);
        var withdrawnStageId = await AddWithdrawnStage(job.PipelineId);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = withdrawnStageId });

        Assert.Equal(withdrawnStageId, moved.CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_ToWithdrawn_SucceedsWithAValidOutcomeReasonId()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var job = OpenTenantContext().Job.Single(x => x.Id == jobId);
        var withdrawnStageId = await AddWithdrawnStage(job.PipelineId);
        var reasonId = await CreateOutcomeReason(StageKindConstants.Withdrawn);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = withdrawnStageId, OutcomeReasonId = reasonId });

        Assert.Equal(withdrawnStageId, moved.CurrentStageId);

        var history = (await service.GetHistory(ticket.Id)).Items;
        Assert.Equal(reasonId, history.Last().OutcomeReasonId);
    }

    [Fact]
    public async Task MoveStage_ToWithdrawn_ThrowsWhenSuppliedOutcomeReasonHasWrongStageKind()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var job = OpenTenantContext().Job.Single(x => x.Id == jobId);
        var withdrawnStageId = await AddWithdrawnStage(job.PipelineId);
        var rejectedReasonId = await CreateOutcomeReason(StageKindConstants.Rejected);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = withdrawnStageId, OutcomeReasonId = rejectedReasonId }));
    }

    [Fact]
    public async Task MoveStage_ToNonRejectedNonWithdrawnStage_ThrowsWhenOutcomeReasonIdIsSupplied()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var reasonId = await CreateOutcomeReason(StageKindConstants.Rejected);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        // Stage index 1 ("Screening") is Active-kind.
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[1].Id, OutcomeReasonId = reasonId }));
    }

    [Fact]
    public async Task MoveStage_ToNonRejectedNonWithdrawnStage_SucceedsWithNoOutcomeReasonId()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[1].Id });

        Assert.Equal(SeededStages()[1].Id, moved.CurrentStageId);
    }

    /// <summary>TIER0-CHUNK9-SPEC.md §0 Decision 11: the pre-existing Opening-on-Hired gate and
    /// this chunk's new OutcomeReason gate are independent — a Hired-kind move is entirely
    /// unaffected by the new gate (it only checks Rejected/Withdrawn targets), mirroring
    /// TicketServiceOpeningGateTests' own "ignores gate entirely" coverage for the reverse case.</summary>
    [Fact]
    public async Task MoveStage_ToHired_IsUnaffectedByTheOutcomeReasonGate()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id });

        Assert.Equal(SeededStages()[4].Id, moved.CurrentStageId);
    }
}
