using Nullref.HireHub.Services.Core.Features.RecordKeeping.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecordKeeping.Services;

/// <summary>TIER0-CHUNK21-SPEC.md §11 (Session 3) — LegalHold open/close, RetentionPolicy
/// versioning, and GetComparablePositions against seeded TicketStageTransition history.</summary>
public class RecordKeepingServiceTests : TestBase
{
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

    // ------------------------------------------------------------------------- LegalHold

    [Fact]
    public async Task OpenHold_ThenCloseHold_RoundTrips()
    {
        var (_, jobId) = SeedCandidateAndJob();
        var service = GetRecordKeepingService();

        var opened = await service.OpenHold(new OpenLegalHoldModel
        {
            Scope = LegalHoldScopeConstants.Job,
            ScopeId = jobId,
            MatterRef = "EEOC Charge 2026-001",
        });

        Assert.Equal(LegalHoldScopeConstants.Job, opened.Scope);
        Assert.Equal(jobId, opened.ScopeId);
        Assert.Null(opened.ClosedAt);
        Assert.Null(opened.ClosedByUserId);

        var closed = await service.CloseHold(opened.Id);

        Assert.NotNull(closed.ClosedAt);
        Assert.NotNull(closed.ClosedByUserId);
    }

    [Fact]
    public async Task CloseHold_AlreadyClosed_Throws()
    {
        var (_, jobId) = SeedCandidateAndJob();
        var service = GetRecordKeepingService();
        var opened = await service.OpenHold(new OpenLegalHoldModel
        {
            Scope = LegalHoldScopeConstants.Job,
            ScopeId = jobId,
            MatterRef = "Matter A",
        });
        await service.CloseHold(opened.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CloseHold(opened.Id));
    }

    [Fact]
    public async Task OpenHold_UnknownTicketScope_ThrowsNotFound()
    {
        var service = GetRecordKeepingService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.OpenHold(new OpenLegalHoldModel
        {
            Scope = LegalHoldScopeConstants.Ticket,
            ScopeId = Guid.NewGuid(),
            MatterRef = "Matter B",
        }));
    }

    [Fact]
    public async Task OpenHold_AlreadyTombstonedTicketScope_StillSucceeds()
    {
        // A litigation hold opened after the ticket was already soft-deleted must still be able
        // to protect it — this is exactly the scenario the purge worker's own hold check exists
        // for (TIER0-CHUNK21-SPEC.md §0 Decision 9).
        var (candidateId, jobId) = SeedCandidateAndJob();
        Guid ticketId;
        using (var context = OpenTenantContext())
        {
            var stageId = context.PipelineStage.OrderBy(x => x.Ordinal).First().Id;
            var ticket = new TenantEntity.Ticket
            {
                PortalToken = OpaqueTokenGenerator.Generate(),
                Title = "t",
                CandidateId = candidateId,
                JobId = jobId,
                CurrentStageId = stageId,
                IsDeleted = true,
                DeletedAt = DateTime.UtcNow,
                DeletedByUserId = Guid.NewGuid(),
            };
            context.Ticket.Add(ticket);
            context.SaveChanges();
            ticketId = ticket.Id;
        }

        var service = GetRecordKeepingService();
        var opened = await service.OpenHold(new OpenLegalHoldModel
        {
            Scope = LegalHoldScopeConstants.Ticket,
            ScopeId = ticketId,
            MatterRef = "Matter C",
        });

        Assert.Equal(ticketId, opened.ScopeId);
    }

    [Fact]
    public async Task ListHolds_FiltersByScopeAndScopeId()
    {
        var (_, jobId) = SeedCandidateAndJob();
        var (_, otherJobId) = SeedCandidateAndJob();
        var service = GetRecordKeepingService();

        var matching = await service.OpenHold(new OpenLegalHoldModel
        {
            Scope = LegalHoldScopeConstants.Job,
            ScopeId = jobId,
            MatterRef = "Matter D",
        });
        await service.OpenHold(new OpenLegalHoldModel
        {
            Scope = LegalHoldScopeConstants.Job,
            ScopeId = otherJobId,
            MatterRef = "Matter E",
        });

        var filtered = await service.ListHolds(LegalHoldScopeConstants.Job, jobId);

        var only = Assert.Single(filtered.Items);
        Assert.Equal(matching.Id, only.Id);
    }

    // --------------------------------------------------------------------- RetentionPolicy

    [Fact]
    public async Task SetRetentionPolicy_ClosesThePriorOpenRow_AndOpensExactlyOneNewOne()
    {
        var service = GetRecordKeepingService();

        // TenantSeedDataService already seeds a default TicketApplicationRecord policy.
        var before = await service.GetCurrentRetentionPolicy(RecordClassConstants.TicketApplicationRecord);
        Assert.NotNull(before);

        var updated = await service.SetRetentionPolicy(new SetRetentionPolicyModel
        {
            RecordClass = RecordClassConstants.TicketApplicationRecord,
            DurationDays = 730,
            Basis = "Updated policy",
        });

        var current = await service.GetCurrentRetentionPolicy(RecordClassConstants.TicketApplicationRecord);
        Assert.Equal(updated.Id, current!.Id);
        Assert.Equal(730, current.DurationDays);

        var history = await service.GetRetentionPolicyHistory(RecordClassConstants.TicketApplicationRecord);
        Assert.Equal(2, history.Items.Count);
        // Newest first.
        Assert.Equal(updated.Id, history.Items[0].Id);
        Assert.Equal(before!.Id, history.Items[1].Id);
        Assert.NotNull(history.Items[1].ValidTo);
        Assert.Null(history.Items[0].ValidTo);
    }

    [Fact]
    public async Task SetRetentionPolicy_RejectsNonPositiveDurationDays()
    {
        var service = GetRecordKeepingService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.SetRetentionPolicy(new SetRetentionPolicyModel
        {
            RecordClass = RecordClassConstants.TicketApplicationRecord,
            DurationDays = 0,
            Basis = "Bad policy",
        }));
    }

    // ------------------------------------------------------------------ GetComparablePositions

    private Guid AddTicketWithTransitions(
        TenantDataContextType context,
        Guid jobId,
        Guid currentStageId,
        params (Guid ToStageId, DateTime OccurredAt, bool WasSkipped)[] transitions)
    {
        var candidate = new TenantEntity.Candidate { FirstName = "T", LastName = Guid.NewGuid().ToString("N")[..8] };
        context.Candidate.Add(candidate);

        var ticket = new TenantEntity.Ticket
        {
            PortalToken = OpaqueTokenGenerator.Generate(),
            Title = "t",
            CandidateId = candidate.Id,
            JobId = jobId,
            CurrentStageId = currentStageId,
        };
        context.Ticket.Add(ticket);

        foreach (var (toStageId, occurredAt, wasSkipped) in transitions)
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id,
                ToStageId = toStageId,
                OccurredAt = occurredAt,
                WasSkipped = wasSkipped,
            });
        }

        context.SaveChanges();
        return ticket.Id;
    }

    [Fact]
    public async Task GetComparablePositions_ExcludesATicketThatEnteredThePipelineAfterAsOfDate()
    {
        var (_, jobId) = SeedCandidateAndJob();
        List<TenantEntity.PipelineStage> stages;
        using (var context = OpenTenantContext())
        {
            stages = context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
        }

        var asOfDate = DateTime.UtcNow.AddDays(-10);

        using (var context = OpenTenantContext())
        {
            AddTicketWithTransitions(context, jobId, stages[0].Id,
                (stages[0].Id, DateTime.UtcNow.AddDays(-1), false)); // entered AFTER asOfDate
        }

        var service = GetRecordKeepingService();
        var positions = await service.GetComparablePositions(jobId, asOfDate);

        Assert.Empty(positions.Items);
    }

    [Fact]
    public async Task GetComparablePositions_ReportsTheEarlierStageAsOfDate_NotTheLaterCurrentStage()
    {
        var (_, jobId) = SeedCandidateAndJob();
        List<TenantEntity.PipelineStage> stages;
        using (var context = OpenTenantContext())
        {
            stages = context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
        }

        var enteredAt = DateTime.UtcNow.AddDays(-30);
        var asOfDate = DateTime.UtcNow.AddDays(-20);
        var movedToInterviewAt = DateTime.UtcNow.AddDays(-5); // AFTER asOfDate

        Guid ticketId;
        using (var context = OpenTenantContext())
        {
            ticketId = AddTicketWithTransitions(context, jobId, stages[2].Id,
                (stages[0].Id, enteredAt, false),
                (stages[2].Id, movedToInterviewAt, false));
        }

        var service = GetRecordKeepingService();
        var positions = (await service.GetComparablePositions(jobId, asOfDate)).Items;

        var only = Assert.Single(positions);
        Assert.Equal(ticketId, only.TicketId);
        Assert.Equal(stages[0].Id, only.StageIdAsOfDate); // still on the New stage as of asOfDate
        Assert.Equal(stages[2].Id, only.CurrentStageId); // but has since moved on to Interview
    }

    [Fact]
    public async Task GetComparablePositions_IncludesATombstonedNotYetPurgedTicketForTheSameJob()
    {
        var (_, jobId) = SeedCandidateAndJob();
        List<TenantEntity.PipelineStage> stages;
        using (var context = OpenTenantContext())
        {
            stages = context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
        }

        var enteredAt = DateTime.UtcNow.AddDays(-30);
        var asOfDate = DateTime.UtcNow;

        Guid ticketId;
        using (var context = OpenTenantContext())
        {
            ticketId = AddTicketWithTransitions(context, jobId, stages[0].Id,
                (stages[0].Id, enteredAt, false));

            var ticket = context.Ticket.IgnoreQueryFilters().Single(x => x.Id == ticketId);
            ticket.IsDeleted = true;
            ticket.DeletedAt = DateTime.UtcNow;
            ticket.DeletedByUserId = Guid.NewGuid();
            context.SaveChanges();
        }

        // Sanity: an ordinary query no longer sees this ticket at all.
        using (var context = OpenTenantContext())
        {
            Assert.False(context.Ticket.Any(x => x.Id == ticketId));
        }

        var service = GetRecordKeepingService();
        var positions = (await service.GetComparablePositions(jobId, asOfDate)).Items;

        Assert.Contains(positions, x => x.TicketId == ticketId);
    }

    [Fact]
    public async Task GetComparablePositions_IgnoresSkipRows_ReportingTheRealTransitionInstead()
    {
        var (_, jobId) = SeedCandidateAndJob();
        List<TenantEntity.PipelineStage> stages;
        using (var context = OpenTenantContext())
        {
            stages = context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
        }

        var enteredAt = DateTime.UtcNow.AddDays(-30);
        var jumpAt = DateTime.UtcNow.AddDays(-15); // New(0) -> Offer(3), skipping Screening(1)/Interview(2)
        var asOfDate = DateTime.UtcNow.AddDays(-10);

        Guid ticketId;
        using (var context = OpenTenantContext())
        {
            ticketId = AddTicketWithTransitions(context, jobId, stages[3].Id,
                (stages[0].Id, enteredAt, false),
                (stages[1].Id, jumpAt, true), // skip row
                (stages[2].Id, jumpAt, true), // skip row
                (stages[3].Id, jumpAt, false)); // the real move
        }

        var service = GetRecordKeepingService();
        var positions = (await service.GetComparablePositions(jobId, asOfDate)).Items;

        var only = Assert.Single(positions);
        Assert.Equal(stages[3].Id, only.StageIdAsOfDate);
    }
}
