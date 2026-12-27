using MediatR;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Queries;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// TIER0-CHUNK12-SPEC.md — the tenant's fixed analytics dashboard: twenty-two read-only reports (the
/// original eight, plus offer-acceptance/interviewer-load added in Chunk 27, the two flow reports of Chunk 52f, the job-board yield of Chunk 55c, the recruiter conversion of Chunk 55b, the spread of Chunk 62a (which also needs ViewRates), the owner's forward view of Chunk 64a (booked GP, which shows its counts without ViewRates, and heads on billing) the demand and openings-flow reports of Chunk 55d and the supply-vs-demand grid of Chunk 66a), all
/// gated by [HasPermission(ViewAnalytics)] (Decision 3 — one coherent "can see aggregate hiring
/// metrics" capability, the same shape ViewAuditLog/ViewDemographicAggregates/ViewScorecards
/// already use for their own single-capability reporting surfaces). The spec's own §6 sketch
/// showed this as one CLASS-level [HasPermission] attribute; HasPermissionAttribute's actual
/// [AttributeUsage(AttributeTargets.Method, ...)] (RestApi/Attributes/HasPermissionAttribute.cs)
/// does not allow that (confirmed the hard way — CS0592 on a first build attempt), matching how
/// every other single-permission-per-surface controller in this codebase (DemographicController,
/// OfferLetterTemplateController, OfferDeclineReasonController) already repeats the same
/// attribute on each action rather than once on the class. Repeated here identically on all
/// sixteen actions — mechanically different from the spec's sketch, not a different decision: the
/// caller still needs exactly one permission for the whole surface either way.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class AnalyticsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "analytics";
    internal const string FunnelPath = "funnel";
    internal const string TimeInStagePath = "time-in-stage";
    internal const string TimeToFillHirePath = "time-to-fill-hire";
    internal const string SourceEffectivenessPath = "source-effectiveness";
    internal const string HiresOverTimePath = "hires-over-time";
    internal const string PipelineCountsPath = "pipeline-counts";
    internal const string ApplicationDropOffPath = "application-drop-off";
    internal const string TimeToFirstPostedPath = "time-to-first-posted";
    internal const string OfferAcceptancePath = "offer-acceptance";
    internal const string InterviewerLoadPath = "interviewer-load";
    internal const string ReportCatalogPath = "report-catalog";
    internal const string StageFlowPath = "stage-flow";
    internal const string StageDurationsPath = "stage-durations";
    internal const string SourceYieldPath = "source-yield";
    internal const string DemandPath = "demand";
    internal const string OpeningsFlowPath = "openings-flow";
    internal const string RecruiterConversionPath = "recruiter-conversion";
    internal const string SpreadPath = "spread";
    internal const string CrossTabPath = "cross-tab";
    internal const string TimeToFillChartPath = "time-to-fill-chart";
    internal const string BookedGpPath = "booked-gp";
    internal const string HeadsOnBillingPath = "heads-on-billing";
    internal const string ClientScorecardsPath = "client-scorecards";
    internal const string GpConcentrationPath = "gp-concentration";
    internal const string SupplyDemandPath = "supply-demand";
    internal const string FallOffsPath = "fall-offs";
    internal const string EvaluationsPath = "evaluations";
    internal const string RetentionCohortsPath = "retention-cohorts";
    internal const string ClinicianLtvPath = "clinician-ltv";
    internal const string PlacementMapPath = "placement-map";
    internal const string SourceRoiPath = "source-roi";
    internal const string FileCompletenessPath = "file-completeness";
    internal const string ExportPath = "export";

    [HttpGet($"{FunnelPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the hiring funnel report")]
    public async Task<ActionResult<FunnelReportModel>> GetFunnel([FromQuery] Guid? jobId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetFunnelAnalyticsQuery(jobId, new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{TimeInStagePath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the time-in-stage report")]
    public async Task<ActionResult<TimeInStageReportModel>> GetTimeInStage([FromQuery] Guid? jobId)
    {
        var query = new GetTimeInStageAnalyticsQuery(jobId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{TimeToFillHirePath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the time-to-fill/time-to-hire report")]
    public async Task<ActionResult<TimeToFillHireReportModel>> GetTimeToFillHire([FromQuery] Guid? jobId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetTimeToFillHireAnalyticsQuery(jobId, new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{SourceEffectivenessPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the source effectiveness report")]
    public async Task<ActionResult<SourceEffectivenessReportModel>> GetSourceEffectiveness([FromQuery] Guid? jobId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetSourceEffectivenessAnalyticsQuery(jobId, new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{HiresOverTimePath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets hires-over-time bucketed report data")]
    public async Task<ActionResult<HiresOverTimeReportModel>> GetHiresOverTime([FromQuery] Guid? jobId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetHiresOverTimeAnalyticsQuery(jobId, new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{PipelineCountsPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets candidate counts per pipeline stage")]
    public async Task<ActionResult<PipelineStageCountsReportModel>> GetPipelineCounts([FromQuery] Guid? jobId)
    {
        var query = new GetPipelineCountsAnalyticsQuery(jobId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{ApplicationDropOffPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the application drop-off report for a job")]
    public async Task<ActionResult<ApplicationDropOffReportModel>> GetApplicationDropOff([FromQuery, Required] Guid jobId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetApplicationDropOffAnalyticsQuery(jobId, new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{TimeToFirstPostedPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the time-to-first-posted report")]
    public async Task<ActionResult<TimeToFirstPostedReportModel>> GetTimeToFirstPosted([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetTimeToFirstPostedAnalyticsQuery(new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{OfferAcceptancePath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the offer acceptance and decline-reason breakdown report")]
    public async Task<ActionResult<OfferAcceptanceReportModel>> GetOfferAcceptance([FromQuery] Guid? jobId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetOfferAcceptanceAnalyticsQuery(jobId, new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{InterviewerLoadPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the interviewer load and calibration report")]
    public async Task<ActionResult<InterviewerLoadReportModel>> GetInterviewerLoad([FromQuery] Guid? jobId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = new GetInterviewerLoadAnalyticsQuery(jobId, new AnalyticsDateRangeModel { From = from, To = to });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 52f. Dates are calendar days (yyyy-MM-dd, UTC); omitted, they default to the trailing 90 days ending today, like the other reports.
    /// More than 180 days, or from after to, is a 422; a job the caller may not see is a 404.</summary>
    [HttpGet($"{StageFlowPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the cumulative flow report (tickets per stage per day) for a job")]
    public async Task<ActionResult<StageFlowReportModel>> GetStageFlow([FromQuery, Required] Guid jobId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var query = new GetStageFlowAnalyticsQuery(jobId, rangeFrom, rangeTo);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{StageDurationsPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the completed stays in one stage of a job (days in stage per ticket), with average and rolling average")]
    public async Task<ActionResult<StageDurationsReportModel>> GetStageDurations([FromQuery, Required] Guid jobId, [FromQuery, Required] Guid stageId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var query = new GetStageDurationsAnalyticsQuery(jobId, stageId, rangeFrom, rangeTo);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 55c. Dates are calendar days (yyyy-MM-dd, UTC) of the day an application arrived; omitted, they default to the trailing 90 days ending today. More than 366 days, or from after to, is a 422.
    /// <c>specialty</c> narrows to the jobs with that specialty (blank means all).</summary>
    [HttpGet($"{SourceYieldPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets where each application source's tickets ended up (furthest stage reached), with placements and placement rate per source")]
    public async Task<ActionResult<SourceYieldReportModel>> GetSourceYield([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? specialty)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var query = new GetSourceYieldAnalyticsQuery(rangeFrom, rangeTo, specialty ?? string.Empty);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 55b. Dates are calendar days (yyyy-MM-dd, UTC) of the day an application first reached each step; omitted, they default to the trailing 90 days ending today. More than 366 days, or from after to, is a 422.</summary>
    [HttpGet($"{RecruiterConversionPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets, per recruiter, the submittals, interviews, offers and starts in the range (credited to the recruiter on the job at the time), with the submit-to-interview ratio")]
    public async Task<ActionResult<RecruiterConversionReportModel>> GetRecruiterConversion([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var query = new GetRecruiterConversionAnalyticsQuery(rangeFrom, rangeTo);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 62a. Dates are calendar days (yyyy-MM-dd, UTC) of the days the assignments ran; omitted, they default to the trailing 90 days ending today. <c>groupBy</c> is client (the default), facility or recruiter. More than 366 days, from after to, or another groupBy is a 422.
    /// Needs ViewRates as well as ViewAnalytics (both attributes must pass, and the service checks ViewRates again so the CSV export cannot bypass it).</summary>
    [HttpGet($"{SpreadPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [HasPermission(PermissionConstants.ViewRates)]
    [SwaggerOperation(Summary = "Gets the weekly spread (bill rate minus pay rate, times guaranteed hours) of the assignments that ran in the range, per client, facility or recruiter")]
    public async Task<ActionResult<SpreadReportModel>> GetSpread([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? groupBy)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var query = new GetSpreadAnalyticsQuery(rangeFrom, rangeTo, groupBy ?? string.Empty);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 63a. Dates are calendar days (yyyy-MM-dd, UTC) of the days the tickets applied; omitted, they default to the trailing 90 days ending today. <c>groupBy</c> is "rows,columns", any two different ones of specialty, state, facility,
    /// client, recruiter, stage and source (default "specialty,state"). More than 366 days, from after to, or another groupBy is a 422. Cells, totals and whole reports under the minimum sample size are withheld.</summary>
    [HttpGet($"{CrossTabPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the applications of the range counted by any two of specialty, state, facility, client, recruiter, stage and source (the cross-tab)")]
    public async Task<ActionResult<CrossTabReportModel>> GetCrossTab([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? groupBy)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var query = new GetCrossTabAnalyticsQuery(rangeFrom, rangeTo, groupBy ?? string.Empty);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 63c. Dates are calendar days (yyyy-MM-dd, UTC) of the days the hires happened; omitted, they default to the trailing 90 days ending today. More than 366 days or from after to is a 422. Fewer hires than the minimum sample size are reduced to their count.</summary>
    [HttpGet($"{TimeToFillChartPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets one point per hire of the range, the days from application (or submittal) to hire, with a rolling average and standard deviation (the time-to-fill control chart)")]
    public async Task<ActionResult<TimeToFillChartReportModel>> GetTimeToFillChart([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var query = new GetTimeToFillChartAnalyticsQuery(rangeFrom, rangeTo);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 64a. <c>weeks</c> (1 to 26, default 13; anything else is a 422) Monday-to-Sunday weeks from the current week: the gross profit already contracted, the upside from live assignments ending in the horizon and the expected line at the 12-month extension rate.
    /// ViewAnalytics only: without ViewRates the counts come back with every money field null and <c>ratesHidden</c> set (not a 403).</summary>
    [HttpGet($"{BookedGpPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the gross profit already contracted for each of the next N weeks, the upside from assignments ending without an extension, and the expected line")]
    public async Task<ActionResult<BookedGpReportModel>> GetBookedGp([FromQuery] int weeks = BookedGpRules.DefaultWeeks)
    {
        var result = await mediator.Send(new GetBookedGpAnalyticsQuery(weeks));
        return Ok(result);
    }

    /// <summary>Chunk 64a. Dates are calendar days (yyyy-MM-dd, UTC), widened to whole Monday-to-Sunday weeks; omitted, the range is 25 weeks back to 13 weeks ahead of the current week. More than 371 days or from after to is a 422. Counts only, no money.</summary>
    [HttpGet($"{HeadsOnBillingPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets, per week, how many clinicians are on billing (worked weeks behind, booked weeks ahead)")]
    public async Task<ActionResult<HeadsOnBillingReportModel>> GetHeadsOnBilling([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = HeadsOnBillingRules.Resolve(from, to, AssignmentRules.TodayUtc());
        var result = await mediator.Send(new GetHeadsOnBillingAnalyticsQuery(rangeFrom, rangeTo));
        return Ok(result);
    }

    /// <summary>Chunk 65a. Dates are calendar days (yyyy-MM-dd, UTC) of the range; omitted, they default to the trailing 90 days ending today. More than 366 days or from after to is a 422. ViewAnalytics only: without ViewRates the money figures are null and <c>canViewRates</c> is false (not a 403).
    /// One scorecard per client, the No-client records and the agency; every figure has its own N and is withheld under the minimum sample size. No trends (the client's own scorecard carries them).</summary>
    [HttpGet($"{ClientScorecardsPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the scorecard figures of every client and of the whole agency (response time, conversion, fill rate, speed to submit, extension rate and, with rates, gross profit)")]
    public async Task<ActionResult<ClientScorecardListModel>> GetClientScorecards([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var result = await mediator.Send(new GetClientScorecardsAnalyticsQuery(rangeFrom, rangeTo));
        return Ok(result);
    }

    /// <summary>Chunk 65b. Dates are calendar days (yyyy-MM-dd, UTC) of the days the assignments ran; omitted, they default to the trailing 90 days ending today. More than 366 days or from after to is a 422. The GP (same estimate as the spread) per client and facility for the treemap;
    /// its total equals the spread's. Needs ViewRates as well as ViewAnalytics (both attributes must pass, and the service checks ViewRates again so the CSV export cannot bypass it). Clients and facilities under the minimum sample size are folded into Other blocks.</summary>
    [HttpGet($"{GpConcentrationPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [HasPermission(PermissionConstants.ViewRates)]
    [SwaggerOperation(Summary = "Gets the gross profit of the assignments that ran in the range per client and facility, with the share held by the top clients (the GP concentration treemap)")]
    public async Task<ActionResult<GpConcentrationReportModel>> GetGpConcentration([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = ResolveDays(from, to);
        var result = await mediator.Send(new GetGpConcentrationAnalyticsQuery(rangeFrom, rangeTo));
        return Ok(result);
    }

    /// <summary>Chunk 55d. <c>groupBy</c> is "specialty,state" (the default); any other value is a 422. A snapshot of the open openings of open jobs.</summary>
    [HttpGet($"{DemandPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the open openings of open jobs by specialty and US state (the demand heat grid)")]
    public async Task<ActionResult<DemandReportModel>> GetDemand([FromQuery] string? groupBy)
    {
        var query = new GetDemandAnalyticsQuery(groupBy ?? string.Empty);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 66a. A snapshot: bench clinicians (people) against open openings, by specialty and US state. <c>horizonDays</c> 1-180, default 30; outside that a 422.</summary>
    [HttpGet($"{SupplyDemandPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets bench supply against open demand by specialty and US state (the supply vs demand grid)")]
    public async Task<ActionResult<SupplyDemandReportModel>> GetSupplyDemand([FromQuery] int? horizonDays)
    {
        var result = await mediator.Send(new GetSupplyDemandAnalyticsQuery(horizonDays ?? BenchRules.DefaultHorizonDays));
        return Ok(result);
    }

    /// <summary>Chunk 67a. Dates are calendar days (yyyy-MM-dd, UTC) of the planned start of the placements; omitted, they default to the trailing 12 whole calendar months. <c>groupBy</c> is recruiter (the default), client or specialty. More than 366 days, from after to, or another groupBy is a 422.
    /// Counts only, so ViewAnalytics is all it needs; a month, group or report under the minimum sample size shows only its N.</summary>
    [HttpGet($"{FallOffsPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the placements that fell off (cancelled before the start or ended early) over those due to start, with who called them off and why, a 12-month trend and a recruiter, client or specialty split")]
    public async Task<ActionResult<FallOffReportModel>> GetFallOffs([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? groupBy)
    {
        var (rangeFrom, rangeTo) = AnalyticsRanges.Months(from, to, FallOffRules.TrendMonths);
        var query = new GetFallOffsPlacementOutcomesQuery(rangeFrom, rangeTo, groupBy ?? string.Empty);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 67b. Dates are calendar days (yyyy-MM-dd, UTC): the facility ratings cover evaluations recorded in the range, the Do Not Return rate covers placements that started in it; omitted, they default to the trailing 12 whole calendar months. More than 366 days, or from after to, is a 422.
    /// Ratings and counts only, so ViewAnalytics is all it needs; a row under the minimum sample size shows only its N. Staff-only data: nothing of it reaches a candidate, the Integration API or the Mobile API.</summary>
    [HttpGet($"{EvaluationsPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets facilities ranked by average clinician rating and the Do Not Return rate by recruiter")]
    public async Task<ActionResult<EvaluationReportModel>> GetEvaluations([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = AnalyticsRanges.Months(from, to, FallOffRules.TrendMonths);
        var result = await mediator.Send(new GetEvaluationsPlacementOutcomesQuery(rangeFrom, rangeTo));
        return Ok(result);
    }

    /// <summary>Chunk 67c. <c>months</c> (3 to 24, default 12, else 422 <c>invalid_months</c>) is how many calendar months of cohorts, the current one included. <c>from</c>/<c>to</c> (yyyy-MM-dd, UTC) bound only the redeploy rate (assignments that ended in the range); omitted, they default to the trailing 12 whole calendar months.
    /// More than 366 days, or from after to, is a 422. Counts only, so ViewAnalytics is all it needs; a cohort or row under the minimum sample size shows only its N.</summary>
    [HttpGet($"{RetentionCohortsPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the retention cohorts (clinicians by the month of their first start, and the share still on assignment or back in each later month) and the redeploy rate overall, by recruiter and by specialty")]
    public async Task<ActionResult<RetentionCohortReportModel>> GetRetentionCohorts([FromQuery] int? months, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = AnalyticsRanges.Months(from, to, RetentionRules.DefaultMonths);
        var result = await mediator.Send(new GetRetentionCohortsPlacementOutcomesQuery(months ?? RetentionRules.DefaultMonths, rangeFrom, rangeTo));
        return Ok(result);
    }

    /// <summary>Chunk 67c. <c>top</c> (5 to 100, default 20, else 422 <c>invalid_top</c>). Ranked by lifetime gross profit to date; a caller without ViewRates gets the same clinicians ranked by weeks on assignment with no gross profit (200, not 403).</summary>
    [HttpGet($"{ClinicianLtvPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the top clinicians by lifetime gross profit (by weeks on assignment without the View Rates permission)")]
    public async Task<ActionResult<ClinicianLtvReportModel>> GetClinicianLtv([FromQuery] int? top)
    {
        var result = await mediator.Send(new GetClinicianLtvPlacementOutcomesQuery(top ?? ClinicianLtvRules.DefaultTop));
        return Ok(result);
    }

    /// <summary>Chunk 68d. Where the clinicians on assignment today are working, per facility, with open orders. Needs ViewAnalytics only: without ViewRates every GP field is null and <c>canViewRates</c> is false (200, not 403); a facility under the minimum sample size shows no GP.
    /// <c>includeFlows</c> (default false) adds the home-state to work-state flows (aggregates of 5 or more; offered when 60% of clinicians have a home state).</summary>
    [HttpGet($"{PlacementMapPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets where the agency's clinicians are working today, per facility, with open orders (GP per week with View Rates)")]
    public async Task<ActionResult<PlacementMapReportModel>> GetPlacementMap([FromQuery] bool includeFlows = false)
    {
        var result = await mediator.Send(new GetPlacementMapAnalyticsQuery(includeFlows));
        return Ok(result);
    }

    /// <summary>Chunk 69. <c>from</c>/<c>to</c> are calendar days snapped to whole months (from to the 1st of its month, to to the last day of its month); omitted, the 6 months ending with this month. More than 12 months, or from after to, is a 422. Money figures (spend, costs, gross profit) are null without ViewRates (200, not 403).</summary>
    [HttpGet($"{SourceRoiPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets spend, applications, submittals, starts, cost per application, submittal and start, and GP per dollar for each application source")]
    public async Task<ActionResult<SourceRoiReportModel>> GetSourceRoi([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = SourceRoiRules.SnapToMonths(from, to, DateOnly.FromDateTime(DateTime.UtcNow));
        var result = await mediator.Send(new GetSourceRoiAnalyticsQuery(rangeFrom, rangeTo));
        return Ok(result);
    }

    /// <summary>Chunk 70. <c>month</c> is <c>yyyy-MM</c>; omitted, the last complete month. Bad text or a future month is a 422. The incomplete files (they name people) are only filled for a caller who also holds ViewCandidates; the report itself needs only ViewAnalytics.</summary>
    [HttpGet($"{FileCompletenessPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the share of travel and per diem placements whose personnel file held the job's required credentials, a competency record and a background check on every day worked in the month, with a 12-month trend and the incomplete files")]
    public async Task<ActionResult<FileCompletenessReportModel>> GetFileCompleteness([FromQuery] string? month)
    {
        FileCompletenessRules.ParseMonth(month, DateOnly.FromDateTime(DateTime.UtcNow), out var error);
        if (error != null)
            throw new RequestValidationException(nameof(month), error);

        var result = await mediator.Send(new GetFileCompletenessAnalyticsQuery(month ?? string.Empty));
        return Ok(result);
    }

    /// <summary>Chunk 55d. Dates are calendar days (yyyy-MM-dd, UTC); the range is widened back to the Monday of <c>from</c> and counted in whole weeks. Omitted, it covers the last 26 weeks including the current one. More than 366 days, or from after to, is a 422.</summary>
    [HttpGet($"{OpeningsFlowPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets, per week, the openings opened, filled and open at the end of the week (the openings created vs filled chart)")]
    public async Task<ActionResult<OpeningsFlowReportModel>> GetOpeningsFlow([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = ResolveWeeks(from, to);
        var query = new GetOpeningsFlowAnalyticsQuery(rangeFrom, rangeTo);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    private static (DateOnly From, DateOnly To) ResolveWeeks(DateOnly? from, DateOnly? to) => AnalyticsRanges.Weeks(from, to);

    private static (DateOnly From, DateOnly To) ResolveDays(DateOnly? from, DateOnly? to) => AnalyticsRanges.Days(from, to);

    /// <summary>Chunk 59c. One report's table as a CSV file: <c>report</c> is one of funnel, source-effectiveness, application-drop-off, offer-acceptance, hires-over-time, interviewer-load, pipeline-counts, time-in-stage, stalled-tickets, stage-flow, stage-durations,
    /// source-yield, recruiter-conversion, demand, openings-flow, spread (also needs ViewRates), cross-tab, time-to-fill-chart, booked-gp (without ViewRates its money columns are empty), heads-on-billing, client-scorecard (needs <c>clientId</c>; money columns empty without ViewRates), client-scorecards (money columns empty without ViewRates), gp-concentration (also needs ViewRates), supply-demand, fall-offs and fall-off-reasons (the table of who called it off and why), evaluation-facilities and evaluation-recruiters (Chunk 67b), source-roi (Chunk 69: cost per source; from/to snap to whole months; money columns empty without ViewRates), and the other parameters are the report's own (<c>jobId</c>, <c>stageId</c>, <c>clientId</c>, <c>from</c>, <c>to</c>, <c>specialty</c>, <c>groupBy</c>, <c>weeks</c>). The numbers are the report's, small-N withholding included. Audited as an export.</summary>
    [HttpGet(ExportPath)]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Downloads one analytics report's table as a CSV file")]
    public async Task<IActionResult> GetExport([FromQuery, Required] AnalyticsExportQueryModel query)
        => CsvFile(await mediator.Send(new GetReportExportQuery(query)));

    [HttpGet($"{ReportCatalogPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the catalog of all analytics reports, labelled by report type")]
    public async Task<ActionResult<ListItemsModel<AnalyticsReportCatalogEntryModel>>> GetReportCatalog()
    {
        var query = new GetReportCatalogAnalyticsQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }
}
