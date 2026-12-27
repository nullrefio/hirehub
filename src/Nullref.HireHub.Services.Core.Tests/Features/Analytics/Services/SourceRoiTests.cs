using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 69: <c>GetSourceRoi</c> end to end on the in-memory database. The clock is fixed at 2026-04-10; the cohort is March 2026 (<see cref="Day0"/> is 2026-03-01), so nothing depends on the wall clock. A pipeline per <see cref="Seed"/>:
/// Applied, Screen, Assessment (Submitted), Interview, Offer, Hired. The spend is entered through the real <see cref="SourceSpendService"/>, so the key the grid writes is the key the report matches.
/// </summary>
public class SourceRoiTests : TestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 4, 10);
    private static readonly DateOnly Mar = new(2026, 3, 1);
    private static DateTime At(int day, int hour = 12) => Day0.AddDays(day).AddHours(hour);

    private sealed class ClockedAnalytics(IServiceConfiguration configuration, Nullref.HireHub.Services.Core.Features.Authorization.Services.IJobAuthorizationService auth) : AnalyticsService(configuration, auth)
    {
        protected override DateTime NowUtc() => new(2026, 4, 10, 12, 0, 0, DateTimeKind.Utc);
    }

    private AnalyticsService Analytics() => GetService<ClockedAnalytics>(GetJobAuthorizationService());

    private SourceSpendService SpendService() => GetService<SourceSpendService>(GetJobAuthorizationService());

    private Task<SourceRoiReportModel> March() => Analytics().GetSourceRoi(Mar, new DateOnly(2026, 3, 31));

    private enum St { Applied, Screen, Assessment, Interview, Offer, Hired }

    private sealed record World(Guid PipelineId, Guid CandidateId, Guid JobId, Dictionary<St, Guid> Stages);

    private World Seed(bool confidential = false)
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

        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipeline.Id, IsConfidential = confidential };
        context.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return new World(pipeline.Id, candidate.Id, job.Id, stages);
    }

    private Guid SeedJob(World world, bool confidential)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Secret", PipelineId = world.PipelineId, IsConfidential = confidential };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private Guid SeedClient(string name, string label)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.IntegrationClient { Name = name, Slug = $"c-{Guid.NewGuid():N}"[..20], SourceLabel = label };
        context.IntegrationClient.Add(client);
        context.SaveChanges();
        return client.Id;
    }

    /// <summary>A ticket that applied on <paramref name="applyDay"/> (a day of March) and went through <paramref name="path"/> a day apart.</summary>
    private Guid SeedTicket(World world, St[] path, string? source = null, Guid? clientId = null, int applyDay = 1, Guid? jobId = null)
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
            Source = source,
            IntegrationClientId = clientId,
        };
        context.Ticket.Add(ticket);
        Guid? previous = null;
        for (var i = 0; i < path.Length; i++)
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = previous, ToStageId = world.Stages[path[i]], OccurredAt = At(applyDay + i) });
            previous = world.Stages[path[i]];
        }

        context.SaveChanges();
        return ticket.Id;
    }

    private void SeedMany(World world, int count, St[] path, string? source = null, Guid? clientId = null, int applyDay = 1, Guid? jobId = null)
    {
        for (var i = 0; i < count; i++)
            SeedTicket(world, path, source, clientId, applyDay, jobId);
    }

    /// <summary>An assignment on the ticket from <paramref name="start"/> to <paramref name="end"/>; 50 pay / 70 bill an hour at 36 hours: a margin of 720 a week, 720/7 a day.</summary>
    private void Assign(Guid ticketId, DateOnly start, DateOnly end, AssignmentStatusConstants? status = null, bool rates = true)
    {
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.Id == ticketId);
        context.Assignment.Add(new TenantEntity.Assignment
        {
            TicketId = ticketId, CandidateId = ticket.CandidateId, JobId = ticket.JobId, StartDate = start, EndDate = end, Status = status,
            PayRate = rates ? 50m : null, BillRate = rates ? 70m : null, RatePeriod = rates ? AssignmentRatePeriodConstants.Hourly : null, GuaranteedHoursPerWeek = rates ? 36m : null,
        });
        context.SaveChanges();
    }

    private async Task Spend(string source, int month, decimal amount, string currency = "USD", Guid? clientId = null)
        => await SpendService().Save(new SaveSourceSpendModel { Source = clientId == null ? source : null, IntegrationClientId = clientId, Month = new DateOnly(2026, month, 1), Amount = amount, Currency = currency });

    private static SourceRoiRowModel Row(SourceRoiReportModel report, string name) => report.Rows.Single(x => x.Name == name);

    private static readonly St[] Placed = [St.Applied, St.Screen, St.Hired];
    private static readonly St[] Submitted = [St.Applied, St.Screen, St.Assessment];
    private static readonly St[] Screened = [St.Applied, St.Screen];

    [Fact]
    public async Task AnIntegrationClient_IsMatchedById_IncludingItsLabelSlashSubSourceTickets_AndARenameKeepsTheRow()
    {
        SignInAsAdmin();
        var world = Seed();
        var client = SeedClient("Northwind Therapy", "Northwind Therapy");
        SeedMany(world, 3, Placed, "Northwind Therapy", client);
        SeedMany(world, 2, Submitted, "Northwind Therapy / Travel", client);
        SeedMany(world, 2, Screened, "Northwind Therapy / Allied", client);
        for (var i = 0; i < 3; i++)
            Assign(SeedTicket(world, Placed, "Northwind Therapy", client), Today.AddDays(-20), Today.AddDays(60));
        await Spend("ignored", 3, 2400m, clientId: client);
        using (var context = OpenTenantContext())
        {
            context.IntegrationClient.Single(x => x.Id == client).Name = "Northwind Therapy Partners";
            context.SaveChanges();
        }

        var report = await March();

        var row = Assert.Single(report.Rows);
        Assert.Equal("Northwind Therapy Partners", row.Name); // the Yield report's name for a client
        Assert.True(row.IsIntegrationClient);
        Assert.Equal(client, row.IntegrationClientId);
        Assert.Equal(10, row.ApplicationCount);
        Assert.Equal(8, row.SubmittalCount); // 6 placed + 2 submitted; the 2 screened do not count
        Assert.Equal(3, row.StartCount); // 6 placed without an assignment are placed, not started
        Assert.Equal(2400m, row.Spend);
        Assert.Equal(1, row.MonthsWithSpend);
        Assert.Equal(240m, row.CostPerApplication);
        Assert.Equal(300m, row.CostPerSubmittal);
        Assert.Equal(800m, row.CostPerStart);
        Assert.Equal(10, report.ApplicationCount);
        Assert.Equal(2400m, report.TotalSpend);
        Assert.Equal("USD", report.Currency);
        Assert.True(report.CanViewMoney);
    }

    [Fact]
    public async Task ATextSource_IsMatchedToSpendTypedInAnotherCase()
    {
        SignInAsAdmin();
        var world = Seed();
        SeedMany(world, 3, Screened, "indeed");
        SeedMany(world, 3, Screened, " Indeed ");
        await Spend("INDEED", 3, 600m);

        var report = await March();

        var row = Assert.Single(report.Rows);
        Assert.Equal(6, row.ApplicationCount);
        Assert.Equal(600m, row.Spend);
        Assert.Equal(100m, row.CostPerApplication);
        Assert.Null(row.CostPerStart); // spend but no start
    }

    [Fact]
    public async Task AStart_IsANonCancelledAssignmentThatBeganOnOrBeforeToday_AndGrossProfitIsTheSpreadToDate()
    {
        SignInAsAdmin();
        var world = Seed();
        Assign(SeedTicket(world, Placed, "Dice"), Today.AddDays(-14), Today.AddDays(70)); // started 14 days ago: 15 days to today inclusive
        Assign(SeedTicket(world, Placed, "Dice"), Today, Today.AddDays(90)); // starts today: a start, 1 day
        Assign(SeedTicket(world, Placed, "Dice"), Today.AddDays(1), Today.AddDays(90)); // starts tomorrow: not yet
        Assign(SeedTicket(world, Placed, "Dice"), Today.AddDays(-30), Today.AddDays(60), AssignmentStatusConstants.Cancelled); // never ran
        Assign(SeedTicket(world, Placed, "Dice"), Today.AddDays(-30), Today.AddDays(-10), AssignmentStatusConstants.EndedEarly); // ran and ended: 21 days
        SeedTicket(world, Placed, "Dice"); // placed, no assignment yet
        await Spend("Dice", 3, 1000m);

        var row = Assert.Single((await March()).Rows);

        Assert.Equal(6, row.ApplicationCount);
        Assert.Equal(3, row.StartCount);
        Assert.Equal(333.33m, row.CostPerStart);
        // 720 a week over 7 = 102.857142... a day: (15 + 1 + 21) days
        Assert.Equal(Math.Round(15 * 720m / 7m, 2) + Math.Round(1 * 720m / 7m, 2) + Math.Round(21 * 720m / 7m, 2), row.GrossProfit);
        Assert.Equal(Math.Round(row.GrossProfit!.Value / 1000m, 2), row.GpPerDollar);
    }

    [Fact]
    public async Task AStartWithoutRates_IsCounted_ButAddsNoGrossProfit_AndIsReported()
    {
        SignInAsAdmin();
        var world = Seed();
        Assign(SeedTicket(world, Placed, "Dice"), Today.AddDays(-6), Today.AddDays(70));
        Assign(SeedTicket(world, Placed, "Dice"), Today.AddDays(-6), Today.AddDays(70), rates: false);
        SeedMany(world, 3, Screened, "Dice");

        var report = await March();

        var row = Assert.Single(report.Rows);
        Assert.Equal(2, row.StartCount);
        Assert.Equal(720m, row.GrossProfit); // 7 days of the one assignment with rates
        Assert.Equal(1, report.StartsWithoutRates);
        Assert.Equal(720m, report.TotalGrossProfit);
    }

    [Fact]
    public async Task ASourceWithNoSpendRow_HasNoCost_NotZero_AndASpendOnlySourceIsListedFirst()
    {
        SignInAsAdmin();
        var world = Seed();
        SeedMany(world, 6, Screened, "Referral");
        await Spend("Indeed Sponsored", 3, 900m);

        var report = await March();

        Assert.Equal(["Indeed Sponsored", "Referral"], report.Rows.Select(x => x.Name));
        var referral = Row(report, "Referral");
        Assert.Null(referral.Spend);
        Assert.Null(referral.CostPerApplication);
        Assert.Equal(0, referral.MonthsWithSpend);
        var sponsored = Row(report, "Indeed Sponsored");
        Assert.False(sponsored.IsSuppressed);
        Assert.Equal(0, sponsored.ApplicationCount);
        Assert.Equal(900m, report.TotalSpend);
    }

    [Fact]
    public async Task ASourceUnderFiveApplications_KeepsItsSpend_ButWithholdsEverythingElse()
    {
        SignInAsAdmin();
        var world = Seed();
        for (var i = 0; i < 4; i++)
            Assign(SeedTicket(world, Placed, "Small Board"), Today.AddDays(-10), Today.AddDays(60));
        await Spend("Small Board", 3, 600m);

        var report = await March();

        var row = Assert.Single(report.Rows);
        Assert.True(row.IsSuppressed);
        Assert.Equal(4, row.ApplicationCount);
        Assert.Equal(600m, row.Spend);
        Assert.Null(row.StartCount);
        Assert.Null(row.SubmittalCount);
        Assert.Null(row.CostPerStart);
        Assert.Null(row.GrossProfit);
        Assert.Equal(0m, report.TotalGrossProfit);
        Assert.Equal(4, report.ApplicationCount);
        Assert.Equal(0, report.StartsWithoutRates);
    }

    [Fact]
    public async Task TwoCurrencies_AreNotSummed_TheRowIsFlagged_AndTheReportHasNoSingleCurrency()
    {
        SignInAsAdmin();
        var world = Seed();
        SeedMany(world, 6, Screened, "Indeed");
        await Spend("Indeed", 2, 100m, "USD");
        await Spend("Indeed", 3, 100m, "CAD");

        var report = await Analytics().GetSourceRoi(new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 31));

        var row = Assert.Single(report.Rows);
        Assert.Null(row.Spend);
        Assert.True(row.HasMixedCurrency);
        Assert.Equal(2, row.MonthsWithSpend);
        Assert.Null(report.Currency);
        Assert.Null(report.TotalSpend);
    }

    [Fact]
    public async Task OnlyTheMonthsOfTheRangeCount_ForTheCohortAndForTheSpend_AndDaysAreSnappedToWholeMonths()
    {
        SignInAsAdmin();
        var world = Seed();
        SeedMany(world, 5, Screened, "Indeed", applyDay: 1); // 2 March
        SeedMany(world, 5, Screened, "Indeed", applyDay: 29); // 30 March
        SeedMany(world, 3, Screened, "Indeed", applyDay: -2); // 27 February: outside
        SeedMany(world, 3, Screened, "Indeed", applyDay: 31); // 1 April: outside
        await Spend("Indeed", 2, 111m);
        await Spend("Indeed", 3, 500m);
        await Spend("Indeed", 4, 222m);

        var report = await Analytics().GetSourceRoi(new DateOnly(2026, 3, 17), new DateOnly(2026, 3, 18));

        Assert.Equal((Mar, new DateOnly(2026, 3, 31)), (report.From, report.To));
        Assert.Equal(1, report.MonthCount);
        var row = Assert.Single(report.Rows);
        Assert.Equal(10, row.ApplicationCount);
        Assert.Equal(500m, row.Spend);
    }

    [Fact]
    public async Task MoreThanTwelveMonths_OrBackwards_Is422()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<RequestValidationException>(() => Analytics().GetSourceRoi(new DateOnly(2025, 3, 1), new DateOnly(2026, 3, 31)));
        await Assert.ThrowsAsync<RequestValidationException>(() => Analytics().GetSourceRoi(new DateOnly(2026, 4, 1), new DateOnly(2026, 3, 31)));
        var twelve = await Analytics().GetSourceRoi(new DateOnly(2025, 4, 15), new DateOnly(2026, 3, 31));
        Assert.Equal(12, twelve.MonthCount);
    }

    [Fact]
    public async Task AConfidentialJob_IsLeftOut_ForACallerWhoMayNotSeeIt_AndKept_ForOneWhoMay()
    {
        var world = Seed();
        var secret = SeedJob(world, confidential: true);
        SeedMany(world, 6, Screened, "Indeed");
        SeedMany(world, 4, Screened, "Indeed", jobId: secret);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates);
        var without = await March();
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates, PermissionConstants.ViewConfidentialJobs);
        var with = await March();

        Assert.Equal(6, Assert.Single(without.Rows).ApplicationCount);
        Assert.Equal(6, without.ApplicationCount);
        Assert.Equal(10, Assert.Single(with.Rows).ApplicationCount);
    }

    [Fact]
    public async Task WithoutViewRates_TheCountsStayAndEveryMoneyFieldIsNull_AndTheSpendIsNotUsed()
    {
        var world = Seed();
        SeedMany(world, 5, Placed, "Indeed");
        Assign(SeedTicket(world, Placed, "Indeed"), Today.AddDays(-10), Today.AddDays(60));
        SignInAsAdmin();
        await Spend("Indeed", 3, 600m);
        await Spend("Indeed Sponsored", 3, 900m); // spend only: not listed without ViewRates
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await March();

        Assert.False(report.CanViewMoney);
        Assert.Null(report.Currency);
        Assert.Null(report.TotalSpend);
        Assert.Null(report.TotalGrossProfit);
        Assert.Equal(0, report.StartsWithoutRates);
        var row = Assert.Single(report.Rows);
        Assert.Equal((6, 6, 1), (row.ApplicationCount, row.SubmittalCount, row.StartCount));
        Assert.Null(row.Spend);
        Assert.Equal(0, row.MonthsWithSpend);
        Assert.Null(row.CostPerApplication);
        Assert.Null(row.CostPerSubmittal);
        Assert.Null(row.CostPerStart);
        Assert.Null(row.GrossProfit);
        Assert.Null(row.GpPerDollar);
    }

    [Fact]
    public async Task TheYieldReport_IsUnchanged_ByTheSharedCohortLoader()
    {
        SignInAsAdmin();
        var world = Seed();
        SeedMany(world, 6, Placed, "Indeed");
        SeedMany(world, 2, Screened, "Indeed");

        var yield = await Analytics().GetSourceYield(Mar, new DateOnly(2026, 3, 31), null);
        var roi = await March();

        var source = Assert.Single(yield.Sources);
        Assert.Equal(8, source.TicketCount);
        Assert.Equal(6, source.PlacedCount);
        Assert.Equal(yield.TicketCount, roi.ApplicationCount);
        Assert.Equal(source.Name, Assert.Single(roi.Rows).Name);
    }
}
