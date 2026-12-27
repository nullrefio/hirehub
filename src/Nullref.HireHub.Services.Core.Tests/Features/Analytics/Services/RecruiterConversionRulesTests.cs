using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 55b: the pure rules of the recruiter conversion leaderboard (attribution at a moment, ratio, small-N, ordering), without a database.</summary>
public class RecruiterConversionRulesTests
{
    private static readonly DateTime T0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Ann = Guid.NewGuid();
    private static readonly Guid Ben = Guid.NewGuid();
    private static readonly Guid Cy = Guid.NewGuid();

    private static RecruiterSpan Span(Guid? user, int fromDay, int? toDay = null) => new(user, T0.AddDays(fromDay), toDay is { } to ? T0.AddDays(to) : null);

    [Fact]
    public void Attribute_PicksTheRowThatCoversTheMoment_StartInclusiveEndExclusive()
    {
        RecruiterSpan[] history = [Span(Ann, 0, 5), Span(Ben, 5)];

        Assert.Equal(Ann, RecruiterConversionRules.Attribute(T0.AddDays(5).AddTicks(-1), history, null, null));
        Assert.Equal(Ben, RecruiterConversionRules.Attribute(T0.AddDays(5), history, null, null));
        Assert.Equal(Ann, RecruiterConversionRules.Attribute(T0, history, null, null));
        Assert.Equal(Ben, RecruiterConversionRules.Attribute(T0.AddDays(500), history, null, null));
    }

    [Fact]
    public void Attribute_HistoryBeatsTheTicketAssigneeAndTheJobsCurrentRecruiter()
        => Assert.Equal(Ann, RecruiterConversionRules.Attribute(T0.AddDays(1), [Span(Ann, 0)], Ben, Cy));

    [Fact]
    public void Attribute_WithNoCoveringRow_FallsBackToTheAssignee_ThenTheJobsRecruiter_ThenNobody()
    {
        RecruiterSpan[] later = [Span(Ann, 10)];

        // A moment before the first row, and an empty history: both have no covering row.
        Assert.Equal(Ben, RecruiterConversionRules.Attribute(T0, later, Ben, Cy));
        Assert.Equal(Cy, RecruiterConversionRules.Attribute(T0, later, null, Cy));
        Assert.Equal(Ben, RecruiterConversionRules.Attribute(T0, [], Ben, Cy));
        Assert.Null(RecruiterConversionRules.Attribute(T0, [], null, null));
    }

    [Fact]
    public void Attribute_ACoveringRowWithoutARecruiter_FallsBack()
    {
        RecruiterSpan[] history = [Span(null, 0)];

        Assert.Equal(Ben, RecruiterConversionRules.Attribute(T0.AddDays(1), history, Ben, Cy));
        Assert.Null(RecruiterConversionRules.Attribute(T0.AddDays(1), history, null, null));
    }

    [Fact]
    public void Attribute_OverlappingRows_TheLatestStartWins()
        => Assert.Equal(Ben, RecruiterConversionRules.Attribute(T0.AddDays(6), [Span(Ann, 0), Span(Ben, 5)], null, null));

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(5, 1, 0.2)]
    [InlineData(3, 2, 0.667)]
    [InlineData(4, 5, 1.25)]
    public void Ratio_IsRoundedToThreePlaces_AndNullWithoutADenominator(int whole, int part, double? expected)
    {
        var ratio = RecruiterConversionRules.Ratio(part, whole);

        if (expected is null)
            Assert.Null(ratio);
        else
            Assert.Equal((decimal)expected.Value, ratio);
    }

    private static List<StepEntry> Entries(Guid? who, int submittals, int interviews = 0, int offers = 0, int starts = 0)
    {
        var list = new List<StepEntry>();
        list.AddRange(Enumerable.Range(0, submittals).Select(_ => new StepEntry(DeskMetricConstants.Submittals, T0, who)));
        list.AddRange(Enumerable.Range(0, interviews).Select(_ => new StepEntry(DeskMetricConstants.Interviews, T0, who)));
        list.AddRange(Enumerable.Range(0, offers).Select(_ => new StepEntry(DeskMetricConstants.Offers, T0, who)));
        list.AddRange(Enumerable.Range(0, starts).Select(_ => new StepEntry(DeskMetricConstants.Starts, T0, who)));
        return list;
    }

    private static readonly Dictionary<Guid, string> Names = new() { [Ann] = "Ann", [Ben] = "Ben", [Cy] = "Cy" };

    [Fact]
    public void Summarise_FillsRatiosAndPlacements_AndWithholdsThemBelowTheMinimum()
    {
        var rows = RecruiterConversionRules.Summarise([.. Entries(Ann, 10, 4, 2, 1), .. Entries(Ben, 4, 4, 4, 4)], Names);

        var ann = rows.Single(x => x.Name == "Ann");
        Assert.Equal(new[] { 10, 4, 2, 1 }, ann.StepCounts);
        Assert.Equal(1, ann.PlacementCount);
        Assert.Equal(0.4m, ann.SubmitToInterviewRatio);

        var ben = rows.Single(x => x.Name == "Ben");
        Assert.True(ben.IsSuppressed);
        Assert.Equal(4, ben.SubmittalCount);
        Assert.Empty(ben.StepCounts);
        Assert.Null(ben.PlacementCount);
        Assert.Null(ben.SubmitToInterviewRatio);
    }

    [Fact]
    public void Summarise_UnknownRecruiterId_GetsAPlaceholderName_AndNobodyBecomesUnassigned()
    {
        var rows = RecruiterConversionRules.Summarise([.. Entries(Guid.NewGuid(), 5), .. Entries(null, 5)], Names);

        Assert.Equal("Unknown user", rows[0].Name);
        Assert.False(rows[0].IsUnassigned);
        Assert.True(rows[1].IsUnassigned);
        Assert.Equal("Unassigned", rows[1].Name);
        Assert.Null(rows[1].RecruiterUserId);
    }

    [Fact]
    public void Summarise_SortsByStartsThenOffersThenInterviewsThenSubmittalsThenName_SuppressedAfter_UnassignedLast()
    {
        var rows = RecruiterConversionRules.Summarise(
        [
            .. Entries(Ann, 5, 1, 1, 1),
            .. Entries(Ben, 5, 3, 2, 1),
            .. Entries(Cy, 9, 2, 0, 3),
            .. Entries(Guid.Empty, 2, 2, 2, 2), // suppressed
            .. Entries(null, 20, 20, 20, 20),
        ], Names);

        Assert.Equal(new[] { "Cy", "Ben", "Ann", "Unknown user", "Unassigned" }, rows.Select(x => x.Name));
    }

    [Fact]
    public void Summarise_EqualTotals_AreOrderedByNameWithoutRegardToCase()
    {
        var rows = RecruiterConversionRules.Summarise([.. Entries(Ben, 5), .. Entries(Ann, 5)], new Dictionary<Guid, string> { [Ann] = "ann", [Ben] = "Ben" });

        Assert.Equal(new[] { "ann", "Ben" }, rows.Select(x => x.Name));
    }

    [Fact]
    public void Summarise_NoEntries_NoRows()
        => Assert.Empty(RecruiterConversionRules.Summarise([], Names));
}
