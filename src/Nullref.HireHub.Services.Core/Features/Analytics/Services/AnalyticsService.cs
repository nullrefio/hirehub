using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Services;

/// <summary>
/// The eight fixed reports of TIER0-CHUNK12-SPEC.md — read-only, computed entirely from tables
/// earlier chunks already built (TicketStageTransition/JobEvent/Opening/CandidateSourceHistory/
/// ApplicationFunnelEvent/Offer), zero new entities. See that spec's §0 for every numbered
/// decision referenced in this file's comments.
/// </summary>
public interface IAnalyticsService
{
    [QueryMethod]
    Task<FunnelReportModel> GetFunnel(Guid? jobId, AnalyticsDateRangeModel range);
    [QueryMethod]
    Task<TimeInStageReportModel> GetTimeInStage(Guid? jobId);
    [QueryMethod]
    Task<TimeToFillHireReportModel> GetTimeToFillHire(Guid? jobId, AnalyticsDateRangeModel range);
    [QueryMethod]
    Task<SourceEffectivenessReportModel> GetSourceEffectiveness(Guid? jobId, AnalyticsDateRangeModel range);
    [QueryMethod]
    Task<HiresOverTimeReportModel> GetHiresOverTime(Guid? jobId, AnalyticsDateRangeModel range);
    [QueryMethod]
    Task<PipelineStageCountsReportModel> GetPipelineCounts(Guid? jobId);
    [QueryMethod]
    Task<ApplicationDropOffReportModel> GetApplicationDropOff(Guid jobId, AnalyticsDateRangeModel range);
    [QueryMethod]
    Task<TimeToFirstPostedReportModel> GetTimeToFirstPosted(AnalyticsDateRangeModel range);
    [QueryMethod]
    Task<OfferAcceptanceReportModel> GetOfferAcceptance(Guid? jobId, AnalyticsDateRangeModel range);
    [QueryMethod]
    Task<InterviewerLoadReportModel> GetInterviewerLoad(Guid? jobId, AnalyticsDateRangeModel range);

    /// <summary>Chunk 52f: cumulative flow for one job. Per day (UTC) from <paramref name="from"/> to <paramref name="to"/>, how many tickets sat
    /// in each stage at the end of the day, rebuilt from <c>TicketStageTransition</c>. At most 180 days (RequestValidationException, HTTP 422,
    /// otherwise, as for <c>from &gt; to</c>). A confidential job the caller may not see is a 404, like an unknown job. Suppressed (counts left out,
    /// N kept) when fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> tickets took part.</summary>
    [QueryMethod]
    Task<StageFlowReportModel> GetStageFlow(Guid jobId, DateOnly from, DateOnly to);

    /// <summary>Chunk 52f: one point per completed stay in <paramref name="stageId"/> of the job's pipeline that ended between the two dates
    /// (exit date, days in stage, ticket id: no candidate names), the average, a rolling average over 10 points and the stage's target. Same
    /// range, access and small-N rules as <see cref="GetStageFlow"/>.</summary>
    [QueryMethod]
    Task<StageDurationsReportModel> GetStageDurations(Guid jobId, Guid stageId, DateOnly from, DateOnly to);

    /// <summary>Chunk 55c: "Which job board sends people we actually place?" Tickets that applied between the two dates (UTC days, at most
    /// <see cref="SourceYieldRules.MaxRangeDays"/>; a RequestValidationException, HTTP 422, otherwise, as for <c>from &gt; to</c>), by source (the integration client's name, else
    /// <c>Ticket.Source</c>, else manual) against the furthest stage reached, by the funnel's corrected reach rule (see <see cref="SourceYieldRules"/>). <paramref name="specialty"/>
    /// narrows to the jobs with that <c>Job.Specialty</c>. A source with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> tickets is reduced to its N. Tickets of a
    /// confidential job the caller may not see are left out (the same rule as <c>GetStageFlow</c>: ViewAnalytics is tenant-wide, without the board-permission scoping).</summary>
    [QueryMethod]
    Task<SourceYieldReportModel> GetSourceYield(DateOnly from, DateOnly to, string? specialty);

    /// <summary>Chunk 69: "What does a start cost us from each job board, and which boards pay off?" The Source yield cohort (tickets by the day they applied, the same source grouping and confidential-job rule) over whole calendar months
    /// (<paramref name="from"/> snaps back to the 1st of its month, <paramref name="to"/> forward to the last day of its month; at most <see cref="SourceRoiRules.MaxMonths"/> months, else a RequestValidationException, HTTP 422, as for <c>from</c> after <c>to</c>),
    /// against the monthly spend entered per source (<c>ISourceSpendService</c>): applications, submittals, starts (a non-cancelled assignment that began on or before today), spend, cost per application, submittal and start, and gross profit per dollar.
    /// Spend, the costs and gross profit need ViewRates tenant-wide; without it they are null and <c>CanViewMoney</c> is false (never a 403). A source with no spend entered has no cost (null, not zero). A source with fewer than
    /// <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> applications is reduced to its N (its spend is still shown).</summary>
    [QueryMethod]
    Task<SourceRoiReportModel> GetSourceRoi(DateOnly from, DateOnly to);

    /// <summary>Chunk 70: "What share of this month's placements had a complete personnel file?" (the shape of the Joint Commission measures HCSS-6 per diem and HCSS-7 travel, see <see cref="FileCompletenessRules"/>). <paramref name="month"/> is <c>yyyy-MM</c>;
    /// blank is the last complete month; bad text or a future month is a RequestValidationException (HTTP 422). Per assignment type (per diem, travel; other employment types are listed as Unclassified), the placements of the month (non-cancelled assignments with a day
    /// worked in it) whose file held the job's required credentials, a competency record and a background check on every day worked, with a 12-month trend ending with the month. A stratum under <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> placements shows its
    /// count only. The incomplete files, with what is missing, are returned only to a caller who also holds ViewCandidates tenant-wide (they name people). Placements on a confidential job the caller may not see are left out (the same rule as <c>GetSourceYield</c>).</summary>
    [QueryMethod]
    Task<FileCompletenessReportModel> GetFileCompleteness(string month);

    /// <summary>Chunk 55d: "Where is demand?" The open openings (approved, not closed) of open jobs, by specialty and US state (read from the end of <c>Job.Location</c> by <c>JobLocationState</c>; no recognisable state means
    /// the "Unknown state" column). <paramref name="groupBy"/> is "specialty,state" or empty; anything else is a RequestValidationException (HTTP 422). Counts of openings, not people, so the small-N rule does not apply. Openings of a confidential
    /// job the caller may not see are left out (the same rule as <c>GetSourceYield</c>).</summary>
    [QueryMethod]
    Task<DemandReportModel> GetDemand(string? groupBy);

    /// <summary>Chunk 66a: "Where do we have clinicians with no orders, and orders with no clinicians?" Bench PEOPLE (wallet owners with fresh availability and a free day inside the next <paramref name="horizonDays"/> days, see <see cref="BenchRules"/>)
    /// against the OPEN OPENINGS of <c>GetDemand</c>, by specialty and US state. <paramref name="horizonDays"/> is 1 to 180 (RequestValidationException, HTTP 422, otherwise). A supply figure of 1 to 4 people is withheld (zero never is); a bench of
    /// fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> people withholds all of them. Openings of a confidential job the caller may not see are left out (the same rule as <c>GetDemand</c>); supply is not job-scoped.</summary>
    [QueryMethod]
    Task<SupplyDemandReportModel> GetSupplyDemand(int horizonDays);

    /// <summary>Chunk 55d: "Are we keeping up?" Openings opened, filled and open at the end of each week (Monday to Sunday, UTC) from the Monday of <paramref name="from"/> to the week of <paramref name="to"/>, at most
    /// <see cref="OpeningsFlowRules.MaxRangeDays"/> days (RequestValidationException, HTTP 422, beyond that or when from is after to). See <see cref="OpeningsFlowRules"/> for reopened openings. Same visibility rule as <c>GetDemand</c>.</summary>
    [QueryMethod]
    Task<OpeningsFlowReportModel> GetOpeningsFlow(DateOnly from, DateOnly to);

    /// <summary>Chunk 55b: "Who converts submittals to interviews, and who needs help?" Per recruiter, how many applications first reached each of My Desk's four steps (submittals, interviews, offers, starts) in the two dates (UTC days, at most
    /// <see cref="RecruiterConversionRules.MaxRangeDays"/>; a RequestValidationException, HTTP 422, otherwise, as for <c>from &gt; to</c>), each credited to the recruiter on the job at the moment of the transition (<c>JobRecruiterHistory</c>; fallbacks in
    /// <see cref="RecruiterConversionRules"/>). A recruiter with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> submittals is reduced to that N. Tickets of a confidential job the caller may not see are left out (the same
    /// rule as <c>GetSourceYield</c>).</summary>
    [QueryMethod]
    Task<RecruiterConversionReportModel> GetRecruiterConversion(DateOnly from, DateOnly to);

    /// <summary>Chunk 62a: "How much spread is running, and where?" The margin of every assignment that ran between the two dates (UTC days, at most <see cref="SpreadRules.MaxRangeDays"/>; a RequestValidationException, HTTP 422, otherwise, as for
    /// <c>from &gt; to</c> or an unknown <paramref name="groupBy"/>), summed per client (default), facility or recruiter, with the rates in force each day (<see cref="SpreadRules"/>). The recruiter is the one on the job that day
    /// (<c>JobRecruiterHistory</c>, the 55b fallbacks). Needs ViewRates tenant-wide as well as ViewAnalytics (403 <c>view_rates_required</c> from the service, so an export cannot slip past the controller's gate). A group with fewer than
    /// <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments, and a report with fewer in all, is reduced to its N. Assignments on a confidential job the caller may not see are left out.</summary>
    [QueryMethod]
    Task<SpreadReportModel> GetSpread(DateOnly from, DateOnly to, string? groupBy);

    /// <summary>Chunk 63a: "How do two things split my applications?" Tickets that applied between the two dates (UTC days, at most <see cref="CrossTabRules.MaxRangeDays"/>; a RequestValidationException, HTTP 422, otherwise, as for
    /// <c>from &gt; to</c> or a bad <paramref name="groupBy"/>), counted by any two of specialty, state, facility, client, recruiter, stage and source ("rows,columns", default "specialty,state"; see <see cref="CrossTabRules"/>). A cell,
    /// row total or column total under <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> is withheld and a report with fewer tickets in all is reduced to its N. Tickets of a confidential job the caller may not see are left
    /// out (the same rule as <c>GetSourceYield</c>).</summary>
    [QueryMethod]
    Task<CrossTabReportModel> GetCrossTab(DateOnly from, DateOnly to, string? groupBy);

    /// <summary>Chunk 63c: the time-to-fill control chart. One entry per hire (the first real move into a Hired-kind stage) between the two dates (UTC days, at most <see cref="TimeToFillChartRules.MaxRangeDays"/>; a RequestValidationException, HTTP 422, otherwise), with
    /// the days from the application (or from the submittal to the client, when the ticket's pipeline has such a stage and the ticket went through it) to the hire, a 10-hire rolling average and standard deviation, and an outlier flag. Fewer than
    /// <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> hires are reduced to their N. Hires on a confidential job the caller may not see are left out.</summary>
    [QueryMethod]
    Task<TimeToFillChartReportModel> GetTimeToFillChart(DateOnly from, DateOnly to);

    /// <summary>Chunk 64a: "How much GP is already contracted for the next N weeks, and what could ending assignments add?" Per Monday-to-Sunday week (UTC, <paramref name="weeks"/> of them from the current week, 1 to <see cref="BookedGpRules.MaxWeeks"/>, a
    /// RequestValidationException, HTTP 422, otherwise), the spread of the assignments that run in it (<see cref="SpreadRules"/>), the upside of a four-week extension of the live assignments ending inside the horizon (left out when their newest redeploy
    /// outcome is not interested or placed elsewhere) and the expected line at the 12-month extension rate (null under the minimum sample size). A caller without ViewRates gets the counts with every money field null and <c>RatesHidden</c> (200, not 403).
    /// Fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments with usable rates reduce the report to its N. Assignments on a confidential job the caller may not see are left out.</summary>
    [QueryMethod]
    Task<BookedGpReportModel> GetBookedGp(int weeks);

    /// <summary>Chunk 64a: "How many clinicians are on billing, week by week?" Per Monday-to-Sunday week from the Monday of <paramref name="from"/> to the Sunday of <paramref name="to"/> (at most <see cref="HeadsOnBillingRules.MaxRangeDays"/> days; a
    /// RequestValidationException, HTTP 422, otherwise, as for <c>from &gt; to</c>), the distinct clinicians with a non-cancelled assignment covering a day of the week: worked weeks behind, booked weeks ahead. No money. Fewer than
    /// <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> clinicians in the range reduce the report to that N. Assignments on a confidential job the caller may not see are left out.</summary>
    [QueryMethod]
    Task<HeadsOnBillingReportModel> GetHeadsOnBilling(DateOnly from, DateOnly to);

    /// <summary>Chunk 65a: "Is this client worth the effort?" One client's scorecard over the two dates (UTC days, at most <see cref="ClientScorecardRules.MaxRangeDays"/>; a RequestValidationException, HTTP 422, otherwise, as for <c>from &gt; to</c>): client response time (to the FIRST
    /// answer), submittal to interview and to start, opening fill rate, speed to submit, the 12-month extension rate and, with ViewRates, GP per hour, total GP and GP per start, each beside the whole agency's figure (this client included) and with 13 weekly trend points
    /// where the figure has one. Each figure has its own N and is withheld under <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/>. Money is null (never a 403) without ViewRates. An unknown client is a 404. Records of a confidential job the caller may not see are left out.</summary>
    [QueryMethod]
    Task<ClientScorecardReportModel> GetClientScorecard(Guid clientId, DateOnly from, DateOnly to);

    /// <summary>Chunk 65a: the scorecards of every client (and the No-client records and the agency) over the two dates, for the client list's Scorecards view and the owner's quadrant. Same figures, ranges and visibility rules as <see cref="GetClientScorecard"/>; no trends.</summary>
    [QueryMethod]
    Task<ClientScorecardListModel> GetClientScorecards(DateOnly from, DateOnly to);

    /// <summary>Chunk 65b: "How much of my GP rests on one client?" The GP of every assignment that ran between the two dates (UTC days, at most <see cref="SpreadRules.MaxRangeDays"/>; a RequestValidationException, HTTP 422, otherwise, as for <c>from &gt; to</c>), per client and then per facility
    /// (<see cref="GpConcentrationRules"/>), for the owner's treemap. The total equals <see cref="GetSpread"/>'s total for the same range. Needs ViewRates tenant-wide as well as ViewAnalytics (403 <c>view_rates_required</c> from the service, so an export cannot slip past the controller's gate).
    /// A client or facility under <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments is folded into an Other block and a report with fewer assignments in all is reduced to its N. Assignments on a confidential job the caller may not see are left out.</summary>
    [QueryMethod]
    Task<GpConcentrationReportModel> GetGpConcentration(DateOnly from, DateOnly to);

    /// <summary>Chunk 68d: where the agency's clinicians are working today, one row per facility (heads, soonest end, open orders, GP for the next seven days) with a point for the map; rows with no usable point are listed and counted, never placed. Needs ViewAnalytics only: a caller
    /// without tenant-wide ViewRates gets every GP field null and <c>CanViewRates</c> false (200, not 403), and a facility with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments shows no GP. Assignments and open orders of a confidential job the caller may not see are left out.
    /// With <paramref name="includeFlows"/>, home-state to work-state flows (aggregates of at least the minimum sample size; offered when 60% of clinicians on assignment have a home state); otherwise <c>Flows</c> is null. "Today" is the UTC date.</summary>
    [QueryMethod]
    Task<PlacementMapReportModel> GetPlacementMap(bool includeFlows);

    /// <summary>TIER0-CHUNK20-SPEC.md §5 — the fixed catalog of this feature's eight existing
    /// reports (Decision 3's classification table; this entry point does not list itself as a
    /// ninth row — see PROGRESS.md's Chunk 20 Session 1 entry for a §7/Definition-of-done
    /// wording discrepancy this surfaced, flagged rather than silently resolved). Pure, static, no
    /// TenantContext access at all: nothing about which reports exist or what type each one is
    /// varies per tenant. Still dispatched through IMediator like every other method here (no
    /// exception carved out for doing no I/O) — Services.Core/AGENTS.md's Chunk 17 note on this
    /// project's blanket “every controller dispatches through IMediator” rule.</summary>
    [QueryMethod]
    Task<ListItemsModel<AnalyticsReportCatalogEntryModel>> GetReportCatalog();
}

[ScopedLifetime]
public class AnalyticsService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService) : ServiceBase(serviceConfiguration), IAnalyticsService
{
    /// <summary>Decision 7's documented fallback when a pipeline's Active-kind stages don't add
    /// up to a usable SLA estimate (any null TargetDays, or a zero sum).</summary>
    public const int DefaultMaturityWindowDays = 30;

    /// <summary>Decision 8's fixed default window for every date-filterable report when the
    /// caller supplies neither bound (or fills in the missing one of a partial pair).</summary>
    public const int DefaultWindowDays = 90;

    // ---------------------------------------------------------------- funnel (Decision 6: gated)

    public async Task<FunnelReportModel> GetFunnel(Guid? jobId, AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);
        var pipelineId = await ResolvePipelineId(jobId);
        var maturityWindowDays = await GetMaturityWindow(pipelineId);
        var maturityCutoff = DateTime.UtcNow.AddDays(-maturityWindowDays);

        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

        if (stages.Count == 0)
        {
            return new FunnelReportModel { ReportType = ReportTypeConstants.Cohort };
        }

        // Terminal-failure stages (Rejected/Withdrawn) are a drop-out, not a further rung of the funnel:
        // a ticket that lands there didn't "reach" every later-ordinal stage just because Rejected/
        // Withdrawn happens to sit after them on the board. Only forward-progress stages (Active,
        // OnHold) and the terminal-success stage (Hired) are funnel rows / count toward reach. Found
        // as a real bug (Chunk 36, 2026-09-26): a rejected/withdrawn ticket was being counted as having
        // reached Hired whenever Rejected/Withdrawn's ordinal happened to sort after Hired's.
        var funnelStages = stages.Where(x => x.Kind != StageKindConstants.Rejected && x.Kind != StageKindConstants.Withdrawn).ToList();

        if (funnelStages.Count == 0)
        {
            return new FunnelReportModel { ReportType = ReportTypeConstants.Cohort };
        }

        var ticketIdsQuery = jobId.HasValue
            ? TenantContext.Ticket.AsNoTracking().Where(x => x.JobId == jobId.Value)
            : TenantContext.Ticket.AsNoTracking().Where(x => x.Job!.PipelineId == pipelineId);

        var ticketIds = await ticketIdsQuery.Select(x => x.Id).ToListAsync();

        // Cohort entry = each ticket's own initial transition (FromStageId == null). Highest
        // ordinal reached = max PipelineStage.Ordinal among ALL of that ticket's transitions
        // (real or WasSkipped) — a skip row is still a "reached stage N or later" per §2/TicketStageTransition's
        // own doc comment, or intermediate-stage pass-through would silently undercount.
        var transitions = await TenantContext.TicketStageTransition.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId))
            .Select(x => new { x.TicketId, x.FromStageId, x.ToStageId, x.OccurredAt })
            .ToListAsync();

        var ordinalByStage = funnelStages.ToDictionary(x => x.Id, x => x.Ordinal);

        var entryByTicket = transitions
            .Where(x => x.FromStageId == null)
            .GroupBy(x => x.TicketId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.OccurredAt));

        var maxOrdinalByTicket = transitions
            .Where(x => ordinalByStage.ContainsKey(x.ToStageId))
            .GroupBy(x => x.TicketId)
            .ToDictionary(g => g.Key, g => g.Max(x => ordinalByStage[x.ToStageId]));

        var excludedForMaturity = 0;
        var cohort = new List<(Guid TicketId, int MaxOrdinal)>();

        foreach (var (ticketId, entryDate) in entryByTicket)
        {
            if (entryDate < rangeFrom || entryDate > rangeTo)
            {
                continue;
            }

            if (entryDate > maturityCutoff)
            {
                excludedForMaturity++;
                continue;
            }

            var maxOrdinal = maxOrdinalByTicket.TryGetValue(ticketId, out var mo) ? mo : funnelStages[0].Ordinal;
            cohort.Add((ticketId, maxOrdinal));
        }

        var report = new FunnelReportModel
        {
            ReportType = ReportTypeConstants.Cohort,
            CohortSize = cohort.Count,
            ExcludedForMaturity = excludedForMaturity,
        };

        int? previousReached = null;
        foreach (var stage in funnelStages)
        {
            var reached = cohort.Count(x => x.MaxOrdinal >= stage.Ordinal);

            report.Stages.Add(new FunnelStageModel
            {
                StageId = stage.Id,
                StageName = stage.Name,
                Ordinal = stage.Ordinal,
                ReachedCount = reached,
                PassThroughRate = previousReached is null
                    ? null
                    : AnalyticsSuppressionHelper.SuppressRate(previousReached.Value, previousReached.Value == 0 ? 0m : (decimal)reached / previousReached.Value),
            });

            previousReached = reached;
        }

        return report;
    }

    // ------------------------------------------------------------ time-in-stage (Decision 6: no)

    public async Task<TimeInStageReportModel> GetTimeInStage(Guid? jobId)
    {
        var stagesQuery = TenantContext.PipelineStage.AsNoTracking().AsQueryable();
        if (jobId.HasValue)
        {
            var pipelineId = await ResolvePipelineId(jobId);
            stagesQuery = stagesQuery.Where(x => x.PipelineId == pipelineId);
        }

        var stages = await stagesQuery.ToListAsync();

        var ticketsQuery = TenantContext.Ticket.AsNoTracking().AsQueryable();
        if (jobId.HasValue)
        {
            ticketsQuery = ticketsQuery.Where(x => x.JobId == jobId.Value);
        }

        var tickets = await ticketsQuery
            .Select(x => new { x.Id, x.CandidateId, x.JobId, x.CurrentStageId, x.CurrentStageEnteredAt })
            .ToListAsync();

        var ticketIds = tickets.Select(x => x.Id).ToList();

        var transitions = await TenantContext.TicketStageTransition.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId))
            .Select(x => new { x.TicketId, x.ToStageId, x.OccurredAt, x.WasSkipped })
            .ToListAsync();

        // Completed dwell intervals: for each ticket, order its transitions, and pair each real
        // (non-skipped) entry into a stage with whatever transition comes immediately after it —
        // that gap is a completed occupancy of the stage the ticket actually sat in. A skip row
        // never represents real dwell time, so it is never used as an interval's START, though it
        // (and any other transition) can validly be the END that closes out a real interval.
        var intervalsByStage = new Dictionary<Guid, List<double>>();

        foreach (var ticketTransitions in transitions.GroupBy(x => x.TicketId))
        {
            var ordered = ticketTransitions.OrderBy(x => x.OccurredAt).ToList();
            for (var i = 0; i < ordered.Count - 1; i++)
            {
                var current = ordered[i];
                if (current.WasSkipped)
                {
                    continue;
                }

                var days = (ordered[i + 1].OccurredAt - current.OccurredAt).TotalDays;
                if (!intervalsByStage.TryGetValue(current.ToStageId, out var list))
                {
                    list = [];
                    intervalsByStage[current.ToStageId] = list;
                }

                list.Add(days);
            }
        }

        var now = DateTime.UtcNow;
        var candidateNames = await TenantContext.Candidate.AsNoTracking()
            .Where(x => tickets.Select(t => t.CandidateId).Contains(x.Id))
            .Select(x => new { x.Id, x.FirstName, x.LastName })
            .ToDictionaryAsync(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());

        var jobTitles = await TenantContext.Job.AsNoTracking()
            .Where(x => tickets.Select(t => t.JobId).Contains(x.Id))
            .Select(x => new { x.Id, x.Title })
            .ToDictionaryAsync(x => x.Id, x => x.Title);

        var report = new TimeInStageReportModel { ReportType = ReportTypeConstants.Snapshot };

        foreach (var stage in stages)
        {
            var currentTickets = tickets.Where(x => x.CurrentStageId == stage.Id).ToList();
            var medianDays = intervalsByStage.TryGetValue(stage.Id, out var intervals)
                ? AnalyticsMath.Median(intervals)
                : null;

            // BoardStageTime is the one place "days in stage" is computed, shared with the board's card signals (Chunk 52a).
            var stalled = currentTickets
                .Where(x => BoardStageTime.IsStalled(stage.Kind, stage.TargetDays, BoardStageTime.Days(x.CurrentStageEnteredAt, now)))
                .ToList();

            report.Stages.Add(new StageQueueModel
            {
                StageId = stage.Id,
                StageName = stage.Name,
                CurrentCount = currentTickets.Count,
                MedianHistoricalDays = medianDays,
                StalledCount = stalled.Count,
            });

            foreach (var ticket in stalled)
            {
                report.StalledTickets.Add(new StalledTicketModel
                {
                    TicketId = ticket.Id,
                    CandidateId = ticket.CandidateId,
                    CandidateDisplayName = candidateNames.TryGetValue(ticket.CandidateId, out var name) ? name : string.Empty,
                    JobId = ticket.JobId,
                    JobTitle = jobTitles.TryGetValue(ticket.JobId, out var title) ? title : string.Empty,
                    StageId = stage.Id,
                    StageName = stage.Name,
                    DaysInStage = BoardStageTime.WholeDays(ticket.CurrentStageEnteredAt, now),
                    TargetDays = stage.TargetDays!.Value,
                });
            }
        }

        return report;
    }

    // ---------------------------------------------------------- time-to-fill/hire (Decision 6: no)

    public async Task<TimeToFillHireReportModel> GetTimeToFillHire(Guid? jobId, AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);

        // Time-to-fill is per-Opening (FEATURES.md §3.4's evergreen-role reasoning) and Opening
        // already carries its own per-headcount ApprovedAt/ClosedAt — no need to reach into
        // JobEvent.Approved at all, which sidesteps the "a Job can have more than one Approved
        // event" ambiguity §2 flagged: each Opening's own approval is unambiguous regardless of
        // how many times the parent Job itself was (re)approved.
        var openingsQuery = TenantContext.Opening.AsNoTracking()
            .Where(x => x.FilledByTicketId != null && x.ApprovedAt != null && x.ClosedAt != null);
        if (jobId.HasValue)
        {
            openingsQuery = openingsQuery.Where(x => x.JobId == jobId.Value);
        }

        var openings = await openingsQuery
            .Select(x => new { x.ApprovedAt, x.ClosedAt })
            .ToListAsync();

        var fillDays = openings
            .Where(x => x.ClosedAt!.Value >= rangeFrom && x.ClosedAt.Value <= rangeTo)
            .Select(x => (x.ClosedAt!.Value - x.ApprovedAt!.Value).TotalDays)
            .ToList();

        // Time-to-hire: cohort entry (first transition, FromStageId == null) to the transition
        // that reached a Hired-kind stage, per ticket.
        var ticketsQuery = TenantContext.Ticket.AsNoTracking().AsQueryable();
        if (jobId.HasValue)
        {
            ticketsQuery = ticketsQuery.Where(x => x.JobId == jobId.Value);
        }

        var ticketIds = await ticketsQuery.Select(x => x.Id).ToListAsync();

        var transitions = await TenantContext.TicketStageTransition.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId))
            .Select(x => new { x.TicketId, x.FromStageId, x.ToStageId, x.OccurredAt, x.WasSkipped })
            .ToListAsync();

        var hiredStageIds = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.Kind == StageKindConstants.Hired)
            .Select(x => x.Id)
            .ToListAsync();
        var hiredStageIdSet = hiredStageIds.ToHashSet();

        var hireDays = new List<double>();

        foreach (var ticketTransitions in transitions.GroupBy(x => x.TicketId))
        {
            var list = ticketTransitions.ToList();
            var entry = list.Where(x => x.FromStageId == null).Select(x => x.OccurredAt).DefaultIfEmpty().Min();
            if (entry == default)
            {
                continue;
            }

            // Real (non-skipped) move into a Hired-kind stage — the actual hire event.
            var hireEvent = list
                .Where(x => !x.WasSkipped && hiredStageIdSet.Contains(x.ToStageId))
                .OrderBy(x => x.OccurredAt)
                .Select(x => (DateTime?)x.OccurredAt)
                .FirstOrDefault();

            if (hireEvent is null || hireEvent.Value < rangeFrom || hireEvent.Value > rangeTo)
            {
                continue;
            }

            hireDays.Add((hireEvent.Value - entry).TotalDays);
        }

        return new TimeToFillHireReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            FilledOpeningCount = fillDays.Count,
            MedianTimeToFillDays = AnalyticsMath.Median(fillDays),
            HiredTicketCount = hireDays.Count,
            MedianTimeToHireDays = AnalyticsMath.Median(hireDays),
        };
    }

    // --------------------------------------------------------- source-effectiveness (Decision 6: gated)

    public async Task<SourceEffectivenessReportModel> GetSourceEffectiveness(Guid? jobId, AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);

        var ticketsQuery = TenantContext.Ticket.AsNoTracking().AsQueryable();
        if (jobId.HasValue)
        {
            ticketsQuery = ticketsQuery.Where(x => x.JobId == jobId.Value);
        }

        var tickets = await ticketsQuery
            .Select(x => new { x.Id, x.CandidateId, x.JobId, x.CreatedTimestamp, x.CurrentStage!.Kind })
            .ToListAsync();

        if (tickets.Count == 0)
        {
            return new SourceEffectivenessReportModel { ReportType = ReportTypeConstants.Cohort };
        }

        var ticketIds = tickets.Select(x => x.Id).ToList();
        var candidateIds = tickets.Select(x => x.CandidateId).Distinct().ToList();
        var jobIds = tickets.Select(x => x.JobId).Distinct().ToList();

        var entryByTicket = (await TenantContext.TicketStageTransition.AsNoTracking()
                .Where(x => ticketIds.Contains(x.TicketId) && x.FromStageId == null)
                .Select(x => new { x.TicketId, x.OccurredAt })
                .ToListAsync())
            .GroupBy(x => x.TicketId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.OccurredAt));

        var pipelineIdByJob = await TenantContext.Job.AsNoTracking()
            .Where(x => jobIds.Contains(x.Id))
            .Select(x => new { x.Id, x.PipelineId })
            .ToDictionaryAsync(x => x.Id, x => x.PipelineId);

        var maturityWindowByPipeline = new Dictionary<Guid, int>();

        var sourceHistory = await TenantContext.CandidateSourceHistory.AsNoTracking()
            .Where(x => candidateIds.Contains(x.CandidateId))
            .Select(x => new { x.CandidateId, x.Source, x.ValidFrom, x.ValidTo })
            .ToListAsync();

        var candidateFallbackSource = await TenantContext.Candidate.AsNoTracking()
            .Where(x => candidateIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Source })
            .ToDictionaryAsync(x => x.Id, x => x.Source);

        var excludedForMaturity = 0;
        var rows = new Dictionary<string, (int Applications, int Hires)>();

        foreach (var ticket in tickets)
        {
            if (!entryByTicket.TryGetValue(ticket.Id, out var entryDate))
            {
                continue;
            }

            if (entryDate < rangeFrom || entryDate > rangeTo)
            {
                continue;
            }

            var pipelineId = pipelineIdByJob.TryGetValue(ticket.JobId, out var pid) ? pid : Guid.Empty;
            if (!maturityWindowByPipeline.TryGetValue(pipelineId, out var windowDays))
            {
                windowDays = await GetMaturityWindow(pipelineId);
                maturityWindowByPipeline[pipelineId] = windowDays;
            }

            if (entryDate > DateTime.UtcNow.AddDays(-windowDays))
            {
                excludedForMaturity++;
                continue;
            }

            // Effective-dated: the source in effect AT TICKET CREATION, never the candidate's
            // current source — a later correction must not rewrite historical attribution
            // (CandidateSourceHistory's own reason for existing).
            var effective = sourceHistory
                .Where(x => x.CandidateId == ticket.CandidateId
                    && x.ValidFrom <= ticket.CreatedTimestamp
                    && (x.ValidTo == null || x.ValidTo > ticket.CreatedTimestamp))
                .OrderByDescending(x => x.ValidFrom)
                .Select(x => x.Source)
                .FirstOrDefault();

            var source = effective ?? (candidateFallbackSource.TryGetValue(ticket.CandidateId, out var fallback) ? fallback : null);
            var key = string.IsNullOrWhiteSpace(source) ? "(unspecified)" : source;

            rows.TryGetValue(key, out var existing);
            var isHired = ticket.Kind == StageKindConstants.Hired;
            rows[key] = (existing.Applications + 1, existing.Hires + (isHired ? 1 : 0));
        }

        var report = new SourceEffectivenessReportModel { ReportType = ReportTypeConstants.Cohort, ExcludedForMaturity = excludedForMaturity };
        foreach (var (source, (applications, hires)) in rows.OrderByDescending(x => x.Value.Applications))
        {
            report.Sources.Add(new SourceEffectivenessRowModel
            {
                Source = source,
                ApplicationCount = applications,
                HireCount = hires,
                PassThroughToHiredRate = AnalyticsSuppressionHelper.SuppressRate(applications, applications == 0 ? 0m : (decimal)hires / applications),
            });
        }

        return report;
    }

    // ------------------------------------------------------------- hires-over-time (Decision 6: no)

    public async Task<HiresOverTimeReportModel> GetHiresOverTime(Guid? jobId, AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);

        var ticketsQuery = TenantContext.Ticket.AsNoTracking().AsQueryable();
        if (jobId.HasValue)
        {
            ticketsQuery = ticketsQuery.Where(x => x.JobId == jobId.Value);
        }

        var ticketIds = await ticketsQuery.Select(x => x.Id).ToListAsync();

        var hiredStageIds = (await TenantContext.PipelineStage.AsNoTracking()
                .Where(x => x.Kind == StageKindConstants.Hired)
                .Select(x => x.Id)
                .ToListAsync())
            .ToHashSet();

        var hireDates = await TenantContext.TicketStageTransition.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId) && !x.WasSkipped)
            .Select(x => new { x.ToStageId, x.OccurredAt })
            .Where(x => hiredStageIds.Contains(x.ToStageId))
            .Select(x => x.OccurredAt)
            .Where(x => x >= rangeFrom && x <= rangeTo)
            .ToListAsync();

        return new HiresOverTimeReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            Buckets = hireDates
            .GroupBy(x => StartOfWeek(x))
            .OrderBy(x => x.Key)
            .Select(g => new HiresOverTimeBucketModel { BucketStart = DateOnly.FromDateTime(g.Key), HireCount = g.Count() })
            .ToList()
        };
    }

    // -------------------------------------------------------------- pipeline-counts (Decision 6: no)

    public async Task<PipelineStageCountsReportModel> GetPipelineCounts(Guid? jobId)
    {
        var stagesQuery = TenantContext.PipelineStage.AsNoTracking().AsQueryable();
        var ticketsQuery = TenantContext.Ticket.AsNoTracking().AsQueryable();

        if (jobId.HasValue)
        {
            var pipelineId = await ResolvePipelineId(jobId);
            stagesQuery = stagesQuery.Where(x => x.PipelineId == pipelineId);
            ticketsQuery = ticketsQuery.Where(x => x.JobId == jobId.Value);
        }

        var stages = await stagesQuery.ToListAsync();
        var counts = await ticketsQuery
            .GroupBy(x => x.CurrentStageId)
            .Select(g => new { StageId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.StageId, x => x.Count);

        return new PipelineStageCountsReportModel
        {
            ReportType = ReportTypeConstants.Snapshot,
            Stages = stages
            .Select(stage => new PipelineStageCountModel
            {
                StageId = stage.Id,
                StageName = stage.Name,
                Kind = stage.Kind,
                Count = counts.TryGetValue(stage.Id, out var count) ? count : 0,
            })
            .ToList()
        };
    }

    // --------------------------------------------------------- application-drop-off (Decision 6: gated)

    public async Task<ApplicationDropOffReportModel> GetApplicationDropOff(Guid jobId, AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);

        // TIER0-CHUNK20-SPEC.md §0 Decision 5 fix: pull every event for this one jobId (bounded
        // by one job's application traffic, not the tenant-wide volume Chunk 12 Decision 8's
        // performance concern was actually about), then gate COHORT MEMBERSHIP once on each
        // session's own Started-event date -- never per event type independently, which is the
        // real, shipped Chunk 12 bug this fixes (a session that started before rangeFrom and
        // submitted inside the window used to have its Started row excluded but its Submitted row
        // included, so SubmittedCount could exceed StartedCount and SubmittedRate could exceed
        // 100%). Mirrors GetFunnel/GetSourceEffectiveness's “gate membership once, then follow the
        // whole lifetime” shape exactly. ApplicationFunnelEvent's own doc comment confirms
        // SessionId is created once per form load, so Started (a flow-level, CustomFieldId == null
        // event) is exactly one row per session to anchor on -- no fallback needed for a session
        // with zero Started rows (confirmed absent as a real case at Session 0 verification).
        var allEvents = await TenantContext.ApplicationFunnelEvent.AsNoTracking()
            .Where(x => x.JobId == jobId)
            .Select(x => new { x.SessionId, x.CustomFieldId, x.EventType, x.OccurredAt })
            .ToListAsync();

        var entryBySession = allEvents
            .Where(x => x.EventType == ApplicationFunnelEventTypeConstants.Started)
            .GroupBy(x => x.SessionId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.OccurredAt));

        var cohortSessionIds = entryBySession
            .Where(kv => kv.Value >= rangeFrom && kv.Value <= rangeTo)
            .Select(kv => kv.Key)
            .ToHashSet();

        // Every event for a cohort session counts regardless of when it individually occurred --
        // a session that entered inside the window but submitted (or answered a later question)
        // after rangeTo is still fully counted, the same “don't just move the bug” requirement
        // the regression tests below check for.
        var events = allEvents.Where(x => cohortSessionIds.Contains(x.SessionId)).ToList();

        var startedSessions = events.Where(x => x.EventType == ApplicationFunnelEventTypeConstants.Started)
            .Select(x => x.SessionId).Distinct().Count();
        var submittedSessions = events.Where(x => x.EventType == ApplicationFunnelEventTypeConstants.Submitted)
            .Select(x => x.SessionId).Distinct().Count();

        var questions = await TenantContext.JobCustomField.AsNoTracking()
            .Where(x => x.JobId == jobId)
            .OrderBy(x => x.DisplayOrder)
            .Select(x => new { x.CustomFieldId, Label = x.CustomField!.Name })
            .ToListAsync();

        var report = new ApplicationDropOffReportModel
        {
            ReportType = ReportTypeConstants.Cohort,
            StartedCount = startedSessions,
            SubmittedCount = submittedSessions,
            SubmittedRate = AnalyticsSuppressionHelper.SuppressRate(
                startedSessions, startedSessions == 0 ? 0m : (decimal)submittedSessions / startedSessions),
        };

        foreach (var question in questions)
        {
            var viewed = events.Where(x => x.EventType == ApplicationFunnelEventTypeConstants.QuestionViewed && x.CustomFieldId == question.CustomFieldId)
                .Select(x => x.SessionId).Distinct().Count();
            var answered = events.Where(x => x.EventType == ApplicationFunnelEventTypeConstants.QuestionAnswered && x.CustomFieldId == question.CustomFieldId)
                .Select(x => x.SessionId).Distinct().Count();

            report.Questions.Add(new QuestionDropOffRowModel
            {
                CustomFieldId = question.CustomFieldId,
                QuestionLabel = question.Label,
                ViewedCount = viewed,
                AnsweredRate = AnalyticsSuppressionHelper.SuppressRate(viewed, viewed == 0 ? 0m : (decimal)answered / viewed),
            });
        }

        return report;
    }

    // ------------------------------------------------------- time-to-first-posted (Decision 6: no)

    public async Task<TimeToFirstPostedReportModel> GetTimeToFirstPosted(AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);

        var events = await TenantContext.JobEvent.AsNoTracking()
            .Where(x => x.EventType == JobEventTypeConstants.Approved || x.EventType == JobEventTypeConstants.Posted)
            .Select(x => new { x.JobId, x.EventType, x.OccurredAt })
            .ToListAsync();

        var days = new List<double>();
        var postedJobCount = 0;

        foreach (var jobEvents in events.GroupBy(x => x.JobId))
        {
            // A Job can have more than one Approved and more than one Posted event (re-approval
            // after Reopened; a repost after being taken down) — §2's confirmed finding. The
            // EARLIEST of each anchors this report: the earliest approval is when the requisition
            // was first cleared to go live, and the earliest posting is the actual "first
            // posted" moment the report name promises; a later re-approval/repost is not a
            // second "first" by definition.
            var firstApproved = jobEvents.Where(x => x.EventType == JobEventTypeConstants.Approved)
                .Select(x => (DateTime?)x.OccurredAt).OrderBy(x => x).FirstOrDefault();
            var firstPosted = jobEvents.Where(x => x.EventType == JobEventTypeConstants.Posted)
                .Select(x => (DateTime?)x.OccurredAt).OrderBy(x => x).FirstOrDefault();

            if (firstApproved is null || firstPosted is null || firstPosted.Value < firstApproved.Value)
            {
                continue;
            }

            if (firstPosted.Value < rangeFrom || firstPosted.Value > rangeTo)
            {
                continue;
            }

            postedJobCount++;
            days.Add((firstPosted.Value - firstApproved.Value).TotalDays);
        }

        return new TimeToFirstPostedReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            PostedJobCount = postedJobCount,
            MedianDaysToFirstPosted = AnalyticsMath.Median(days),
        };
    }

    // ----------------------------------------------------------- offer-acceptance (Decision 6: gated, Chunk 27)

    /// <summary>Chunk 27 -- one of TIER0-CHUNK12/20-SPEC.md's two ROADMAP-flagged deferred
    /// metrics. Classified Cohort: group offers by ExtendedAt within the requested window and
    /// follow each to its eventual outcome, same shape as Funnel/SourceEffectiveness. The
    /// maturity gate is this chunk's own interpretive call -- no PipelineStage.TargetDays
    /// concept applies to an Offer, so "has this offer reached a terminal status" (anything but
    /// Extended) stands in for a fixed day-count window; an offer still sitting in Extended
    /// hasn't resolved yet and is excluded from every count/rate, reported via
    /// ExcludedForMaturity for transparency. Rescinded is a company-initiated withdrawal, not a
    /// candidate decision, so it is excluded from AcceptanceRate's denominator and reported as
    /// its own count.</summary>
    public async Task<OfferAcceptanceReportModel> GetOfferAcceptance(Guid? jobId, AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);

        var offersQuery = TenantContext.Offer.AsNoTracking()
            .Where(x => x.ExtendedAt != null && x.ExtendedAt >= rangeFrom && x.ExtendedAt <= rangeTo);
        if (jobId.HasValue)
        {
            offersQuery = offersQuery.Where(x => x.Ticket!.JobId == jobId.Value);
        }

        var offers = await offersQuery
            .Select(x => new
            {
                x.Status,
                ReasonName = x.OfferDeclineReason != null ? x.OfferDeclineReason.Name : null,
            })
            .ToListAsync();

        var report = new OfferAcceptanceReportModel
        {
            ReportType = ReportTypeConstants.Cohort,
            ExtendedCount = offers.Count,
            ExcludedForMaturity = offers.Count(x => x.Status == OfferStatusConstants.Extended),
            AcceptedCount = offers.Count(x => x.Status == OfferStatusConstants.Accepted),
            DeclinedCount = offers.Count(x => x.Status == OfferStatusConstants.Declined),
            RescindedCount = offers.Count(x => x.Status == OfferStatusConstants.Rescinded),
        };

        var resolvedCount = report.AcceptedCount + report.DeclinedCount;
        report.AcceptanceRate = AnalyticsSuppressionHelper.SuppressRate(
            resolvedCount, resolvedCount == 0 ? 0m : (decimal)report.AcceptedCount / resolvedCount);

        report.DeclineReasons = offers
            .Where(x => x.Status == OfferStatusConstants.Declined)
            .GroupBy(x => string.IsNullOrWhiteSpace(x.ReasonName) ? "(unspecified)" : x.ReasonName!)
            .Select(g => new OfferDeclineReasonBreakdownRowModel { ReasonName = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .ToList();

        return report;
    }

    // ------------------------------------------------------------- interviewer-load (Decision 6: no, Chunk 27)

    /// <summary>Chunk 27 -- the second ROADMAP-flagged deferred metric. Classified Activity: the
    /// calibration half groups submitted scorecards by their own SubmittedAt occurrence date,
    /// same shape as TimeToFillHire/HiresOverTime/TimeToFirstPosted. UpcomingPanelCount is
    /// deliberately a current, non-date-ranged snapshot embedded in the same response --
    /// precedented by TimeInStageReportModel (Snapshot) also embedding a non-windowed
    /// StalledTickets list; here Activity stays the dominant classification because the
    /// calibration half is this report's primary, date-filterable content and "load" is a small
    /// supplementary field, not the other way around. Median, not mean, per FEATURES.md's own
    /// "median-with-distribution rather than bare means" statistical-hygiene principle -- same
    /// reasoning every other report here already follows via AnalyticsMath.Median.</summary>
    public async Task<InterviewerLoadReportModel> GetInterviewerLoad(Guid? jobId, AnalyticsDateRangeModel range)
    {
        var (rangeFrom, rangeTo) = ResolveRange(range.From, range.To);

        var submissionsQuery = TenantContext.ScorecardSubmission.AsNoTracking()
            .Where(x => x.Status == ScorecardSubmissionStatusConstants.Submitted
                && x.SubmittedAt != null && x.SubmittedAt >= rangeFrom && x.SubmittedAt <= rangeTo);
        if (jobId.HasValue)
        {
            submissionsQuery = submissionsQuery.Where(x => x.InterviewKit!.InterviewPanel!.Ticket!.JobId == jobId.Value);
        }

        // Defensive: OverallRecommendation is nullable in the schema even though the entity's own
        // doc comment implies it is always set once Submitted -- don't assume, filter it out.
        var submissions = await submissionsQuery
            .Where(x => x.OverallRecommendation != null)
            .Select(x => new { x.InterviewerUserId, x.OverallRecommendation })
            .ToListAsync();

        var ratingsByInterviewer = submissions
            .GroupBy(x => x.InterviewerUserId)
            .ToDictionary(g => g.Key, g => g.Select(x => (double)x.OverallRecommendation!.Value).ToList());

        var upcomingPanelsQuery = TenantContext.InterviewPanelParticipant.AsNoTracking()
            .Where(x => x.InterviewPanel!.Status == InterviewPanelStatusConstants.Scheduled
                && x.InterviewPanel.ScheduledStart >= DateTime.UtcNow);
        if (jobId.HasValue)
        {
            upcomingPanelsQuery = upcomingPanelsQuery.Where(x => x.InterviewPanel!.Ticket!.JobId == jobId.Value);
        }

        var upcomingByInterviewer = await upcomingPanelsQuery
            .GroupBy(x => x.UserId)
            .Select(g => new { InterviewerUserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.InterviewerUserId, x => x.Count);

        var interviewerIds = ratingsByInterviewer.Keys.Union(upcomingByInterviewer.Keys).ToList();

        var displayNames = await TenantContext.UserAccount.AsNoTracking()
            .Where(x => interviewerIds.Contains(x.UserId))
            .Select(x => new { x.UserId, x.FullName })
            .ToDictionaryAsync(x => x.UserId, x => x.FullName);

        var allRatings = submissions.Select(x => (double)x.OverallRecommendation!.Value).ToList();

        var report = new InterviewerLoadReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            SubmittedCount = submissions.Count,
            TenantMedianOverallRating = AnalyticsMath.Median(allRatings),
        };

        foreach (var interviewerId in interviewerIds)
        {
            var ratings = ratingsByInterviewer.TryGetValue(interviewerId, out var r) ? r : [];

            report.Interviewers.Add(new InterviewerLoadRowModel
            {
                InterviewerUserId = interviewerId,
                InterviewerDisplayName = displayNames.TryGetValue(interviewerId, out var name) ? name : "(unknown user)",
                SubmittedCount = ratings.Count,
                MedianOverallRating = ratings.Count >= AnalyticsSuppressionHelper.MinimumSampleSize
                    ? AnalyticsMath.Median(ratings)
                    : null,
                UpcomingPanelCount = upcomingByInterviewer.TryGetValue(interviewerId, out var count) ? count : 0,
            });
        }

        return report;
    }

    // ------------------------------------------------------------ report-catalog (TIER0-CHUNK20-SPEC.md §5)

    // ------------------------------------------------- flow reports (Chunk 52f; Decision 6: small-N gated)

    public async Task<StageFlowReportModel> GetStageFlow(Guid jobId, DateOnly from, DateOnly to)
    {
        ValidateDayRange(from, to);
        var job = await LoadAccessibleJob(jobId);

        var stages = await LoadPipelineStages(job.PipelineId);
        var moves = await LoadJobMoves(jobId, to);

        var stageIds = stages.Select(x => x.Id).ToList();
        var (days, ticketCount) = StageFlowReplay.Replay(moves, stageIds, from, to);

        var suppressed = ticketCount < AnalyticsSuppressionHelper.MinimumSampleSize;

        var report = new StageFlowReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            JobId = jobId,
            From = from,
            To = to,
            TicketCount = ticketCount,
            IsSuppressed = suppressed,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            Stages = stages.Select(x => new StageFlowStageModel { StageId = x.Id, StageName = x.Name, Ordinal = x.Ordinal, Kind = x.Kind }).ToList(),
        };

        // Per-stage counts of a job with so few tickets point at single people, so the whole series is withheld; N stays.
        if (!suppressed)
        {
            for (var d = 0; d < days.Count; d++)
            {
                report.Days.Add(new StageFlowDayModel { Date = from.AddDays(d), Counts = [.. days[d]] });
            }
        }

        return report;
    }

    public async Task<StageDurationsReportModel> GetStageDurations(Guid jobId, Guid stageId, DateOnly from, DateOnly to)
    {
        ValidateDayRange(from, to);
        var job = await LoadAccessibleJob(jobId);

        var stage = await TenantContext.PipelineStage.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == stageId && x.PipelineId == job.PipelineId)
            .ThrowIfNotFoundAsync(nameof(GetStageDurations));

        // A stay belongs to the range by the day it ENDED, so moves are loaded up to the end of `to`; a stay that started long before `from` still counts.
        var moves = await LoadJobMoves(jobId, to);
        var rangeStart = StageFlowReplay.StartOfDayUtc(from);
        var rangeEnd = StageFlowReplay.StartOfDayUtc(to.AddDays(1));

        var stays = StageFlowReplay.CompletedStays(moves, stageId)
            .Where(x => x.ExitedAt >= rangeStart && x.ExitedAt < rangeEnd)
            .ToList();

        var suppressed = stays.Count < AnalyticsSuppressionHelper.MinimumSampleSize;

        var report = new StageDurationsReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            JobId = jobId,
            StageId = stage.Id,
            StageName = stage.Name,
            From = from,
            To = to,
            TargetDays = stage.TargetDays,
            StayCount = stays.Count,
            IsSuppressed = suppressed,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            RollingWindow = StageFlowReplay.RollingWindow,
        };

        if (suppressed)
        {
            return report;
        }

        var days = stays.Select(x => Math.Round((x.ExitedAt - x.EnteredAt).TotalDays, 2)).ToList();
        var rolling = StageFlowReplay.RollingAverage(days);

        for (var i = 0; i < stays.Count; i++)
        {
            report.Points.Add(new StageDurationPointModel
            {
                TicketId = stays[i].TicketId,
                ExitDate = DateOnly.FromDateTime(stays[i].ExitedAt),
                DaysInStage = days[i],
                RollingAverageDays = rolling[i] is { } r ? Math.Round(r, 2) : null,
            });
        }

        report.AverageDays = Math.Round(days.Average(), 2);
        return report;
    }

    // ------------------------------------------------- job-board yield (Chunk 55c; Decision 6: small-N gated)

    public async Task<SourceYieldReportModel> GetSourceYield(DateOnly from, DateOnly to, string? specialty)
    {
        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > SourceYieldRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {SourceYieldRules.MaxRangeDays} days.");
        }

        var wantedSpecialty = string.IsNullOrWhiteSpace(specialty) ? null : specialty.Trim();

        var (cohort, specialties) = await LoadYieldCohort(await VisibleYieldTickets(), from, to, wantedSpecialty);
        var yieldTickets = cohort.Select(x => x.Ticket).ToList();

        var sources = SourceYieldRules.Summarise(yieldTickets);

        return new SourceYieldReportModel
        {
            ReportType = ReportTypeConstants.Cohort,
            From = from,
            To = to,
            Specialty = wantedSpecialty,
            Specialties = specialties,
            TicketCount = cohort.Count,
            ChartedTicketCount = sources.Where(x => !x.IsSuppressed).Sum(x => x.TicketCount),
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            Stages = SourceYieldRules.Stages
                .Select(x => new SourceYieldStageModel { Stage = x, Name = SourceYieldRules.Label(x), Description = SourceYieldRules.Description(x) })
                .ToList(),
            Sources = sources,
        };
    }

    /// <summary>Chunk 69: the tickets the caller may see for the yield reports: those of a confidential job only for someone who may see that job (ViewConfidentialJobs tenant-wide, or a role on it).</summary>
    private async Task<IQueryable<TenantEntity.Ticket>> VisibleYieldTickets()
    {
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        var userId = UserContextService.UserId;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        return tickets;
    }

    /// <summary>
    /// The cohort of the job-board yield (Chunk 55c), shared by the yield report and the cost-per-source report (Chunk 69) so their source keys, applied-day rule and buckets cannot drift: the visible tickets (narrowed to <paramref name="wantedSpecialty"/> when given)
    /// that applied between the two days (their initial transition, else the creation time), each reduced to its source key and the bucket it ended in; and the specialties of all visible jobs.
    /// </summary>
    private async Task<(List<(Guid TicketId, YieldTicket Ticket)> Cohort, List<string> Specialties)> LoadYieldCohort(IQueryable<TenantEntity.Ticket> visibleTickets, DateOnly from, DateOnly to, string? wantedSpecialty)
    {
        var tickets = visibleTickets;
        var specialties = await tickets
            .Where(x => x.Job!.Specialty != null && x.Job.Specialty != "")
            .Select(x => x.Job!.Specialty!)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        if (wantedSpecialty != null)
        {
            tickets = tickets.Where(x => x.Job!.Specialty == wantedSpecialty);
        }

        var rows = await tickets
            .Select(x => new
            {
                x.Id,
                x.IntegrationClientId,
                ClientName = x.IntegrationClient != null ? x.IntegrationClient.Name : null,
                x.Source,
                x.CreatedTimestamp,
                x.CurrentStageId,
                CurrentKind = x.CurrentStage!.Kind,
            })
            .ToListAsync();

        // The day a ticket applied is its initial transition (FromStageId == null), like the funnel and source effectiveness; the creation time only stands in for a ticket with no history.
        var ticketIds = tickets.Select(x => x.Id);
        var entryByTicket = (await TenantContext.TicketStageTransition.AsNoTracking()
                .Where(x => x.FromStageId == null && ticketIds.Contains(x.TicketId))
                .Select(x => new { x.TicketId, x.OccurredAt })
                .ToListAsync())
            .GroupBy(x => x.TicketId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.OccurredAt));

        var rangeStart = StageFlowReplay.StartOfDayUtc(from);
        var rangeEnd = StageFlowReplay.StartOfDayUtc(to.AddDays(1));
        var cohort = rows
            .Where(x =>
            {
                var entered = entryByTicket.TryGetValue(x.Id, out var at) ? at : x.CreatedTimestamp;
                return entered >= rangeStart && entered < rangeEnd;
            })
            .ToList();

        var cohortIds = cohort.Select(x => x.Id).ToList();
        var stageById = (await TenantContext.PipelineStage.AsNoTracking()
                .Select(x => new { x.Id, x.Ordinal, x.Kind, x.Milestone })
                .ToListAsync())
            .ToDictionary(x => x.Id, x => new ReachedStage(x.Ordinal, x.Kind, x.Milestone));

        // Every stage a ticket has had a transition into, skipped rows included (the funnel's rule: a jump over a stage still reached "that stage or later").
        var reachedByTicket = new Dictionary<Guid, List<ReachedStage>>();
        if (cohortIds.Count > 0)
        {
            var reachedPairs = await TenantContext.TicketStageTransition.AsNoTracking()
                .Where(x => cohortIds.Contains(x.TicketId))
                .Select(x => new { x.TicketId, x.ToStageId })
                .Distinct()
                .ToListAsync();

            foreach (var pair in reachedPairs)
            {
                if (!stageById.TryGetValue(pair.ToStageId, out var reachedStage))
                {
                    continue;
                }

                if (!reachedByTicket.TryGetValue(pair.TicketId, out var forTicket))
                {
                    forTicket = [];
                    reachedByTicket[pair.TicketId] = forTicket;
                }

                forTicket.Add(reachedStage);
            }
        }

        var yieldTickets = new List<(Guid TicketId, YieldTicket Ticket)>(cohort.Count);
        foreach (var row in cohort)
        {
            var reached = new List<ReachedStage>();
            if (reachedByTicket.TryGetValue(row.Id, out var recorded))
            {
                reached.AddRange(recorded);
            }

            if (stageById.TryGetValue(row.CurrentStageId, out var current))
            {
                reached.Add(current);
            }

            var name = SourceYieldRules.SourceName(row.ClientName, row.Source);
            yieldTickets.Add((row.Id, new YieldTicket(
                SourceYieldRules.SourceKey(row.IntegrationClientId, name),
                name,
                row.IntegrationClientId,
                SourceYieldRules.Classify(reached, row.CurrentKind))));
        }

        return (yieldTickets, specialties);
    }


    // ------------------------------------------------- cost per source (Chunk 69; Decision 7: small-N gated)

    public async Task<SourceRoiReportModel> GetSourceRoi(DateOnly from, DateOnly to)
    {
        var today = DateOnly.FromDateTime(NowUtc());
        (from, to) = SourceRoiRules.SnapToMonths(from, to, today);

        var canViewMoney = await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewRates);
        var visible = await VisibleYieldTickets();
        var (cohort, _) = await LoadYieldCohort(visible, from, to, null);
        var cohortIds = cohort.Select(x => x.TicketId).ToList();

        // A start is a non-cancelled assignment whose first day is today or earlier. Gross profit (the 62a spread estimate, to today) is only worked out for a caller who may see rates.
        var started = new Dictionary<Guid, decimal?>();
        foreach (var chunk in cohortIds.Chunk(1000))
        {
            var ids = chunk.ToList();
            var assignmentTicket = (await TenantContext.Assignment.AsNoTracking()
                    .Where(a => ids.Contains(a.TicketId) && a.StartDate <= today && a.Status != AssignmentStatusConstants.Cancelled)
                    .Select(a => new { a.Id, a.TicketId })
                    .ToListAsync())
                .ToDictionary(x => x.Id, x => x.TicketId);
            foreach (var ticketId in assignmentTicket.Values)
                started[ticketId] = null;

            if (!canViewMoney || assignmentTicket.Count == 0)
                continue;

            foreach (var source in await SpreadQueries.Load(TenantContext, visible.Where(t => ids.Contains(t.Id)), DateOnly.MinValue, today))
            {
                if (!assignmentTicket.TryGetValue(source.Assignment.Id, out var ticketId))
                    continue;

                var (spread, days) = SpreadRules.SpreadIn(source.Assignment, source.Assignment.Start, source.Assignment.End < today ? source.Assignment.End : today);
                started[ticketId] = days > 0 ? spread : null;
            }
        }

        var roiTickets = cohort
            .Select(x => new RoiTicket(x.Ticket.Key, x.Ticket.Name, x.Ticket.IntegrationClientId, x.Ticket.Stage, started.ContainsKey(x.TicketId), started.TryGetValue(x.TicketId, out var gp) ? gp : null))
            .ToList();

        // Spend is money: not even read without ViewRates.
        var spend = new List<RoiSpend>();
        if (canViewMoney)
        {
            spend = (await TenantContext.SourceSpend.AsNoTracking()
                    .Where(x => x.Month >= from && x.Month <= to)
                    .Select(x => new { x.SourceKey, Name = x.IntegrationClient != null ? x.IntegrationClient.Name : x.Source, x.IntegrationClientId, x.Month, x.Amount, x.Currency })
                    .ToListAsync())
                .Select(x => new RoiSpend(x.SourceKey, x.Name, x.IntegrationClientId, x.Month, x.Amount, x.Currency))
                .ToList();
        }

        var rows = SourceRoiRules.Build(roiTickets, spend, canViewMoney);

        return new SourceRoiReportModel
        {
            ReportType = ReportTypeConstants.Cohort,
            From = from,
            To = to,
            MonthCount = SourceRoiRules.MonthsBetween(from, to),
            CanViewMoney = canViewMoney,
            Currency = canViewMoney ? SourceRoiRules.CurrencyOf(spend) : null,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            ApplicationCount = cohort.Count,
            TotalSpend = canViewMoney ? SourceRoiRules.TotalSpend(spend) : null,
            TotalGrossProfit = canViewMoney ? rows.Where(x => !x.IsSuppressed).Sum(x => x.GrossProfit ?? 0m) : null,
            StartsWithoutRates = canViewMoney ? SourceRoiRules.StartsWithoutRates(roiTickets, rows) : 0,
            Rows = rows,
        };
    }

    // ------------------------------------------------- personnel-file completeness (Chunk 70; Decision 8: small-N gated)

    public async Task<FileCompletenessReportModel> GetFileCompleteness(string month)
    {
        var today = DateOnly.FromDateTime(NowUtc());
        var selected = FileCompletenessRules.ParseMonth(month, today, out var error);
        if (error != null)
            throw new RequestValidationException(nameof(month), error);

        var userId = UserContextService.UserId;
        var firstMonth = selected.AddMonths(-(FileCompletenessRules.TrendMonths - 1));
        var spanEnd = SourceSpendRules.LastOfMonth(selected);
        var showMeasureIds = await TenantContext.Company.AsNoTracking().Select(x => x.ShowHcssMeasureIds).FirstOrDefaultAsync();
        var canViewFiles = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewCandidates);

        // Visibility is the Source yield rule: a confidential job's placements only for someone who may see that job.
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        var excludesConfidential = false;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
            excludesConfidential = true;
        }

        // Placements: assignments (not people) that are not cancelled and have a day inside the 12 months.
        var assignments = await TenantContext.Assignment.AsNoTracking()
            .Where(a => tickets.Select(t => t.Id).Contains(a.TicketId) && a.Status != AssignmentStatusConstants.Cancelled && a.StartDate <= spanEnd && a.EndDate >= firstMonth)
            .Select(a => new
            {
                a.Id,
                a.TicketId,
                a.CandidateId,
                a.JobId,
                a.StartDate,
                a.EndDate,
                EmploymentType = a.Job!.EmploymentType,
                JobTitle = a.Job.Title,
                FacilityName = a.ClientFacility != null ? a.ClientFacility.Name : (a.Facility ?? a.Job.Facility),
                a.Candidate!.FirstName,
                a.Candidate.LastName,
                a.Candidate.Email,
            })
            .ToListAsync();
        var typed = assignments.Select(x => (Row: x, Type: FileCompletenessRules.AssignmentTypeOf(x.EmploymentType))).ToList();
        var judged = typed.Where(x => x.Type != FileCompletenessAssignmentTypeConstants.Unclassified).ToList();

        // The credential types that carry a role (retired ones too: their valid documents are still evidence).
        var roleRows = await TenantContext.CredentialType.AsNoTracking()
            .Where(x => x.Role != null)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new { x.Id, x.Name, Role = x.Role!.Value })
            .ToListAsync();
        var roleTypes = roleRows
            .GroupBy(x => x.Role)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<FileRoleType>)g.Select(x => new FileRoleType(x.Id, x.Name)).ToList());

        // The job's requirements as they stood at the end of the span, then per placement only the rows that existed by the end of its window, merged job > facility > client (Chunk 57c).
        var jobIds = judged.Select(x => x.Row.JobId).Distinct().ToList();
        var requirementRows = (await CredentialReadinessEngine.LoadRequirementRows(TenantContext, jobIds))
            .Where(x => DateOnly.FromDateTime(x.CreatedTimestamp) <= spanEnd)
            .ToLookup(x => x.JobId);

        var emails = judged.Select(x => CredentialReadinessEngine.NormalizeEmail(x.Row.Email)).Where(x => x != null).Select(x => x!).Distinct().ToList();
        var typeIds = requirementRows.SelectMany(x => x).Select(x => x.TypeId).Concat(roleRows.Select(x => x.Id)).Distinct().ToList();
        var wallet = (await CredentialReadinessEngine.LoadWallet(TenantContext, emails, typeIds))
            .ToLookup(
                x => (x.Email, x.TypeId),
                x => new FileCredential(x.Status, x.ExpiresOn, DateOnly.FromDateTime(x.CreatedTimestamp), x.ReviewedAt is { } at ? DateOnly.FromDateTime(at) : null));

        var placements = new List<FilePlacement>();
        var incomplete = new List<IncompleteFileModel>();
        var unclassifiedTexts = new List<string?>();
        for (var i = 0; i < FileCompletenessRules.TrendMonths; i++)
        {
            var first = firstMonth.AddMonths(i);
            foreach (var (row, type) in typed)
            {
                if (FileCompletenessRules.Window(row.StartDate, row.EndDate, first, today) is not { } window)
                    continue;

                if (type == FileCompletenessAssignmentTypeConstants.Unclassified)
                {
                    if (first == selected)
                        unclassifiedTexts.Add(row.EmploymentType);

                    continue;
                }

                var email = CredentialReadinessEngine.NormalizeEmail(row.Email);
                var required = CredentialReadinessEngine.MergeByJob(requirementRows[row.JobId].Where(x => DateOnly.FromDateTime(x.CreatedTimestamp) <= window.To))
                    .Where(x => x.IsRequired)
                    .Select(x => new FileRequiredItem(x.TypeId, x.Name, DateOnly.FromDateTime(x.CreatedTimestamp)))
                    .ToList();
                var gaps = FileCompletenessRules.JudgeFile(window, required, roleTypes, typeId => email == null ? [] : wallet[(email, typeId)]);
                placements.Add(new FilePlacement(first, type, gaps.Count == 0));

                if (first == selected && gaps.Count > 0 && canViewFiles)
                {
                    incomplete.Add(new IncompleteFileModel
                    {
                        AssignmentId = row.Id,
                        TicketId = row.TicketId,
                        CandidateId = row.CandidateId,
                        CandidateName = $"{row.FirstName} {row.LastName}".Trim(),
                        JobId = row.JobId,
                        JobTitle = row.JobTitle,
                        FacilityName = row.FacilityName,
                        AssignmentType = type,
                        StartDate = row.StartDate,
                        EndDate = row.EndDate,
                        Gaps = gaps,
                    });
                }
            }
        }

        var trend = FileCompletenessRules.Summarise(placements, selected, today, showMeasureIds);
        return new FileCompletenessReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            Month = selected,
            IsMonthComplete = selected < SourceSpendRules.FirstOfMonth(today),
            ShowMeasureIds = showMeasureIds,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            Strata = trend[^1].Strata,
            Trend = trend,
            Unclassified = FileCompletenessRules.Unclassified(unclassifiedTexts),
            CompetencyTypeNames = roleRows.Where(x => x.Role == CredentialTypeRoleConstants.Competency).Select(x => x.Name).ToList(),
            BackgroundCheckTypeNames = roleRows.Where(x => x.Role == CredentialTypeRoleConstants.BackgroundCheck).Select(x => x.Name).ToList(),
            ExcludesConfidential = excludesConfidential,
            CanViewFiles = canViewFiles,
            IncompleteFiles = incomplete
                .OrderBy(x => x.CandidateName, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.StartDate).ThenBy(x => x.JobTitle, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }

    // ------------------------------------------------- recruiter conversion leaderboard (Chunk 55b; Decision 6: small-N gated)

    public async Task<RecruiterConversionReportModel> GetRecruiterConversion(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > RecruiterConversionRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {RecruiterConversionRules.MaxRangeDays} days.");
        }

        // Visibility: tickets of a confidential job only for someone who may see that job (ViewConfidentialJobs tenant-wide, or a role on it).
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        var userId = UserContextService.UserId;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        var ticketIds = tickets.Select(x => x.Id);
        var rangeStart = StageFlowReplay.StartOfDayUtc(from);
        var rangeEnd = StageFlowReplay.StartOfDayUtc(to.AddDays(1));

        // One query per step (the same First-entry shape as My Desk): the earliest non-skipped transition of each ticket into the step's milestones over ALL history, kept only when it falls in the range.
        var firsts = new List<(DeskMetricConstants Step, Guid TicketId, DateTime At)>();
        foreach (var step in DeskRules.Metrics)
        {
            var found = await DeskRules.StepReached(TenantContext.TicketStageTransition.AsNoTracking(), TenantContext.PipelineStage.AsNoTracking(), step)
                .Where(x => ticketIds.Contains(x.TicketId))
                .GroupBy(x => x.TicketId)
                .Select(g => new { TicketId = g.Key, At = g.Min(x => x.OccurredAt) })
                .Where(first => first.At >= rangeStart && first.At < rangeEnd)
                .ToListAsync();

            firsts.AddRange(found.Select(x => (step, x.TicketId, x.At)));
        }

        var ids = firsts.Select(x => x.TicketId).Distinct().ToList();
        var ticketInfo = await TenantContext.Ticket.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.JobId, x.AssignedToUserId, JobRecruiterUserId = x.Job!.RecruiterUserId })
            .ToDictionaryAsync(x => x.Id);

        var jobIds = ticketInfo.Values.Select(x => x.JobId).Distinct().ToList();
        var historyByJob = (await TenantContext.JobRecruiterHistory.AsNoTracking()
                .Where(x => jobIds.Contains(x.JobId))
                .Select(x => new { x.JobId, x.RecruiterUserId, x.ValidFrom, x.ValidTo })
                .ToListAsync())
            .GroupBy(x => x.JobId)
            .ToDictionary(g => g.Key, g => g.Select(x => new RecruiterSpan(x.RecruiterUserId, x.ValidFrom, x.ValidTo)).ToList());

        var entries = new List<StepEntry>(firsts.Count);
        foreach (var (step, ticketId, at) in firsts)
        {
            if (!ticketInfo.TryGetValue(ticketId, out var info))
            {
                continue;
            }

            historyByJob.TryGetValue(info.JobId, out var spans);
            entries.Add(new StepEntry(step, at, RecruiterConversionRules.Attribute(at, spans ?? new List<RecruiterSpan>(), info.AssignedToUserId, info.JobRecruiterUserId)));
        }

        var recruiterIds = entries.Where(x => x.RecruiterUserId != null).Select(x => x.RecruiterUserId!.Value).Distinct().ToList();
        var names = (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => recruiterIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        var teamCounts = DeskRules.Metrics.Select(step => entries.Count(x => x.Step == step)).ToList();
        var recruiters = RecruiterConversionRules.Summarise(entries, names);

        // Chunk 62b: weekly targets (the four counted steps; spread is money and has no place on this tab). No target rows = no change to the report.
        var recruiterRowIds = recruiters.Where(x => x.RecruiterUserId != null).Select(x => x.RecruiterUserId!.Value).ToList();
        var targets = await RecruiterTargetQueries.Load(TenantContext, to, includeSpread: false, recruiterRowIds);
        var hasTargets = RecruiterConversionRules.AttachTargets(recruiters, targets, from, to);

        // Chunk 65a: speed to submit, activity-based like the tab (samples whose first submittal fell in the range), credited to the recruiter on the job at that moment.
        var speedEntries = await LoadSpeedEntries(userId, from, to);
        var teamSpeed = RecruiterConversionRules.AttachSpeed(recruiters, speedEntries);

        return new RecruiterConversionReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = from,
            To = to,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            Steps = DeskRules.Metrics
                .Select(x => new RecruiterConversionStepModel { Step = x, Name = x.ToString(), Description = RecruiterConversionRules.Description(x) })
                .ToList(),
            TeamStepCounts = teamCounts,
            TeamSubmitToInterviewRatio = AnalyticsSuppressionHelper.SuppressRate(teamCounts[0], RecruiterConversionRules.Ratio(teamCounts[1], teamCounts[0])),
            TeamSpeedToSubmitDays = teamSpeed,
            HasTargets = hasTargets,
            Recruiters = recruiters,
        };
    }

    /// <summary>Chunk 65a: the speed-to-submit samples whose first submittal fell in the range (anchors from a year before it), each with the recruiter credited at that moment: the job's history, else the ticket's assignee, else the job's recruiter.</summary>
    private async Task<List<(Guid? RecruiterUserId, SpeedSample Sample)>> LoadSpeedEntries(Guid userId, DateOnly from, DateOnly to)
    {
        var rangeStart = StageFlowReplay.StartOfDayUtc(from);
        var rangeEnd = StageFlowReplay.StartOfDayUtc(to.AddDays(1));
        var data = await SpeedToSubmitQueries.Load(TenantContext, await VisibleOpenings(), await VisibleJobsForAnalytics(userId), from.AddDays(-RecruiterConversionRules.MaxRangeDays), to);
        var samples = data.Samples().Where(x => x.FirstSubmittedAt is { } at && at >= rangeStart && at < rangeEnd && x.FirstTicketId != null).ToList();
        if (samples.Count == 0)
            return [];

        var ticketIds = samples.Select(x => x.FirstTicketId!.Value).Distinct().ToList();
        var ticketInfo = await TenantContext.Ticket.AsNoTracking()
            .Where(x => ticketIds.Contains(x.Id))
            .Select(x => new { x.Id, x.AssignedToUserId, JobRecruiterUserId = x.Job!.RecruiterUserId })
            .ToDictionaryAsync(x => x.Id);
        var jobIds = samples.Select(x => x.JobId).Distinct().ToList();
        var historyByJob = (await TenantContext.JobRecruiterHistory.AsNoTracking()
                .Where(x => jobIds.Contains(x.JobId))
                .Select(x => new { x.JobId, x.RecruiterUserId, x.ValidFrom, x.ValidTo })
                .ToListAsync())
            .GroupBy(x => x.JobId)
            .ToDictionary(g => g.Key, g => g.Select(x => new RecruiterSpan(x.RecruiterUserId, x.ValidFrom, x.ValidTo)).ToList());

        var entries = new List<(Guid? RecruiterUserId, SpeedSample Sample)>(samples.Count);
        foreach (var sample in samples)
        {
            ticketInfo.TryGetValue(sample.FirstTicketId!.Value, out var info);
            historyByJob.TryGetValue(sample.JobId, out var spans);
            entries.Add((RecruiterConversionRules.Attribute(sample.FirstSubmittedAt!.Value, spans ?? new List<RecruiterSpan>(), info?.AssignedToUserId, info?.JobRecruiterUserId), sample));
        }

        return entries;
    }

    // ------------------------------------------------- gross-profit roll-up (Chunk 62a; rates behind ViewRates, small-N gated)

    public async Task<SpreadReportModel> GetSpread(DateOnly from, DateOnly to, string? groupBy)
    {
        var grouping = SpreadRules.ParseGroupBy(groupBy, out var error);
        if (grouping == null)
        {
            throw new RequestValidationException(nameof(groupBy), error!);
        }

        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > SpreadRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {SpreadRules.MaxRangeDays} days.");
        }

        var userId = UserContextService.UserId;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates))
        {
            throw new CodedForbiddenException("view_rates_required", "The spread report needs the View Rates permission.");
        }

        // Visibility: tickets of a confidential job only for someone who may see that job (the same rule as the recruiter conversion).
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        var sources = await SpreadQueries.Load(TenantContext, tickets, from, to);
        var bySource = sources.ToDictionary(x => x.Assignment.Id);

        Func<SpreadAssignment, DateOnly, SpreadGroup> groupOf;
        if (grouping == SpreadRules.GroupByRecruiter)
        {
            var jobIds = sources.Select(x => x.JobId).Distinct().ToList();
            var historyByJob = (await TenantContext.JobRecruiterHistory.AsNoTracking()
                    .Where(x => jobIds.Contains(x.JobId))
                    .Select(x => new { x.JobId, x.RecruiterUserId, x.ValidFrom, x.ValidTo })
                    .ToListAsync())
                .GroupBy(x => x.JobId)
                .ToDictionary(g => g.Key, g => g.Select(x => new RecruiterSpan(x.RecruiterUserId, x.ValidFrom, x.ValidTo)).ToList());

            // Every recruiter that can be credited on some day: on a history row, the job now, or the ticket's assignee.
            var recruiterIds = historyByJob.Values.SelectMany(x => x).Select(x => x.RecruiterUserId)
                .Concat(sources.Select(x => x.JobRecruiterUserId)).Concat(sources.Select(x => x.TicketAssigneeUserId))
                .Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
            var names = (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => recruiterIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

            groupOf = (assignment, day) =>
            {
                var source = bySource[assignment.Id];
                historyByJob.TryGetValue(source.JobId, out var spans);
                var recruiter = RecruiterConversionRules.Attribute(StageFlowReplay.StartOfDayUtc(day), spans ?? new List<RecruiterSpan>(), source.TicketAssigneeUserId, source.JobRecruiterUserId);
                return recruiter is { } id
                    ? new SpreadGroup(id.ToString(), names.GetValueOrDefault(id, "Unknown user"), false)
                    : new SpreadGroup(string.Empty, "Unassigned", true);
            };
        }
        else if (grouping == SpreadRules.GroupByFacility)
        {
            groupOf = (assignment, _) => SpreadQueries.FacilityGroup(bySource[assignment.Id]);
        }
        else
        {
            groupOf = (assignment, _) => SpreadQueries.ClientGroup(bySource[assignment.Id]);
        }

        return SpreadRules.Build(sources.Select(x => x.Assignment), from, to, grouping, groupOf);
    }

    // ------------------------------------------------- owner's forward view (Chunk 64a)

    /// <summary>The tickets the caller may see: all of them with tenant-wide ViewConfidentialJobs, else those of non-confidential jobs and of jobs they hold a grant on (GetSpread's rule).</summary>
    private async Task<IQueryable<TenantEntity.Ticket>> VisibleTicketsForAnalytics(Guid userId)
    {
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        return tickets;
    }

    public async Task<BookedGpReportModel> GetBookedGp(int weeks)
    {
        BookedGpRules.ValidateWeeks(weeks);

        var userId = UserContextService.UserId;
        var ratesHidden = !await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates);
        var tickets = await VisibleTicketsForAnalytics(userId);

        var today = AssignmentRules.TodayUtc();
        var horizon = BookedGpRules.Horizon(today, weeks);
        var data = await BookedGpQueries.Load(TenantContext, tickets, today, horizon[^1].End);
        return BookedGpRules.Build(data.Sources, today, weeks, BookedGpRules.ExtensionRate(data.Ended, data.Extended), data.Ended, data.Extended, ratesHidden);
    }

    public async Task<HeadsOnBillingReportModel> GetHeadsOnBilling(DateOnly from, DateOnly to)
    {
        var today = AssignmentRules.TodayUtc();
        var (start, end) = HeadsOnBillingRules.Resolve(from, to, today);

        var tickets = await VisibleTicketsForAnalytics(UserContextService.UserId);
        // The SQL form of AssignmentRules.CountsOn (Chunk 67a): not cancelled, and the dates (the early end is already in EndDate) overlap the range.
        var rows = await TenantContext.Assignment.AsNoTracking()
            .Where(a => a.Status != AssignmentStatusConstants.Cancelled && a.StartDate <= end && a.EndDate >= start)
            .Join(tickets, a => a.TicketId, t => t.Id, (a, _) => new { a.CandidateId, a.StartDate, a.EndDate })
            .ToListAsync();
        return HeadsOnBillingRules.Build(rows.Select(x => (x.CandidateId, x.StartDate, x.EndDate)), start, end, today);
    }

    // ------------------------------------------------- client scorecard (Chunk 65a; money behind ViewRates, small-N gated per figure)

    public async Task<ClientScorecardReportModel> GetClientScorecard(Guid clientId, DateOnly from, DateOnly to)
    {
        ValidateScorecardRange(from, to);
        var client = await TenantContext.Client.AsNoTracking()
            .Where(x => x.Id == clientId)
            .Select(x => new { x.Id, x.Name, x.IsActive })
            .FirstOrDefaultAsync()
            .ThrowIfNotFoundAsync(nameof(GetClientScorecard));

        var today = AssignmentRules.TodayUtc();
        var (facts, canViewRates) = await LoadScorecardFacts(from, to, today, trend: true);
        var agency = ClientScorecardRules.Build(facts, null, true, "Agency", true, from, to, today);
        var row = ClientScorecardRules.Build(facts, client.Id, false, client.Name, client.IsActive, from, to, today);
        ClientScorecardRules.AttachAgency(row, agency);
        ClientScorecardRules.AttachTrend(row, facts, client.Id, to, today);

        return new ClientScorecardReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = from,
            To = to,
            ExtensionFrom = today.AddDays(-BookedGpRules.ExtensionLookbackDays),
            ExtensionTo = today.AddDays(-1),
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            CanViewRates = canViewRates,
            TrendWeekEnds = ClientScorecardRules.TrendWeekEnds(to).ToList(),
            Client = row,
        };
    }

    public async Task<ClientScorecardListModel> GetClientScorecards(DateOnly from, DateOnly to)
    {
        ValidateScorecardRange(from, to);
        var clients = await TenantContext.Client.AsNoTracking()
            .OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.IsActive })
            .ToListAsync();

        var today = AssignmentRules.TodayUtc();
        var (facts, canViewRates) = await LoadScorecardFacts(from, to, today, trend: false);
        var agency = ClientScorecardRules.Build(facts, null, true, "Agency", true, from, to, today);

        var rows = new List<ClientScorecardModel>();
        foreach (var client in clients)
        {
            var row = ClientScorecardRules.Build(facts, client.Id, false, client.Name, client.IsActive, from, to, today);
            if (client.IsActive || ClientScorecardRules.HasData(row))
                rows.Add(row);
        }

        var noClient = ClientScorecardRules.Build(facts, null, false, "No client", true, from, to, today);
        if (ClientScorecardRules.HasData(noClient))
            rows.Add(noClient);

        foreach (var row in rows)
            ClientScorecardRules.AttachAgency(row, agency);

        return new ClientScorecardListModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = from,
            To = to,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            CanViewRates = canViewRates,
            Agency = agency,
            Clients = rows,
        };
    }

    // ------------------------------------------------- GP concentration (Chunk 65b; money-only, so ViewRates is required like the spread)

    public async Task<GpConcentrationReportModel> GetGpConcentration(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > SpreadRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {SpreadRules.MaxRangeDays} days.");
        }

        var userId = UserContextService.UserId;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates))
        {
            throw new CodedForbiddenException("view_rates_required", "The GP concentration report needs the View Rates permission.");
        }

        var tickets = await VisibleTicketsForAnalytics(userId);
        var sources = await SpreadQueries.Load(TenantContext, tickets, from, to);
        return GpConcentrationRules.Build(sources, from, to);
    }

    // ------------------------------------------------- placement map (Chunk 68d; counts always, money only with ViewRates and never under the minimum sample size)

    public async Task<PlacementMapReportModel> GetPlacementMap(bool includeFlows)
    {
        var userId = UserContextService.UserId;
        var canViewRates = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates);
        var tickets = await VisibleTicketsForAnalytics(userId);
        var openings = await VisibleOpenings();

        var today = AssignmentRules.TodayUtc();
        var assignments = TenantContext.Assignment.AsNoTracking().Join(tickets, a => a.TicketId, t => t.Id, (a, t) => a);
        var source = await PlacementMapQueries.Load(TenantContext, assignments, openings, today, withRates: canViewRates, withHomeState: includeFlows);

        Func<PlacementAssignmentRow, decimal>? gpPerWeek = canViewRates
            ? row => row.Rates == null ? 0m : SpreadRules.SpreadIn(row.Rates, today, today.AddDays(6)).Spread
            : null;
        var report = PlacementMapRules.Build(source, today, ZipCentroids.Shared, gpPerWeek);
        report.GeneratedAt = DateTime.UtcNow;
        if (includeFlows)
            report.Flows = PlacementMapRules.Flows(source);

        return report;
    }

    private static void ValidateScorecardRange(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > ClientScorecardRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {ClientScorecardRules.MaxRangeDays} days.");
        }
    }

    /// <summary>The facts of every client over the range (widened to the trend span when <paramref name="trend"/>), under the caller's visibility; money only with tenant-wide ViewRates.</summary>
    private async Task<(ScorecardFacts Facts, bool CanViewRates)> LoadScorecardFacts(DateOnly from, DateOnly to, DateOnly today, bool trend)
    {
        var userId = UserContextService.UserId;
        var canViewRates = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates);
        var tickets = await VisibleTicketsForAnalytics(userId);
        var openings = await VisibleOpenings();
        var jobs = await VisibleJobsForAnalytics(userId);
        var loadFrom = trend ? DateOnlyMin(from, to.AddDays(-ClientScorecardRules.TrendSpanDays)) : from;
        var facts = await ClientScorecardQueries.Load(TenantContext, tickets, openings, jobs, loadFrom, to, today, canViewRates);
        return (facts, canViewRates);
    }

    private static DateOnly DateOnlyMin(DateOnly a, DateOnly b) => a < b ? a : b;

    /// <summary>The jobs the caller may see: all of them with tenant-wide ViewConfidentialJobs, else those that are not confidential and those they hold a grant on.</summary>
    private async Task<IQueryable<TenantEntity.Job>> VisibleJobsForAnalytics(Guid userId)
    {
        var jobs = TenantContext.Job.AsNoTracking().AsQueryable();
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            jobs = jobs.Where(x => !x.IsConfidential || grantedJobIds.Contains(x.Id));
        }

        return jobs;
    }

    // ------------------------------------------------- cross-tab (Chunk 63a; Decision 6: small-N gated)

    public async Task<CrossTabReportModel> GetCrossTab(DateOnly from, DateOnly to, string? groupBy)
    {
        if (!CrossTabRules.TryParseGroupBy(groupBy, out var rowDimension, out var columnDimension, out var error))
        {
            throw new RequestValidationException(nameof(groupBy), error!);
        }

        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > CrossTabRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {CrossTabRules.MaxRangeDays} days.");
        }

        // Visibility: tickets of a confidential job only for someone who may see that job (ViewConfidentialJobs tenant-wide, or a role on it).
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        var userId = UserContextService.UserId;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        var rows = await tickets
            .Select(x => new
            {
                x.Id,
                x.IntegrationClientId,
                IntegrationClientName = x.IntegrationClient != null ? x.IntegrationClient.Name : null,
                x.Source,
                x.CreatedTimestamp,
                StageName = x.CurrentStage!.Name,
                x.Job!.Specialty,
                x.Job.Location,
                FacilityText = x.Job.Facility,
                x.Job.FacilityId,
                FacilityName = x.Job.ClientFacility != null ? x.Job.ClientFacility.Name : null,
                ClientId = x.Job.ClientFacility != null ? (Guid?)x.Job.ClientFacility.ClientId : null,
                ClientName = x.Job.ClientFacility != null && x.Job.ClientFacility.Client != null ? x.Job.ClientFacility.Client.Name : null,
                RecruiterUserId = x.AssignedToUserId ?? x.Job.RecruiterUserId,
            })
            .ToListAsync();

        // The day a ticket applied is its initial transition (FromStageId == null), like the funnel and the job-board yield; the creation time only stands in for a ticket with no history.
        var ticketIds = tickets.Select(x => x.Id);
        var entryByTicket = (await TenantContext.TicketStageTransition.AsNoTracking()
                .Where(x => x.FromStageId == null && ticketIds.Contains(x.TicketId))
                .Select(x => new { x.TicketId, x.OccurredAt })
                .ToListAsync())
            .GroupBy(x => x.TicketId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.OccurredAt));

        var rangeStart = StageFlowReplay.StartOfDayUtc(from);
        var rangeEnd = StageFlowReplay.StartOfDayUtc(to.AddDays(1));
        var cohort = rows
            .Where(x =>
            {
                var entered = entryByTicket.TryGetValue(x.Id, out var at) ? at : x.CreatedTimestamp;
                return entered >= rangeStart && entered < rangeEnd;
            })
            .ToList();

        var recruiterIds = cohort.Where(x => x.RecruiterUserId != null).Select(x => x.RecruiterUserId!.Value).Distinct().ToList();
        var names = recruiterIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => recruiterIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        CrossTabValue ValueOf(string dimension, int index)
        {
            var x = cohort[index];
            return dimension switch
            {
                CrossTabRules.Specialty => CrossTabRules.SpecialtyValue(x.Specialty),
                CrossTabRules.State => CrossTabRules.StateValue(x.Location),
                CrossTabRules.Facility => CrossTabRules.FacilityValue(x.FacilityId, x.FacilityName, x.FacilityText),
                CrossTabRules.Client => CrossTabRules.ClientValue(x.ClientId, x.ClientName),
                CrossTabRules.Recruiter => CrossTabRules.RecruiterValue(x.RecruiterUserId, x.RecruiterUserId is { } id ? names.GetValueOrDefault(id) : null),
                CrossTabRules.Stage => CrossTabRules.StageValue(x.StageName),
                _ => CrossTabRules.SourceValue(x.IntegrationClientId, x.IntegrationClientName, x.Source),
            };
        }

        var placed = Enumerable.Range(0, cohort.Count)
            .Select(i => new CrossTabTicket(ValueOf(rowDimension, i), ValueOf(columnDimension, i)))
            .ToList();

        return CrossTabRules.Build(placed, rowDimension, columnDimension, from, to, AnalyticsSuppressionHelper.MinimumSampleSize);
    }

    // ------------------------------------------------- time-to-fill control chart (Chunk 63c; small-N gated)

    public async Task<TimeToFillChartReportModel> GetTimeToFillChart(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > TimeToFillChartRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {TimeToFillChartRules.MaxRangeDays} days.");
        }

        // Visibility: tickets of a confidential job only for someone who may see that job (ViewConfidentialJobs tenant-wide, or a role on it).
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        var userId = UserContextService.UserId;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.Kind == StageKindConstants.Hired || x.Milestone == StageMilestoneConstants.ClientSubmitted)
            .Select(x => new { x.Id, x.PipelineId, x.Kind, x.Milestone })
            .ToListAsync();
        var hiredStageIds = stages.Where(x => x.Kind == StageKindConstants.Hired).Select(x => x.Id).ToHashSet();
        var submittedStageIds = stages.Where(x => x.Milestone == StageMilestoneConstants.ClientSubmitted).Select(x => x.Id).ToHashSet();
        var pipelinesWithSubmitted = stages.Where(x => x.Milestone == StageMilestoneConstants.ClientSubmitted).Select(x => x.PipelineId).ToHashSet();

        var rangeStart = StageFlowReplay.StartOfDayUtc(from);
        var rangeEnd = StageFlowReplay.StartOfDayUtc(to.AddDays(1));
        var ticketIds = tickets.Select(x => x.Id);

        // Tickets with a real hire move inside the range; their whole history is then read to find the FIRST hire (a re-hire later does not count again) and the start of the clock.
        var candidateIds = (await TenantContext.TicketStageTransition.AsNoTracking()
                .Where(x => !x.WasSkipped && hiredStageIds.Contains(x.ToStageId) && x.OccurredAt >= rangeStart && x.OccurredAt < rangeEnd && ticketIds.Contains(x.TicketId))
                .Select(x => x.TicketId)
                .Distinct()
                .ToListAsync());

        var hires = new List<TimeToFillHire>();
        if (candidateIds.Count > 0)
        {
            var moves = (await TenantContext.TicketStageTransition.AsNoTracking()
                    .Where(x => candidateIds.Contains(x.TicketId))
                    .Select(x => new { x.TicketId, x.FromStageId, x.ToStageId, x.OccurredAt, x.WasSkipped })
                    .ToListAsync())
                .GroupBy(x => x.TicketId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var info = (await tickets.Where(x => candidateIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.CreatedTimestamp, x.Job!.PipelineId })
                    .ToListAsync())
                .ToDictionary(x => x.Id);

            foreach (var ticketId in candidateIds)
            {
                if (!moves.TryGetValue(ticketId, out var list) || !info.TryGetValue(ticketId, out var ticket))
                {
                    continue;
                }

                var firstHire = list.Where(x => !x.WasSkipped && hiredStageIds.Contains(x.ToStageId)).Min(x => x.OccurredAt);
                if (firstHire < rangeStart || firstHire >= rangeEnd)
                {
                    continue;
                }

                var applied = list.Where(x => x.FromStageId == null).Select(x => (DateTime?)x.OccurredAt).Min() ?? ticket.CreatedTimestamp;
                DateTime? submitted = null;
                if (pipelinesWithSubmitted.Contains(ticket.PipelineId))
                {
                    submitted = list.Where(x => !x.WasSkipped && submittedStageIds.Contains(x.ToStageId) && x.OccurredAt <= firstHire).Select(x => (DateTime?)x.OccurredAt).Min();
                }

                hires.Add(new TimeToFillHire(ticketId, applied, submitted, firstHire));
            }
        }

        return TimeToFillChartRules.Build(hires, from, to, AnalyticsSuppressionHelper.MinimumSampleSize);
    }

    // ------------------------------------------------- demand heat grid and openings flow (Chunk 55d; counts of openings, no small-N gate)

    public async Task<DemandReportModel> GetDemand(string? groupBy)
    {
        if (DemandRules.ParseGroupBy(groupBy, out var error) == null)
        {
            throw new RequestValidationException(nameof(groupBy), error!);
        }

        var openings = await VisibleOpenings();
        var rows = await openings
            .Where(x => x.Job!.IsOpen && (x.ClosedAt == null || x.ClosedAt < x.OpenedAt))
            .Select(x => new { x.JobId, x.Job!.Specialty, x.Job.Location })
            .ToListAsync();

        var jobs = rows
            .GroupBy(x => x.JobId)
            .Select(g => new DemandJob(g.First().Specialty, g.First().Location, g.Count()))
            .ToList();

        return DemandRules.Build(jobs);
    }

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<SupplyDemandReportModel> GetSupplyDemand(int horizonDays)
    {
        if (horizonDays < BenchRules.MinHorizonDays || horizonDays > BenchRules.MaxHorizonDays)
        {
            throw new RequestValidationException(nameof(horizonDays), $"The horizon must be between {BenchRules.MinHorizonDays} and {BenchRules.MaxHorizonDays} days.");
        }

        var now = NowUtc();
        var today = DateOnly.FromDateTime(now);
        var openings = await VisibleOpenings();
        var rows = await openings
            .Where(x => x.Job!.IsOpen && (x.ClosedAt == null || x.ClosedAt < x.OpenedAt))
            .Select(x => new { x.JobId, x.Job!.Specialty, x.Job.Location })
            .ToListAsync();

        var jobs = rows
            .GroupBy(x => x.JobId)
            .Select(g => new DemandJob(g.First().Specialty, g.First().Location, g.Count()))
            .ToList();

        var bench = await BenchEngine.Load(TenantContext, today, horizonDays, now);
        return SupplyDemandRules.Build(jobs, bench, today, horizonDays, AnalyticsSuppressionHelper.MinimumSampleSize);
    }

    public async Task<OpeningsFlowReportModel> GetOpeningsFlow(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > OpeningsFlowRules.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {OpeningsFlowRules.MaxRangeDays} days.");
        }

        var openings = await VisibleOpenings();
        var rows = await openings
            .Select(x => new { x.OpenedAt, x.ClosedAt, Filled = x.FilledByTicketId != null })
            .ToListAsync();

        return OpeningsFlowRules.Build(rows.Select(x => new FlowOpening(x.OpenedAt, x.ClosedAt, x.Filled)), from, to, DateTime.UtcNow);
    }

    /// <summary>Approved-and-opened openings (<c>OpenedAt</c> set), minus those of a confidential job the caller may not see: <c>ViewConfidentialJobs</c> tenant-wide, or a role on the job (the 52f/55c rule; ViewAnalytics itself is tenant-wide). The rule lives in <see cref="OpeningVisibility"/> (Chunk 68d).</summary>
    private Task<IQueryable<TenantDataContext.Entity.Opening>> VisibleOpenings()
        => OpeningVisibility.Apply(TenantContext, jobAuthorizationService, UserContextService.UserId);

    private static void ValidateDayRange(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");
        }

        if (to.DayNumber - from.DayNumber + 1 > StageFlowReplay.MaxRangeDays)
        {
            throw new RequestValidationException(nameof(to), $"The date range can be at most {StageFlowReplay.MaxRangeDays} days.");
        }
    }

    /// <summary>The job, or a 404 when it does not exist or is confidential and the caller has neither ViewConfidentialJobs tenant-wide nor a
    /// role on it (the same rule <c>TicketVisibility</c> applies to the board, without its board-permission scoping: like every other report
    /// here, ViewAnalytics is a tenant-wide capability). A 404 rather than a 403 so a confidential job's existence is not confirmed.</summary>
    private async Task<TenantDataContext.Entity.Job> LoadAccessibleJob(Guid jobId)
    {
        var job = await TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId)
            .ThrowIfNotFoundAsync(nameof(LoadAccessibleJob));

        if (job.IsConfidential)
        {
            var userId = UserContextService.UserId;
            var allowed = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs)
                || (await jobAuthorizationService.GetJobIdsWithActorGrant(userId)).Contains(jobId);
            if (!allowed)
            {
                throw new EntityNotFoundException(nameof(LoadAccessibleJob));
            }
        }

        return job;
    }

    private async Task<List<TenantDataContext.Entity.PipelineStage>> LoadPipelineStages(Guid pipelineId)
        => await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

    /// <summary>The single query behind both flow reports: the real (not skipped) moves of every not-deleted ticket of the job, up to the end
    /// of <paramref name="to"/>. Deleted tickets drop out through the Ticket query filter inside the subquery.</summary>
    private async Task<List<StageMove>> LoadJobMoves(Guid jobId, DateOnly to)
    {
        var endExclusive = StageFlowReplay.StartOfDayUtc(to.AddDays(1));

        return await TenantContext.TicketStageTransition.AsNoTracking()
            .Where(x => !x.WasSkipped
                && x.OccurredAt < endExclusive
                && TenantContext.Ticket.Any(t => t.Id == x.TicketId && t.JobId == jobId))
            .Select(x => new StageMove(x.TicketId, x.ToStageId, x.OccurredAt))
            .ToListAsync();
    }

    // ---------------------------------------------------------------- report catalog (Chunk 20)

    /// <summary>Hand-written, fixed rows — metadata about a fixed, code-defined set of reports,
    /// not derived reflectively from AnalyticsController's own action list (a more fragile
    /// coupling for no real benefit at eight fixed rows, per the spec's own instruction). Lists
    /// this feature's eight existing reports — it does not list itself as a ninth row (see the
    /// interface doc comment above and PROGRESS.md's Chunk 20 Session 1 entry for why §7's/the
    /// Definition of done's “nine rows” wording does not match Decision 3's own eight-report
    /// classification table, and how this was resolved).</summary>
    public Task<ListItemsModel<AnalyticsReportCatalogEntryModel>> GetReportCatalog()
    {
        var items = new List<AnalyticsReportCatalogEntryModel>
        {
            new()
            {
                ReportName = "funnel",
                DisplayName = "Hiring Funnel",
                ReportType = ReportTypeConstants.Cohort,
                RequiresJobId = false,
                Description = "Pipeline pass-through, grouped by each ticket's own cohort entry date and followed through its lifetime; maturity-gated.",
            },
            new()
            {
                ReportName = "time-in-stage",
                DisplayName = "Time in Stage",
                ReportType = ReportTypeConstants.Snapshot,
                RequiresJobId = false,
                Description = "Current per-stage ticket counts, stalled-ticket list, and historical median dwell time, as of right now.",
            },
            new()
            {
                ReportName = "time-to-fill-hire",
                DisplayName = "Time to Fill / Time to Hire",
                ReportType = ReportTypeConstants.Activity,
                RequiresJobId = false,
                Description = "Median days from Opening approval to fill, and from a ticket's cohort entry to its hire event, grouped by each event's own occurrence date.",
            },
            new()
            {
                ReportName = "source-effectiveness",
                DisplayName = "Source Effectiveness",
                ReportType = ReportTypeConstants.Cohort,
                RequiresJobId = false,
                Description = "Application and hire counts by candidate source, grouped by each ticket's own cohort entry date; maturity-gated.",
            },
            new()
            {
                ReportName = "hires-over-time",
                DisplayName = "Hires Over Time",
                ReportType = ReportTypeConstants.Activity,
                RequiresJobId = false,
                Description = "Hire counts bucketed weekly by the hire transition's own occurrence date.",
            },
            new()
            {
                ReportName = "pipeline-counts",
                DisplayName = "Pipeline Counts",
                ReportType = ReportTypeConstants.Snapshot,
                RequiresJobId = false,
                Description = "Tickets currently sitting in each pipeline stage right now.",
            },
            new()
            {
                ReportName = "application-drop-off",
                DisplayName = "Application Drop-Off",
                ReportType = ReportTypeConstants.Cohort,
                RequiresJobId = true,
                Description = "Per-question funnel drop-off for one job's application form, grouped by each session's own Started-event date and followed through its lifetime.",
            },
            new()
            {
                ReportName = "time-to-first-posted",
                DisplayName = "Time to First Posted",
                ReportType = ReportTypeConstants.Activity,
                RequiresJobId = false,
                Description = "Median days from a job's earliest approval to its earliest posting, grouped by the posting's own occurrence date.",
            },
            new()
            {
                ReportName = "offer-acceptance",
                DisplayName = "Offer Acceptance",
                ReportType = ReportTypeConstants.Cohort,
                RequiresJobId = false,
                Description = "Offer outcomes (accepted/declined/rescinded) and decline-reason breakdown, grouped by each offer's own extension date and followed through to its outcome.",
            },
            new()
            {
                ReportName = "interviewer-load",
                DisplayName = "Interviewer Load & Calibration",
                ReportType = ReportTypeConstants.Activity,
                RequiresJobId = false,
                Description = "Per-interviewer submitted-scorecard volume and median overall rating (for calibration against the tenant median), plus each interviewer's current upcoming-panel load.",
            },
        };

        return Task.FromResult(new ListItemsModel<AnalyticsReportCatalogEntryModel> { Items = items });
    }

    // --------------------------------------------------------------------------- shared helpers

    /// <summary>Decision 8: trailing 90-day default when either bound is omitted.</summary>
    private static (DateTime From, DateTime To) ResolveRange(DateTime? from, DateTime? to)
    {
        var now = DateTime.UtcNow;
        return (from ?? now.AddDays(-DefaultWindowDays), to ?? now);
    }

    /// <summary>Decision 9: an explicit jobId resolves to that job's own pipeline; omitting it
    /// resolves to the tenant's default pipeline, never a cross-pipeline merge of stage sets.</summary>
    private async Task<Guid> ResolvePipelineId(Guid? jobId)
    {
        if (jobId.HasValue)
        {
            var job = await TenantContext.Job.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == jobId.Value)
                .ThrowIfNotFoundAsync(nameof(ResolvePipelineId));
            return job.PipelineId;
        }

        var defaultPipeline = await TenantContext.Pipeline.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IsDefault)
            .ThrowIfNotFoundAsync(nameof(ResolvePipelineId));
        return defaultPipeline.Id;
    }

    /// <summary>Decision 7: sum TargetDays across a pipeline's Active-kind stages; fall back to
    /// DefaultMaturityWindowDays when any of them is null or the sum is zero (a tenant that never
    /// set SLA targets) — OnHold/terminal-kind stages' TargetDays are excluded from the sum even
    /// when set, since they don't describe how long an active candidate should take to convert.</summary>
    public async Task<int> GetMaturityWindow(Guid pipelineId)
    {
        var activeStages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Active)
            .Select(x => x.TargetDays)
            .ToListAsync();

        if (activeStages.Count == 0 || activeStages.Any(x => x == null))
        {
            return DefaultMaturityWindowDays;
        }

        var sum = activeStages.Sum(x => x!.Value);
        return sum == 0 ? DefaultMaturityWindowDays : sum;
    }

    private static DateTime StartOfWeek(DateTime value)
    {
        var date = value.Date;
        var diff = (7 + (int)date.DayOfWeek - (int)DayOfWeek.Monday) % 7;
        return date.AddDays(-diff);
    }
}
