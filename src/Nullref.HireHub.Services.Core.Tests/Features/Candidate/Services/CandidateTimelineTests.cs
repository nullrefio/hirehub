using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers CandidateService.GetTimeline (TIER0-CHUNK8-SPEC.md §0 Decisions 6/7) — every
/// event source present, WasSkipped exclusion, confidential-job exclusion, chronological
/// ordering, and that no AuditEntry-sourced event ever appears.</summary>
public class CandidateTimelineTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob(bool isConfidential = false)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId, IsConfidential = isConfidential };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    private List<TenantEntity.PipelineStage> SeededStages()
    {
        using var context = OpenTenantContext();
        return context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
    }

    [Fact]
    public async Task GetTimeline_ShowsABlockedTicketAsOneEventWithItsReason_AndDropsItOnceCleared()
    {
        SignInAsAdmin();
        var service = BuildService();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var ticketService = GetTicketService();
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await ticketService.Block(ticket.Id, new BlockTicketModel { Reason = "Waiting on the licence check" });

        var blocked = Assert.Single((await service.GetTimeline(candidateId)).Items, x => x.EventType == CandidateTimelineEventTypeConstants.TicketBlocked);
        Assert.Equal(ticket.Id, blocked.TicketId);
        Assert.Contains("Waiting on the licence check", blocked.Description);

        await ticketService.Unblock(ticket.Id);
        Assert.DoesNotContain((await service.GetTimeline(candidateId)).Items, x => x.EventType == CandidateTimelineEventTypeConstants.TicketBlocked);
    }

    [Fact]
    public async Task GetTimeline_IncludesACreatedEvent()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var timeline = (await service.GetTimeline(candidate.Id)).Items;

        var created = Assert.Single(timeline, x => x.EventType == CandidateTimelineEventTypeConstants.Created);
        Assert.Equal("Candidate created", created.Description);
    }

    [Fact]
    public async Task GetTimeline_IncludesASourceChangedEventPerHistoryRow()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "LinkedIn" });
        await service.SetSource(candidate.Id, new SetCandidateSourceModel { Source = "Referral" });

        var timeline = (await service.GetTimeline(candidate.Id)).Items;

        var sourceEvents = timeline.Where(x => x.EventType == CandidateTimelineEventTypeConstants.SourceChanged).ToList();
        Assert.Equal(2, sourceEvents.Count);
        Assert.Contains(sourceEvents, x => x.Description == "Source set to LinkedIn");
        Assert.Contains(sourceEvents, x => x.Description == "Source set to Referral");
    }

    [Fact]
    public async Task GetTimeline_IncludesAnAppliedEventForEachTicket()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var candidateService = BuildService();
        var ticketService = GetTicketService();

        await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var timeline = (await candidateService.GetTimeline(candidateId)).Items;

        var applied = Assert.Single(timeline, x => x.EventType == CandidateTimelineEventTypeConstants.Applied);
        Assert.Equal("Applied to Staff Engineer", applied.Description);
        Assert.Equal(jobId, applied.JobId);
    }

    [Fact]
    public async Task GetTimeline_IncludesAStageChangedEventForANonSkippedMove()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var candidateService = BuildService();
        var ticketService = GetTicketService();
        var stages = SeededStages();

        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1].Id }); // adjacent move, no skip

        var timeline = (await candidateService.GetTimeline(candidateId)).Items;

        var stageChanged = Assert.Single(timeline, x => x.EventType == CandidateTimelineEventTypeConstants.StageChanged);
        Assert.Equal($"Moved to {stages[1].Name} on Staff Engineer", stageChanged.Description);
    }

    [Fact]
    public async Task GetTimeline_ExcludesWasSkippedRows()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var candidateService = BuildService();
        var ticketService = GetTicketService();
        var stages = SeededStages();

        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        // Jump from stage 0 straight to stage 3 — synthetic WasSkipped rows for stages 1 and 2.
        await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[3].Id });

        var timeline = (await candidateService.GetTimeline(candidateId)).Items;

        // Applied (stage 0) + exactly one StageChanged (the real move to stage 3) — the two
        // synthetic skip rows must not appear.
        var stageChangedEvents = timeline.Where(x => x.EventType == CandidateTimelineEventTypeConstants.StageChanged).ToList();
        var only = Assert.Single(stageChangedEvents);
        Assert.Equal($"Moved to {stages[3].Name} on Staff Engineer", only.Description);
    }

    [Fact]
    public async Task GetTimeline_ExcludesATicketOnAConfidentialJobTheCallerCannotSee()
    {
        var (candidateId, jobId) = SeedCandidateAndJob(isConfidential: true);

        // Create the ticket as an Admin (can see confidential jobs) — TicketService.Create's own
        // Get() call would otherwise 404 for a caller who can't see the confidential job it just
        // created a ticket on.
        SignInAsAdmin();
        await GetTicketService().Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        // Now switch to a signed-in caller with no tenant-wide ViewConfidentialJobs and no
        // JobRoleActor grant — the actual caller GetTimeline is checked against.
        SignInAsUserWithPermissions();
        var candidateService = BuildService();

        var timeline = (await candidateService.GetTimeline(candidateId)).Items;

        // Only the Created event survives — the whole ticket (and its Applied event) is hidden.
        var only = Assert.Single(timeline);
        Assert.Equal(CandidateTimelineEventTypeConstants.Created, only.EventType);
    }

    [Fact]
    public async Task GetTimeline_IncludesAConfidentialJobsTicketWhenTheCallerHoldsAGrant()
    {
        var (candidateId, jobId) = SeedCandidateAndJob(isConfidential: true);

        SignInAsAdmin();
        await GetTicketService().Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var callerId = SignInAsUserWithPermissions();
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Interviewer, UserId = callerId });
            context.SaveChanges();
        }

        var candidateService = BuildService();
        var timeline = (await candidateService.GetTimeline(candidateId)).Items;

        Assert.Contains(timeline, x => x.EventType == CandidateTimelineEventTypeConstants.Applied);
    }

    [Fact]
    public async Task GetTimeline_ReturnsEventsInChronologicalOrder()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var candidateService = BuildService();
        var ticketService = GetTicketService();
        var stages = SeededStages();

        await candidateService.SetSource(candidateId, new SetCandidateSourceModel { Source = "LinkedIn" });
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1].Id });

        var timeline = (await candidateService.GetTimeline(candidateId)).Items;

        var ordered = timeline.OrderBy(x => x.OccurredAt).ToList();
        Assert.Equal(ordered.Select(x => x.OccurredAt), timeline.Select(x => x.OccurredAt));
    }
}
