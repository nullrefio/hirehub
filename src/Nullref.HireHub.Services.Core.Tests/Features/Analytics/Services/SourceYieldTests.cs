using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 55c: the job-board yield report (<c>GetSourceYield</c>). Every timestamp is written relative to <see cref="Day0"/> (2026-03-01 UTC), so nothing depends on the wall clock. One pipeline per <see cref="Seed"/>, in board order:
/// Applied, Screen, Assessment, Interview, Offer, Hired, then Rejected and Withdrawn AFTER Hired (so a rejection has the highest ordinal, the case the reach rule exists for).
/// </summary>
public class SourceYieldTests : TestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static DateOnly D(int offset) => DateOnly.FromDateTime(Day0.AddDays(offset));
    private static DateTime At(int day, int hour = 12) => Day0.AddDays(day).AddHours(hour);

    private AnalyticsService BuildService() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private enum St { Applied, Screen, Assessment, Interview, Offer, Hired, Rejected, Withdrawn }

    private sealed record World(Guid PipelineId, Guid CandidateId, Guid JobId, Dictionary<St, Guid> Stages);

    private World Seed(string? specialty = null, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);

        var stages = new Dictionary<St, Guid>();
        void Stage(St key, int ordinal, StageKindConstants kind, StageMilestoneConstants milestone)
        {
            var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = key.ToString(), Ordinal = ordinal, Kind = kind, Milestone = milestone };
            context.PipelineStage.Add(stage);
            stages[key] = stage.Id;
        }

        Stage(St.Applied, 0, StageKindConstants.Active, StageMilestoneConstants.Applied);
        Stage(St.Screen, 1, StageKindConstants.Active, StageMilestoneConstants.Screen);
        Stage(St.Assessment, 2, StageKindConstants.Active, StageMilestoneConstants.Assessment);
        Stage(St.Interview, 3, StageKindConstants.Active, StageMilestoneConstants.Interview);
        Stage(St.Offer, 4, StageKindConstants.Active, StageMilestoneConstants.Offer);
        Stage(St.Hired, 5, StageKindConstants.Hired, StageMilestoneConstants.Hired);
        Stage(St.Rejected, 6, StageKindConstants.Rejected, StageMilestoneConstants.Archived);
        Stage(St.Withdrawn, 7, StageKindConstants.Withdrawn, StageMilestoneConstants.Archived);

        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipeline.Id, Specialty = specialty, IsConfidential = confidential };
        context.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();

        return new World(pipeline.Id, candidate.Id, job.Id, stages);
    }

    private Guid SeedJob(World world, string? specialty, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Other", PipelineId = world.PipelineId, Specialty = specialty, IsConfidential = confidential };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private Guid SeedClient(string name)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.IntegrationClient { Name = name, Slug = $"c-{Guid.NewGuid():N}"[..20], SourceLabel = name };
        context.IntegrationClient.Add(client);
        context.SaveChanges();
        return client.Id;
    }

    /// <summary>A ticket that applied on <paramref name="applyDay"/> and then went through <paramref name="path"/> (one day apart); the last stage is its current one. The first stage is entered by the initial transition.</summary>
    private Guid SeedTicket(World world, St[] path, string? source = null, Guid? clientId = null, int applyDay = 1, Guid? jobId = null, bool deleted = false, St[]? skipped = null)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"),
            Title = "t",
            CandidateId = world.CandidateId,
            JobId = jobId ?? world.JobId,
            CurrentStageId = world.Stages[path[^1]],
            CurrentStageEnteredAt = At(applyDay + path.Length),
            IsDeleted = deleted,
            Source = source,
            IntegrationClientId = clientId,
        };
        context.Ticket.Add(ticket);
        Guid? previous = null;
        for (var i = 0; i < path.Length; i++)
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id, FromStageId = previous, ToStageId = world.Stages[path[i]], OccurredAt = At(applyDay + i),
            });
            previous = world.Stages[path[i]];
        }

        foreach (var jumped in skipped ?? [])
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id, FromStageId = world.Stages[St.Applied], ToStageId = world.Stages[jumped], OccurredAt = At(applyDay + 1), WasSkipped = true,
            });
        }

        context.SaveChanges();
        return ticket.Id;
    }

    private void SeedMany(World world, int count, St[] path, string? source = null, Guid? clientId = null, int applyDay = 1, Guid? jobId = null)
    {
        for (var i = 0; i < count; i++)
        {
            SeedTicket(world, path, source, clientId, applyDay, jobId);
        }
    }

    private static SourceYieldSourceModel Row(SourceYieldReportModel report, string name) => report.Sources.Single(x => x.Name == name);

    private static int Count(SourceYieldSourceModel row, SourceYieldStageConstants stage) => row.StageCounts[(int)stage];

    // ------------------------------------------------------------------------------------ reach rule

    [Fact]
    public async Task EveryBucket_IsReachedByTheFurthestForwardStage_AndARejectionIsNotARung()
    {
        var world = Seed();
        // One of each, all from the career site (7 buckets, 9 tickets: never suppressed).
        SeedTicket(world, [St.Applied, St.Rejected], "Career Site"); // rejected early: only its application and the rejection
        SeedTicket(world, [St.Applied], "Career Site"); // awaiting screen
        SeedTicket(world, [St.Applied, St.Screen, St.Rejected], "Career Site"); // screened (the rejection has ordinal 6, higher than Hired's 5)
        SeedTicket(world, [St.Applied, St.Screen, St.Assessment], "Career Site"); // submitted
        SeedTicket(world, [St.Applied, St.Screen, St.Assessment, St.Interview, St.Withdrawn], "Career Site"); // interviewed
        SeedTicket(world, [St.Applied, St.Screen, St.Interview, St.Offer], "Career Site"); // offered
        SeedTicket(world, [St.Applied, St.Screen, St.Interview, St.Offer, St.Hired], "Career Site"); // placed
        SeedTicket(world, [St.Applied, St.Withdrawn], "Career Site"); // withdrew before screening: rejected early
        SeedTicket(world, [St.Applied, St.Screen, St.Interview, St.Offer, St.Hired], "Career Site"); // placed

        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        var row = Row(report, "Career Site");
        Assert.Equal(9, row.TicketCount);
        Assert.Equal(new[] { 2, 1, 1, 1, 1, 1, 2 }, row.StageCounts);
        Assert.Equal(2, row.PlacedCount);
        Assert.Equal(2m / 9m, row.PlacementRate);
        Assert.Equal(SourceYieldRules.Stages, report.Stages.Select(x => x.Stage));
    }

    [Fact]
    public async Task ASkippedTransition_StillCountsAsReachingThatStageOrLater()
    {
        var world = Seed();
        // Moved straight from Applied to Offer; the stages jumped over have synthetic WasSkipped rows. The furthest is Offer either way.
        for (var i = 0; i < 5; i++)
        {
            SeedTicket(world, [St.Applied, St.Offer], "Career Site", skipped: [St.Screen, St.Assessment, St.Interview]);
        }

        var row = Row(await BuildService().GetSourceYield(D(0), D(5), null), "Career Site");

        Assert.Equal(5, Count(row, SourceYieldStageConstants.Offered));
        Assert.Equal(0, Count(row, SourceYieldStageConstants.Interviewed));
    }

    [Fact]
    public async Task ATicketWithNoHistory_IsPlacedByItsCurrentStage_AndByItsCreationDate()
    {
        var world = Seed();
        // No transition rows at all: the date falls back to the creation time (now), so the range is built around today.
        for (var i = 0; i < 5; i++)
        {
            using var context = OpenTenantContext();
            context.Ticket.Add(new TenantEntity.Ticket
            {
                PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = world.CandidateId, JobId = world.JobId,
                CurrentStageId = world.Stages[St.Interview], CurrentStageEnteredAt = DateTime.UtcNow, Source = "Event",
            });
            context.SaveChanges();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var report = await BuildService().GetSourceYield(today.AddDays(-1), today.AddDays(1), null);

        Assert.Equal(5, Count(Row(report, "Event"), SourceYieldStageConstants.Interviewed));
    }

    // ------------------------------------------------------------------------------------ source naming

    [Fact]
    public async Task SourceIsTheIntegrationClientName_ElseTheTicketSource_ElseManual()
    {
        var world = Seed();
        var nursing = SeedClient("Harborside Nursing");
        var therapy = SeedClient("Northwind Therapy");
        // The client name wins over whatever Ticket.Source says ("{label} / {sub-source}" for a board).
        SeedMany(world, 5, [St.Applied], "Harborside Nursing / Search", nursing);
        SeedMany(world, 5, [St.Applied], "Northwind Therapy", therapy);
        // Text sources merge ignoring case and surrounding blanks.
        SeedMany(world, 3, [St.Applied], "Career Site");
        SeedMany(world, 2, [St.Applied], " career site ");
        SeedMany(world, 5, [St.Applied], "Referral");
        // Nothing at all = a recruiter added it.
        SeedMany(world, 5, [St.Applied]);

        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        Assert.Equal(new[] { "Career Site", "Harborside Nursing", "Northwind Therapy", "Manual (recruiter-added)", "Referral" }, report.Sources.Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.True(Row(report, "Harborside Nursing").IsIntegrationClient);
        Assert.Equal(nursing, Row(report, "Harborside Nursing").IntegrationClientId);
        Assert.False(Row(report, "Referral").IsIntegrationClient);
        Assert.Equal(5, Row(report, "Career Site").TicketCount);
        Assert.Equal(5, Row(report, SourceYieldRules.ManualSourceName).TicketCount);
        Assert.Equal(25, report.TicketCount);
    }

    [Fact]
    public async Task TwoClientsWithTheSameName_StayTwoSources()
    {
        var world = Seed();
        SeedMany(world, 5, [St.Applied], null, SeedClient("Board"));
        SeedMany(world, 5, [St.Applied], null, SeedClient("Board"));

        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        Assert.Equal(2, report.Sources.Count);
        Assert.All(report.Sources, x => Assert.Equal(5, x.TicketCount));
    }

    [Fact]
    public async Task SourcesAreSortedLargestFirst()
    {
        var world = Seed();
        SeedMany(world, 5, [St.Applied], "Small");
        SeedMany(world, 8, [St.Applied], "Big");

        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        Assert.Equal(new[] { "Big", "Small" }, report.Sources.Select(x => x.Name));
    }

    // ------------------------------------------------------------------------------------ small N

    [Fact]
    public async Task ASourceBelowFiveTickets_ShowsOnlyN_AndLeavesTheChartedTotalOut()
    {
        var world = Seed();
        SeedMany(world, 6, [St.Applied, St.Screen, St.Interview, St.Offer, St.Hired], "Big board");
        SeedMany(world, 4, [St.Applied, St.Screen, St.Interview, St.Offer, St.Hired], "Tiny board");

        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        var tiny = Row(report, "Tiny board");
        Assert.Equal(4, tiny.TicketCount);
        Assert.True(tiny.IsSuppressed);
        Assert.Empty(tiny.StageCounts);
        Assert.Null(tiny.PlacedCount);
        Assert.Null(tiny.PlacementRate);

        var big = Row(report, "Big board");
        Assert.False(big.IsSuppressed);
        Assert.Equal(1m, big.PlacementRate);

        Assert.Equal(10, report.TicketCount);
        Assert.Equal(6, report.ChartedTicketCount);
        Assert.Equal(5, report.MinimumSampleSize);
    }

    [Fact]
    public async Task ExactlyFiveTickets_IsNotSuppressed()
    {
        var world = Seed();
        SeedMany(world, 5, [St.Applied, St.Screen], "Edge");

        var row = Row(await BuildService().GetSourceYield(D(0), D(5), null), "Edge");

        Assert.False(row.IsSuppressed);
        Assert.Equal(5, Count(row, SourceYieldStageConstants.Screened));
        Assert.Equal(0m, row.PlacementRate);
    }

    // ------------------------------------------------------------------------------------ filters

    [Fact]
    public async Task SpecialtyFilter_NarrowsToThoseJobs_AndListsEverySpecialty()
    {
        var world = Seed("Med/Surg");
        var ortho = SeedJob(world, "Orthopedics");
        SeedMany(world, 5, [St.Applied], "Board");
        SeedMany(world, 7, [St.Applied, St.Screen], "Board", jobId: ortho);

        var service = BuildService();
        var all = await service.GetSourceYield(D(0), D(5), null);
        var medSurg = await service.GetSourceYield(D(0), D(5), "Med/Surg");
        var orthopedics = await service.GetSourceYield(D(0), D(5), "  Orthopedics ");
        var blank = await service.GetSourceYield(D(0), D(5), "   ");

        Assert.Equal(12, Row(all, "Board").TicketCount);
        Assert.Equal(new[] { "Med/Surg", "Orthopedics" }, all.Specialties);
        Assert.Null(all.Specialty);

        Assert.Equal(5, Row(medSurg, "Board").TicketCount);
        Assert.Equal("Med/Surg", medSurg.Specialty);
        Assert.Equal(new[] { "Med/Surg", "Orthopedics" }, medSurg.Specialties);

        Assert.Equal(7, Row(orthopedics, "Board").TicketCount);
        Assert.Equal("Orthopedics", orthopedics.Specialty);

        Assert.Equal(12, Row(blank, "Board").TicketCount);
        Assert.Null(blank.Specialty);
    }

    [Fact]
    public async Task ASpecialtyNobodyAppliedTo_IsAnEmptyReport()
    {
        var world = Seed("Med/Surg");
        SeedMany(world, 5, [St.Applied], "Board");

        var report = await BuildService().GetSourceYield(D(0), D(5), "Radiology");

        Assert.Empty(report.Sources);
        Assert.Equal(0, report.TicketCount);
    }

    [Fact]
    public async Task DateRange_IsByTheDayTheTicketApplied_BothEndsInclusive()
    {
        var world = Seed();
        SeedMany(world, 5, [St.Applied], "Before", applyDay: 0); // 12:00 on day 0, the range starts on day 1
        SeedMany(world, 5, [St.Applied], "FirstDay", applyDay: 1);
        SeedMany(world, 5, [St.Applied], "LastDay", applyDay: 3);
        SeedMany(world, 5, [St.Applied], "After", applyDay: 4);

        var report = await BuildService().GetSourceYield(D(1), D(3), null);

        Assert.Equal(new[] { "FirstDay", "LastDay" }, report.Sources.Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal(10, report.TicketCount);
        Assert.Equal(D(1), report.From);
        Assert.Equal(D(3), report.To);
    }

    [Fact]
    public async Task ATicketIsFollowedPastTheEndOfTheRange_ToWhereItIsNow()
    {
        var world = Seed();
        // Applied on day 1 and placed on day 5: the range is day 1 only, but the cohort is followed to where its tickets are now.
        for (var i = 0; i < 5; i++)
        {
            SeedTicket(world, [St.Applied, St.Screen, St.Interview, St.Offer, St.Hired], "Board", applyDay: 1);
        }

        var row = Row(await BuildService().GetSourceYield(D(1), D(1), null), "Board");

        Assert.Equal(5, Count(row, SourceYieldStageConstants.Placed));
    }

    [Fact]
    public async Task ADateRangeOfMoreThan366Days_OrBackwards_IsRejected()
    {
        var service = BuildService();

        await service.GetSourceYield(D(0), D(365), null); // 366 days: allowed
        await Assert.ThrowsAsync<RequestValidationException>(() => service.GetSourceYield(D(0), D(366), null));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.GetSourceYield(D(5), D(4), null));
    }

    [Fact]
    public async Task DeletedTickets_AreLeftOut()
    {
        var world = Seed();
        SeedMany(world, 5, [St.Applied], "Board");
        SeedTicket(world, [St.Applied], "Board", deleted: true);

        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        Assert.Equal(5, Row(report, "Board").TicketCount);
    }

    [Fact]
    public async Task AnEmptyTenant_IsAnEmptyReport_WithTheBucketsListed()
    {
        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        Assert.Empty(report.Sources);
        Assert.Equal(0, report.TicketCount);
        Assert.Equal(ReportTypeConstants.Cohort, report.ReportType);
        Assert.Equal(7, report.Stages.Count);
        Assert.Equal("Rejected early", report.Stages[0].Name);
        Assert.Equal("Placed", report.Stages[^1].Name);
    }

    // ------------------------------------------------------------------------------------ visibility

    [Fact]
    public async Task ConfidentialJobTickets_AreLeftOut_ForACallerWhoMayNotSeeTheJob()
    {
        var world = Seed();
        var secret = SeedJob(world, "Executive", confidential: true);
        SeedMany(world, 5, [St.Applied], "Board");
        SeedMany(world, 5, [St.Applied, St.Screen], "Secret board", jobId: secret);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSourceYield(D(0), D(5), null);

        Assert.Equal(new[] { "Board" }, report.Sources.Select(x => x.Name));
        Assert.Equal(5, report.TicketCount);
        Assert.DoesNotContain("Executive", report.Specialties);
    }

    [Fact]
    public async Task ConfidentialJobTickets_AreIncluded_WithViewConfidentialJobs_OrARoleOnTheJob()
    {
        var world = Seed();
        var secret = SeedJob(world, "Executive", confidential: true);
        SeedMany(world, 5, [St.Applied, St.Screen], "Secret board", jobId: secret);

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal(5, Row(await BuildService().GetSourceYield(D(0), D(5), null), "Secret board").TicketCount);

        var granted = SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = secret, UserId = granted, JobRole = JobRoleConstants.Interviewer });
            context.SaveChanges();
        }

        var report = await BuildService().GetSourceYield(D(0), D(5), null);
        Assert.Equal(5, Row(report, "Secret board").TicketCount);
        Assert.Contains("Executive", report.Specialties);
    }
}
