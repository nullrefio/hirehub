using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 63c: <c>GetTimeToFillChart</c> against a database. Timestamps are relative to <see cref="Day0"/> (2026-03-01 UTC). One pipeline (Applied, Submitted to client, Hired) or one without the middle stage; the arithmetic is in
/// <see cref="TimeToFillChartRulesTests"/>, these check which hires are found, which clock each uses, the range and the confidential-job rule.
/// </summary>
public class TimeToFillChartTests : TestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static DateOnly D(int offset) => DateOnly.FromDateTime(Day0.AddDays(offset));
    private static DateTime At(int day, int hour = 12) => Day0.AddDays(day).AddHours(hour);

    private AnalyticsService BuildService() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private sealed record World(Guid PipelineId, Guid CandidateId, Guid Applied, Guid? Submitted, Guid Hired);

    private World Seed(bool withSubmitted)
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        var applied = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        var hired = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Hired", Ordinal = 2, Kind = StageKindConstants.Hired, Milestone = StageMilestoneConstants.Hired };
        context.PipelineStage.AddRange(applied, hired);
        TenantEntity.PipelineStage? submitted = null;
        if (withSubmitted)
        {
            submitted = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Submitted to client", Ordinal = 1, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.ClientSubmitted };
            context.PipelineStage.Add(submitted);
        }

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return new World(pipeline.Id, candidate.Id, applied.Id, submitted?.Id, hired.Id);
    }

    private Guid SeedJob(World world, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = world.PipelineId, IsConfidential = confidential };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    /// <summary>A ticket applied on <paramref name="applyDay"/> and hired on <paramref name="hireDay"/>, optionally submitted to the client on <paramref name="submitDay"/>.</summary>
    private Guid SeedHire(World world, Guid jobId, int applyDay, int hireDay, int? submitDay = null, bool skippedHire = false)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = world.CandidateId, JobId = jobId, CurrentStageId = world.Hired, CurrentStageEnteredAt = At(hireDay),
        };
        context.Ticket.Add(ticket);
        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = null, ToStageId = world.Applied, OccurredAt = At(applyDay) });
        if (submitDay is { } submit)
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = world.Applied, ToStageId = world.Submitted!.Value, OccurredAt = At(submit) });
        }

        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = world.Applied, ToStageId = world.Hired, OccurredAt = At(hireDay), WasSkipped = skippedHire });
        context.SaveChanges();
        return ticket.Id;
    }

    [Fact]
    public async Task EachHireInTheRange_IsOnePoint_WithTheDaysFromTheApplication()
    {
        var world = Seed(withSubmitted: false);
        var job = SeedJob(world);
        var ids = new[] { SeedHire(world, job, 1, 11), SeedHire(world, job, 2, 22), SeedHire(world, job, 3, 33), SeedHire(world, job, 4, 44), SeedHire(world, job, 5, 55) };

        var report = await BuildService().GetTimeToFillChart(D(0), D(60));

        Assert.False(report.IsSuppressed);
        Assert.Equal(5, report.HireCount);
        Assert.Equal(ids, report.Points.Select(x => x.TicketId));
        Assert.Equal([10d, 20d, 30d, 40d, 50d], report.Points.Select(x => x.Days));
        Assert.Equal(D(11), report.Points[0].HireDate);
        Assert.Equal(30, report.AverageDays);
    }

    [Fact]
    public async Task APipelineWithASubmittedToClientStage_CountsFromTheSubmittal()
    {
        var world = Seed(withSubmitted: true);
        var job = SeedJob(world);
        SeedHire(world, job, 1, 31, submitDay: 21);   // 10 days from the submittal
        for (var i = 2; i <= 5; i++)
        {
            SeedHire(world, job, i, 30 + i, submitDay: 30);
        }

        var report = await BuildService().GetTimeToFillChart(D(0), D(60));

        Assert.All(report.Points, x => Assert.Equal("Submitted", x.Basis));
        Assert.Equal(10, report.Points[0].Days);
        Assert.Equal(5, report.SubmittedBasisCount);
    }

    [Fact]
    public async Task ATicketThatSkippedTheSubmittedStage_FallsBackToTheApplication()
    {
        var world = Seed(withSubmitted: true);
        var job = SeedJob(world);
        var plain = SeedHire(world, job, 1, 31);
        for (var i = 2; i <= 5; i++)
        {
            SeedHire(world, job, i, 30 + i, submitDay: 30);
        }

        var report = await BuildService().GetTimeToFillChart(D(0), D(60));

        var point = report.Points.Single(x => x.TicketId == plain);
        Assert.Equal("Applied", point.Basis);
        Assert.Equal(30, point.Days);
    }

    [Fact]
    public async Task OnlyHiresInsideTheRange_AreCounted_AndASkippedMoveIsNotAHire()
    {
        var world = Seed(withSubmitted: false);
        var job = SeedJob(world);
        for (var i = 0; i < 5; i++)
        {
            SeedHire(world, job, 1, 20 + i);
        }

        SeedHire(world, job, 1, 90);                          // after the range
        SeedHire(world, job, 1, 10);                          // before the range
        SeedHire(world, job, 1, 25, skippedHire: true);       // a skipped move into Hired is not a hire

        var report = await BuildService().GetTimeToFillChart(D(15), D(40));

        Assert.Equal(5, report.HireCount);
    }

    [Fact]
    public async Task FewerThanFiveHires_ShowOnlyTheCount()
    {
        var world = Seed(withSubmitted: false);
        var job = SeedJob(world);
        for (var i = 0; i < 4; i++)
        {
            SeedHire(world, job, 1, 20 + i);
        }

        var report = await BuildService().GetTimeToFillChart(D(0), D(60));

        Assert.True(report.IsSuppressed);
        Assert.Equal(4, report.HireCount);
        Assert.Empty(report.Points);
    }

    [Fact]
    public async Task ABadRange_IsA422()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetTimeToFillChart(D(5), D(0)));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetTimeToFillChart(D(0), D(400)));
    }

    [Fact]
    public async Task ConfidentialJobHires_AreLeftOut_ForACallerWhoMayNotSeeTheJob_AndIncludedWithViewConfidentialJobs()
    {
        var world = Seed(withSubmitted: false);
        var open = SeedJob(world);
        var secret = SeedJob(world, confidential: true);
        for (var i = 0; i < 5; i++)
        {
            SeedHire(world, open, 1, 20 + i);
            SeedHire(world, secret, 1, 30 + i);
        }

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var hidden = await BuildService().GetTimeToFillChart(D(0), D(60));
        Assert.Equal(5, hidden.HireCount);

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        var shown = await BuildService().GetTimeToFillChart(D(0), D(60));
        Assert.Equal(10, shown.HireCount);
    }
}
