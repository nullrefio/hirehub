using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 63a: <c>GetCrossTab</c> against a database. Timestamps are relative to <see cref="Day0"/> (2026-03-01 UTC). One pipeline (Applied, Interview, Hired); the pure rules (order, folding, small-N) are in
/// <see cref="CrossTabRulesTests"/>, these check what each dimension reads from the data, the cohort range and the confidential-job rule.
/// </summary>
public class CrossTabTests : TestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static DateOnly D(int offset) => DateOnly.FromDateTime(Day0.AddDays(offset));
    private static DateTime At(int day, int hour = 12) => Day0.AddDays(day).AddHours(hour);

    private AnalyticsService BuildService() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private sealed record World(Guid PipelineId, Guid CandidateId, Guid Applied, Guid Interview, Guid Hired);

    private World Seed()
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        var applied = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        var interview = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Interview", Ordinal = 1, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Interview };
        var hired = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Hired", Ordinal = 2, Kind = StageKindConstants.Hired, Milestone = StageMilestoneConstants.Hired };
        context.PipelineStage.AddRange(applied, interview, hired);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return new World(pipeline.Id, candidate.Id, applied.Id, interview.Id, hired.Id);
    }

    private Guid SeedUser(string first)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = first, LastName = "Recruiter", Email = $"{first}.{Guid.NewGuid():N}@acme.test".ToLowerInvariant(), IsActive = true };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    private Guid SeedJob(World world, string? specialty, string? location, Guid? recruiter = null, bool confidential = false, string? facilityText = null, Guid? facilityId = null)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job
        {
            Title = "Staff Nurse", PipelineId = world.PipelineId, Specialty = specialty, Location = location, RecruiterUserId = recruiter, IsConfidential = confidential, Facility = facilityText, FacilityId = facilityId,
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private (Guid ClientId, Guid FacilityId) SeedFacility(string client, string facility)
    {
        using var context = OpenTenantContext();
        var owner = new TenantEntity.Client { Name = client };
        context.Client.Add(owner);
        var site = new TenantEntity.Facility { ClientId = owner.Id, Name = facility };
        context.Facility.Add(site);
        context.SaveChanges();
        return (owner.Id, site.Id);
    }

    private void SeedTickets(World world, Guid jobId, int count, string? source = null, Guid? assignee = null, bool hired = false, int applyDay = 1)
    {
        for (var i = 0; i < count; i++)
        {
            using var context = OpenTenantContext();
            var current = hired ? world.Hired : world.Applied;
            var ticket = new TenantEntity.Ticket
            {
                PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = world.CandidateId, JobId = jobId, CurrentStageId = current, CurrentStageEnteredAt = At(applyDay + 1),
                Source = source, AssignedToUserId = assignee,
            };
            context.Ticket.Add(ticket);
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = null, ToStageId = world.Applied, OccurredAt = At(applyDay) });
            if (hired)
            {
                context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = world.Applied, ToStageId = world.Hired, OccurredAt = At(applyDay + 1) });
            }

            context.SaveChanges();
        }
    }

    private static int CountOf(CrossTabReportModel report, string rowKey, string columnKey)
        => report.Cells.Single(x => x.RowKey == rowKey && x.ColumnKey == columnKey).Count!.Value;

    [Fact]
    public async Task Default_IsSpecialtyByState_ReadFromTheJobsSpecialtyAndTheEndOfItsLocation()
    {
        var world = Seed();
        var icu = SeedJob(world, "ICU", "Austin, TX");
        var er = SeedJob(world, "ER", "Portland, OR 97201");
        SeedTickets(world, icu, 6);
        SeedTickets(world, er, 5);

        var report = await BuildService().GetCrossTab(D(0), D(5), null);

        Assert.Equal(("specialty", "state"), (report.RowDimension, report.ColumnDimension));
        Assert.Equal(11, report.TicketCount);
        Assert.Equal(6, CountOf(report, "icu", "TX"));
        Assert.Equal(5, CountOf(report, "er", "OR"));
        Assert.Equal([6, 5], report.Rows.Select(x => x.Total));
    }

    [Fact]
    public async Task RecruiterByStage_UsesTheAssigneeElseTheJobsRecruiter_AndTheStageNow()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var bob = SeedUser("Bob");
        var job = SeedJob(world, "ICU", "Austin, TX", recruiter: ann);
        SeedTickets(world, job, 5);                       // no assignee: the job's recruiter, Ann
        SeedTickets(world, job, 5, assignee: bob, hired: true);

        var report = await BuildService().GetCrossTab(D(0), D(5), "recruiter,stage");

        Assert.Equal(["Ann Recruiter", "Bob Recruiter"], report.Rows.Select(x => x.Name).OrderBy(x => x));
        var annKey = report.Rows.Single(x => x.Name == "Ann Recruiter").Key;
        var bobKey = report.Rows.Single(x => x.Name == "Bob Recruiter").Key;
        Assert.Equal(5, CountOf(report, annKey, "applied"));
        Assert.Equal(5, CountOf(report, bobKey, "hired"));
    }

    [Fact]
    public async Task ClientByFacility_ReadsTheFacilitysClient_AndAJobWithNoFacilityIsInTheCatchAll()
    {
        var world = Seed();
        var (clientId, facilityId) = SeedFacility("Mercy Health", "Mercy North");
        var linked = SeedJob(world, "ICU", "Austin, TX", facilityId: facilityId);
        var free = SeedJob(world, "ICU", "Austin, TX", facilityText: "Walk-in clinic");
        var none = SeedJob(world, "ICU", "Austin, TX");
        SeedTickets(world, linked, 5);
        SeedTickets(world, free, 5);
        SeedTickets(world, none, 5);

        var report = await BuildService().GetCrossTab(D(0), D(5), "client,facility");

        Assert.Equal(["Mercy Health", "No client"], report.Rows.Select(x => x.Name));
        Assert.True(report.Rows[^1].IsCatchAll);
        Assert.Equal(["Mercy North", "Walk-in clinic", "No facility"], report.Columns.Select(x => x.Name));
        Assert.Equal(5, CountOf(report, "id:" + clientId.ToString("N"), "id:" + facilityId.ToString("N")));
        Assert.Equal(10, report.Rows.Single(x => x.IsCatchAll).Total);
    }

    [Fact]
    public async Task SourceByStage_UsesTheTicketSource_AndManualWhenThereIsNone()
    {
        var world = Seed();
        var job = SeedJob(world, "ICU", "Austin, TX");
        SeedTickets(world, job, 5, source: "Career Site");
        SeedTickets(world, job, 5);

        var report = await BuildService().GetCrossTab(D(0), D(5), "source,stage");

        Assert.Equal(["Career Site", "Manual (recruiter-added)"], report.Rows.Select(x => x.Name).OrderBy(x => x));
    }

    [Fact]
    public async Task OnlyTicketsThatAppliedInTheRangeAreCounted()
    {
        var world = Seed();
        var job = SeedJob(world, "ICU", "Austin, TX");
        SeedTickets(world, job, 5, applyDay: 2);
        SeedTickets(world, job, 5, applyDay: 20);

        var report = await BuildService().GetCrossTab(D(0), D(5), null);

        Assert.Equal(5, report.TicketCount);
    }

    [Fact]
    public async Task ACellUnderTheMinimumIsWithheld_AndAReportUnderItIsReducedToItsN()
    {
        var world = Seed();
        var job = SeedJob(world, "ICU", "Austin, TX");
        var other = SeedJob(world, "ICU", "Portland, OR");
        SeedTickets(world, job, 6);
        SeedTickets(world, other, 2);

        var report = await BuildService().GetCrossTab(D(0), D(5), null);
        var small = report.Cells.Single(x => x.ColumnKey == "OR");
        Assert.True(small.IsSuppressed);
        Assert.Null(small.Count);
        Assert.Equal(1, report.WithheldCellCount);

        var tiny = await BuildService().GetCrossTab(D(0), D(0), null);
        Assert.True(tiny.IsSuppressed);
        Assert.Equal(0, tiny.TicketCount);
        Assert.Empty(tiny.Cells);
    }

    [Theory]
    [InlineData("specialty")]
    [InlineData("state,state")]
    [InlineData("gender,state")]
    public async Task ABadGrouping_IsA422(string groupBy)
        => await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetCrossTab(D(0), D(5), groupBy));

    [Fact]
    public async Task ABackwardsOrTooLongRange_IsA422()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetCrossTab(D(5), D(0), null));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetCrossTab(D(0), D(CrossTabRules.MaxRangeDays), null));
    }

    [Fact]
    public async Task ConfidentialJobTickets_AreLeftOut_ForACallerWhoMayNotSeeTheJob_AndIncludedWithViewConfidentialJobs()
    {
        var world = Seed();
        var open = SeedJob(world, "ICU", "Austin, TX");
        var secret = SeedJob(world, "Executive", "Austin, TX", confidential: true);
        SeedTickets(world, open, 5);
        SeedTickets(world, secret, 5);

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var hidden = await BuildService().GetCrossTab(D(0), D(5), null);
        Assert.Equal(5, hidden.TicketCount);
        Assert.DoesNotContain(hidden.Rows, x => x.Name == "Executive");

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        var shown = await BuildService().GetCrossTab(D(0), D(5), null);
        Assert.Equal(10, shown.TicketCount);
    }
}
