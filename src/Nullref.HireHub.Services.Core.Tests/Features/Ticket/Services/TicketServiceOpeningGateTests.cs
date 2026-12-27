using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>
/// Covers TicketService.MoveStage's Opening-fill gate on a Hired-kind transition
/// (TIER0-CHUNK4-SPEC.md §0/§7) — the counterpart to JobOpeningTests' coverage of
/// JobService.RecordEvent's Opened-event gate. Stage index 4 ("Hired") comes from the six
/// stages TenantSeedDataService seeds: New(0) Screening(1) Interview(2) Offer(3) Hired(4)
/// Rejected(5) — same list TicketServiceTests.SeededStages documents.
/// </summary>
public class TicketServiceOpeningGateTests : TestBase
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

    private void SetRequireOpeningsForHires(bool value)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }
        company.RequireOpeningsForHires = value;
        context.SaveChanges();
    }

    private async Task<Guid> CreateApprovedOpening(Guid jobId)
    {
        var jobService = GetService<JobService>(GetJobAuthorizationService());
        var opening = await jobService.CreateOpening(jobId, new CreateOpeningModel());
        await jobService.ApproveOpening(jobId, new ApproveOpeningJobModel { OpeningId = opening.Id });
        return opening.Id;
    }

    [Fact]
    public async Task MoveStage_ToHired_SucceedsWithNoOpeningId_WhenRequireOpeningsForHiresIsFalse()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(false);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id });

        Assert.Equal(SeededStages()[4].Id, moved.CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_ToHired_ThrowsWithNoOpeningId_WhenRequireOpeningsForHiresIsTrue()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(true);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id }));
    }

    [Fact]
    public async Task MoveStage_ToHired_SucceedsAndFillsTheOpening_WhenRequireOpeningsForHiresIsTrue()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(true);
        var openingId = await CreateApprovedOpening(jobId);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id, OpeningId = openingId });

        Assert.Equal(SeededStages()[4].Id, moved.CurrentStageId);

        var jobService = GetService<JobService>(GetJobAuthorizationService());
        var opening = Assert.Single((await jobService.ListOpenings(jobId)).Items);
        Assert.Equal(ticket.Id, opening.FilledByTicketId);
        Assert.NotNull(opening.ClosedAt);
    }

    [Fact]
    public async Task MoveStage_ToHired_ThrowsWhenOpeningBelongsToAnotherJob()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var (_, otherJobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(true);
        var foreignOpeningId = await CreateApprovedOpening(otherJobId);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id, OpeningId = foreignOpeningId }));
    }

    [Fact]
    public async Task MoveStage_ToHired_ThrowsWhenOpeningIsNotApproved()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(true);
        var jobService = GetService<JobService>(GetJobAuthorizationService());
        var pendingOpening = await jobService.CreateOpening(jobId, new CreateOpeningModel());
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id, OpeningId = pendingOpening.Id }));
    }

    [Fact]
    public async Task MoveStage_ToHired_ThrowsWhenOpeningIsAlreadyFilled()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(true);
        var openingId = await CreateApprovedOpening(jobId);
        var service = GetTicketService();

        var firstTicket = await service.Create(new CreateTicketModel { Title = "first", CandidateId = candidateId, JobId = jobId });
        await service.MoveStage(firstTicket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id, OpeningId = openingId });

        var secondTicket = await service.Create(new CreateTicketModel { Title = "second", CandidateId = candidateId, JobId = jobId });
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.MoveStage(secondTicket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id, OpeningId = openingId }));
    }

    [Fact]
    public async Task MoveStage_ToHired_HonoursAnOpeningIdEvenWhenRequireOpeningsForHiresIsFalse()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(false);
        var openingId = await CreateApprovedOpening(jobId);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[4].Id, OpeningId = openingId });

        var jobService = GetService<JobService>(GetJobAuthorizationService());
        var opening = Assert.Single((await jobService.ListOpenings(jobId)).Items);
        Assert.Equal(ticket.Id, opening.FilledByTicketId);
    }

    [Fact]
    public async Task MoveStage_ToNonHiredStage_IgnoresOpeningGateEntirely()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        SetRequireOpeningsForHires(true);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = SeededStages()[1].Id });

        Assert.Equal(SeededStages()[1].Id, moved.CurrentStageId);
    }
}
