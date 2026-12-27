using System.Reflection;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.RestApi.Attributes;
using Nullref.HireHub.RestApi.Controllers;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// TIER0-CHUNK12-SPEC.md §7. Covers AnalyticsSuppressionHelper, the maturity-window
/// computation, the funnel's pass-through/skip-row/maturity-exclusion logic, source
/// effectiveness's effective-dated attribution, time-in-stage's stalled-list logic, application
/// drop-off's suppression/ordering, and the controller's permission gate.
/// </summary>
public class AnalyticsServiceTests : TestBase
{
    private AnalyticsService BuildService() => GetService<AnalyticsService>(GetJobAuthorizationService());

    // ---------------------------------------------------- AnalyticsSuppressionHelper (Decision 5)

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    public void SuppressRate_ThresholdBoundary(int n, bool expectShown)
    {
        var result = AnalyticsSuppressionHelper.SuppressRate(n, 0.5m);

        if (expectShown)
        {
            Assert.Equal(0.5m, result);
        }
        else
        {
            Assert.Null(result);
        }
    }

    // ---------------------------------------------------------- maturity window (Decision 7)

    private Guid SeedPipelineWithStages(params (string Name, StageKindConstants Kind, int? TargetDays)[] stages)
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);

        var ordinal = 0;
        foreach (var (name, kind, targetDays) in stages)
        {
            context.PipelineStage.Add(new TenantEntity.PipelineStage
            {
                PipelineId = pipeline.Id,
                Name = name,
                Ordinal = ordinal++,
                Kind = kind,
                Milestone = StageMilestoneConstants.Applied,
                TargetDays = targetDays,
            });
        }

        context.SaveChanges();
        return pipeline.Id;
    }

    [Fact]
    public async Task GetMaturityWindow_AllActiveStagesHaveTargetDays_SumsThem()
    {
        var pipelineId = SeedPipelineWithStages(
            ("A", StageKindConstants.Active, 10),
            ("B", StageKindConstants.Active, 15),
            ("C", StageKindConstants.Active, 20));

        var window = await BuildService().GetMaturityWindow(pipelineId);

        Assert.Equal(45, window);
    }

    [Fact]
    public async Task GetMaturityWindow_OneActiveStageHasNullTargetDays_FallsBackToDefault()
    {
        var pipelineId = SeedPipelineWithStages(
            ("A", StageKindConstants.Active, 10),
            ("B", StageKindConstants.Active, null));

        var window = await BuildService().GetMaturityWindow(pipelineId);

        Assert.Equal(AnalyticsService.DefaultMaturityWindowDays, window);
    }

    [Fact]
    public async Task GetMaturityWindow_ExcludesOnHoldAndTerminalKindStagesEvenWhenSet()
    {
        var pipelineId = SeedPipelineWithStages(
            ("A", StageKindConstants.Active, 0),
            ("On Hold", StageKindConstants.OnHold, 100),
            ("Hired", StageKindConstants.Hired, 100));

        // The only Active-kind stage has TargetDays == 0, so the Active-only sum is 0 -> falls
        // back to the default. If OnHold/Hired's TargetDays were wrongly included the sum would
        // be 200, not 0, and this assertion would fail.
        var window = await BuildService().GetMaturityWindow(pipelineId);

        Assert.Equal(AnalyticsService.DefaultMaturityWindowDays, window);
    }

    // --------------------------------------------------------------------- funnel (Decision 6/7)

    [Fact]
    public async Task GetFunnel_ComputesPassThroughIncludingSkipRowsAndExcludesImmatureCohortMembers()
    {
        Guid pipelineId, jobId, stageAId, stageBId, stageCId, stageHiredId;
        using (var context = OpenTenantContext())
        {
            var pipeline = new TenantEntity.Pipeline { Name = "funnel-pipeline" };
            context.Pipeline.Add(pipeline);
            pipelineId = pipeline.Id;

            var stageA = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "A", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            var stageB = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "B", Ordinal = 1, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            var stageC = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "C", Ordinal = 2, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            var stageHired = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "Hired", Ordinal = 3, Kind = StageKindConstants.Hired, Milestone = StageMilestoneConstants.Hired };
            context.PipelineStage.AddRange(stageA, stageB, stageC, stageHired);
            stageAId = stageA.Id; stageBId = stageB.Id; stageCId = stageC.Id; stageHiredId = stageHired.Id;

            var job = new TenantEntity.Job { Title = "Funnel Job", PipelineId = pipelineId };
            context.Job.Add(job);
            jobId = job.Id;

            context.SaveChanges();

            var matureEntry = DateTime.UtcNow.AddDays(-60);
            var immatureEntry = DateTime.UtcNow.AddDays(-5); // inside the 30-day default maturity window

            // T1: reaches A only.
            AddTicketWithTransitions(context, jobId, stageAId, matureEntry,
                (null, stageAId, matureEntry, false));

            // T2: reaches A, B.
            AddTicketWithTransitions(context, jobId, stageBId, matureEntry,
                (null, stageAId, matureEntry, false),
                (stageAId, stageBId, matureEntry.AddDays(1), false));

            // T3: A -> C directly, skipping B (synthetic skip row for B, real row for C).
            AddTicketWithTransitions(context, jobId, stageCId, matureEntry,
                (null, stageAId, matureEntry, false),
                (stageAId, stageBId, matureEntry.AddDays(2), true),
                (stageAId, stageCId, matureEntry.AddDays(2), false));

            // T4: full pass A, B, C, Hired.
            AddTicketWithTransitions(context, jobId, stageHiredId, matureEntry,
                (null, stageAId, matureEntry, false),
                (stageAId, stageBId, matureEntry.AddDays(1), false),
                (stageBId, stageCId, matureEntry.AddDays(2), false),
                (stageCId, stageHiredId, matureEntry.AddDays(3), false));

            // T5: reaches A only (second early drop-off, to get ReachedCount(A) = 5).
            AddTicketWithTransitions(context, jobId, stageAId, matureEntry,
                (null, stageAId, matureEntry, false));

            // T6: too recent to have matured -> excluded from the cohort entirely.
            AddTicketWithTransitions(context, jobId, stageAId, immatureEntry,
                (null, stageAId, immatureEntry, false));

            context.SaveChanges();
        }

        var report = await BuildService().GetFunnel(jobId, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Cohort, report.ReportType);
        Assert.Equal(5, report.CohortSize);
        Assert.Equal(1, report.ExcludedForMaturity);

        var byId = report.Stages.ToDictionary(x => x.StageId);
        Assert.Equal(5, byId[stageAId].ReachedCount);
        Assert.Null(byId[stageAId].PassThroughRate);

        Assert.Equal(3, byId[stageBId].ReachedCount); // T2, T3 (skip), T4
        Assert.Equal(0.6m, byId[stageBId].PassThroughRate); // 3/5, N=5 >= 5 -> shown

        Assert.Equal(2, byId[stageCId].ReachedCount); // T3, T4
        Assert.Null(byId[stageCId].PassThroughRate); // N = ReachedCount(B) = 3 < 5 -> suppressed

        Assert.Equal(1, byId[stageHiredId].ReachedCount); // T4
        Assert.Null(byId[stageHiredId].PassThroughRate); // N = ReachedCount(C) = 2 < 5 -> suppressed
    }

    [Fact]
    public async Task GetFunnel_ExcludesRejectedWithdrawnStagesAndDoesNotCountThemAsReachingHired()
    {
        Guid pipelineId, jobId, stageAId, stageBId, stageHiredId, stageRejectedId;
        using (var context = OpenTenantContext())
        {
            var pipeline = new TenantEntity.Pipeline { Name = "funnel-terminal-pipeline" };
            context.Pipeline.Add(pipeline);
            pipelineId = pipeline.Id;

            var stageA = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "A", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            var stageB = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "B", Ordinal = 1, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            var stageHired = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "Hired", Ordinal = 2, Kind = StageKindConstants.Hired, Milestone = StageMilestoneConstants.Hired };
            // Rejected sorts LAST (highest ordinal) -- this is the real-world layout that triggered
            // the bug: a naive max-ordinal comparison would treat Rejected as "further" than Hired.
            var stageRejected = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "Rejected", Ordinal = 3, Kind = StageKindConstants.Rejected, Milestone = StageMilestoneConstants.Applied };
            context.PipelineStage.AddRange(stageA, stageB, stageHired, stageRejected);
            stageAId = stageA.Id; stageBId = stageB.Id; stageHiredId = stageHired.Id; stageRejectedId = stageRejected.Id;

            var job = new TenantEntity.Job { Title = "Funnel Terminal Job", PipelineId = pipelineId };
            context.Job.Add(job);
            jobId = job.Id;

            context.SaveChanges();

            var entry = DateTime.UtcNow.AddDays(-60);

            // T1: A -> B -> Rejected. Never reaches Hired -- must NOT count toward Hired's ReachedCount
            // despite Rejected's ordinal (3) being higher than Hired's (2).
            AddTicketWithTransitions(context, jobId, stageRejectedId, entry,
                (null, stageAId, entry, false),
                (stageAId, stageBId, entry.AddDays(1), false),
                (stageBId, stageRejectedId, entry.AddDays(2), false));

            // T2: A -> B -> Hired. Legitimately reaches Hired.
            AddTicketWithTransitions(context, jobId, stageHiredId, entry,
                (null, stageAId, entry, false),
                (stageAId, stageBId, entry.AddDays(1), false),
                (stageBId, stageHiredId, entry.AddDays(2), false));

            context.SaveChanges();
        }

        var report = await BuildService().GetFunnel(jobId, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(2, report.CohortSize);

        // Rejected must not appear as a funnel row at all.
        Assert.DoesNotContain(report.Stages, x => x.StageId == stageRejectedId);
        Assert.Equal(3, report.Stages.Count);

        var byId = report.Stages.ToDictionary(x => x.StageId);
        Assert.Equal(2, byId[stageAId].ReachedCount); // T1, T2
        Assert.Equal(2, byId[stageBId].ReachedCount); // T1, T2
        Assert.Equal(1, byId[stageHiredId].ReachedCount); // T2 only -- T1 was rejected, not hired
    }

    private static void AddTicketWithTransitions(
        TenantDataContextType context,
        Guid jobId,
        Guid currentStageId,
        DateTime currentStageEnteredAt,
        params (Guid? FromStageId, Guid ToStageId, DateTime OccurredAt, bool WasSkipped)[] transitions)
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
            CurrentStageEnteredAt = currentStageEnteredAt,
        };
        context.Ticket.Add(ticket);

        foreach (var (fromStageId, toStageId, occurredAt, wasSkipped) in transitions)
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id,
                FromStageId = fromStageId,
                ToStageId = toStageId,
                OccurredAt = occurredAt,
                WasSkipped = wasSkipped,
            });
        }
    }

    // ------------------------------------------------------- time-to-first-posted (multi-event)

    [Fact]
    public async Task GetTimeToFirstPosted_UsesEarliestApprovedAndEarliestPostedWhenAJobHasMultipleOfEach()
    {
        Guid jobId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Reposted Job", PipelineId = pipelineId };
            context.Job.Add(job);
            jobId = job.Id;
            context.SaveChanges();

            var firstApproved = DateTime.UtcNow.AddDays(-40);
            var reApproved = DateTime.UtcNow.AddDays(-20); // e.g. re-approved after Reopened
            var firstPosted = DateTime.UtcNow.AddDays(-35); // 5 days after the FIRST approval
            var rePosted = DateTime.UtcNow.AddDays(-10);

            context.JobEvent.AddRange(
                new TenantEntity.JobEvent { JobId = jobId, EventType = JobEventTypeConstants.Approved, OccurredAt = firstApproved },
                new TenantEntity.JobEvent { JobId = jobId, EventType = JobEventTypeConstants.Posted, OccurredAt = firstPosted },
                new TenantEntity.JobEvent { JobId = jobId, EventType = JobEventTypeConstants.Approved, OccurredAt = reApproved },
                new TenantEntity.JobEvent { JobId = jobId, EventType = JobEventTypeConstants.Posted, OccurredAt = rePosted });
            context.SaveChanges();
        }

        var report = await BuildService().GetTimeToFirstPosted(new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
        Assert.Equal(1, report.PostedJobCount);
        Assert.NotNull(report.MedianDaysToFirstPosted);
        Assert.Equal(5, report.MedianDaysToFirstPosted!.Value, 3);
    }

    // ---------------------------------------------------- source effectiveness (effective-dated)

    [Fact]
    public async Task GetSourceEffectiveness_AttributesToTheSourceInEffectAtTicketCreation_NotTheCurrentSource()
    {
        Guid jobId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var firstStageId = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).First().Id;

            var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "L", Source = "Referral" };
            context.Candidate.Add(candidate);

            var job = new TenantEntity.Job { Title = "Source Job", PipelineId = pipelineId };
            context.Job.Add(job);
            jobId = job.Id;
            context.SaveChanges();

            var ticketCreatedAt = DateTime.UtcNow.AddDays(-45);

            // Original source at ticket-creation time.
            context.CandidateSourceHistory.Add(new TenantEntity.CandidateSourceHistory
            {
                CandidateId = candidate.Id,
                Source = "Job Board",
                ValidFrom = ticketCreatedAt.AddDays(-30),
                ValidTo = ticketCreatedAt.AddDays(10), // superseded AFTER ticket creation
            });
            // The later correction — current source, must NOT be what this ticket attributes to.
            context.CandidateSourceHistory.Add(new TenantEntity.CandidateSourceHistory
            {
                CandidateId = candidate.Id,
                Source = "Referral",
                ValidFrom = ticketCreatedAt.AddDays(10),
                ValidTo = null,
            });

            var ticket = new TenantEntity.Ticket
            {
                PortalToken = OpaqueTokenGenerator.Generate(),
                Title = "t",
                CandidateId = candidate.Id,
                JobId = jobId,
                CurrentStageId = firstStageId,
                CurrentStageEnteredAt = ticketCreatedAt,
            };
            context.Ticket.Add(ticket);
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id,
                FromStageId = null,
                ToStageId = firstStageId,
                OccurredAt = ticketCreatedAt,
                WasSkipped = false,
            });
            context.SaveChanges();

            // CreatedTimestamp is stamped by AuditableEntityBase at insert time (now), not at the
            // synthetic ticketCreatedAt used for cohort/history dates above -- force it to match
            // so the effective-dating lookup resolves against the same instant this fixture means
            // by "ticket creation."
            ticket.GetType().GetProperty("CreatedTimestamp")!.SetValue(ticket, ticketCreatedAt);
            context.SaveChanges();
        }

        var report = await BuildService().GetSourceEffectiveness(jobId, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Cohort, report.ReportType);
        var row = Assert.Single(report.Sources);
        Assert.Equal("Job Board", row.Source);
    }

    // ------------------------------------------------------------------------- time-in-stage

    [Fact]
    public async Task GetTimeInStage_CountsStalledOnlyWhenTargetDaysIsSetAndExceeded()
    {
        Guid jobId, stalledStageId, noTargetStageId;
        using (var context = OpenTenantContext())
        {
            var pipeline = new TenantEntity.Pipeline { Name = "stall-pipeline" };
            context.Pipeline.Add(pipeline);

            var stalledStage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Screening", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied, TargetDays = 5 };
            var noTargetStage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Interview", Ordinal = 1, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied, TargetDays = null };
            context.PipelineStage.AddRange(stalledStage, noTargetStage);
            stalledStageId = stalledStage.Id;
            noTargetStageId = noTargetStage.Id;

            var job = new TenantEntity.Job { Title = "Stall Job", PipelineId = pipeline.Id };
            context.Job.Add(job);
            jobId = job.Id;
            context.SaveChanges();

            // Stalled: 10 days in a 5-day-target stage.
            AddTicketWithTransitions(context, jobId, stalledStageId, DateTime.UtcNow.AddDays(-10),
                (null, stalledStageId, DateTime.UtcNow.AddDays(-10), false));

            // Not stalled: 2 days in the same 5-day-target stage.
            AddTicketWithTransitions(context, jobId, stalledStageId, DateTime.UtcNow.AddDays(-2),
                (null, stalledStageId, DateTime.UtcNow.AddDays(-2), false));

            // In the no-target stage for a long time -- never counts as stalled.
            AddTicketWithTransitions(context, jobId, noTargetStageId, DateTime.UtcNow.AddDays(-100),
                (null, noTargetStageId, DateTime.UtcNow.AddDays(-100), false));

            context.SaveChanges();
        }

        var report = await BuildService().GetTimeInStage(jobId);

        Assert.Equal(ReportTypeConstants.Snapshot, report.ReportType);
        var byId = report.Stages.ToDictionary(x => x.StageId);
        Assert.Equal(1, byId[stalledStageId].StalledCount);
        Assert.Equal(0, byId[noTargetStageId].StalledCount);
        var stalledTicket = Assert.Single(report.StalledTickets);
        Assert.Equal(jobId, stalledTicket.JobId);
        Assert.Equal("Stall Job", stalledTicket.JobTitle);
        Assert.Equal(stalledStageId, stalledTicket.StageId);
        Assert.Equal("Screening", stalledTicket.StageName);
    }

    [Fact]
    public async Task GetTimeInStage_NeverFlagsANonActiveStageAsStalledEvenWithTargetDaysSet()
    {
        Guid jobId, rejectedStageId;
        using (var context = OpenTenantContext())
        {
            var pipeline = new TenantEntity.Pipeline { Name = "non-active-stall-pipeline" };
            context.Pipeline.Add(pipeline);

            // A Rejected-kind (terminal) stage with TargetDays set -- before the fix, a ticket
            // that landed here and just sat (as terminal tickets do) would be wrongly flagged as
            // stalled forever.
            var rejectedStage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Rejected", Ordinal = 0, Kind = StageKindConstants.Rejected, Milestone = StageMilestoneConstants.Applied, TargetDays = 5 };
            context.PipelineStage.Add(rejectedStage);
            rejectedStageId = rejectedStage.Id;

            var job = new TenantEntity.Job { Title = "Non-Active Stall Job", PipelineId = pipeline.Id };
            context.Job.Add(job);
            jobId = job.Id;
            context.SaveChanges();

            // Sitting in the Rejected stage for 100 days -- well past the 5-day TargetDays.
            AddTicketWithTransitions(context, jobId, rejectedStageId, DateTime.UtcNow.AddDays(-100),
                (null, rejectedStageId, DateTime.UtcNow.AddDays(-100), false));

            context.SaveChanges();
        }

        var report = await BuildService().GetTimeInStage(jobId);

        var byId = report.Stages.ToDictionary(x => x.StageId);
        Assert.Equal(0, byId[rejectedStageId].StalledCount);
        Assert.Empty(report.StalledTickets);
    }

    // -------------------------------------------------------------------- application drop-off

    [Fact]
    public async Task GetApplicationDropOff_SuppressesLowNRatesAndOrdersQuestionsByJobDisplayOrder()
    {
        Guid jobId, fieldFirstId, fieldSecondId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Drop-off Job", PipelineId = pipelineId };
            context.Job.Add(job);
            jobId = job.Id;

            var fieldFirst = new TenantEntity.CustomField { Name = "Why do you want this role?", Type = CustomFieldTypeConstants.Text, DisplayOrder = 5 };
            var fieldSecond = new TenantEntity.CustomField { Name = "Years of experience", Type = CustomFieldTypeConstants.Text, DisplayOrder = 1 };
            context.CustomField.AddRange(fieldFirst, fieldSecond);
            fieldFirstId = fieldFirst.Id;
            fieldSecondId = fieldSecond.Id;
            context.SaveChanges();

            // Job's own form order is the OPPOSITE of CustomField.DisplayOrder above -- proves
            // the report orders by JobCustomField.DisplayOrder, not CustomField's tenant default.
            context.JobCustomField.Add(new TenantEntity.JobCustomField { JobId = jobId, CustomFieldId = fieldFirstId, DisplayOrder = 0 });
            context.JobCustomField.Add(new TenantEntity.JobCustomField { JobId = jobId, CustomFieldId = fieldSecondId, DisplayOrder = 1 });

            var now = DateTime.UtcNow;
            // 2 sessions started (below MinimumSampleSize) -> SubmittedRate suppressed.
            for (var i = 0; i < 2; i++)
            {
                context.ApplicationFunnelEvent.Add(new TenantEntity.ApplicationFunnelEvent { JobId = jobId, SessionId = Guid.NewGuid(), EventType = ApplicationFunnelEventTypeConstants.Started, OccurredAt = now });
            }

            context.SaveChanges();
        }

        var report = await BuildService().GetApplicationDropOff(jobId, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Cohort, report.ReportType);
        Assert.Equal(2, report.StartedCount);
        Assert.Equal(0, report.SubmittedCount);
        Assert.Null(report.SubmittedRate); // N = 2 < 5 -> suppressed

        Assert.Equal(2, report.Questions.Count);
        Assert.Equal(fieldFirstId, report.Questions[0].CustomFieldId); // JobCustomField.DisplayOrder 0
        Assert.Equal(fieldSecondId, report.Questions[1].CustomFieldId); // JobCustomField.DisplayOrder 1
        Assert.All(report.Questions, q => Assert.Null(q.AnsweredRate)); // 0 viewed -> N=0 -> suppressed
    }

    // ---------------------------------------------- ReportType on the list-shaped reports

    [Fact]
    public async Task GetTimeToFillHire_SetsReportTypeActivity()
    {
        var report = await BuildService().GetTimeToFillHire(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
    }

    [Fact]
    public async Task GetHiresOverTime_SetsReportTypeActivity()
    {
        var report = await BuildService().GetHiresOverTime(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
    }

    [Fact]
    public async Task GetPipelineCounts_SetsReportTypeSnapshot()
    {
        var report = await BuildService().GetPipelineCounts(null);

        Assert.Equal(ReportTypeConstants.Snapshot, report.ReportType);
    }

    // ---------------------------------------------------------------------- report catalog

    [Fact]
    public async Task GetReportCatalog_ReturnsOneRowPerExistingReport_WithApplicationDropOffAloneRequiringJobId()
    {
        // TIER0-CHUNK20-SPEC.md §7 and its own Definition of done both say the catalog
        // "returns exactly nine rows" -- that did not match §0 Decision 3's own eight-report
        // classification table as of Chunk 20 (see the historical note this test used to carry,
        // still true for that snapshot in time). Chunk 27 adds two more real rows
        // (offer-acceptance/interviewer-load), so the count below is 10, not 8 -- an actual
        // growth of the catalog, not a re-litigation of the old wording discrepancy.
        var result = await BuildService().GetReportCatalog();

        Assert.Equal(10, result.Items.Count);

        var requiresJobIdRows = result.Items.Where(x => x.RequiresJobId).ToList();
        var requiresJobIdRow = Assert.Single(requiresJobIdRows);
        Assert.Equal("application-drop-off", requiresJobIdRow.ReportName);

        var pathConstants = typeof(AnalyticsController)
            .GetFields(BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(f => f.Name.EndsWith("Path") && f.Name != nameof(AnalyticsController.ControllerMainPath) && f.Name != nameof(AnalyticsController.ReportCatalogPath)
                // Chunk 52f's two flow reports have their own tabs on the page and are deliberately not catalog rows; nor are the later tab reports (55c source yield, 55b recruiter conversion, 55d demand and openings flow) or the 59c CSV export or the 62a spread or the 63a cross-tab.
                && f.Name != "StageFlowPath" && f.Name != "StageDurationsPath" && f.Name != "SourceYieldPath" && f.Name != "RecruiterConversionPath"
                && f.Name != "DemandPath" && f.Name != "OpeningsFlowPath" && f.Name != "ExportPath" && f.Name != "SpreadPath" && f.Name != "CrossTabPath" && f.Name != "TimeToFillChartPath" && f.Name != "BookedGpPath" && f.Name != "HeadsOnBillingPath" && f.Name != "ClientScorecardsPath" && f.Name != "GpConcentrationPath" && f.Name != "SupplyDemandPath" && f.Name != "FallOffsPath" && f.Name != "EvaluationsPath" && f.Name != "RetentionCohortsPath" && f.Name != "ClinicianLtvPath" && f.Name != "PlacementMapPath" && f.Name != "SourceRoiPath" && f.Name != "FileCompletenessPath")
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToHashSet();

        Assert.Equal(10, pathConstants.Count);
        foreach (var row in result.Items)
        {
            Assert.Contains(row.ReportName, pathConstants);
            Assert.False(string.IsNullOrWhiteSpace(row.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(row.Description));
        }

        // Every row's own ReportType matches Decision 3's classification table.
        var byName = result.Items.ToDictionary(x => x.ReportName);
        Assert.Equal(ReportTypeConstants.Cohort, byName["funnel"].ReportType);
        Assert.Equal(ReportTypeConstants.Cohort, byName["source-effectiveness"].ReportType);
        Assert.Equal(ReportTypeConstants.Cohort, byName["application-drop-off"].ReportType);
        Assert.Equal(ReportTypeConstants.Snapshot, byName["time-in-stage"].ReportType);
        Assert.Equal(ReportTypeConstants.Snapshot, byName["pipeline-counts"].ReportType);
        Assert.Equal(ReportTypeConstants.Activity, byName["hires-over-time"].ReportType);
        Assert.Equal(ReportTypeConstants.Activity, byName["time-to-fill-hire"].ReportType);
        Assert.Equal(ReportTypeConstants.Activity, byName["time-to-first-posted"].ReportType);
        Assert.Equal(ReportTypeConstants.Cohort, byName["offer-acceptance"].ReportType);
        Assert.Equal(ReportTypeConstants.Activity, byName["interviewer-load"].ReportType);
    }

    // ------------------------------------------ application drop-off cohort-anchoring (Decision 5)

    private Guid SeedJobOnDefaultPipeline()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = $"drop-off-anchoring-{Guid.NewGuid():N}", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    [Fact]
    public async Task GetApplicationDropOff_SessionStartedBeforeWindowAndSubmittedInsideIt_IsExcludedFromBothCounts()
    {
        var jobId = SeedJobOnDefaultPipeline();
        var sessionId = Guid.NewGuid();
        var rangeFrom = DateTime.UtcNow.AddDays(-30);
        var rangeTo = DateTime.UtcNow;

        using (var context = OpenTenantContext())
        {
            context.ApplicationFunnelEvent.Add(new TenantEntity.ApplicationFunnelEvent
            {
                JobId = jobId,
                SessionId = sessionId,
                EventType = ApplicationFunnelEventTypeConstants.Started,
                OccurredAt = rangeFrom.AddDays(-10), // BEFORE the window -- this session's own cohort entry date is out of range.
            });
            context.ApplicationFunnelEvent.Add(new TenantEntity.ApplicationFunnelEvent
            {
                JobId = jobId,
                SessionId = sessionId,
                EventType = ApplicationFunnelEventTypeConstants.Submitted,
                OccurredAt = rangeFrom.AddDays(5), // INSIDE the window.
            });
            context.SaveChanges();
        }

        var report = await BuildService().GetApplicationDropOff(jobId, new AnalyticsDateRangeModel { From = rangeFrom, To = rangeTo });

        // Pre-fix, this session's Submitted event alone fell inside [rangeFrom, rangeTo] and was
        // counted while its Started event was excluded, so SubmittedCount (1) exceeded
        // StartedCount (0) and SubmittedRate could read above 100%. Fixed: cohort membership is
        // gated on the session's own Started date, which is outside the window, so the whole
        // session -- both events -- is excluded.
        Assert.Equal(0, report.StartedCount);
        Assert.Equal(0, report.SubmittedCount);
        Assert.Null(report.SubmittedRate);
    }

    [Fact]
    public async Task GetApplicationDropOff_SessionStartedInsideWindowAndSubmittedAfterIt_IsCountedInBoth()
    {
        var jobId = SeedJobOnDefaultPipeline();
        var sessionId = Guid.NewGuid();
        var rangeFrom = DateTime.UtcNow.AddDays(-30);
        var rangeTo = DateTime.UtcNow;

        using (var context = OpenTenantContext())
        {
            context.ApplicationFunnelEvent.Add(new TenantEntity.ApplicationFunnelEvent
            {
                JobId = jobId,
                SessionId = sessionId,
                EventType = ApplicationFunnelEventTypeConstants.Started,
                OccurredAt = rangeFrom.AddDays(1), // INSIDE the window -- this session's cohort entry.
            });
            context.ApplicationFunnelEvent.Add(new TenantEntity.ApplicationFunnelEvent
            {
                JobId = jobId,
                SessionId = sessionId,
                EventType = ApplicationFunnelEventTypeConstants.Submitted,
                OccurredAt = rangeTo.AddDays(5), // AFTER the window -- must still count once the fix follows the whole session's lifetime.
            });
            context.SaveChanges();
        }

        var report = await BuildService().GetApplicationDropOff(jobId, new AnalyticsDateRangeModel { From = rangeFrom, To = rangeTo });

        // The fix must not become "only count events strictly inside the window" -- that would
        // just move the bug. This session entered the cohort inside the window, so both its
        // Started and its (later, out-of-window) Submitted event count.
        Assert.Equal(1, report.StartedCount);
        Assert.Equal(1, report.SubmittedCount);
    }

    // ---------------------------------------------------------------- offer-acceptance (Chunk 27)

    private Guid SeedTicketOnDefaultPipeline()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).First().Id;

        var candidate = new TenantEntity.Candidate { FirstName = "O", LastName = Guid.NewGuid().ToString("N")[..8] };
        context.Candidate.Add(candidate);

        var job = new TenantEntity.Job { Title = $"offer-job-{Guid.NewGuid():N}", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();

        var ticket = new TenantEntity.Ticket
        {
            PortalToken = OpaqueTokenGenerator.Generate(),
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stageId,
            CurrentStageEnteredAt = DateTime.UtcNow,
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        return ticket.Id;
    }

    [Fact]
    public async Task GetOfferAcceptance_ComputesRateExcludingUnresolvedAndRescindedOffers()
    {
        var extendedAt = DateTime.UtcNow.AddDays(-10);
        Guid reasonId;
        using (var context = OpenTenantContext())
        {
            var reason = new TenantEntity.OfferDeclineReason { Name = "Compensation" };
            context.OfferDeclineReason.Add(reason);
            context.SaveChanges();
            reasonId = reason.Id;
        }

        // 3 Accepted, 2 Declined (with a reason) -- 5 resolved, N=5 >= MinimumSampleSize -> rate shown.
        for (var i = 0; i < 3; i++)
        {
            var ticketId = SeedTicketOnDefaultPipeline();
            using var context = OpenTenantContext();
            context.Offer.Add(new TenantEntity.Offer { TicketId = ticketId, Status = OfferStatusConstants.Accepted, ExtendedAt = extendedAt, StartDate = DateTime.UtcNow.AddDays(30) });
            context.SaveChanges();
        }

        for (var i = 0; i < 2; i++)
        {
            var ticketId = SeedTicketOnDefaultPipeline();
            using var context = OpenTenantContext();
            context.Offer.Add(new TenantEntity.Offer { TicketId = ticketId, Status = OfferStatusConstants.Declined, OfferDeclineReasonId = reasonId, ExtendedAt = extendedAt, StartDate = DateTime.UtcNow.AddDays(30) });
            context.SaveChanges();
        }

        // Still-open offer -- excluded from every count/rate, reported via ExcludedForMaturity.
        var extendedTicketId = SeedTicketOnDefaultPipeline();
        using (var context = OpenTenantContext())
        {
            context.Offer.Add(new TenantEntity.Offer { TicketId = extendedTicketId, Status = OfferStatusConstants.Extended, ExtendedAt = extendedAt, StartDate = DateTime.UtcNow.AddDays(30) });
            context.SaveChanges();
        }

        // Company-withdrawn offer -- excluded from AcceptanceRate's denominator, counted separately.
        var rescindedTicketId = SeedTicketOnDefaultPipeline();
        using (var context = OpenTenantContext())
        {
            context.Offer.Add(new TenantEntity.Offer { TicketId = rescindedTicketId, Status = OfferStatusConstants.Rescinded, ExtendedAt = extendedAt, RescindedAt = DateTime.UtcNow, StartDate = DateTime.UtcNow.AddDays(30) });
            context.SaveChanges();
        }

        var report = await BuildService().GetOfferAcceptance(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Cohort, report.ReportType);
        Assert.Equal(7, report.ExtendedCount);
        Assert.Equal(1, report.ExcludedForMaturity);
        Assert.Equal(3, report.AcceptedCount);
        Assert.Equal(2, report.DeclinedCount);
        Assert.Equal(1, report.RescindedCount);
        Assert.Equal(0.6m, report.AcceptanceRate); // 3/5, N=5 >= 5 -> shown

        var reasonRow = Assert.Single(report.DeclineReasons);
        Assert.Equal("Compensation", reasonRow.ReasonName);
        Assert.Equal(2, reasonRow.Count);
    }

    [Fact]
    public async Task GetOfferAcceptance_SuppressesRateBelowMinimumSampleSize()
    {
        // 2 Accepted, 1 Declined -- 3 resolved, N=3 < MinimumSampleSize -> rate suppressed.
        for (var i = 0; i < 2; i++)
        {
            var ticketId = SeedTicketOnDefaultPipeline();
            using var context = OpenTenantContext();
            context.Offer.Add(new TenantEntity.Offer { TicketId = ticketId, Status = OfferStatusConstants.Accepted, ExtendedAt = DateTime.UtcNow.AddDays(-5), StartDate = DateTime.UtcNow.AddDays(30) });
            context.SaveChanges();
        }

        var declinedTicketId = SeedTicketOnDefaultPipeline();
        using (var context = OpenTenantContext())
        {
            context.Offer.Add(new TenantEntity.Offer { TicketId = declinedTicketId, Status = OfferStatusConstants.Declined, ExtendedAt = DateTime.UtcNow.AddDays(-5), StartDate = DateTime.UtcNow.AddDays(30) });
            context.SaveChanges();
        }

        var report = await BuildService().GetOfferAcceptance(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(3, report.AcceptedCount + report.DeclinedCount);
        Assert.Null(report.AcceptanceRate);
    }

    [Fact]
    public async Task GetOfferAcceptance_LabelsANullDeclineReasonAsUnspecified()
    {
        var ticketId = SeedTicketOnDefaultPipeline();
        using (var context = OpenTenantContext())
        {
            context.Offer.Add(new TenantEntity.Offer { TicketId = ticketId, Status = OfferStatusConstants.Declined, OfferDeclineReasonId = null, ExtendedAt = DateTime.UtcNow.AddDays(-5), StartDate = DateTime.UtcNow.AddDays(30) });
            context.SaveChanges();
        }

        var report = await BuildService().GetOfferAcceptance(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        var row = Assert.Single(report.DeclineReasons);
        Assert.Equal("(unspecified)", row.ReasonName);
        Assert.Equal(1, row.Count);
    }

    // -------------------------------------------------------------- interviewer-load (Chunk 27)

    [Fact]
    public async Task GetInterviewerLoad_ComputesPerInterviewerMedianAgainstTenantMedian()
    {
        var interviewerId = Guid.NewGuid();
        var submittedAt = DateTime.UtcNow.AddDays(-5);

        // 5 submissions for this interviewer -- N=5 >= MinimumSampleSize -> median shown.
        // Ratings: No, No, Yes, Yes, StrongYes -> sorted [1,1,2,2,3], median = 2 (Yes).
        var ratings = new[]
        {
            ScorecardRatingConstants.No, ScorecardRatingConstants.No, ScorecardRatingConstants.Yes,
            ScorecardRatingConstants.Yes, ScorecardRatingConstants.StrongYes,
        };

        using (var context = OpenTenantContext())
        {
            foreach (var rating in ratings)
            {
                context.ScorecardSubmission.Add(new TenantEntity.ScorecardSubmission
                {
                    InterviewKitId = Guid.NewGuid(),
                    InterviewerUserId = interviewerId,
                    Status = ScorecardSubmissionStatusConstants.Submitted,
                    OverallRecommendation = rating,
                    SubmittedAt = submittedAt,
                });
            }

            context.UserAccount.Add(new TenantEntity.UserAccount(interviewerId) { Email = "interviewer@example.com", FirstName = "Ivy", LastName = "Interviewer" });

            // A Draft submission (no SubmittedAt) -- must not be counted.
            context.ScorecardSubmission.Add(new TenantEntity.ScorecardSubmission
            {
                InterviewKitId = Guid.NewGuid(),
                InterviewerUserId = interviewerId,
                Status = ScorecardSubmissionStatusConstants.Draft,
            });

            context.SaveChanges();
        }

        var report = await BuildService().GetInterviewerLoad(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
        Assert.Equal(5, report.SubmittedCount);
        Assert.Equal(2.0, report.TenantMedianOverallRating);

        var row = Assert.Single(report.Interviewers);
        Assert.Equal(interviewerId, row.InterviewerUserId);
        Assert.Equal("Ivy Interviewer", row.InterviewerDisplayName);
        Assert.Equal(5, row.SubmittedCount);
        Assert.Equal(2.0, row.MedianOverallRating);
    }

    [Fact]
    public async Task GetInterviewerLoad_SuppressesMedianBelowMinimumSampleSize_AndLabelsAnUnknownUser()
    {
        var interviewerId = Guid.NewGuid();
        var submittedAt = DateTime.UtcNow.AddDays(-5);

        // 4 submissions -- N=4 < MinimumSampleSize -> median suppressed. No UserAccount seeded
        // for this interviewer -- display name falls back to "(unknown user)".
        using (var context = OpenTenantContext())
        {
            for (var i = 0; i < 4; i++)
            {
                context.ScorecardSubmission.Add(new TenantEntity.ScorecardSubmission
                {
                    InterviewKitId = Guid.NewGuid(),
                    InterviewerUserId = interviewerId,
                    Status = ScorecardSubmissionStatusConstants.Submitted,
                    OverallRecommendation = ScorecardRatingConstants.Yes,
                    SubmittedAt = submittedAt,
                });
            }

            context.SaveChanges();
        }

        var report = await BuildService().GetInterviewerLoad(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        var row = Assert.Single(report.Interviewers);
        Assert.Equal(4, row.SubmittedCount);
        Assert.Null(row.MedianOverallRating);
        Assert.Equal("(unknown user)", row.InterviewerDisplayName);
    }

    [Fact]
    public async Task GetInterviewerLoad_UpcomingPanelCountOnlyCountsScheduledFuturePanels()
    {
        var interviewerId = Guid.NewGuid();

        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var stageId = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).First().Id;
            var candidate = new TenantEntity.Candidate { FirstName = "P", LastName = "Panel" };
            context.Candidate.Add(candidate);
            var job = new TenantEntity.Job { Title = "Panel Job", PipelineId = pipelineId };
            context.Job.Add(job);
            context.SaveChanges();

            var ticket = new TenantEntity.Ticket
            {
                PortalToken = OpaqueTokenGenerator.Generate(),
                Title = "t",
                CandidateId = candidate.Id,
                JobId = job.Id,
                CurrentStageId = stageId,
                CurrentStageEnteredAt = DateTime.UtcNow,
            };
            context.Ticket.Add(ticket);
            context.SaveChanges();

            // Scheduled + future -- counts.
            var futurePanel = new TenantEntity.InterviewPanel { TicketId = ticket.Id, Status = InterviewPanelStatusConstants.Scheduled, ScheduledStart = DateTime.UtcNow.AddDays(3), ScheduledEnd = DateTime.UtcNow.AddDays(3).AddHours(1) };
            context.InterviewPanel.Add(futurePanel);

            // Scheduled but in the PAST -- must not count.
            var pastPanel = new TenantEntity.InterviewPanel { TicketId = ticket.Id, Status = InterviewPanelStatusConstants.Scheduled, ScheduledStart = DateTime.UtcNow.AddDays(-3), ScheduledEnd = DateTime.UtcNow.AddDays(-3).AddHours(1) };
            context.InterviewPanel.Add(pastPanel);

            // Cancelled and in the future -- must not count.
            var cancelledPanel = new TenantEntity.InterviewPanel { TicketId = ticket.Id, Status = InterviewPanelStatusConstants.Cancelled, ScheduledStart = DateTime.UtcNow.AddDays(3), ScheduledEnd = DateTime.UtcNow.AddDays(3).AddHours(1) };
            context.InterviewPanel.Add(cancelledPanel);

            context.SaveChanges();

            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = futurePanel.Id, UserId = interviewerId });
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = pastPanel.Id, UserId = interviewerId });
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = cancelledPanel.Id, UserId = interviewerId });
            context.SaveChanges();
        }

        var report = await BuildService().GetInterviewerLoad(null, new AnalyticsDateRangeModel { From = DateTime.UtcNow.AddDays(-365), To = DateTime.UtcNow });

        var row = Assert.Single(report.Interviewers);
        Assert.Equal(interviewerId, row.InterviewerUserId);
        Assert.Equal(0, row.SubmittedCount); // no scorecards at all -- row exists purely for load.
        Assert.Null(row.MedianOverallRating);
        Assert.Equal(1, row.UpcomingPanelCount);
    }

    // ------------------------------------------------------------------------ permission gating

    [Fact]
    public void AnalyticsController_EveryActionRequiresViewAnalytics()
    {
        var actions = typeof(AnalyticsController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.HttpGetAttribute>().Any())
            .ToList();

        Assert.Equal(33, actions.Count); // 31 reports (the personnel-file completeness of Chunk 70, the cost per source of Chunk 69, the placement map of Chunk 68d, the retention cohorts and clinician lifetime table of Chunk 67c, the evaluations of Chunk 67b, the fall-offs of Chunk 67a, the supply-vs-demand grid of Chunk 66a, the GP concentration of Chunk 65b, the spread of Chunk 62a, the cross-tab of Chunk 63a, the time-to-fill chart of Chunk 63c, booked GP and heads on billing of Chunk 64a and the client scorecards of Chunk 65a included) plus the catalog plus the CSV export (Chunk 59c)

        foreach (var action in actions)
        {
            // Every attribute must pass, so an action may stack them (the spread needs ViewRates as well): ViewAnalytics is in one of them and, apart from the spread, it is the only one.
            var attributes = action.GetCustomAttributes<HasPermissionAttribute>().Select(a => (PermissionConstants[])a.Arguments![0]!).ToList();
            Assert.True(attributes.Count > 0, $"{action.Name} is missing [HasPermission].");
            Assert.Contains(attributes, permissions => permissions.Contains(PermissionConstants.ViewAnalytics));
            if (action.Name is not (nameof(AnalyticsController.GetSpread) or nameof(AnalyticsController.GetGpConcentration)))
                Assert.Single(attributes);
        }

        var spread = typeof(AnalyticsController).GetMethod(nameof(AnalyticsController.GetSpread))!
            .GetCustomAttributes<HasPermissionAttribute>().Select(a => (PermissionConstants[])a.Arguments![0]!).ToList();
        Assert.Equal(2, spread.Count);
        Assert.Contains(spread, permissions => permissions.SequenceEqual([PermissionConstants.ViewRates]));

        var concentration = typeof(AnalyticsController).GetMethod(nameof(AnalyticsController.GetGpConcentration))!
            .GetCustomAttributes<HasPermissionAttribute>().Select(a => (PermissionConstants[])a.Arguments![0]!).ToList();
        Assert.Equal(2, concentration.Count);
        Assert.Contains(concentration, permissions => permissions.SequenceEqual([PermissionConstants.ViewRates]));
    }
}
