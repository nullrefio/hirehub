using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 65a: the pure rules of the client scorecard, without a database. The range is the 28 days from <see cref="From"/> (2026-03-02) to <see cref="To"/>; every instant is written as a day offset from <see cref="From"/>.
/// </summary>
public class ClientScorecardRulesTests
{
    private static readonly DateOnly From = new(2026, 3, 2);
    private static readonly DateOnly To = From.AddDays(27);
    private static readonly DateOnly Today = new(2026, 10, 29);
    private static readonly Guid Cedar = Guid.NewGuid();
    private static readonly Guid Gorge = Guid.NewGuid();

    private static DateTime At(double day) => From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(day);

    private static ScorecardSubmittal Sub(Guid? client, double sentDay, double? answeredAfterDays = null, SubmittalStatusConstants? status = null)
        => new(Guid.NewGuid(), Guid.NewGuid(), client, At(sentDay), answeredAfterDays is { } d ? At(sentDay + d) : null,
            status ?? (answeredAfterDays == null ? SubmittalStatusConstants.Sent : SubmittalStatusConstants.ClientReviewing));

    private static ScorecardFacts Facts(
        IEnumerable<ScorecardSubmittal>? submittals = null, IEnumerable<ScorecardTicket>? tickets = null, IEnumerable<ScorecardStart>? starts = null, IEnumerable<ScorecardClose>? closes = null,
        IEnumerable<SpeedSample>? speed = null, IEnumerable<EndedAssignment>? endings = null, IEnumerable<SpreadSource>? money = null, bool withMoney = false,
        Dictionary<Guid, List<Guid>>? byStartedTicket = null, Dictionary<Guid, int>? heads = null)
        => new(submittals?.ToList() ?? [], tickets?.ToList() ?? [], starts?.ToList() ?? [], closes?.ToList() ?? [], speed?.ToList() ?? [], endings?.ToList() ?? [],
            withMoney ? money?.ToList() ?? [] : null, byStartedTicket ?? [], heads ?? [], heads?.Values.Sum() ?? 0);

    private static ClientScorecardModel Client(ScorecardFacts facts, Guid? id, DateOnly? from = null, DateOnly? to = null)
        => ClientScorecardRules.Build(facts, id, false, "Client", true, from ?? From, to ?? To, Today);

    private static ClientScorecardModel Agency(ScorecardFacts facts) => ClientScorecardRules.Build(facts, null, true, "Agency", true, From, To, Today);

    private static ClientScorecardFigureModel Figure(ClientScorecardModel row, ClientScorecardFigureConstants figure) => row.Figures.Single(x => x.Figure == figure);

    private static ScorecardTicket Cohort(Guid? client, double submittedDay, double? interviewDay = null, bool asked = false, double? startDay = null)
        => new(Guid.NewGuid(), client, At(submittedDay), interviewDay is { } i ? At(i) : null, asked, startDay is { } s ? At(s) : null);

    // ---- shape

    [Fact]
    public void Build_AlwaysReturnsTheTenFigures_InEnumOrder_WithTheirTexts()
    {
        var row = Client(Facts(), Cedar);

        Assert.Equal(Enum.GetValues<ClientScorecardFigureConstants>(), row.Figures.Select(x => x.Figure));
        Assert.All(row.Figures, x => Assert.False(string.IsNullOrWhiteSpace(x.Name)));
        Assert.All(row.Figures, x => Assert.False(string.IsNullOrWhiteSpace(x.Description)));
        Assert.Equal([ClientScorecardFigureConstants.ResponseDays, ClientScorecardFigureConstants.SpeedToSubmitDays, ClientScorecardFigureConstants.SubmittalsPerStart], row.Figures.Where(x => !x.HigherIsBetter).Select(x => x.Figure));
        Assert.Equal([ClientScorecardFigureConstants.GpPerHour, ClientScorecardFigureConstants.TotalGp, ClientScorecardFigureConstants.GpPerStart], row.Figures.Where(x => x.IsMoney).Select(x => x.Figure));
    }

    // ---- client response time

    [Fact]
    public void ResponseDays_IsTheMedian_AnEvenCountAveragesTheMiddleTwo()
    {
        var facts = Facts(submittals: new[] { 1d, 2d, 3d, 4d, 5d, 6d }.Select((d, i) => Sub(Cedar, i, d)));

        var figure = Figure(Client(facts, Cedar), ClientScorecardFigureConstants.ResponseDays);

        Assert.Equal(3.5m, figure.Value);
        Assert.Equal(6, figure.SampleSize);
        Assert.False(figure.IsSuppressed);
    }

    [Fact]
    public void ResponseDays_ClientReviewingCountsAsAnswered_AStillSentOneIsUnansweredNotInTheMedian_AWithdrawnWithoutAnAnswerIsInNeither()
    {
        var submittals = new List<ScorecardSubmittal> { Sub(Cedar, 0, 1), Sub(Cedar, 1, 1), Sub(Cedar, 2, 1), Sub(Cedar, 3, 1), Sub(Cedar, 4, 3) };
        submittals.Add(Sub(Cedar, 5));                                                  // still Sent
        submittals.Add(Sub(Cedar, 6));                                                  // still Sent
        submittals.Add(Sub(Cedar, 7, status: SubmittalStatusConstants.Withdrawn));      // withdrawn before any answer

        var row = Client(Facts(submittals: submittals), Cedar);

        var figure = Figure(row, ClientScorecardFigureConstants.ResponseDays);
        Assert.Equal(5, figure.SampleSize);
        Assert.Equal(1m, figure.Value);
        Assert.Equal(2, row.UnansweredCount);
        Assert.Equal(8, row.SubmittalCount);
    }

    [Fact]
    public void ResponseDays_OnlySubmittalsSentInTheRangeCount()
    {
        var facts = Facts(submittals: Enumerable.Range(0, 5).Select(i => Sub(Cedar, -10 + i, 2)).Concat(Enumerable.Range(0, 4).Select(i => Sub(Cedar, i, 2))));

        var figure = Figure(Client(facts, Cedar), ClientScorecardFigureConstants.ResponseDays);

        Assert.Equal(4, figure.SampleSize);
        Assert.True(figure.IsSuppressed);
        Assert.Null(figure.Value);
    }

    // ---- conversion cohort

    [Fact]
    public void Conversion_UsesTheCohortOfFirstEverSubmittalsInTheRange()
    {
        var tickets = new List<ScorecardTicket>
        {
            Cohort(Cedar, 1, interviewDay: 3, startDay: 8),
            Cohort(Cedar, 2, interviewDay: 4),
            Cohort(Cedar, 3, asked: true),   // interview by the client's answer alone
            Cohort(Cedar, 4),
            Cohort(Cedar, 5),
            Cohort(Cedar, -3, interviewDay: -1, startDay: 2), // first submitted before the range: another cohort
        };

        var row = Client(Facts(tickets: tickets), Cedar);

        var interview = Figure(row, ClientScorecardFigureConstants.SubmitToInterview);
        var start = Figure(row, ClientScorecardFigureConstants.SubmitToStart);
        Assert.Equal(5, interview.SampleSize);
        Assert.Equal(0.6m, interview.Value);
        Assert.Equal(0.2m, start.Value);
        Assert.Equal(5, start.SampleSize);
    }

    [Fact]
    public void Conversion_FewerThanFiveInTheCohort_IsWithheldWithItsN()
    {
        var row = Client(Facts(tickets: [Cohort(Cedar, 1, interviewDay: 2), Cohort(Cedar, 2, interviewDay: 3), Cohort(Cedar, 3)]), Cedar);

        var interview = Figure(row, ClientScorecardFigureConstants.SubmitToInterview);
        Assert.True(interview.IsSuppressed);
        Assert.Null(interview.Value);
        Assert.Equal(3, interview.SampleSize);
    }

    // ---- fill rate

    [Fact]
    public void FillRate_IsFilledOverCloses_AndAnOpeningWithoutAnEffectiveCloseIsNotCounted()
    {
        // The loader leaves a reopened opening out (OpeningsFlowRules.EffectiveClose is null for it); the rule counts only the closes it is given in range.
        var closes = new List<ScorecardClose>
        {
            new(Guid.NewGuid(), Cedar, At(2), true), new(Guid.NewGuid(), Cedar, At(3), true), new(Guid.NewGuid(), Cedar, At(4), true),
            new(Guid.NewGuid(), Cedar, At(5), false), new(Guid.NewGuid(), Cedar, At(6), false),
            new(Guid.NewGuid(), Cedar, At(-5), false),   // closed before the range
        };

        var figure = Figure(Client(Facts(closes: closes), Cedar), ClientScorecardFigureConstants.FillRate);

        Assert.Equal(0.6m, figure.Value);
        Assert.Equal(5, figure.SampleSize);
    }

    [Fact]
    public void EffectiveClose_OfAReopenedOpening_IsNull()
        => Assert.Null(OpeningsFlowRules.EffectiveClose(new FlowOpening(At(10), At(5), true)));

    // ---- speed to submit and extension rate

    [Fact]
    public void SpeedToSubmit_IsTheMedianOfAnchorsInTheRange_AndAwaitingOnesAreCountedApart()
    {
        var speed = new List<SpeedSample>();
        foreach (var d in new[] { 1d, 2d, 3d, 4d, 5d })
            speed.Add(new SpeedSample(Guid.NewGuid(), Cedar, At(2), At(2 + d), Guid.NewGuid()));
        speed.Add(new SpeedSample(Guid.NewGuid(), Cedar, At(3), null, null));
        speed.Add(new SpeedSample(Guid.NewGuid(), Cedar, At(-9), At(-5), Guid.NewGuid())); // anchored before the range

        var row = Client(Facts(speed: speed), Cedar);

        var figure = Figure(row, ClientScorecardFigureConstants.SpeedToSubmitDays);
        Assert.Equal(3m, figure.Value);
        Assert.Equal(5, figure.SampleSize);
        Assert.Equal(1, row.AwaitingFirstSubmittalCount);
    }

    [Fact]
    public void ExtensionRate_IsPerClient_ThroughTheSharedHelper_AndTheAgencyPoolsEveryRow()
    {
        var endings = new List<EndedAssignment>();
        for (var i = 0; i < 5; i++)
            endings.Add(new EndedAssignment(Guid.NewGuid(), Cedar, Today.AddDays(-30), i < 3));
        for (var i = 0; i < 5; i++)
            endings.Add(new EndedAssignment(Guid.NewGuid(), Gorge, Today.AddDays(-30), false));
        endings.Add(new EndedAssignment(Guid.NewGuid(), null, Today.AddDays(-30), true));
        var facts = Facts(endings: endings);

        var cedar = Figure(Client(facts, Cedar), ClientScorecardFigureConstants.ExtensionRate);
        var agency = Figure(Agency(facts), ClientScorecardFigureConstants.ExtensionRate);

        Assert.Equal(BookedGpRules.ExtensionRate(5, 3), cedar.Value);
        Assert.Equal(5, cedar.SampleSize);
        Assert.Equal(BookedGpRules.ExtensionRate(11, 4), agency.Value);
        Assert.Equal(11, agency.SampleSize);
    }

    // ---- submittals per start

    [Fact]
    public void SubmittalsPerStart_ExcludesDirectPlacements_AndIsNullNotSuppressedWithNoStarts()
    {
        var submittals = Enumerable.Range(0, 12).Select(i => Sub(Cedar, i)).ToList();
        var starts = new List<ScorecardStart> { new(Guid.NewGuid(), Cedar, At(10), true), new(Guid.NewGuid(), Cedar, At(11), true), new(Guid.NewGuid(), Cedar, At(12), true), new(Guid.NewGuid(), Cedar, At(13), false) };

        var row = Client(Facts(submittals: submittals, starts: starts), Cedar);

        var figure = Figure(row, ClientScorecardFigureConstants.SubmittalsPerStart);
        Assert.Equal(4m, figure.Value); // 12 submittals / 3 starts that had a submittal
        Assert.Equal(12, figure.SampleSize);
        Assert.Equal(4, row.StartCount);
        Assert.Equal(1, row.StartsWithoutSubmittal);

        var none = Figure(Client(Facts(submittals: submittals), Cedar), ClientScorecardFigureConstants.SubmittalsPerStart);
        Assert.Null(none.Value);
        Assert.False(none.IsSuppressed);
        Assert.Equal(12, none.SampleSize);
    }

    [Fact]
    public void SubmittalsPerStart_FewerThanFiveSubmittals_IsWithheld()
    {
        var row = Client(Facts(submittals: [Sub(Cedar, 1), Sub(Cedar, 2)], starts: [new ScorecardStart(Guid.NewGuid(), Cedar, At(5), true)]), Cedar);

        var figure = Figure(row, ClientScorecardFigureConstants.SubmittalsPerStart);
        Assert.True(figure.IsSuppressed);
        Assert.Null(figure.Value);
    }

    // ---- money

    private static SpreadSource Source(Guid? client, decimal? pay, decimal? bill, decimal hours, int startDay = 0, int endDay = 27)
        => new(new SpreadAssignment(Guid.NewGuid(), From.AddDays(startDay), From.AddDays(endDay), pay, bill, AssignmentRatePeriodConstants.Hourly, hours, []),
            Guid.NewGuid(), null, null, null, client, client == null ? null : "Client", null, null, null);

    [Fact]
    public void WithoutViewRates_TheMoneyIsNullWithNZero_AndTheCountsStay()
    {
        var facts = Facts(submittals: Enumerable.Range(0, 5).Select(i => Sub(Cedar, i, 1)), starts: [new ScorecardStart(Guid.NewGuid(), Cedar, At(3), true)]);

        var row = Client(facts, Cedar);

        foreach (var figure in row.Figures.Where(x => x.IsMoney))
        {
            Assert.Null(figure.Value);
            Assert.Equal(0, figure.SampleSize);
            Assert.False(figure.IsSuppressed);
        }

        Assert.Equal(5, row.SubmittalCount);
        Assert.Equal(1, row.StartCount);
        Assert.NotNull(Figure(row, ClientScorecardFigureConstants.ResponseDays).Value);
    }

    [Fact]
    public void GpPerHour_WeightsByHours_NotTheMeanOfHourlyMargins()
    {
        // One week: four assignments of 40 h at 10 an hour and one of 10 h at 20 an hour: 1,800 over 170 hours.
        var money = Enumerable.Range(0, 4).Select(_ => Source(Cedar, 50m, 60m, 40m)).Append(Source(Cedar, 50m, 70m, 10m)).ToList();
        var facts = Facts(money: money, withMoney: true);

        var row = Client(facts, Cedar, From, From.AddDays(6));

        var figure = Figure(row, ClientScorecardFigureConstants.GpPerHour);
        Assert.Equal(10.59m, figure.Value);
        Assert.Equal(5, figure.SampleSize);
    }

    [Fact]
    public void TotalGp_EqualsTheSpreadReportsClientRow_ForTheSameAssignments()
    {
        var money = new List<SpreadSource>
        {
            Source(Cedar, 53.17m, 77.33m, 36m), Source(Cedar, 54m, 79m, 36m, 3, 20), Source(Cedar, 55.55m, 74.01m, 37.5m, -4, 9),
            Source(Cedar, 56m, 80m, 36m, 5, 40), Source(Cedar, 54m, 76m, 24m, 0, 27), Source(Gorge, 56m, 64m, 36m),
        };
        var facts = Facts(money: money, withMoney: true);

        var row = Client(facts, Cedar);
        var report = SpreadRules.Build(money.Select(x => x.Assignment), From, To, SpreadRules.GroupByClient, (a, _) => SpreadQueries.ClientGroup(money.Single(x => x.Assignment.Id == a.Id)));

        var cedarRow = report.Rows.Single(x => x.Key == Cedar.ToString());
        Assert.Equal(cedarRow.Spread, Figure(row, ClientScorecardFigureConstants.TotalGp).Value);
        Assert.Equal(5, Figure(row, ClientScorecardFigureConstants.TotalGp).SampleSize);
        Assert.Equal(report.TotalSpread, Figure(Agency(facts), ClientScorecardFigureConstants.TotalGp).Value);
    }

    [Fact]
    public void MoneyFigures_UnderFiveRatedAssignments_AreWithheldWithTheirN()
    {
        var facts = Facts(money: [Source(Cedar, 50m, 70m, 36m), Source(Cedar, 50m, 70m, 36m), Source(Cedar, null, null, 36m)], withMoney: true);

        var row = Client(facts, Cedar);

        var total = Figure(row, ClientScorecardFigureConstants.TotalGp);
        Assert.True(total.IsSuppressed);
        Assert.Null(total.Value);
        Assert.Equal(2, total.SampleSize);
    }

    [Fact]
    public void GpPerStart_IsTheMeanContractedGpOfTheAssignmentsOnTheTicketsThatStartedInTheRange()
    {
        // Five starts, each with one assignment of 4 weeks at 36 h and a 20 an hour margin: 2,880 a contract (not limited to the range).
        var starts = new List<ScorecardStart>();
        var money = new List<SpreadSource>();
        var byTicket = new Dictionary<Guid, List<Guid>>();
        for (var i = 0; i < 5; i++)
        {
            var start = new ScorecardStart(Guid.NewGuid(), Cedar, At(10 + i), true);
            var source = Source(Cedar, 50m, 70m, 36m, 30 + i, 57 + i); // runs after the range
            starts.Add(start);
            money.Add(source);
            byTicket[start.TicketId] = [source.Assignment.Id];
        }

        var facts = Facts(starts: starts, money: money, withMoney: true, byStartedTicket: byTicket);

        var figure = Figure(Client(facts, Cedar), ClientScorecardFigureConstants.GpPerStart);

        Assert.Equal(2880m, figure.Value);
        Assert.Equal(5, figure.SampleSize);
    }

    // ---- the agency

    [Fact]
    public void TheAgencyRow_PoolsEveryRecord_ThisClientAndTheNoClientRowsIncluded_AndAttachAgencyCopiesIt()
    {
        var submittals = new List<ScorecardSubmittal>();
        submittals.AddRange(Enumerable.Range(0, 5).Select(i => Sub(Cedar, i, 1)));      // 1 day
        submittals.AddRange(Enumerable.Range(0, 5).Select(i => Sub(Gorge, i, 5)));      // 5 days
        submittals.AddRange(Enumerable.Range(0, 4).Select(i => Sub(null, i, 9)));       // 9 days, no client
        var facts = Facts(submittals: submittals);

        var agency = Agency(facts);
        var cedar = Client(facts, Cedar);
        ClientScorecardRules.AttachAgency(cedar, agency);

        var pooled = Figure(agency, ClientScorecardFigureConstants.ResponseDays);
        Assert.Equal(14, pooled.SampleSize);
        Assert.Equal(5m, pooled.Value); // median of 5 x 1, 5 x 5 and 4 x 9; not the mean of the clients' medians
        var figure = Figure(cedar, ClientScorecardFigureConstants.ResponseDays);
        Assert.Equal(5m, figure.AgencyValue);
        Assert.Equal(14, figure.AgencySampleSize);
        Assert.Equal(1m, figure.Value);
        Assert.Null(pooled.AgencyValue);
        Assert.Equal(14, agency.SubmittalCount);
        Assert.Null(agency.ClientId);
        Assert.False(agency.IsUnassigned);

        var none = Client(facts, null);
        Assert.True(none.IsUnassigned);
        Assert.Equal(4, none.SubmittalCount);
    }

    [Fact]
    public void ActiveHeads_ArePerClient_AndTheAgencyCountsEachClinicianOnce()
    {
        var facts = new ScorecardFacts([], [], [], [], [], [], null, new Dictionary<Guid, List<Guid>>(), new Dictionary<Guid, int> { [Cedar] = 3, [Guid.Empty] = 1 }, 3);

        Assert.Equal(3, Client(facts, Cedar).ActiveHeads);
        Assert.Equal(1, Client(facts, null).ActiveHeads);
        Assert.Equal(3, Agency(facts).ActiveHeads);
    }

    // ---- trend

    [Fact]
    public void Trend_HasThirteenWeeklyPoints_OldestFirst_AndNullWhereTheWindowHasFewerThanFiveRecords()
    {
        // Only the last 28-day window (ending on To) has five answered submittals.
        var submittals = Enumerable.Range(0, 5).Select(i => Sub(Cedar, 24 + i * 0.5, 2)).ToList();
        var facts = Facts(submittals: submittals);
        var row = Client(facts, Cedar);

        ClientScorecardRules.AttachTrend(row, facts, Cedar, To, Today);

        var trend = Figure(row, ClientScorecardFigureConstants.ResponseDays).Trend;
        Assert.Equal(13, trend.Count);
        Assert.Equal(2m, trend[12]);
        Assert.All(trend.Take(12), x => Assert.Null(x));
        Assert.Equal(13, ClientScorecardRules.TrendWeekEnds(To).Count);
        Assert.Equal(To, ClientScorecardRules.TrendWeekEnds(To)[12]);
        Assert.Equal(To.AddDays(-84), ClientScorecardRules.TrendWeekEnds(To)[0]);
        Assert.Empty(Figure(row, ClientScorecardFigureConstants.ExtensionRate).Trend);
        Assert.Empty(Figure(row, ClientScorecardFigureConstants.TotalGp).Trend);
        Assert.Equal(13, Figure(row, ClientScorecardFigureConstants.SubmitToStart).Trend.Count);
    }

    [Fact]
    public void Trend_WithoutViewRates_LeavesTheMoneyTrendEmpty()
    {
        var facts = Facts();
        var row = Client(facts, Cedar);

        ClientScorecardRules.AttachTrend(row, facts, Cedar, To, Today);

        Assert.Empty(Figure(row, ClientScorecardFigureConstants.GpPerHour).Trend);
    }

    [Fact]
    public void HasData_IsFalseForAnEmptyRow_AndTheExtensionRateAloneDoesNotCount()
    {
        var empty = Client(Facts(endings: Enumerable.Range(0, 6).Select(_ => new EndedAssignment(Guid.NewGuid(), Cedar, Today.AddDays(-5), true))), Cedar);
        var busy = Client(Facts(submittals: [Sub(Cedar, 1)]), Cedar);

        Assert.False(ClientScorecardRules.HasData(empty));
        Assert.True(ClientScorecardRules.HasData(busy));
    }
}
