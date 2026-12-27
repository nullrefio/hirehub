using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>TIER0-CHUNK13-SPEC.md §8 — TicketService.GetPublicStatus (the anonymous public
/// status portal) and TicketService.GetGhostedTickets (the guaranteed-outcome-notification
/// worklist). Shares TicketServiceTests' seeded-stage/seed-candidate-and-job fixtures rather
/// than duplicating them under a new name.</summary>
public class TicketServicePortalAndGhostedTests : TestBase
{
    /// <summary>The six stages TenantSeedDataService seeds, in Ordinal order:
    /// New(0) Screening(1) Interview(2) Offer(3) Hired(4) Rejected(5). Matches
    /// TicketServiceTests.SeededStages exactly — TenantSeedDataService seeds no Withdrawn/OnHold
    /// stage, so those two StageKindConstants values are exercised directly against
    /// PipelineStage rows constructed by hand where a test needs them (Withdrawn: the ghosted
    /// fixture below; OnHold: the fallback-label test below).</summary>
    private List<TenantEntity.PipelineStage> SeededStages()
    {
        using var context = OpenTenantContext();
        return context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
    }

    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob(string jobTitle = "Staff Engineer")
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    private Guid SeedUser(string firstName = "Rita", string lastName = "Recruiter", string email = "rita@example.com")
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = firstName, LastName = lastName, Email = email };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    private void SetCompany(bool guaranteedOutcomeNotificationEnabled = false, bool showOutcomeReasonToCandidates = false)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }
        company.GuaranteedOutcomeNotificationEnabled = guaranteedOutcomeNotificationEnabled;
        company.ShowOutcomeReasonToCandidates = showOutcomeReasonToCandidates;
        context.SaveChanges();
    }

    private string PortalTokenFor(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.Ticket.Single(x => x.Id == ticketId).PortalToken;
    }

    // ---------- GetPublicStatus ----------

    [Fact]
    public async Task GetPublicStatus_RejectsAnUnknownToken()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => GetTicketService().GetPublicStatus("not-a-real-token"));

    [Fact]
    public async Task Create_AssignsANonEmptyUniquePortalToken()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();

        var ticketA = await service.Create(new CreateTicketModel { Title = "A", CandidateId = candidateId, JobId = jobId });
        var ticketB = await service.Create(new CreateTicketModel { Title = "B", CandidateId = candidateId, JobId = jobId });

        var tokenA = PortalTokenFor(ticketA.Id);
        var tokenB = PortalTokenFor(ticketB.Id);
        Assert.False(string.IsNullOrEmpty(tokenA));
        Assert.False(string.IsNullOrEmpty(tokenB));
        Assert.NotEqual(tokenA, tokenB);
    }

    [Fact]
    public async Task GetPublicStatus_HappyPath_UsesCandidateFacingNameAssignedRecruiterAndNoOutcomeReason()
    {
        var (candidateId, jobId) = SeedCandidateAndJob("Staff Engineer");
        var stages = SeededStages();
        using (var context = OpenTenantContext())
        {
            var stage = context.PipelineStage.Single(x => x.Id == stages[0].Id);
            stage.CandidateFacingName = "Application Received";
            context.SaveChanges();
        }
        var userId = SeedUser();

        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId, AssignedToUserId = userId });

        var status = await service.GetPublicStatus(PortalTokenFor(ticket.Id));

        Assert.Equal("Staff Engineer", status.JobTitle);
        Assert.Equal("Application Received", status.StageLabel);
        Assert.Equal(StageKindConstants.Active, status.StageKind);
        Assert.Equal("Rita Recruiter", status.ContactName);
        Assert.Equal("rita@example.com", status.ContactEmail);
        Assert.Null(status.OutcomeReasonName);
    }

    [Fact]
    public async Task GetPublicStatus_NoAssignedRecruiter_OmitsContactRatherThanInventingOne()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var status = await service.GetPublicStatus(PortalTokenFor(ticket.Id));

        Assert.Null(status.ContactName);
        Assert.Null(status.ContactEmail);
    }

    [Theory]
    [InlineData(StageKindConstants.Active, "In Progress")]
    [InlineData(StageKindConstants.Hired, "Hired")]
    [InlineData(StageKindConstants.Rejected, "Not Moving Forward")]
    [InlineData(StageKindConstants.Withdrawn, "Withdrawn")]
    [InlineData(StageKindConstants.OnHold, "On Hold")]
    public async Task GetPublicStatus_NullCandidateFacingName_FallsBackByKind(StageKindConstants kind, string expectedLabel)
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        Guid stageId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Job.Single(x => x.Id == jobId).PipelineId;
            var stage = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "Custom", Ordinal = 99, Kind = kind };
            context.PipelineStage.Add(stage);
            context.SaveChanges();
            stageId = stage.Id;
        }

        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await service.MoveStage(ticket.Id, new MoveTicketStageModel
        {
            StageId = stageId,
            OutcomeReasonId = kind is StageKindConstants.Rejected or StageKindConstants.Withdrawn
                ? await SeedOutcomeReason(kind)
                : null,
        });

        var status = await service.GetPublicStatus(PortalTokenFor(ticket.Id));

        Assert.Equal(expectedLabel, status.StageLabel);
        Assert.Equal(kind, status.StageKind);
    }

    private async Task<Guid> SeedOutcomeReason(StageKindConstants kind)
    {
        using var context = OpenTenantContext();
        var reason = new TenantEntity.OutcomeReason { Name = $"{kind} reason", StageKind = kind };
        context.OutcomeReason.Add(reason);
        context.SaveChanges();
        return reason.Id;
    }

    public static IEnumerable<object[]> OutcomeReasonVisibilityCases()
    {
        // (targetKind, showOutcomeReasonToCandidates, expectReasonVisible)
        yield return [StageKindConstants.Rejected, true, true];
        yield return [StageKindConstants.Rejected, false, false];
        yield return [StageKindConstants.Withdrawn, true, true];
        yield return [StageKindConstants.Withdrawn, false, false];
    }

    [Theory]
    [MemberData(nameof(OutcomeReasonVisibilityCases))]
    public async Task GetPublicStatus_OutcomeReasonName_OnlyVisibleWhenTerminalAndSettingIsOn(
        StageKindConstants targetKind, bool showOutcomeReasonToCandidates, bool expectReasonVisible)
    {
        SetCompany(showOutcomeReasonToCandidates: showOutcomeReasonToCandidates);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var targetStageId = targetKind == StageKindConstants.Rejected
            ? stages.Single(x => x.Kind == StageKindConstants.Rejected).Id
            : await SeedWithdrawnStage(jobId);

        var reasonId = await SeedOutcomeReason(targetKind);
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = targetStageId, OutcomeReasonId = reasonId });

        var status = await service.GetPublicStatus(PortalTokenFor(ticket.Id));

        if (expectReasonVisible)
            Assert.Equal($"{targetKind} reason", status.OutcomeReasonName);
        else
            Assert.Null(status.OutcomeReasonName);
    }

    [Fact]
    public async Task GetPublicStatus_ActiveTicket_NeverExposesOutcomeReasonNameEvenWhenSettingIsOn()
    {
        SetCompany(showOutcomeReasonToCandidates: true);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var status = await service.GetPublicStatus(PortalTokenFor(ticket.Id));

        Assert.Null(status.OutcomeReasonName);
    }

    private async Task<Guid> SeedWithdrawnStage(Guid jobId)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Job.Single(x => x.Id == jobId).PipelineId;
        var stage = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "Withdrawn", Ordinal = 98, Kind = StageKindConstants.Withdrawn };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    // ---------- GetGhostedTickets ----------

    private void SendTicketEmail(Guid ticketId, DateTime sentAt)
    {
        using var context = OpenTenantContext();
        context.TicketEmail.Add(new TenantEntity.TicketEmail
        {
            TicketId = ticketId,
            ToEmail = "candidate@example.com",
            Subject = "Update",
            Body = "Body",
            SentByUserId = Guid.NewGuid(),
            SentAt = sentAt,
        });
        context.SaveChanges();
    }

    private void BackdateCurrentStageEnteredAt(Guid ticketId, DateTime enteredAt)
    {
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.Id == ticketId);
        ticket.CurrentStageEnteredAt = enteredAt;
        context.SaveChanges();
    }

    [Fact]
    public async Task GetGhostedTickets_EmptyWhenSettingIsOff_RegardlessOfData()
    {
        SetCompany(guaranteedOutcomeNotificationEnabled: false);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        var reasonId = await SeedOutcomeReason(StageKindConstants.Rejected);
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages.Single(x => x.Kind == StageKindConstants.Rejected).Id, OutcomeReasonId = reasonId });
        BackdateCurrentStageEnteredAt(ticket.Id, DateTime.UtcNow.AddDays(-30));

        var result = (await service.GetGhostedTickets()).Items;

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetGhostedTickets_PastThresholdWithNoEmail_IsIncluded()
    {
        SetCompany(guaranteedOutcomeNotificationEnabled: true);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        var reasonId = await SeedOutcomeReason(StageKindConstants.Rejected);
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages.Single(x => x.Kind == StageKindConstants.Rejected).Id, OutcomeReasonId = reasonId });
        BackdateCurrentStageEnteredAt(ticket.Id, DateTime.UtcNow.AddDays(-(TicketService.GhostedThresholdDays + 1)));

        var result = (await service.GetGhostedTickets()).Items;

        var only = Assert.Single(result);
        Assert.Equal(ticket.Id, only.TicketId);
        Assert.Equal("Ada Lovelace", only.CandidateDisplayName);
        Assert.True(only.DaysSinceEnteredStage >= TicketService.GhostedThresholdDays + 1);
    }

    [Fact]
    public async Task GetGhostedTickets_PastThresholdButEmailedSinceEnteringStage_IsExcluded()
    {
        SetCompany(guaranteedOutcomeNotificationEnabled: true);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        var reasonId = await SeedOutcomeReason(StageKindConstants.Rejected);
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages.Single(x => x.Kind == StageKindConstants.Rejected).Id, OutcomeReasonId = reasonId });
        var enteredAt = DateTime.UtcNow.AddDays(-(TicketService.GhostedThresholdDays + 1));
        BackdateCurrentStageEnteredAt(ticket.Id, enteredAt);
        SendTicketEmail(ticket.Id, enteredAt.AddHours(1));

        var result = (await service.GetGhostedTickets()).Items;

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetGhostedTickets_NotYetPastThreshold_IsExcluded()
    {
        SetCompany(guaranteedOutcomeNotificationEnabled: true);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        var reasonId = await SeedOutcomeReason(StageKindConstants.Rejected);
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages.Single(x => x.Kind == StageKindConstants.Rejected).Id, OutcomeReasonId = reasonId });
        BackdateCurrentStageEnteredAt(ticket.Id, DateTime.UtcNow.AddDays(-1));

        var result = (await service.GetGhostedTickets()).Items;

        Assert.Empty(result);
    }

    [Theory]
    [InlineData(0)] // Active (New) — never reached its Rejected/Withdrawn stage.
    [InlineData(1)] // Hired.
    public async Task GetGhostedTickets_NonTerminalOrHiredTicket_IsExcludedRegardlessOfAge(int stageKindOrdinal)
    {
        SetCompany(guaranteedOutcomeNotificationEnabled: true);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        if (stageKindOrdinal == 1)
            await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages.Single(x => x.Kind == StageKindConstants.Hired).Id });

        BackdateCurrentStageEnteredAt(ticket.Id, DateTime.UtcNow.AddDays(-30));

        var result = (await service.GetGhostedTickets()).Items;

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetGhostedTickets_RejectedEmailedThenReactivatedAndReRejected_OnlyConsidersThePostReactivationWindow()
    {
        SetCompany(guaranteedOutcomeNotificationEnabled: true);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        var reasonId = await SeedOutcomeReason(StageKindConstants.Rejected);

        // First rejection, long ago, and the candidate WAS emailed about it back then.
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages.Single(x => x.Kind == StageKindConstants.Rejected).Id, OutcomeReasonId = reasonId });
        var firstRejectedAt = DateTime.UtcNow.AddDays(-60);
        BackdateCurrentStageEnteredAt(ticket.Id, firstRejectedAt);
        SendTicketEmail(ticket.Id, firstRejectedAt.AddHours(1));

        // Reactivated back to New, then re-rejected recently — no email sent this second time.
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[0].Id });
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages.Single(x => x.Kind == StageKindConstants.Rejected).Id, OutcomeReasonId = reasonId });
        var secondRejectedAt = DateTime.UtcNow.AddDays(-(TicketService.GhostedThresholdDays + 1));
        BackdateCurrentStageEnteredAt(ticket.Id, secondRejectedAt);

        var result = (await service.GetGhostedTickets()).Items;

        // The old email (before the second CurrentStageEnteredAt) does not suppress this: the
        // clock genuinely restarted on reactivation (TIER0-CHUNK13-SPEC.md §0 Decision 6).
        var only = Assert.Single(result);
        Assert.Equal(ticket.Id, only.TicketId);
    }
}
