using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 55d: <c>GetDemand</c> (the heat grid) and <c>GetOpeningsFlow</c> (openings opened vs filled per week) against a database. Every timestamp is relative to <see cref="Monday"/> (2026-03-02, a Monday). The pure rules have
/// their own tests (<see cref="DemandRulesTests"/>, <see cref="OpeningsFlowRulesTests"/>); these check the queries, the open-job and open-opening filters and the confidential-job rule.
/// </summary>
public class DemandFlowTests : TestBase
{
    private static readonly DateTime Monday = new(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);
    private static DateOnly D(int offset) => DateOnly.FromDateTime(Monday.AddDays(offset));
    private static DateTime At(int day, int hour = 12) => Monday.AddDays(day).AddHours(hour);

    private AnalyticsService BuildService() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private Guid PipelineId()
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        context.SaveChanges();
        return pipeline.Id;
    }

    private Guid SeedJob(Guid pipelineId, string? specialty, string? location, bool isOpen = true, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipelineId, Specialty = specialty, Location = location, IsOpen = isOpen, IsConfidential = confidential };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private void SeedOpening(Guid jobId, DateTime? openedAt, DateTime? closedAt = null, bool filled = false)
    {
        using var context = OpenTenantContext();
        context.Opening.Add(new TenantEntity.Opening
        {
            JobId = jobId,
            OpeningCode = $"OPN-{Guid.NewGuid():N}"[..20],
            ApprovalStatus = openedAt == null ? OpeningApprovalStatusConstants.Pending : OpeningApprovalStatusConstants.Approved,
            OpenedAt = openedAt,
            ClosedAt = closedAt,
            FilledByTicketId = filled ? Guid.NewGuid() : null,
        });
        context.SaveChanges();
    }

    private void SeedOpenings(Guid jobId, int count)
    {
        for (var i = 0; i < count; i++)
        {
            SeedOpening(jobId, At(-5));
        }
    }

    // ------------------------------------------------------------------------------------ demand

    [Fact]
    public async Task Demand_GroupsOpenOpeningsBySpecialtyAndState_AndKeepsAnUnknownStateColumn()
    {
        var pipeline = PipelineId();
        SeedOpenings(SeedJob(pipeline, "Med/Surg", "Portland, OR"), 3);
        SeedOpenings(SeedJob(pipeline, "Med/Surg", "Portland, OR 97201"), 2);
        SeedOpenings(SeedJob(pipeline, "Med/Surg", "Seattle, WA"), 1);
        SeedOpenings(SeedJob(pipeline, "ICU", "Remote - US"), 4);
        SeedOpenings(SeedJob(pipeline, null, "Boise, ID"), 1);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetDemand(null);

        Assert.Equal(11, report.OpenOpeningCount);
        Assert.Equal(5, report.OpenJobCount);
        Assert.Equal(new[] { "Med/Surg", "ICU", DemandRules.NoSpecialtyKey }, report.Rows.Select(x => x.Key));
        Assert.Equal(new[] { "OR", "ID", "WA", "unknown" }, report.Columns.Select(x => x.Key));
        Assert.Equal(5, report.Cells.Single(x => x.RowKey == "Med/Surg" && x.ColumnKey == "OR").OpenOpenings);
        Assert.Equal(4, report.Cells.Single(x => x.RowKey == "ICU" && x.ColumnKey == "unknown").OpenOpenings);
        Assert.True(report.Columns[^1].IsUnknown);
    }

    [Fact]
    public async Task Demand_CountsOnlyOpenOpeningsOfOpenJobs()
    {
        var pipeline = PipelineId();
        var open = SeedJob(pipeline, "ICU", "Portland, OR");
        SeedOpening(open, At(-10));                              // open: counted
        SeedOpening(open, At(-10), At(-3), filled: true);        // filled
        SeedOpening(open, At(-10), At(-3));                      // closed without a fill
        SeedOpening(open, null);                                 // never approved
        SeedOpening(open, At(-2), At(-8), filled: true);         // reopened (closed before its latest open): open again, counted
        SeedOpening(SeedJob(pipeline, "ICU", "Portland, OR", isOpen: false), At(-10)); // job closed or on hold
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetDemand("specialty,state");

        Assert.Equal(2, report.OpenOpeningCount);
        Assert.Equal(1, report.OpenJobCount);
        Assert.Equal(2, Assert.Single(report.Cells).OpenOpenings);
    }

    [Fact]
    public async Task Demand_AnythingButTheDefaultGrouping_Is422()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetDemand("specialty"));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetDemand("specialty,state,recruiter"));
    }

    [Fact]
    public async Task Demand_EmptyTenant_IsAnEmptyGrid()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetDemand(null);

        Assert.Equal(0, report.OpenOpeningCount);
        Assert.Empty(report.Rows);
        Assert.Empty(report.Columns);
        Assert.Empty(report.Cells);
    }

    [Fact]
    public async Task Demand_ConfidentialJobs_AreLeftOutForACallerWhoMayNotSeeThem_AndIncludedWithPermissionOrARole()
    {
        var pipeline = PipelineId();
        SeedOpenings(SeedJob(pipeline, "ICU", "Portland, OR"), 2);
        var secret = SeedJob(pipeline, "Executive", "Austin, TX", confidential: true);
        SeedOpenings(secret, 3);

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var hidden = await BuildService().GetDemand(null);
        Assert.Equal(2, hidden.OpenOpeningCount);
        Assert.DoesNotContain(hidden.Rows, x => x.Key == "Executive");

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal(5, (await BuildService().GetDemand(null)).OpenOpeningCount);

        var granted = SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = secret, UserId = granted, JobRole = JobRoleConstants.Interviewer });
            context.SaveChanges();
        }

        Assert.Equal(5, (await BuildService().GetDemand(null)).OpenOpeningCount);
    }

    // ------------------------------------------------------------------------------------ openings flow

    [Fact]
    public async Task OpeningsFlow_BuildsTheWeeklyOpenedFilledAndBacklogSeries()
    {
        var job = SeedJob(PipelineId(), "ICU", "Portland, OR");
        SeedOpening(job, At(1));                              // week 0, still open
        SeedOpening(job, At(2), At(9), filled: true);         // opened week 0, filled week 1
        SeedOpening(job, At(8), At(15));                      // opened week 1, closed unfilled week 2
        SeedOpening(job, At(16));                             // week 2
        SeedOpening(job, At(-30));                            // already open before the range
        SeedOpening(job, null);                               // never approved
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetOpeningsFlow(D(0), D(20));

        Assert.Equal(DateOnly.FromDateTime(Monday), report.From);
        Assert.Equal(1, report.StartingBacklog);
        Assert.Equal(new[] { 2, 1, 1 }, report.Weeks.Select(x => x.OpenedCount));
        Assert.Equal(new[] { 0, 1, 0 }, report.Weeks.Select(x => x.FilledCount));
        Assert.Equal(new[] { 0, 0, 1 }, report.Weeks.Select(x => x.ClosedUnfilledCount));
        Assert.Equal(new[] { 3, 3, 3 }, report.Weeks.Select(x => x.OpenBacklog));
        Assert.All(report.Weeks, w => Assert.False(w.IsPartial));
    }

    [Fact]
    public async Task OpeningsFlow_AReopenedOpening_IsOpenedOnceAndNeverCountedAsFilled()
    {
        var job = SeedJob(PipelineId(), "ICU", "Portland, OR");
        SeedOpening(job, At(10), At(3), filled: true); // closed on day 3, opened again on day 10
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetOpeningsFlow(D(0), D(20));

        Assert.Equal(new[] { 0, 1, 0 }, report.Weeks.Select(x => x.OpenedCount));
        Assert.Equal(0, report.TotalFilled);
        Assert.Equal(1, report.ReopenedCount);
        Assert.Equal(1, report.Weeks[^1].OpenBacklog);
    }

    [Fact]
    public async Task OpeningsFlow_ConfidentialJobs_FollowTheSameRuleAsTheGrid()
    {
        var pipeline = PipelineId();
        SeedOpening(SeedJob(pipeline, "ICU", "Portland, OR"), At(1));
        SeedOpening(SeedJob(pipeline, "Executive", "Austin, TX", confidential: true), At(2));

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        Assert.Equal(1, (await BuildService().GetOpeningsFlow(D(0), D(6))).TotalOpened);

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal(2, (await BuildService().GetOpeningsFlow(D(0), D(6))).TotalOpened);
    }

    [Fact]
    public async Task OpeningsFlow_RejectsABackwardsRange_AndMoreThan366Days()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetOpeningsFlow(D(5), D(0)));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetOpeningsFlow(D(0), D(366)));
        Assert.Equal(53, (await BuildService().GetOpeningsFlow(D(0), D(365))).Weeks.Count);
    }

    [Fact]
    public async Task OpeningsFlow_EmptyTenant_GivesZeroedWeeks()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetOpeningsFlow(D(0), D(27));

        Assert.Equal(4, report.Weeks.Count);
        Assert.All(report.Weeks, w => Assert.Equal(0, w.OpenBacklog));
    }
}
