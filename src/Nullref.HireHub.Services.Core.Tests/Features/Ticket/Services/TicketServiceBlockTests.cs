using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>
/// Chunk 52c (BOARD-SIGNALS-PLAN.md): TicketService.Block / Unblock. Permission (EditCandidates) is a controller concern and is covered in
/// RestApi.Tests; here the service rules: the reason length, who set it and when, the audit entry, visibility (a confidential job's ticket is
/// NotFound to a caller without access), that a stage move neither stops on a blocked ticket nor clears the flag, and that clearing works.
/// </summary>
public class TicketServiceBlockTests : TestBase
{
    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob(bool confidentialJob = false)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId, IsConfidential = confidentialJob };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    private async Task<Guid> SeedTicket(bool confidentialJob = false)
    {
        var (candidateId, jobId) = SeedCandidateAndJob(confidentialJob);
        var ticket = await GetTicketService().Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        return ticket.Id;
    }

    private List<TenantEntity.AuditEntry> AuditFor(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Where(x => x.SubjectId == ticketId).ToList();
    }

    [Fact]
    public async Task Block_SetsTheReasonWhoAndWhen_AndReturnsThemOnTheTicket()
    {
        var actor = SignInAsAdmin();
        var id = await SeedTicket();
        var before = DateTime.UtcNow.AddSeconds(-1);

        var blocked = await GetTicketService().Block(id, new BlockTicketModel { Reason = "  Waiting on the licence check  " });

        Assert.Equal("Waiting on the licence check", blocked.BlockedReason);
        Assert.Equal(actor, blocked.BlockedByUserId);
        Assert.InRange(blocked.BlockedAt!.Value, before, DateTime.UtcNow.AddSeconds(1));
        var board = (await GetTicketService().ListBoard()).Items.Single(x => x.Id == id);
        Assert.Equal("Waiting on the licence check", board.BlockedReason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    [InlineData("  ab  ")]
    public async Task Block_RejectsAReasonUnderThreeCharacters(string reason)
    {
        SignInAsAdmin();
        var id = await SeedTicket();

        await Assert.ThrowsAnyAsync<Exception>(() => GetTicketService().Block(id, new BlockTicketModel { Reason = reason }));

        Assert.Null((await GetTicketService().Get(id)).BlockedReason);
    }

    [Fact]
    public async Task Block_RejectsAReasonOver280Characters_AndAcceptsExactly3And280()
    {
        SignInAsAdmin();
        var id = await SeedTicket();
        var service = GetTicketService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Block(id, new BlockTicketModel { Reason = new string('x', 281) }));

        Assert.Equal("abc", (await service.Block(id, new BlockTicketModel { Reason = "abc" })).BlockedReason);
        Assert.Equal(280, (await service.Block(id, new BlockTicketModel { Reason = new string('x', 280) })).BlockedReason!.Length);
    }

    [Fact]
    public async Task Block_WritesOneTicketUpdateAuditEntry_AndUnblockWritesAnother()
    {
        SignInAsAdmin();
        var id = await SeedTicket();
        var service = GetTicketService();

        await service.Block(id, new BlockTicketModel { Reason = "Waiting on references" });
        var afterBlock = Assert.Single(AuditFor(id));
        Assert.Equal(AuditSubjectTypeConstants.Ticket, afterBlock.SubjectType);
        Assert.Equal(AuditActionConstants.Update, afterBlock.Action);
        Assert.Equal(AuditResultConstants.Success, afterBlock.Result);

        await service.Unblock(id);
        Assert.Equal(2, AuditFor(id).Count);
    }

    [Fact]
    public async Task Block_OnAnAlreadyBlockedTicket_ReplacesTheReason()
    {
        SignInAsAdmin();
        var id = await SeedTicket();
        var service = GetTicketService();
        await service.Block(id, new BlockTicketModel { Reason = "First reason" });

        var again = await service.Block(id, new BlockTicketModel { Reason = "Second reason" });

        Assert.Equal("Second reason", again.BlockedReason);
    }

    [Fact]
    public async Task Block_ForAnUnknownTicket_IsNotFound()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => GetTicketService().Block(Guid.NewGuid(), new BlockTicketModel { Reason = "Whatever" }));
    }

    [Fact]
    public async Task Block_AndUnblock_OnAConfidentialJobsTicket_AreNotFoundForACallerWithoutAccess()
    {
        SignInAsAdmin();
        var id = await SeedTicket(confidentialJob: true);
        SignInAsUserWithPermissions(PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);
        var service = GetTicketService();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Block(id, new BlockTicketModel { Reason = "Should not work" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Unblock(id));

        using var context = OpenTenantContext();
        Assert.Null(context.Ticket.Single(x => x.Id == id).BlockedReason);
        Assert.Empty(context.AuditEntry.Where(x => x.SubjectId == id && x.Action == AuditActionConstants.Update));
    }

    [Fact]
    public async Task Block_OnAConfidentialJobsTicket_WorksForACallerWithConfidentialAccess()
    {
        SignInAsAdmin();
        var id = await SeedTicket(confidentialJob: true);

        var blocked = await GetTicketService().Block(id, new BlockTicketModel { Reason = "Sensitive hire on hold" });

        Assert.NotNull(blocked.BlockedReason);
    }

    [Fact]
    public async Task ABlockedTicket_CanStillBeMoved_AndStaysBlockedThroughTheMove()
    {
        SignInAsAdmin();
        var id = await SeedTicket();
        List<TenantEntity.PipelineStage> stages;
        using (var context = OpenTenantContext())
            stages = context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
        var service = GetTicketService();
        var blocked = await service.Block(id, new BlockTicketModel { Reason = "Waiting on the licence check" });

        var moved = await service.MoveStage(id, new MoveTicketStageModel { StageId = stages[2].Id });

        Assert.Equal(stages[2].Id, moved.CurrentStageId);
        Assert.Equal("Waiting on the licence check", moved.BlockedReason);
        Assert.Equal(blocked.BlockedAt, moved.BlockedAt);
        Assert.Equal(blocked.BlockedByUserId, moved.BlockedByUserId);
        Assert.Equal("Waiting on the licence check", (await service.Get(id)).BlockedReason);
    }

    [Fact]
    public async Task Update_OfATicket_DoesNotTouchTheBlockedFlag()
    {
        SignInAsAdmin();
        var id = await SeedTicket();
        var service = GetTicketService();
        await service.Block(id, new BlockTicketModel { Reason = "Waiting on the licence check" });

        var updated = await service.Update(id, new UpdateTicketModel { Title = "renamed" });

        Assert.Equal("Waiting on the licence check", updated.BlockedReason);
    }

    [Fact]
    public async Task Unblock_ClearsTheReasonWhoAndWhen()
    {
        SignInAsAdmin();
        var id = await SeedTicket();
        var service = GetTicketService();
        await service.Block(id, new BlockTicketModel { Reason = "Waiting on the licence check" });

        var cleared = await service.Unblock(id);

        Assert.Null(cleared.BlockedReason);
        Assert.Null(cleared.BlockedAt);
        Assert.Null(cleared.BlockedByUserId);
        Assert.Null((await service.ListBoard()).Items.Single(x => x.Id == id).BlockedReason);
    }

    [Fact]
    public async Task Unblock_OnATicketThatIsNotBlocked_IsANoOpWithNoAuditEntry()
    {
        SignInAsAdmin();
        var id = await SeedTicket();

        var result = await GetTicketService().Unblock(id);

        Assert.Null(result.BlockedReason);
        Assert.Empty(AuditFor(id));
    }
}
