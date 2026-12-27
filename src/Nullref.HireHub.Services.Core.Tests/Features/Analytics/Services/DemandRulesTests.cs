using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 55d: the pure rules of the demand heat grid (grouping by specialty and state, the Unknown-state column, ordering), without a database.</summary>
public class DemandRulesTests
{
    private static DemandJob J(string? specialty, string? location, int openings = 1) => new(specialty, location, openings);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("specialty,state")]
    [InlineData("state,specialty")]
    [InlineData(" State , SPECIALTY ")]
    public void ParseGroupBy_AcceptsTheDefaultInAnyForm(string? value)
    {
        Assert.Equal("specialty,state", DemandRules.ParseGroupBy(value, out var error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData("specialty")]
    [InlineData("state")]
    [InlineData("specialty,state,facility")]
    [InlineData("specialty,specialty")]
    [InlineData("recruiter")]
    public void ParseGroupBy_RefusesAnythingElse_WithAMessage(string value)
    {
        Assert.Null(DemandRules.ParseGroupBy(value, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Build_CountsOpenOpeningsPerSpecialtyAndState()
    {
        var report = DemandRules.Build(
        [
            J("Med/Surg", "Portland, OR", 3),
            J("Med/Surg", "Portland, OR 97201", 2),
            J("Med/Surg", "Seattle, WA", 1),
            J("Critical Care (ICU)", "Portland, OR", 4),
        ]);

        Assert.Equal(ReportTypeConstants.Snapshot, report.ReportType);
        Assert.Equal("specialty,state", report.GroupBy);
        Assert.Equal(10, report.OpenOpeningCount);
        Assert.Equal(4, report.OpenJobCount);
        Assert.Equal(new[] { "Med/Surg", "Critical Care (ICU)" }, report.Rows.Select(x => x.Key));
        Assert.Equal(new[] { 6, 4 }, report.Rows.Select(x => x.OpenOpenings));
        Assert.Equal(new[] { 3, 1 }, report.Rows.Select(x => x.JobCount));
        Assert.Equal(new[] { "OR", "WA" }, report.Columns.Select(x => x.Key));
        Assert.Equal(new[] { 9, 1 }, report.Columns.Select(x => x.OpenOpenings));

        var cell = report.Cells.Single(x => x.RowKey == "Med/Surg" && x.ColumnKey == "OR");
        Assert.Equal(5, cell.OpenOpenings);
        Assert.Equal(2, cell.JobCount);
        Assert.Equal(3, report.Cells.Count); // empty cells are not listed
        Assert.DoesNotContain(report.Cells, x => x.RowKey == "Critical Care (ICU)" && x.ColumnKey == "WA");
    }

    [Fact]
    public void Build_PutsJobsWithoutARecognisableState_InTheUnknownStateColumn_LastAndNeverGuessed()
    {
        var report = DemandRules.Build(
        [
            J("Med/Surg", "Remote - US", 5),
            J("Med/Surg", null, 1),
            J("Med/Surg", "Portland, Oregon", 1), // a full name is not parsed
            J("Med/Surg", "Boise, ID", 1),
        ]);

        var last = report.Columns[^1];
        Assert.True(last.IsUnknown);
        Assert.Equal("unknown", last.Key);
        Assert.Equal("Unknown state", last.Name);
        Assert.Equal(7, last.OpenOpenings);
        Assert.Equal(3, last.JobCount);
        Assert.Equal(new[] { "ID", "unknown" }, report.Columns.Select(x => x.Key)); // Unknown is last even though it is the biggest
        Assert.Equal(7, report.Cells.Single(x => x.ColumnKey == "unknown").OpenOpenings);
        Assert.DoesNotContain(report.Columns.Take(report.Columns.Count - 1), x => x.IsUnknown);
    }

    [Fact]
    public void Build_PutsJobsWithoutASpecialty_InTheNoSpecialtyRow_Last()
    {
        var report = DemandRules.Build([J(null, "Portland, OR", 9), J("  ", "Portland, OR", 1), J("ICU", "Portland, OR", 2)]);

        Assert.Equal(new[] { "ICU", DemandRules.NoSpecialtyKey }, report.Rows.Select(x => x.Key));
        var none = report.Rows[^1];
        Assert.True(none.IsUnspecified);
        Assert.Equal("No specialty", none.Name);
        Assert.Equal(10, none.OpenOpenings);
        Assert.False(report.Rows[0].IsUnspecified);
    }

    [Fact]
    public void Build_MergesSpecialtiesThatDifferOnlyByCaseOrSpaces_UnderOneSpelling_WhateverTheOrder()
    {
        var a = DemandRules.Build([J("family medicine", "Boise, ID"), J(" Family Medicine ", "Boise, ID"), J("Family medicine", "Boise, ID")]);
        var b = DemandRules.Build([J("Family medicine", "Boise, ID"), J("Family Medicine", "Boise, ID"), J("family medicine", "Boise, ID")]);

        Assert.Single(a.Rows);
        Assert.Equal(3, a.Rows[0].OpenOpenings);
        Assert.Equal(a.Rows[0].Key, b.Rows[0].Key);
        Assert.Equal("Family Medicine", a.Rows[0].Key); // ordinal order: capital letters first
    }

    [Fact]
    public void Build_IgnoresJobsWithNoOpenOpenings()
    {
        var report = DemandRules.Build([J("ICU", "Portland, OR", 0), J("ICU", "Portland, OR", 2)]);

        Assert.Equal(2, report.OpenOpeningCount);
        Assert.Equal(1, report.OpenJobCount);
    }

    [Fact]
    public void Build_OrdersByCountThenName_AndIsEmptyForNoJobs()
    {
        var report = DemandRules.Build([J("B", "Austin, TX", 2), J("A", "Boise, ID", 2), J("C", "Austin, TX", 5)]);

        Assert.Equal(new[] { "C", "A", "B" }, report.Rows.Select(x => x.Key));
        Assert.Equal(new[] { "TX", "ID" }, report.Columns.Select(x => x.Key));

        var empty = DemandRules.Build([]);
        Assert.Equal(0, empty.OpenOpeningCount);
        Assert.Empty(empty.Rows);
        Assert.Empty(empty.Columns);
        Assert.Empty(empty.Cells);
    }
}
