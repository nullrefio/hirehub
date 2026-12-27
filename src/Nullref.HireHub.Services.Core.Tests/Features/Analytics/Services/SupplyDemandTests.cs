using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 66a: <c>GetSupplyDemand</c> against a database (the in-memory provider). The clock is fixed at 2026-10-29 12:00 UTC. The pure rules have their own tests (<see cref="SupplyDemandRulesTests"/>, <c>BenchRulesTests</c>).</summary>
public class SupplyDemandTests : SupplyDemandTestBase
{
    private static SupplyDemandCellModel Cell(SupplyDemandReportModel report, string row, string column)
        => report.Cells.Single(x => x.RowKey == row && x.ColumnKey == column);

    [Fact]
    public async Task TheGrid_PutsTheBenchAgainstTheOpenOpenings_ByCellWithTheLicenceAndPreferenceRules()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "Critical Care (ICU)", "Portland, OR", 2);
        Demand(pipeline, "Med/Surg", "Vancouver, WA", 4);
        // Seven ICU nurses holding an NLC licence (home TX) who prefer TX, five Med/Surg nurses with an OR licence who prefer OR.
        Bench(7, "icu", ["ICU"], CompactLicenceName, "TX", ["TX"]);
        Bench(5, "ms", ["Med/Surg"], StateLicenceName, "OR", ["OR"]);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(30);

        Assert.Equal(12, report.BenchCount);
        Assert.Equal(6, report.OpenOpeningCount);
        Assert.False(report.IsSuppressed);
        var icuTexas = Cell(report, "Critical Care (ICU)", "TX");
        Assert.Equal(7, icuTexas.Supply);
        Assert.Equal(0, icuTexas.Demand);
        Assert.Equal(7, icuTexas.Gap);
        Assert.Equal(SupplyDemandBandConstants.StrongSurplus, icuTexas.Band);
        var medSurgWashington = Cell(report, "Med/Surg", "WA");
        Assert.Equal(0, medSurgWashington.Supply);
        Assert.Equal(4, medSurgWashington.Demand);
        Assert.Equal(SupplyDemandBandConstants.StrongUnmet, medSurgWashington.Band);
        Assert.Equal(5, Cell(report, "Med/Surg", "OR").Supply);
        // An NLC licence is valid in every member state, shown as bench coverage even where the person did not say they would go.
        Assert.Equal(7, report.Columns.Single(x => x.Key == "AZ").LicensedSupply);
        Assert.Equal(0, report.Columns.Single(x => x.Key == "AZ").Supply);
    }

    [Fact]
    public async Task StaleAndBusyPeople_AreLeftOutAndCounted()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "ICU", "Portland, OR", 1);
        Bench(5, "ok", ["ICU"], StateLicenceName, "OR", ["OR"]);
        // Confirmed 40 days ago: stale.
        for (var i = 0; i < 2; i++)
        {
            Person($"stale{i}@bench.test");
            Availability($"stale{i}@bench.test", 5, 60, ["ICU"], ["OR"], confirmedAt: Now.AddDays(-40));
            Licence($"stale{i}@bench.test", StateLicenceName, "OR", 300);
        }

        // Busy: an assignment covering the whole window.
        var busy = Person("busy@bench.test");
        Availability("busy@bench.test", 5, 25, ["ICU"], ["OR"]);
        Licence("busy@bench.test", StateLicenceName, "OR", 300);
        Assignment(busy, -20, 60);
        // A cancelled assignment does not block.
        var free = Person("free@bench.test");
        Availability("free@bench.test", 5, 25, ["ICU"], ["OR"]);
        Licence("free@bench.test", StateLicenceName, "OR", 300);
        Assignment(free, -20, 60, AssignmentStatusConstants.Cancelled);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(30);

        Assert.Equal(6, report.BenchCount);
        Assert.Equal(2, report.StaleExcludedCount);
        Assert.Equal(1, report.BusyExcludedCount);
        Assert.Equal(6, Cell(report, "ICU", "OR").Supply);
    }

    [Fact]
    public async Task APersonWithTwoCandidateRecords_IsOnePerson()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "ICU", "Portland, OR", 1);
        Bench(5, "p", ["ICU"], StateLicenceName, "OR", ["OR"]);
        Person("p0@bench.test", "Pat", "Second");
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(30);

        Assert.Equal(5, report.BenchCount);
        Assert.Equal(5, Cell(report, "ICU", "OR").Supply);
    }

    [Fact]
    public async Task APersonWithNoEmail_HasNoAvailabilityAndIsNeverOnTheBench()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "ICU", "Portland, OR", 1);
        using (var context = OpenTenantContext())
        {
            context.Candidate.Add(new TenantEntity.Candidate { FirstName = "No", LastName = "Email" });
            context.SaveChanges();
        }

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(30);

        Assert.Equal(0, report.BenchCount);
        Assert.Equal(1, report.OpenOpeningCount);
    }

    [Fact]
    public async Task AnAvailabilityRowWithNoCandidateRecord_IsSkipped()
    {
        Availability("ghost@bench.test", 5, 60);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(30);

        Assert.Equal(0, report.BenchCount);
        Assert.Equal(0, report.StaleExcludedCount);
    }

    [Fact]
    public async Task AnExpiredLicence_LeavesThePersonInTheUnknownStateColumn()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "Med/Surg", "Portland, OR", 1);
        Bench(5, "exp", ["Med/Surg"], StateLicenceName, "OR", ["OR"]);
        Person("lapsed@bench.test");
        Availability("lapsed@bench.test", 5, 60, ["Med/Surg"], ["OR"]);
        Licence("lapsed@bench.test", StateLicenceName, "OR", -30);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(30);

        Assert.Equal(6, report.BenchCount);
        Assert.Equal(5, Cell(report, "Med/Surg", "OR").Supply);
        var unknown = report.Columns.Single(x => x.Key == DemandRules.UnknownStateKey);
        Assert.True(unknown.SupplyWithheld);
        Assert.Null(unknown.Supply);
    }

    [Fact]
    public async Task ConfidentialJobs_AreLeftOutOfTheDemandForACallerWhoMayNotSeeThem()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "ICU", "Portland, OR", 2);
        Demand(pipeline, "Executive", "Austin, TX", 3, confidential: true);

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var hidden = await BuildService().GetSupplyDemand(30);
        Assert.Equal(2, hidden.OpenOpeningCount);
        Assert.DoesNotContain(hidden.Rows, x => x.Key == "Executive");

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal(5, (await BuildService().GetSupplyDemand(30)).OpenOpeningCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(181)]
    public async Task AHorizonOutsideOneTo180_Is422(int horizon)
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetSupplyDemand(horizon));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(180)]
    public async Task TheEdgesOfTheHorizonRange_Work(int horizon)
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(horizon);

        Assert.Equal(horizon, report.HorizonDays);
        Assert.Equal(Today, report.AsOf);
    }

    [Fact]
    public async Task TheHorizonDecidesWhoIsOnTheBench()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "ICU", "Portland, OR", 1);
        Bench(5, "late", ["ICU"], StateLicenceName, "OR", ["OR"], from: 45, to: 120);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        Assert.Equal(0, (await BuildService().GetSupplyDemand(30)).BenchCount);
        Assert.Equal(5, (await BuildService().GetSupplyDemand(60)).BenchCount);
    }

    [Fact]
    public async Task AnEmptyTenant_IsAnEmptyGrid()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetSupplyDemand(30);

        Assert.Equal(0, report.BenchCount);
        Assert.False(report.IsSuppressed);
        Assert.Empty(report.Rows);
        Assert.Empty(report.Cells);
    }
}
