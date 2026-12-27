using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 65a: speed to submit, pure. The first submittal at or after the anchor counts (an earlier one is ignored); an anchor with none is awaiting and not in the median; a median under five samples is withheld.</summary>
public class SpeedToSubmitRulesTests
{
    private static readonly DateTime Start = new(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);
    private static DateTime At(double days) => Start.AddDays(days);

    private static Dictionary<Guid, List<(DateTime At, Guid TicketId)>> Submittals(Guid job, params (double Day, Guid Ticket)[] rows)
        => new() { [job] = rows.Select(x => (At(x.Day), x.Ticket)).OrderBy(x => x.Item1).ToList() };

    [Fact]
    public void Pair_TakesTheFirstSubmittalAtOrAfterTheAnchor_AndIgnoresAnEarlierOne()
    {
        var job = Guid.NewGuid();
        var early = Guid.NewGuid();
        var late = Guid.NewGuid();
        var samples = SpeedToSubmitRules.Pair([new SpeedAnchor(job, null, At(10))], Submittals(job, (3, early), (12, late), (20, early)));

        var sample = Assert.Single(samples);
        Assert.Equal(At(12), sample.FirstSubmittedAt);
        Assert.Equal(late, sample.FirstTicketId);
        Assert.Equal(2d, sample.Days);
    }

    [Fact]
    public void Pair_ASubmittalAtTheExactAnchorInstant_IsZeroDays()
    {
        var job = Guid.NewGuid();
        var sample = Assert.Single(SpeedToSubmitRules.Pair([new SpeedAnchor(job, null, At(4))], Submittals(job, (4, Guid.NewGuid()))));

        Assert.Equal(0d, sample.Days);
    }

    [Fact]
    public void Pair_AnAnchorWithNoSubmittal_IsAwaiting_AndAJobWithNoRowsToo()
    {
        var job = Guid.NewGuid();
        var samples = SpeedToSubmitRules.Pair([new SpeedAnchor(job, null, At(10)), new SpeedAnchor(Guid.NewGuid(), null, At(1))], Submittals(job, (3, Guid.NewGuid())));

        Assert.All(samples, x => Assert.Null(x.FirstSubmittedAt));
        Assert.All(samples, x => Assert.Null(x.Days));
    }

    [Fact]
    public void Pair_TwoOpeningsOfOneJob_AreTwoSamples()
    {
        var job = Guid.NewGuid();
        var samples = SpeedToSubmitRules.Pair([new SpeedAnchor(job, null, At(1)), new SpeedAnchor(job, null, At(5))], Submittals(job, (6, Guid.NewGuid())));

        Assert.Equal([5d, 1d], samples.Select(x => x.Days));
    }

    [Fact]
    public void Summarise_IsTheMedian_OfSamplesWithASubmittal_AndCountsTheAwaitingApart()
    {
        var job = Guid.NewGuid();
        var anchors = Enumerable.Range(0, 6).Select(i => new SpeedAnchor(job, null, At(i * 10))).ToList();
        // Days 1, 2, 3, 4, 5 for the first five anchors; the sixth has no submittal after it.
        var byJob = Submittals(job, (1, Guid.NewGuid()), (12, Guid.NewGuid()), (23, Guid.NewGuid()), (34, Guid.NewGuid()), (45, Guid.NewGuid()));

        var (median, count, awaiting) = SpeedToSubmitRules.Summarise(SpeedToSubmitRules.Pair(anchors, byJob));

        Assert.Equal(3d, median);
        Assert.Equal(5, count);
        Assert.Equal(1, awaiting);
    }

    [Fact]
    public void Summarise_AnEvenCount_AveragesTheMiddleTwo_AndRoundsToOneDecimal()
    {
        var samples = new[] { 1d, 2d, 4d, 8.5d, 9d, 10d }.Select(d => new SpeedSample(Guid.NewGuid(), null, At(0), At(d), Guid.NewGuid())).ToList();

        var (median, count, _) = SpeedToSubmitRules.Summarise(samples);

        Assert.Equal(6.3d, median); // (4 + 8.5) / 2 = 6.25
        Assert.Equal(6, count);
    }

    [Fact]
    public void Summarise_FewerThanFiveSamples_WithholdsTheMedian_ButKeepsN()
    {
        var samples = new[] { 1d, 2d, 3d, 4d }.Select(d => new SpeedSample(Guid.NewGuid(), null, At(0), At(d), null)).ToList();

        var (median, count, awaiting) = SpeedToSubmitRules.Summarise(samples);

        Assert.Null(median);
        Assert.Equal(4, count);
        Assert.Equal(0, awaiting);
    }
}
