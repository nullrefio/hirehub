using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers CandidateListQueryModel.InTalentPoolOnly (TIER0-CHUNK14-SPEC.md §0 Decision 1)
/// — a Candidate with zero Tickets, or whose every Ticket sits on a Sourced-milestone stage, is
/// in the talent pool; a Candidate with a Ticket on any other milestone is not.</summary>
public class CandidateTalentPoolTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(),
        new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    private async Task<Guid> AddSourcedStage(Guid pipelineId)
    {
        var pipelineService = GetService<Nullref.HireHub.Services.Core.Features.Pipeline.Services.PipelineService>();
        var stage = await pipelineService.AddStage(pipelineId, new Nullref.HireHub.Services.Core.Features.Pipeline.Models.CreatePipelineStageModel
        {
            Name = "Sourced",
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Sourced,
        });
        return stage.Id;
    }

    [Fact]
    public async Task List_InTalentPoolOnly_IncludesACandidateWithNoTickets()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var result = await service.List(new CandidateListQueryModel { InTalentPoolOnly = true });

        Assert.Contains(result.Items, x => x.Id == candidate.Id);
    }

    [Fact]
    public async Task List_InTalentPoolOnly_IncludesACandidateWhoseOnlyTicketIsOnASourcedMilestoneStage()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        Guid pipelineId, jobId, sourcedStageId;
        using (var context = OpenTenantContext())
        {
            pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
            context.Job.Add(job);
            context.SaveChanges();
            jobId = job.Id;
        }
        sourcedStageId = await AddSourcedStage(pipelineId);

        var ticketService = GetTicketService();
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidate.Id, JobId = jobId });
        await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = sourcedStageId });

        var result = await service.List(new CandidateListQueryModel { InTalentPoolOnly = true });

        Assert.Contains(result.Items, x => x.Id == candidate.Id);
    }

    [Fact]
    public async Task List_InTalentPoolOnly_ExcludesACandidateWithATicketOnAnyOtherMilestone()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        Guid pipelineId, jobId;
        using (var context = OpenTenantContext())
        {
            pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
            context.Job.Add(job);
            context.SaveChanges();
            jobId = job.Id;
        }

        var ticketService = GetTicketService();
        // TicketService.Create enters at the first stage of the default pipeline, which per
        // TenantSeedDataService is "New" (Applied milestone), not Sourced.
        await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidate.Id, JobId = jobId });

        var result = await service.List(new CandidateListQueryModel { InTalentPoolOnly = true });

        Assert.DoesNotContain(result.Items, x => x.Id == candidate.Id);
    }

    [Fact]
    public async Task List_WithoutInTalentPoolOnly_IncludesEveryCandidateRegardlessOfTicketState()
    {
        var service = BuildService();
        var poolCandidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        Guid pipelineId, jobId;
        using (var context = OpenTenantContext())
        {
            pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
            context.Job.Add(job);
            context.SaveChanges();
            jobId = job.Id;
        }

        var pipelineCandidate = await service.Create(new CreateCandidateModel { FirstName = "Grace", LastName = "Hopper" });
        var ticketService = GetTicketService();
        await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = pipelineCandidate.Id, JobId = jobId });

        var result = await service.List(new CandidateListQueryModel());

        Assert.Contains(result.Items, x => x.Id == poolCandidate.Id);
        Assert.Contains(result.Items, x => x.Id == pipelineCandidate.Id);
    }

    [Theory]
    [InlineData("ADA")]
    [InlineData("lovelace")]
    [InlineData("ada love")]
    [InlineData("ADA@EXAMPLE.COM")]
    [InlineData("  example.com ")]
    public async Task List_WithSearch_MatchesNameAndEmailCaseInsensitively(string search)
    {
        var service = BuildService();
        var match = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" });
        var other = await service.Create(new CreateCandidateModel { FirstName = "Grace", LastName = "Hopper", Email = "grace@other.org" });

        var result = await service.List(new CandidateListQueryModel { Search = search });

        Assert.Contains(result.Items, x => x.Id == match.Id);
        Assert.DoesNotContain(result.Items, x => x.Id == other.Id);
    }
}
