using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 63a: the pure rules of the cross-tab (dimension parsing, values, order, folding, small-N). No database.</summary>
public class CrossTabRulesTests
{
    private static readonly DateOnly From = new(2026, 3, 1);
    private static readonly DateOnly To = new(2026, 3, 31);

    private static CrossTabTicket T(string? specialty, string? location)
        => new(CrossTabRules.SpecialtyValue(specialty), CrossTabRules.StateValue(location));

    private static List<CrossTabTicket> Many(int count, string? specialty, string? location) => Enumerable.Range(0, count).Select(_ => T(specialty, location)).ToList();

    private static CrossTabReportModel Build(IReadOnlyList<CrossTabTicket> tickets, int minimum = 5)
        => CrossTabRules.Build(tickets, CrossTabRules.Specialty, CrossTabRules.State, From, To, minimum);

    // ------------------------------------------------------------------------------------ groupBy

    [Theory]
    [InlineData(null, "specialty", "state")]
    [InlineData("", "specialty", "state")]
    [InlineData("recruiter,stage", "recruiter", "stage")]
    [InlineData(" Stage , SOURCE ", "stage", "source")]
    [InlineData("state,specialty", "state", "specialty")]
    public void GroupBy_IsRowsThenColumns_AnyCase_AndEmptyIsSpecialtyByState(string? groupBy, string row, string column)
    {
        Assert.True(CrossTabRules.TryParseGroupBy(groupBy, out var r, out var c, out var error));
        Assert.Equal((row, column), (r, c));
        Assert.Null(error);
    }

    [Theory]
    [InlineData("specialty")]
    [InlineData("specialty,specialty")]
    [InlineData("specialty,state,stage")]
    [InlineData("specialty,age")]
    [InlineData("gender,state")]
    public void GroupBy_WithOneDimension_TheSameTwice_AnUnknownOne_OrDemographics_IsRefused(string groupBy)
    {
        Assert.False(CrossTabRules.TryParseGroupBy(groupBy, out _, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Dimensions_AreTheSevenOfThePlan_AndNoDemographic()
        => Assert.Equal(["specialty", "state", "facility", "client", "recruiter", "stage", "source"], CrossTabRules.Dimensions.Select(x => x.Key));

    // ------------------------------------------------------------------------------------ values

    [Fact]
    public void Values_HaveACatchAllForWhatIsMissing_AndMergeSpellingsThatDifferByCase()
    {
        Assert.True(CrossTabRules.SpecialtyValue(" ").IsCatchAll);
        Assert.Equal("No specialty", CrossTabRules.SpecialtyValue(null).Name);
        Assert.Equal(CrossTabRules.SpecialtyValue("ICU").Key, CrossTabRules.SpecialtyValue(" icu ").Key);
        Assert.Equal(("OR", false), (CrossTabRules.StateValue("Portland, OR 97201").Key, CrossTabRules.StateValue("Portland, OR 97201").IsCatchAll));
        Assert.Equal(("Unknown state", true), (CrossTabRules.StateValue("Remote - US").Name, CrossTabRules.StateValue("Remote - US").IsCatchAll));
        Assert.Equal("No client", CrossTabRules.ClientValue(null, null).Name);
        Assert.Equal("Unassigned", CrossTabRules.RecruiterValue(null, null).Name);
        Assert.Equal("Unknown user", CrossTabRules.RecruiterValue(Guid.NewGuid(), " ").Name);
        Assert.Equal("Manual (recruiter-added)", CrossTabRules.SourceValue(null, null, null).Name);
        Assert.Equal("Career Site", CrossTabRules.SourceValue(null, null, "Career Site").Name);
    }

    [Fact]
    public void Facility_UsesTheRecordWhenThereIsOne_ElseTheText_ElseNone()
    {
        var id = Guid.NewGuid();
        Assert.Equal(("Mercy North", false), (CrossTabRules.FacilityValue(id, "Mercy North", "mercy n.").Name, CrossTabRules.FacilityValue(id, "Mercy North", "x").IsCatchAll));
        Assert.Equal("Mercy N.", CrossTabRules.FacilityValue(null, null, "Mercy N.").Name);
        Assert.Equal("No facility", CrossTabRules.FacilityValue(null, null, null).Name);
    }

    // ------------------------------------------------------------------------------------ the table

    [Fact]
    public void Build_CountsEachPair_WithTotals_BiggestFirst_AndCatchAllsLast()
    {
        var tickets = new List<CrossTabTicket>();
        tickets.AddRange(Many(6, "ICU", "Austin, TX"));
        tickets.AddRange(Many(5, "ICU", "Portland, OR"));
        tickets.AddRange(Many(9, "ER", "Austin, TX"));
        tickets.AddRange(Many(5, null, "Remote"));
        tickets.AddRange(Many(5, "ER", "Remote"));

        var report = Build(tickets);

        Assert.False(report.IsSuppressed);
        Assert.Equal(30, report.TicketCount);
        Assert.Equal(["ER", "ICU", "No specialty"], report.Rows.Select(x => x.Name));
        Assert.Equal([14, 11, 5], report.Rows.Select(x => x.Total));
        Assert.Equal(["TX", "OR", "Unknown state"], report.Columns.Select(x => x.Name));
        Assert.True(report.Columns[^1].IsCatchAll);
        Assert.Equal(30, report.Columns.Sum(x => x.Total));
        Assert.Equal(30, report.Rows.Sum(x => x.Total));
        Assert.Equal(9, report.Cells.Single(x => x.RowKey == "er" && x.ColumnKey == "TX").Count);
        Assert.DoesNotContain(report.Cells, x => x.RowKey == "icu" && x.ColumnKey == "unknown");
        Assert.All(report.Cells, x => Assert.False(x.IsSuppressed));
        Assert.Equal(0, report.WithheldCellCount);
    }

    [Fact]
    public void Build_WithholdsACellUnderTheMinimum_ButKeepsItsRowAndColumnTotalsWhenTheyAreBigEnough()
    {
        var tickets = new List<CrossTabTicket>();
        tickets.AddRange(Many(7, "ICU", "Austin, TX"));
        tickets.AddRange(Many(2, "ICU", "Portland, OR"));
        tickets.AddRange(Many(6, "ER", "Portland, OR"));

        var report = Build(tickets);

        var small = report.Cells.Single(x => x.RowKey == "icu" && x.ColumnKey == "OR");
        Assert.True(small.IsSuppressed);
        Assert.Null(small.Count);
        Assert.Equal(1, report.WithheldCellCount);
        Assert.Equal(9, report.Rows.Single(x => x.Name == "ICU").Total);
        Assert.Equal(8, report.Columns.Single(x => x.Name == "OR").Total);
    }

    [Fact]
    public void Build_WithholdsATotalUnderTheMinimum()
    {
        var tickets = new List<CrossTabTicket>();
        tickets.AddRange(Many(8, "ICU", "Austin, TX"));
        tickets.AddRange(Many(3, "ER", "Austin, TX"));

        var report = Build(tickets);

        var er = report.Rows.Single(x => x.Name == "ER");
        Assert.True(er.IsSuppressed);
        Assert.Null(er.Total);
        Assert.Equal(11, report.Columns.Single().Total);
    }

    [Fact]
    public void Build_WithFewerTicketsThanTheMinimumInAll_IsReducedToItsN()
    {
        var report = Build(Many(4, "ICU", "Austin, TX"));

        Assert.True(report.IsSuppressed);
        Assert.Equal(4, report.TicketCount);
        Assert.Empty(report.Rows);
        Assert.Empty(report.Columns);
        Assert.Empty(report.Cells);
        Assert.Equal(5, report.MinimumSampleSize);
    }

    [Fact]
    public void Build_FoldsTheSmallestNamedValuesIntoOther_WhenThereAreMoreThanTheMax()
    {
        var tickets = new List<CrossTabTicket>();
        for (var i = 0; i < CrossTabRules.MaxHeaders + 5; i++)
        {
            tickets.AddRange(Many(6, $"Spec {i:00}", "Austin, TX"));
        }

        tickets.AddRange(Many(5, null, "Austin, TX"));
        var report = Build(tickets);

        Assert.Equal(CrossTabRules.MaxHeaders + 1, report.Rows.Count);
        Assert.Equal("Other (6 more)", report.Rows[^2].Name);
        Assert.True(report.Rows[^2].IsCatchAll);
        Assert.Equal(36, report.Rows[^2].Total);
        Assert.Equal("No specialty", report.Rows[^1].Name);
        Assert.Equal(tickets.Count, report.Rows.Sum(x => x.Total));
        Assert.Equal(36, report.Cells.Single(x => x.RowKey == CrossTabRules.OtherKey).Count);
    }

    [Fact]
    public void Build_PicksTheSameSpelling_NoMatterTheOrder()
    {
        var a = Build([.. Many(3, "Icu", "TX"), .. Many(3, "ICU", "TX")]);
        var b = Build([.. Many(3, "ICU", "TX"), .. Many(3, "Icu", "TX")]);

        Assert.Equal("ICU", a.Rows.Single().Name);
        Assert.Equal(a.Rows.Single().Name, b.Rows.Single().Name);
        Assert.Equal(6, a.Rows.Single().Total);
    }

    [Fact]
    public void Build_ListsEveryDimension_AndSaysWhichTwoWereAsked()
    {
        var report = CrossTabRules.Build(Many(5, "ICU", "TX"), "recruiter", "stage", From, To, 5);

        Assert.Equal(("recruiter", "stage"), (report.RowDimension, report.ColumnDimension));
        Assert.Equal(7, report.Dimensions.Count);
        Assert.Equal(ReportTypeConstants.Cohort, report.ReportType);
        Assert.Equal(CrossTabRules.MaxHeaders, report.MaxHeaders);
    }
}
