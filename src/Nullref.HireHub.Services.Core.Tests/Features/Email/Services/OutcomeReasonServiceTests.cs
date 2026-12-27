using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

/// <summary>TIER0-CHUNK9-SPEC.md §0 Decision 1 — OutcomeReason CRUD, the StageKind restriction to
/// Rejected/Withdrawn, and Delete's Restrict-backed reference check.</summary>
public class OutcomeReasonServiceTests : TestBase
{
    [Theory]
    [InlineData(StageKindConstants.Rejected)]
    [InlineData(StageKindConstants.Withdrawn)]
    public async Task Create_Succeeds_ForRejectedOrWithdrawn(StageKindConstants stageKind)
    {
        var service = GetService<OutcomeReasonService>();

        var model = await service.Create(new SaveOutcomeReasonModel { Name = "Reason", StageKind = stageKind });

        Assert.Equal(stageKind, model.StageKind);
    }

    [Theory]
    [InlineData(StageKindConstants.Active)]
    [InlineData(StageKindConstants.Hired)]
    [InlineData(StageKindConstants.OnHold)]
    public async Task Create_Rejects_AnyOtherStageKind(StageKindConstants stageKind)
    {
        var service = GetService<OutcomeReasonService>();

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.Create(new SaveOutcomeReasonModel { Name = "Reason", StageKind = stageKind }));
    }

    [Fact]
    public async Task List_FiltersByStageKind_WhenSupplied()
    {
        var service = GetService<OutcomeReasonService>();
        await service.Create(new SaveOutcomeReasonModel { Name = "R1", StageKind = StageKindConstants.Rejected });
        await service.Create(new SaveOutcomeReasonModel { Name = "W1", StageKind = StageKindConstants.Withdrawn });

        var rejectedOnly = (await service.List(StageKindConstants.Rejected)).Items;

        var reason = Assert.Single(rejectedOnly);
        Assert.Equal("R1", reason.Name);
    }

    [Fact]
    public async Task List_ReturnsEverything_WhenNoFilterSupplied()
    {
        var service = GetService<OutcomeReasonService>();
        await service.Create(new SaveOutcomeReasonModel { Name = "R1", StageKind = StageKindConstants.Rejected });
        await service.Create(new SaveOutcomeReasonModel { Name = "W1", StageKind = StageKindConstants.Withdrawn });

        var all = (await service.List()).Items;

        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task Update_ChangesFields()
    {
        var service = GetService<OutcomeReasonService>();
        var model = await service.Create(new SaveOutcomeReasonModel { Name = "R1", StageKind = StageKindConstants.Rejected });

        var updated = await service.Update(model.Id, new SaveOutcomeReasonModel { Name = "R1-renamed", StageKind = StageKindConstants.Withdrawn });

        Assert.Equal("R1-renamed", updated.Name);
        Assert.Equal(StageKindConstants.Withdrawn, updated.StageKind);
    }

    [Fact]
    public async Task Delete_Succeeds_WhenNotReferencedByAnyHistoricalTransition()
    {
        var service = GetService<OutcomeReasonService>();
        var model = await service.Create(new SaveOutcomeReasonModel { Name = "R1", StageKind = StageKindConstants.Rejected });

        await service.Delete(model.Id);

        await Assert.ThrowsAnyAsync<Exception>(() => service.Get(model.Id));
    }

    /// <summary>TIER0-CHUNK9-SPEC.md §4/§6 — a real Restrict-backed check, unlike
    /// EmailTemplateService.Delete's no-op case.</summary>
    [Fact]
    public async Task Delete_ThrowsWhenReferencedByAHistoricalStageTransition()
    {
        var reasonService = GetService<OutcomeReasonService>();
        var reason = await reasonService.Create(new SaveOutcomeReasonModel { Name = "R1", StageKind = StageKindConstants.Rejected });

        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
            var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
            context.Candidate.Add(candidate);
            context.Job.Add(job);
            context.SaveChanges();

            var rejectedStage = context.PipelineStage.Single(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Rejected);

            var ticketService = GetTicketService();
            var ticket = ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidate.Id, JobId = job.Id }).GetAwaiter().GetResult();
            ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = rejectedStage.Id, OutcomeReasonId = reason.Id }).GetAwaiter().GetResult();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => reasonService.Delete(reason.Id));
    }

    [Fact]
    public async Task Get_ThrowsForAnUnknownId()
        => await Assert.ThrowsAnyAsync<Exception>(() => GetService<OutcomeReasonService>().Get(Guid.NewGuid()));
}
