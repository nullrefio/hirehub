using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 66a: the supply-vs-demand grid rules (Decisions 66a-4 to 66a-7), pure. Bench people are built by hand; a bench needs five people or the whole report is suppressed, so most tests add <see cref="Fillers"/>.</summary>
public class SupplyDemandRulesTests
{
    private static readonly DateOnly AsOf = new(2026, 10, 29);

    private static BenchPerson P(string email, string[] specialties, string[] valid, string[]? preferred = null)
        => new(email, Guid.NewGuid(), specialties, valid.ToHashSet(StringComparer.Ordinal), (preferred ?? []).ToHashSet(StringComparer.Ordinal), AsOf);

    /// <summary>Five people nobody asks about (an ID licence, a specialty no job has), so a test with a few people of its own is not suppressed.</summary>
    private static List<BenchPerson> Fillers(string tag = "filler") => Enumerable.Range(0, 5).Select(i => P($"{tag}{i}@x.test", ["Hospice"], ["ID"])).ToList();

    private static List<BenchPerson> Many(int count, string tag, string[] specialties, string[] valid, string[]? preferred = null)
        => Enumerable.Range(0, count).Select(i => P($"{tag}{i}@x.test", specialties, valid, preferred)).ToList();

    private static SupplyDemandReportModel Build(IEnumerable<DemandJob> demand, IEnumerable<BenchPerson> people, int stale = 0, int busy = 0)
        => SupplyDemandRules.Build(demand, new BenchSnapshot(people.ToList(), stale, busy), AsOf, 30, 5);

    private static SupplyDemandCellModel Cell(SupplyDemandReportModel report, string row, string column)
        => report.Cells.Single(x => x.RowKey == row && x.ColumnKey == column);

    private static DemandJob Job(string? specialty, string? location, int openings) => new(specialty, location, openings);

    // ---- who is counted where

    [Fact]
    public void AnNlcHolder_IsCountedOncePerMemberState_AndOnceInTheRowColumnAndGrandTotals()
    {
        var people = Many(6, "nlc", ["ICU"], ["TX", "AZ", "FL"]);

        var report = Build([Job("Critical Care (ICU)", "Portland, OR", 1)], people);

        Assert.Equal(6, report.BenchCount);
        Assert.Equal(6, Cell(report, "Critical Care (ICU)", "TX").Supply);
        Assert.Equal(6, Cell(report, "Critical Care (ICU)", "AZ").Supply);
        Assert.Equal(6, Cell(report, "Critical Care (ICU)", "FL").Supply);
        Assert.Equal(6, report.Rows.Single(x => x.Key == "Critical Care (ICU)").Supply);
        Assert.Equal(6, report.Columns.Single(x => x.Key == "TX").Supply);
    }

    [Fact]
    public void APersonWithTwoSpecialties_IsInBothRows_ButOnceInTheColumnAndTheGrandTotal()
    {
        var people = Many(5, "two", ["ICU", "Med/Surg"], ["TX"]);
        var demand = new[] { Job("Critical Care (ICU)", "Portland, OR", 1), Job("Med/Surg", "Portland, OR", 1) };

        var report = Build(demand, people);

        Assert.Equal(5, report.BenchCount);
        Assert.Equal(5, report.Rows.Single(x => x.Key == "Critical Care (ICU)").Supply);
        Assert.Equal(5, report.Rows.Single(x => x.Key == "Med/Surg").Supply);
        Assert.Equal(5, report.Columns.Single(x => x.Key == "TX").Supply);
        Assert.Equal(5, Cell(report, "Med/Surg", "TX").Supply);
    }

    [Fact]
    public void ICU_LandsInTheCriticalCareDemandRow_NotInARowOfItsOwn()
    {
        var report = Build([Job("Critical Care (ICU)", "Portland, OR", 3)], Many(5, "icu", ["ICU"], ["TX"]));

        Assert.DoesNotContain(report.Rows, x => x.Key == "ICU");
        var row = report.Rows.Single(x => x.Key == "Critical Care (ICU)");
        Assert.False(row.IsSupplyOnly);
        Assert.Equal(5, row.Supply);
        Assert.Equal(3, row.Demand);
    }

    [Fact]
    public void ASpecialtyNoJobHas_GetsASupplyOnlyRow_CaseMerged_AfterTheDemandRows()
    {
        var people = new List<BenchPerson>();
        people.AddRange(Many(3, "a", ["Telemetry"], ["OR"]));
        people.AddRange(Many(2, "b", ["telemetry"], ["OR"]));

        var report = Build([Job("Med/Surg", "Portland, OR", 1)], people);

        Assert.Equal(["Med/Surg", "Telemetry"], report.Rows.Select(x => x.Key));
        var row = report.Rows[1];
        Assert.True(row.IsSupplyOnly);
        Assert.Equal(0, row.Demand);
        Assert.Equal(5, row.Supply);
        Assert.Equal(5, Cell(report, "Telemetry", "OR").Supply);
    }

    [Fact]
    public void NoSpecialty_GoesToTheNoSpecialtyRow_AndIsNotReadAsAGap()
    {
        var report = Build([Job(null, "Portland, OR", 2)], Many(5, "none", [], ["OR"]));

        var row = Assert.Single(report.Rows);
        Assert.Equal(DemandRules.NoSpecialtyKey, row.Key);
        Assert.True(row.IsUnspecified);
        Assert.False(row.IsSupplyOnly);
        var cell = Cell(report, DemandRules.NoSpecialtyKey, "OR");
        Assert.Equal(5, cell.Supply);
        Assert.Equal(3, cell.Gap);
        Assert.Equal(SupplyDemandBandConstants.NotCompared, cell.Band);
    }

    [Fact]
    public void NoSpecialtyWithNoJobDemand_StillGetsItsRow_LastAndSupplyOnly()
    {
        var people = new List<BenchPerson>();
        people.AddRange(Many(5, "n", [], ["OR"]));
        people.AddRange(Many(5, "m", ["Med/Surg"], ["OR"]));

        var report = Build([Job("Med/Surg", "Portland, OR", 1)], people);

        Assert.Equal(["Med/Surg", DemandRules.NoSpecialtyKey], report.Rows.Select(x => x.Key));
        Assert.True(report.Rows[1].IsSupplyOnly);
        Assert.True(report.Rows[1].IsUnspecified);
    }

    [Fact]
    public void NoValidLicence_GoesToTheUnknownStateColumn_LastAndNotCompared()
    {
        var people = Many(5, "unlic", ["Med/Surg"], []);

        var report = Build([Job("Med/Surg", "Portland, OR", 2)], people);

        Assert.Equal(["OR", DemandRules.UnknownStateKey], report.Columns.Select(x => x.Key));
        var column = report.Columns[1];
        Assert.True(column.IsUnknown);
        Assert.Equal(5, column.Supply);
        Assert.Null(column.LicensedSupply);
        Assert.Equal(SupplyDemandBandConstants.NotCompared, Cell(report, "Med/Surg", DemandRules.UnknownStateKey).Band);
        Assert.Equal(0, Cell(report, "Med/Surg", "OR").Supply);
    }

    [Fact]
    public void LicensedOutsideTheirPreferences_IsCountedOutside_NotInTheGrid_ButInLicensedSupply()
    {
        var people = new List<BenchPerson>();
        people.AddRange(Many(5, "pref", ["ICU"], ["TX", "OR"], ["TX"]));
        people.AddRange(Many(2, "out", ["ICU"], ["OR"], ["TX"]));

        var report = Build([Job("Critical Care (ICU)", "Portland, OR", 4)], people);

        Assert.Equal(7, report.BenchCount);
        Assert.Equal(2, report.OutsidePreferenceCount);
        Assert.Equal(0, Cell(report, "Critical Care (ICU)", "OR").Supply);
        var oregon = report.Columns.Single(x => x.Key == "OR");
        Assert.Equal(0, oregon.Supply);
        Assert.Equal(7, oregon.LicensedSupply);
        Assert.Equal(5, report.Columns.Single(x => x.Key == "TX").Supply);
        Assert.Equal(5, report.Rows.Single(x => x.Key == "Critical Care (ICU)").Supply);
    }

    [Fact]
    public void PreferredStatesThatAreNotStates_AreNotARestriction()
    {
        // The engine drops entries like "NLC" before they reach the rules: an empty preference set means no restriction.
        var report = Build([Job("Critical Care (ICU)", "Portland, OR", 1)], Many(5, "nlcpref", ["ICU"], ["TX", "AZ"], []));

        Assert.Equal(0, report.OutsidePreferenceCount);
        Assert.Equal(5, Cell(report, "Critical Care (ICU)", "AZ").Supply);
    }

    // ---- small N

    [Fact]
    public void SupplyOfOneToFour_IsWithheld_WithItsGapRatioAndBand_ButZeroIsNot()
    {
        var people = new List<BenchPerson>();
        people.AddRange(Many(4, "few", ["Med/Surg"], ["OR"]));
        people.AddRange(Fillers());
        var demand = new[] { Job("Med/Surg", "Portland, OR", 2), Job("Med/Surg", "Vancouver, WA", 4) };

        var report = Build(demand, people);

        var withheld = Cell(report, "Med/Surg", "OR");
        Assert.True(withheld.SupplyWithheld);
        Assert.Null(withheld.Supply);
        Assert.Null(withheld.Gap);
        Assert.Null(withheld.GapRatio);
        Assert.Equal(SupplyDemandBandConstants.Withheld, withheld.Band);
        Assert.Equal(2, withheld.Demand);

        var none = Cell(report, "Med/Surg", "WA");
        Assert.False(none.SupplyWithheld);
        Assert.Equal(0, none.Supply);
        Assert.Equal(-4, none.Gap);
        Assert.Equal(-1m, none.GapRatio);
        Assert.Equal(SupplyDemandBandConstants.StrongUnmet, none.Band);

        var row = report.Rows.Single(x => x.Key == "Med/Surg");
        Assert.True(row.SupplyWithheld);
        Assert.Null(row.Supply);
        var column = report.Columns.Single(x => x.Key == "OR");
        Assert.True(column.SupplyWithheld);
        Assert.True(column.LicensedSupplyWithheld);
        Assert.Null(column.LicensedSupply);
    }

    [Fact]
    public void ExactlyFivePeople_IsShown()
    {
        var report = Build([Job("Med/Surg", "Portland, OR", 2)], Many(5, "five", ["Med/Surg"], ["OR"]));

        var cell = Cell(report, "Med/Surg", "OR");
        Assert.False(cell.SupplyWithheld);
        Assert.Equal(5, cell.Supply);
        Assert.Equal(3, cell.Gap);
    }

    [Fact]
    public void ABenchOfFewerThanFive_SuppressesEverySupplyFigure_AndAddsNoSupplyOnlyRows()
    {
        var people = Many(3, "tiny", ["Telemetry"], ["OR"]);

        var report = Build([Job("Med/Surg", "Portland, OR", 2)], people, stale: 1, busy: 1);

        Assert.True(report.IsSuppressed);
        Assert.Null(report.BenchCount);
        Assert.Equal(0, report.OutsidePreferenceCount);
        Assert.Equal(1, report.StaleExcludedCount);
        Assert.Equal(1, report.BusyExcludedCount);
        Assert.Equal(2, report.OpenOpeningCount);
        Assert.Equal(["Med/Surg"], report.Rows.Select(x => x.Key));
        Assert.All(report.Rows, x => Assert.Null(x.Supply));
        Assert.All(report.Columns, x => Assert.Null(x.Supply));
        var cell = Assert.Single(report.Cells);
        Assert.Equal(2, cell.Demand);
        Assert.Null(cell.Supply);
        Assert.Equal(SupplyDemandBandConstants.Withheld, cell.Band);
    }

    [Fact]
    public void AnEmptyBench_IsNotSuppressed_AndEveryOpenCellIsStrongUnmet()
    {
        var report = Build([Job("Med/Surg", "Portland, OR", 2)], []);

        Assert.False(report.IsSuppressed);
        Assert.Equal(0, report.BenchCount);
        var cell = Assert.Single(report.Cells);
        Assert.Equal(0, cell.Supply);
        Assert.Equal(-2, cell.Gap);
        Assert.Equal(SupplyDemandBandConstants.StrongUnmet, cell.Band);
    }

    [Fact]
    public void TheReportCarriesTheContext()
    {
        var report = SupplyDemandRules.Build([], new BenchSnapshot([], 2, 3), AsOf, 60, 5);

        Assert.Equal(ReportTypeConstants.Snapshot, report.ReportType);
        Assert.Equal(AsOf, report.AsOf);
        Assert.Equal(60, report.HorizonDays);
        Assert.Equal(5, report.MinimumSampleSize);
        Assert.Equal(30, report.AvailabilityStaleAfterDays);
        Assert.Equal(2, report.StaleExcludedCount);
        Assert.Equal(3, report.BusyExcludedCount);
        Assert.Empty(report.Cells);
    }

    // ---- bands

    [Theory]
    [InlineData(4, 4, SupplyDemandBandConstants.Balanced)]
    [InlineData(7, 0, SupplyDemandBandConstants.StrongSurplus)]
    [InlineData(3, 2, SupplyDemandBandConstants.Surplus)]       // gap 1 of 3: 0.333
    [InlineData(4, 2, SupplyDemandBandConstants.StrongSurplus)] // gap 2 of 4: exactly 0.5
    [InlineData(5, 4, SupplyDemandBandConstants.Surplus)]
    [InlineData(3, 4, SupplyDemandBandConstants.Unmet)]         // -0.25
    [InlineData(2, 4, SupplyDemandBandConstants.StrongUnmet)]   // exactly -0.5
    [InlineData(0, 3, SupplyDemandBandConstants.StrongUnmet)]
    public void Band_CutsTheRatioAtHalf(int supply, int demand, SupplyDemandBandConstants expected)
    {
        Assert.Equal(expected, SupplyDemandRules.Band(supply, demand, catchAll: false));
    }

    [Fact]
    public void Band_ACatchAllIsNeverReadAsAGap()
    {
        Assert.Equal(SupplyDemandBandConstants.NotCompared, SupplyDemandRules.Band(9, 0, catchAll: true));
        Assert.Equal(SupplyDemandBandConstants.NotCompared, SupplyDemandRules.Band(0, 9, catchAll: true));
    }

    [Theory]
    [InlineData(7, 0, 1.0)]
    [InlineData(0, 4, -1.0)]
    [InlineData(1, 3, -0.667)]
    [InlineData(4, 4, 0.0)]
    [InlineData(0, 0, 0.0)]
    public void Ratio_IsTheGapOverTheLargerNumber_InThreeDecimals(int supply, int demand, double expected)
    {
        Assert.Equal((decimal)expected, SupplyDemandRules.Ratio(supply, demand));
    }

    // ---- order

    [Fact]
    public void Order_RowsAndColumnsByPeoplePlusOpenings_SupplyOnlyAfterDemandRows_CatchAllsLast()
    {
        var people = new List<BenchPerson>();
        people.AddRange(Many(6, "med", ["Med/Surg"], ["OR"]));
        people.AddRange(Many(5, "tele", ["Telemetry"], ["WA"]));
        people.AddRange(Many(5, "nolic", [], []));
        var demand = new[] { Job("ICU", "Portland, OR", 1), Job("Med/Surg", "Portland, OR", 1), Job("Med/Surg", "Boise, ID", 1), Job(null, "Remote - US", 1) };

        var report = Build(demand, people);

        // Med/Surg 1+1 openings + 6 people = 8; ICU 1; Telemetry (supply only) 5; No specialty last.
        Assert.Equal(["Med/Surg", "ICU", "Telemetry", DemandRules.NoSpecialtyKey], report.Rows.Select(x => x.Key));
        // OR 6 people + 1; WA 5; ID 1 opening; Unknown last.
        Assert.Equal(["OR", "WA", "ID", DemandRules.UnknownStateKey], report.Columns.Select(x => x.Key));
        Assert.Equal(report.Cells.OrderBy(x => report.Rows.FindIndex(r => r.Key == x.RowKey)).ThenBy(x => report.Columns.FindIndex(c => c.Key == x.ColumnKey)).Select(x => (x.RowKey, x.ColumnKey)),
            report.Cells.Select(x => (x.RowKey, x.ColumnKey)));
    }

    [Fact]
    public void ACellIsListedOnlyWithSupplyOrDemand()
    {
        var report = Build([Job("Med/Surg", "Portland, OR", 1), Job("Med/Surg", "Seattle, WA", 1)], Many(5, "p", ["Med/Surg"], ["OR"]));

        Assert.Equal(["OR", "WA"], report.Cells.Select(x => x.ColumnKey));
        Assert.Equal(0, report.Cells.Single(x => x.ColumnKey == "WA").Supply);
    }
}
