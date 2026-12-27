using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>A submittal as the scorecard reads it. <see cref="RespondedAt"/> is <c>ClientRespondedAt</c> (the FIRST client answer since Chunk 65a; ClientReviewing counts as an answer).</summary>
public sealed record ScorecardSubmittal(Guid SubmittalId, Guid TicketId, Guid? ClientId, DateTime SubmittedAt, DateTime? RespondedAt, SubmittalStatusConstants Status);

/// <summary>A ticket in the conversion cohort: its first-ever submittal, the first interview and start transitions at or after it, and whether any of its submittals was answered with InterviewRequested or Accepted.</summary>
public sealed record ScorecardTicket(Guid TicketId, Guid? ClientId, DateTime FirstSubmittedAt, DateTime? FirstInterviewAt, bool ClientAskedForInterview, DateTime? FirstStartAt);

/// <summary>A ticket's first-ever entry into the Starts step. <see cref="HadSubmittal"/> is false for a direct placement.</summary>
public sealed record ScorecardStart(Guid TicketId, Guid? ClientId, DateTime StartAt, bool HadSubmittal);

/// <summary>An opening's effective close (a reopened opening has none) and whether it was filled.</summary>
public sealed record ScorecardClose(Guid OpeningId, Guid? ClientId, DateTime ClosedAt, bool Filled);

/// <summary>
/// Everything the scorecard figures are computed from, loaded once over the widest window needed (see <see cref="ClientScorecardQueries.Load"/>). <see cref="Money"/> is null without View Rates and then no money is computed.
/// <see cref="ActiveHeads"/> is keyed by client id (<see cref="Guid.Empty"/> = no client; a dictionary cannot hold a null key); <see cref="AgencyActiveHeads"/> counts each clinician once across clients.
/// </summary>
public sealed record ScorecardFacts(
    IReadOnlyList<ScorecardSubmittal> Submittals,
    IReadOnlyList<ScorecardTicket> Tickets,
    IReadOnlyList<ScorecardStart> Starts,
    IReadOnlyList<ScorecardClose> Closes,
    IReadOnlyList<SpeedSample> Speed,
    IReadOnlyList<EndedAssignment> Endings,
    IReadOnlyList<SpreadSource>? Money,
    IReadOnlyDictionary<Guid, List<Guid>> AssignmentsByStartedTicket,
    IReadOnlyDictionary<Guid, int> ActiveHeads,
    int AgencyActiveHeads)
{
    /// <summary>The money sources by assignment id (assignments of the range plus those of the started tickets).</summary>
    public IReadOnlyDictionary<Guid, SpreadSource> MoneyById { get; } = (Money ?? []).GroupBy(x => x.Assignment.Id).ToDictionary(g => g.Key, g => g.First());
}

/// <summary>
/// The rules of the client scorecard (Chunk 65a, DATA-INSIGHTS-CHUNK65-SPEC.md Decisions 5 to 10), pure so every number is testable without a database. A row is built for one client, for the No-client records, or for the whole agency
/// (pooled over everything, this client included: Decision 8) over <c>[from, to]</c> UTC days.
///
/// <b>Response time</b>: median days from <c>SubmittedAt</c> to <c>ClientRespondedAt</c> over submittals sent in the range that have a response (ClientReviewing counts as one); still-Sent ones are counted as unanswered; a withdrawn submittal that never got an answer is in neither.
/// <b>Submittal to interview / start</b>: a cohort of tickets whose FIRST-ever submittal falls in the range; interviewed = reached an interview step at or after that submittal or a submittal was answered with InterviewRequested/Accepted; started = reached Starts at or after it.
/// <b>Fill rate</b>: openings whose effective close is in the range, filled over filled plus closed unfilled. <b>Speed to submit</b>: <see cref="SpeedToSubmitRules"/> over anchors in the range. <b>Extension rate</b>: the 12-month rate of <see cref="BookedGpRules.ExtensionRate"/> as of today, whatever the range.
/// <b>GP per hour</b>: spread over guaranteed hours of the active days that have both. <b>Total GP</b>: the spread of the range (equals the spread report's client row). <b>GP per start</b>: mean contracted GP of the assignments on tickets that started in the range.
/// <b>Submittals per start</b>: submittals sent in the range over starts in the range on tickets that had a submittal (direct placements are counted apart).
/// <b>Small N</b>: each figure has its own N; below <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> the value is withheld. Money is null without View Rates.
/// </summary>
public static class ClientScorecardRules
{
    public const int MaxRangeDays = 366;
    public const int TrendWeeks = 13;
    public const int TrendWindowDays = 28;

    /// <summary>The figures that carry a weekly trend on the single-client endpoint.</summary>
    public static readonly ClientScorecardFigureConstants[] TrendFigures =
    [
        ClientScorecardFigureConstants.ResponseDays, ClientScorecardFigureConstants.SubmitToInterview, ClientScorecardFigureConstants.SubmitToStart,
        ClientScorecardFigureConstants.FillRate, ClientScorecardFigureConstants.SpeedToSubmitDays, ClientScorecardFigureConstants.GpPerHour,
    ];

    public static readonly ClientScorecardFigureConstants[] AllFigures = Enum.GetValues<ClientScorecardFigureConstants>();

    /// <summary>The widest window the trends need: the first point's 28 days start this many days before <c>to</c> (12 weeks plus 27 days).</summary>
    public static int TrendSpanDays => 7 * (TrendWeeks - 1) + TrendWindowDays - 1;

    public static string Name(ClientScorecardFigureConstants figure) => figure switch
    {
        ClientScorecardFigureConstants.ResponseDays => "Client response time",
        ClientScorecardFigureConstants.SubmitToInterview => "Submittal to interview",
        ClientScorecardFigureConstants.SubmitToStart => "Submittal to start",
        ClientScorecardFigureConstants.FillRate => "Opening fill rate",
        ClientScorecardFigureConstants.SpeedToSubmitDays => "Speed to submit",
        ClientScorecardFigureConstants.ExtensionRate => "Extension rate",
        ClientScorecardFigureConstants.GpPerHour => "GP per hour",
        ClientScorecardFigureConstants.TotalGp => "Total GP",
        ClientScorecardFigureConstants.SubmittalsPerStart => "Submittals per start",
        _ => "GP per start",
    };

    public static string Description(ClientScorecardFigureConstants figure) => figure switch
    {
        ClientScorecardFigureConstants.ResponseDays => "Median days from sending a submittal to the client's first answer (reviewing counts), over submittals sent in the range.",
        ClientScorecardFigureConstants.SubmitToInterview => "Of the candidates first submitted in the range, the share who reached an interview. Recent submittals may not have matured yet.",
        ClientScorecardFigureConstants.SubmitToStart => "Of the candidates first submitted in the range, the share who started. Recent submittals may not have matured yet.",
        ClientScorecardFigureConstants.FillRate => "Of the openings that closed in the range, the share that were filled rather than closed without a hire.",
        ClientScorecardFigureConstants.SpeedToSubmitDays => "Median days from an opening coming up (or, for a job with none, the job being created) to our first submittal on the job.",
        ClientScorecardFigureConstants.ExtensionRate => "Of the assignments that reached their end in the last 12 months, the share that were extended at least once.",
        ClientScorecardFigureConstants.GpPerHour => "Gross profit per guaranteed hour, over the days worked in the range that have rates and hours. An estimate, not timesheets.",
        ClientScorecardFigureConstants.TotalGp => "Gross profit of the days worked in the range, from guaranteed hours and the rates on record.",
        ClientScorecardFigureConstants.SubmittalsPerStart => "Submittals sent in the range for each start in the range (direct placements without a submittal are left out).",
        _ => "Average contracted gross profit of an assignment on a candidate who started in the range, extensions included.",
    };

    public static bool HigherIsBetter(ClientScorecardFigureConstants figure)
        => figure is not (ClientScorecardFigureConstants.ResponseDays or ClientScorecardFigureConstants.SpeedToSubmitDays or ClientScorecardFigureConstants.SubmittalsPerStart);

    public static bool IsMoney(ClientScorecardFigureConstants figure)
        => figure is ClientScorecardFigureConstants.GpPerHour or ClientScorecardFigureConstants.TotalGp or ClientScorecardFigureConstants.GpPerStart;

    /// <summary>The thirteen week-end dates, oldest first: point k is <c>to - 7 * (12 - k)</c>.</summary>
    public static IReadOnlyList<DateOnly> TrendWeekEnds(DateOnly to)
        => Enumerable.Range(0, TrendWeeks).Select(k => to.AddDays(-7 * (TrendWeeks - 1 - k))).ToList();

    /// <summary>
    /// One client's row (with <paramref name="agency"/> false: <paramref name="clientId"/> null is the No-client records), or the whole agency's (<paramref name="agency"/> true) over <c>[from, to]</c>. Pure. Trends are not filled here.
    /// </summary>
    public static ClientScorecardModel Build(ScorecardFacts facts, Guid? clientId, bool agency, string name, bool isActive, DateOnly from, DateOnly to, DateOnly today)
    {
        var min = AnalyticsSuppressionHelper.MinimumSampleSize;
        var start = StageFlowReplay.StartOfDayUtc(from);
        var end = StageFlowReplay.StartOfDayUtc(to.AddDays(1));
        bool Match(Guid? id) => agency || id == clientId;
        bool In(DateTime at) => at >= start && at < end;
        var hasMoney = facts.Money != null;

        var submittals = facts.Submittals.Where(x => Match(x.ClientId) && In(x.SubmittedAt)).ToList();
        var answered = submittals.Where(x => x.RespondedAt != null).ToList();
        var unanswered = submittals.Count(x => x.Status == SubmittalStatusConstants.Sent && x.RespondedAt == null);

        var cohort = facts.Tickets.Where(x => Match(x.ClientId) && In(x.FirstSubmittedAt)).ToList();
        var interviewed = cohort.Count(x => x.ClientAskedForInterview || x.FirstInterviewAt != null);
        var started = cohort.Count(x => x.FirstStartAt != null);

        var closes = facts.Closes.Where(x => Match(x.ClientId) && In(x.ClosedAt)).ToList();
        var speed = SpeedToSubmitRules.Summarise(facts.Speed.Where(x => Match(x.ClientId) && In(x.AnchorAt)));
        var (ended, extended) = ExtensionRateQueries.Count(facts.Endings, clientId, agency);

        var starts = facts.Starts.Where(x => Match(x.ClientId) && In(x.StartAt)).ToList();
        var startsWithSubmittal = starts.Count(x => x.HadSubmittal);

        var figures = new List<ClientScorecardFigureModel>
        {
            Figure(ClientScorecardFigureConstants.ResponseDays, answered.Count >= min ? Days(AnalyticsMath.Median(answered.Select(x => Math.Max(0d, (x.RespondedAt!.Value - x.SubmittedAt).TotalDays)).ToList())) : null, answered.Count),
            Figure(ClientScorecardFigureConstants.SubmitToInterview, cohort.Count >= min ? Rate(interviewed, cohort.Count) : null, cohort.Count),
            Figure(ClientScorecardFigureConstants.SubmitToStart, cohort.Count >= min ? Rate(started, cohort.Count) : null, cohort.Count),
            Figure(ClientScorecardFigureConstants.FillRate, closes.Count >= min ? Rate(closes.Count(x => x.Filled), closes.Count) : null, closes.Count),
            Figure(ClientScorecardFigureConstants.SpeedToSubmitDays, speed.MedianDays is { } median ? (decimal)median : null, speed.Count),
            Figure(ClientScorecardFigureConstants.ExtensionRate, BookedGpRules.ExtensionRate(ended, extended), ended),
        };

        // Money: nulled with N 0 and not suppressed when the caller cannot view rates.
        if (hasMoney)
        {
            var inRange = facts.Money!.Where(x => Match(x.ClientId)).Select(x => SpreadRules.TotalsIn(x.Assignment, from, to)).ToList();
            var withMargin = inRange.Where(x => x.Days > 0).ToList();
            var withHours = inRange.Where(x => x.Hours > 0).ToList();
            var perStart = new List<decimal>();
            foreach (var s in starts)
            {
                if (!facts.AssignmentsByStartedTicket.TryGetValue(s.TicketId, out var ids))
                    continue;

                foreach (var id in ids)
                {
                    if (facts.MoneyById.TryGetValue(id, out var source) && SpreadRules.TotalsIn(source.Assignment, source.Assignment.Start, source.Assignment.End) is { Days: > 0 } whole)
                        perStart.Add(whole.Spread);
                }
            }

            figures.Add(Figure(ClientScorecardFigureConstants.GpPerHour, withHours.Count >= min ? Money(withHours.Sum(x => x.HourDaysSpread) / withHours.Sum(x => x.Hours)) : null, withHours.Count));
            figures.Add(Figure(ClientScorecardFigureConstants.TotalGp, withMargin.Count >= min ? Money(withMargin.Sum(x => x.Spread)) : null, withMargin.Count));
            figures.Add(SubmittalsPerStart(submittals.Count, startsWithSubmittal, min));
            figures.Add(Figure(ClientScorecardFigureConstants.GpPerStart, perStart.Count >= min ? Money(perStart.Average()) : null, perStart.Count));
        }
        else
        {
            figures.Add(NoMoney(ClientScorecardFigureConstants.GpPerHour));
            figures.Add(NoMoney(ClientScorecardFigureConstants.TotalGp));
            figures.Add(SubmittalsPerStart(submittals.Count, startsWithSubmittal, min));
            figures.Add(NoMoney(ClientScorecardFigureConstants.GpPerStart));
        }

        return new ClientScorecardModel
        {
            ClientId = agency ? null : clientId,
            Name = name,
            IsUnassigned = !agency && clientId == null,
            IsActive = isActive,
            SubmittalCount = submittals.Count,
            UnansweredCount = unanswered,
            StartCount = starts.Count,
            StartsWithoutSubmittal = starts.Count - startsWithSubmittal,
            AwaitingFirstSubmittalCount = speed.Awaiting,
            ActiveHeads = agency ? facts.AgencyActiveHeads : facts.ActiveHeads.GetValueOrDefault(clientId ?? Guid.Empty),
            Figures = figures.OrderBy(x => (int)x.Figure).ToList(),
        };
    }

    /// <summary>True when the row has anything to show for the range: a submittal, a start, a waiting sample or a figure with an N (the extension rate looks 12 months back whatever the range, so it does not count).</summary>
    public static bool HasData(ClientScorecardModel row)
        => row.SubmittalCount > 0 || row.StartCount > 0 || row.AwaitingFirstSubmittalCount > 0
            || row.Figures.Any(x => x.Figure != ClientScorecardFigureConstants.ExtensionRate && x.SampleSize > 0);

    /// <summary>Fills <c>AgencyValue</c> and <c>AgencySampleSize</c> on each figure of <paramref name="client"/> from the agency row (pooled, this client included).</summary>
    public static void AttachAgency(ClientScorecardModel client, ClientScorecardModel agency)
    {
        foreach (var figure in client.Figures)
        {
            var pooled = agency.Figures.FirstOrDefault(x => x.Figure == figure.Figure);
            if (pooled == null)
                continue;

            figure.AgencyValue = pooled.Value;
            figure.AgencySampleSize = pooled.SampleSize;
        }
    }

    /// <summary>Decision 10: thirteen weekly points per trended figure, point k = the figure over the 28 days ending <c>to - 7 * (12 - k)</c>; a suppressed or empty point is null. Money trends are left empty without View Rates.</summary>
    public static void AttachTrend(ClientScorecardModel client, ScorecardFacts facts, Guid? clientId, DateOnly to, DateOnly today)
    {
        var weekEnds = TrendWeekEnds(to);
        var series = TrendFigures.ToDictionary(x => x, _ => new List<decimal?>());
        foreach (var weekEnd in weekEnds)
        {
            var window = Build(facts, clientId, false, client.Name, client.IsActive, weekEnd.AddDays(-(TrendWindowDays - 1)), weekEnd, today);
            foreach (var figure in TrendFigures)
                series[figure].Add(window.Figures.First(x => x.Figure == figure).Value);
        }

        foreach (var figure in client.Figures.Where(x => series.ContainsKey(x.Figure)))
        {
            if (IsMoney(figure.Figure) && facts.Money == null)
                continue;

            figure.Trend = series[figure.Figure];
        }
    }

    private static ClientScorecardFigureModel SubmittalsPerStart(int submittals, int startsWithSubmittal, int min)
    {
        var figure = Figure(ClientScorecardFigureConstants.SubmittalsPerStart, null, submittals);
        if (startsWithSubmittal == 0)
        {
            // No starts to divide by: no value, and not "fewer than 5" either.
            figure.IsSuppressed = false;
            return figure;
        }

        if (submittals >= min)
            figure.Value = Math.Round((decimal)submittals / startsWithSubmittal, 1, MidpointRounding.AwayFromZero);

        return figure;
    }

    private static ClientScorecardFigureModel Figure(ClientScorecardFigureConstants figure, decimal? value, int n) => new()
    {
        Figure = figure,
        Name = Name(figure),
        Description = Description(figure),
        IsMoney = IsMoney(figure),
        HigherIsBetter = HigherIsBetter(figure),
        Value = value,
        SampleSize = n,
        IsSuppressed = n < AnalyticsSuppressionHelper.MinimumSampleSize,
    };

    private static ClientScorecardFigureModel NoMoney(ClientScorecardFigureConstants figure)
    {
        var model = Figure(figure, null, 0);
        model.IsSuppressed = false;
        return model;
    }

    private static decimal? Days(double? value) => value is { } v ? Math.Round((decimal)v, 1, MidpointRounding.AwayFromZero) : null;

    private static decimal Rate(int part, int whole) => Math.Round((decimal)part / whole, 3, MidpointRounding.AwayFromZero);

    private static decimal Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
