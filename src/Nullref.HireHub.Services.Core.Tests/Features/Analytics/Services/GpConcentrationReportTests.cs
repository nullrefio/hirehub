using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 65b: <c>GetGpConcentration</c> end to end on the in-memory database. Dates are relative to <see cref="Monday"/> (2026-03-02). Covers the ViewRates re-check, the range rules, the total equal to <c>GetSpread</c>'s, the client and facility folding and confidential jobs.</summary>
public class GpConcentrationReportTests : BoardSignalsTestBase
{
    private static readonly DateOnly Monday = new(2026, 3, 2);
    private static readonly DateOnly Sunday = Monday.AddDays(6);

    private AnalyticsService BuildAnalytics() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private void SignIn(bool rates = true, bool confidential = true)
    {
        var permissions = new List<PermissionConstants> { PermissionConstants.ViewAnalytics };
        if (rates)
            permissions.Add(PermissionConstants.ViewRates);
        if (confidential)
            permissions.Add(PermissionConstants.ViewConfidentialJobs);
        SignInAsUserWithPermissions(permissions.ToArray());
    }

    private Guid Place(World world, decimal pay, decimal bill, Guid? facilityId, Guid? jobId = null, int startDay = 0, int endDay = 27)
    {
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: SeedCandidate("Nurse", Guid.NewGuid().ToString("N")[..6]), jobId: jobId);
        var assignment = SeedAssignment(ticket, Monday.AddDays(startDay), Monday.AddDays(endDay), null);
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == assignment);
        row.PayRate = pay;
        row.BillRate = bill;
        row.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        row.GuaranteedHoursPerWeek = 36m;
        row.FacilityId = facilityId;
        context.SaveChanges();
        return assignment;
    }

    private Guid AddFacility(Guid clientId, string name)
    {
        using var context = OpenTenantContext();
        var facility = new TenantEntity.Facility { ClientId = clientId, Name = name };
        context.Facility.Add(facility);
        context.SaveChanges();
        return facility.Id;
    }

    [Fact]
    public async Task WithoutViewRates_TheServiceRefuses_EvenForSomeoneWithViewAnalytics()
    {
        SignIn(rates: false);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => BuildAnalytics().GetGpConcentration(Monday, Sunday));

        Assert.Equal("view_rates_required", ex.Code);
    }

    [Fact]
    public async Task AFromAfterTo_AndAMoreThanAYearRange_Are422()
    {
        SignIn();

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetGpConcentration(Sunday, Monday));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetGpConcentration(Monday, Monday.AddDays(366)));
        Assert.NotNull(await BuildAnalytics().GetGpConcentration(Monday, Monday.AddDays(365)));
    }

    [Fact]
    public async Task AnEmptyTenant_GivesAnEmptySuppressedReport()
    {
        SignIn();

        var report = await BuildAnalytics().GetGpConcentration(Monday, Sunday);

        Assert.True(report.IsSuppressed);
        Assert.Equal(0, report.AssignmentCount);
        Assert.Empty(report.Clients);
        Assert.Null(report.TotalGp);
    }

    [Fact]
    public async Task TheTotal_EqualsTheSpreadReportsTotalForTheSameRange_AndSmallClientsFold()
    {
        SignIn();
        var world = SeedWorld();
        var (cedar, riverside) = SeedClientWithFacility("Cedar Grove", "Riverside");
        var gresham = AddFacility(cedar, "Gresham");
        var (_, vancouver) = SeedClientWithFacility("Columbia Gorge", "Vancouver");
        for (var i = 0; i < 5; i++)
            Place(world, 50m, 70m, riverside);                        // 720 a week each
        for (var i = 0; i < 2; i++)
            Place(world, 50m, 77.77m, gresham);
        for (var i = 0; i < 3; i++)
            Place(world, 60m, 100m, vancouver, startDay: -3, endDay: 4);
        for (var i = 0; i < 5; i++)
            Place(world, 60m, 90m, null);

        var report = await BuildAnalytics().GetGpConcentration(Monday, Sunday);
        var spread = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.Equal(spread.TotalSpread, report.TotalGp);
        Assert.Equal(spread.AssignmentCount, report.AssignmentCount);
        Assert.Equal(["Cedar Grove", "No client", "Other clients"], report.Clients.Select(x => x.Name).OrderBy(x => x == "Other clients" ? 2 : x == "No client" ? 1 : 0));
        var cedarBlock = report.Clients.Single(x => x.Name == "Cedar Grove");
        Assert.Equal(7, cedarBlock.AssignmentCount);
        Assert.Equal(["Riverside", "Other facilities"], cedarBlock.Facilities.Select(x => x.Name));
        var other = report.Clients.Single(x => x.IsOther);
        Assert.Equal(3, other.AssignmentCount);
        Assert.Empty(other.Facilities);
        Assert.Equal("Cedar Grove", report.TopClientName);
    }

    [Fact]
    public async Task AssignmentsOnAConfidentialJob_AreLeftOutWithoutAGrant_AndCountedWithTheTenantWidePermission()
    {
        var world = SeedWorld();
        var (_, facility) = SeedClientWithFacility("Cedar Grove", "Riverside");
        for (var i = 0; i < 5; i++)
            Place(world, 50m, 70m, facility);
        var secret = SeedWorld(confidentialJob: true, jobTitle: "Secret search");
        for (var i = 0; i < 5; i++)
            Place(secret, 50m, 70m, facility, jobId: secret.JobId);

        SignIn(confidential: false);
        var without = await BuildAnalytics().GetGpConcentration(Monday, Sunday);
        SignIn(confidential: true);
        var with = await BuildAnalytics().GetGpConcentration(Monday, Sunday);

        Assert.Equal(5, without.AssignmentCount);
        Assert.Equal(10, with.AssignmentCount);
        Assert.Equal(2 * without.TotalGp, with.TotalGp);
    }
}
