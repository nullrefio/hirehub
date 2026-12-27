namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>Shared optional date-range filter for the report queries below. Both bounds are
/// optional; ResolveRange's trailing-90-day default (Decision 8) applies when either or both are
/// omitted.</summary>
public class AnalyticsDateRangeModel
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

/// <summary>
/// Response models for the eight fixed analytics reports (TIER0-CHUNK12-SPEC.md §4). Every
/// model that carries a rate/percentage/median exposes the count(s) it was computed from as a
/// required, non-nullable field alongside it (Decision 4, "always show N" enforced
/// structurally) — a rate field anywhere in this file with no adjacent count field is a spec
/// violation, not a style choice.
/// </summary>
public class FunnelStageModel
{
    public Guid StageId { get; set; }
    public string StageName { get; set; } = string.Empty;
    public int Ordinal { get; set; }

    /// <summary>N — how many cohort members reached this stage or later. Always populated.</summary>
    public int ReachedCount { get; set; }

    /// <summary>Reached-this-stage / reached-prior-stage. Null for the entry stage (no prior to
    /// compare against) and suppressed (AnalyticsSuppressionHelper) when the PRIOR stage's
    /// ReachedCount is below MinimumSampleSize.</summary>
    public decimal? PassThroughRate { get; set; }
}

public class FunnelReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) —
    /// always Cohort for this report.</summary>
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>N for the whole cohort — mature, in-range entrants only.</summary>
    public int CohortSize { get; set; }

    /// <summary>Transparency count: how many entrants in the date range were excluded because
    /// the cohort hasn't had time to mature yet (Decision 7) — never silently dropped.</summary>
    public int ExcludedForMaturity { get; set; }

    public List<FunnelStageModel> Stages { get; set; } = [];
}

public class StageQueueModel
{
    public Guid StageId { get; set; }
    public string StageName { get; set; } = string.Empty;

    /// <summary>N — tickets currently sitting in this stage right now.</summary>
    public int CurrentCount { get; set; }

    /// <summary>Median days across every COMPLETED historical occupancy of this stage. Null only
    /// when zero completed intervals exist — never suppressed by small N, since this is a
    /// snapshot/historical metric, not a forward-looking cohort rate (Decision 6).</summary>
    public double? MedianHistoricalDays { get; set; }

    /// <summary>Tickets currently in this stage whose CurrentStageEnteredAt is older than the
    /// stage's TargetDays. Always 0 when TargetDays is null — there is no target to breach.</summary>
    public int StalledCount { get; set; }
}

public class TimeInStageReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) —
    /// always Snapshot for this report.</summary>
    public ReportTypeConstants ReportType { get; set; }

    public List<StageQueueModel> Stages { get; set; } = [];
    public List<StalledTicketModel> StalledTickets { get; set; } = [];
}

public class StalledTicketModel
{
    public Guid TicketId { get; set; }
    public Guid CandidateId { get; set; }
    public string CandidateDisplayName { get; set; } = string.Empty;
    public Guid JobId { get; set; }
    public string JobTitle { get; set; } = string.Empty;
    public Guid StageId { get; set; }
    public string StageName { get; set; } = string.Empty;
    public int DaysInStage { get; set; }
    public int TargetDays { get; set; }
}

public class TimeToFillHireReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) —
    /// always Activity for this report.</summary>
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>N for MedianTimeToFillDays — Openings with FilledByTicketId set and both
    /// ApprovedAt/ClosedAt populated, within the requested window on ClosedAt.</summary>
    public int FilledOpeningCount { get; set; }
    public double? MedianTimeToFillDays { get; set; }

    /// <summary>N for MedianTimeToHireDays — Tickets that reached a Hired-kind stage within the
    /// requested window on the hire transition's OccurredAt.</summary>
    public int HiredTicketCount { get; set; }
    public double? MedianTimeToHireDays { get; set; }
}

public class SourceEffectivenessRowModel
{
    /// <summary>"(unspecified)" for null/empty, mirroring DemographicDataService's own
    /// convention for an unanswered/blank group label.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>N — tickets attributed to this source, resolved from CandidateSourceHistory as
    /// of ticket-creation time (Decision applies the same effective-dating discipline
    /// CandidateSourceHistory itself exists for), not the candidate's current source.</summary>
    public int ApplicationCount { get; set; }

    public int HireCount { get; set; }

    /// <summary>HireCount / ApplicationCount, suppressed under MinimumSampleSize on
    /// ApplicationCount.</summary>
    public decimal? PassThroughToHiredRate { get; set; }
}

public class SourceEffectivenessReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) —
    /// always Cohort for this report.</summary>
    public ReportTypeConstants ReportType { get; set; }

    public int ExcludedForMaturity { get; set; }
    public List<SourceEffectivenessRowModel> Sources { get; set; } = [];
}

public class HiresOverTimeBucketModel : AbstractValidatableModel, IModel
{
    /// <summary>Start of a weekly (Monday-anchored) bucket — a fixed granularity choice for this
    /// chunk's fixed dashboard; the FEATURES.md wording only says "week/month" without picking
    /// one, and adding a granularity switch is exactly the report-builder-grade UI this chunk
    /// deliberately isn't building (Decision 8).</summary>
    public DateOnly BucketStart { get; set; }
    public int HireCount { get; set; }
}

/// <summary>Thin report-level wrapper around HiresOverTimeBucketModel (TIER0-CHUNK20-SPEC.md §4
/// option (a)) so this report carries its own ReportType field the same way every other report's
/// response model does, rather than leaving it available only via GetReportCatalog. Replaces the
/// bare ListItemsModel&lt;HiresOverTimeBucketModel&gt; GetHiresOverTime/HiresOverTime used to
/// return — a breaking change to that one method/action's return type, deliberately chosen over
/// option (b) (see Services.Core/AGENTS.md's Chunk 20 section for the full reasoning).</summary>
public class HiresOverTimeReportModel : AbstractValidatableModel, IModel
{
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    public List<HiresOverTimeBucketModel> Buckets { get; set; } = [];
}

public class PipelineStageCountModel : AbstractValidatableModel, IModel
{
    public Guid StageId { get; set; }
    public string StageName { get; set; } = string.Empty;
    public StageKindConstants Kind { get; set; }
    public int Count { get; set; }
}

/// <summary>Thin report-level wrapper around PipelineStageCountModel (TIER0-CHUNK20-SPEC.md §4
/// option (a)), the same rationale as HiresOverTimeReportModel above — replaces the bare
/// ListItemsModel&lt;PipelineStageCountModel&gt; GetPipelineCounts/PipelineCounts used to
/// return.</summary>
public class PipelineStageCountsReportModel : AbstractValidatableModel, IModel
{
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    public List<PipelineStageCountModel> Stages { get; set; } = [];
}

public class QuestionDropOffRowModel
{
    public Guid CustomFieldId { get; set; }
    public string QuestionLabel { get; set; } = string.Empty;

    /// <summary>N — distinct sessions that viewed this question.</summary>
    public int ViewedCount { get; set; }

    /// <summary>Distinct-answered-sessions / ViewedCount, suppressed under MinimumSampleSize on
    /// ViewedCount.</summary>
    public decimal? AnsweredRate { get; set; }
}

public class ApplicationDropOffReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) —
    /// always Cohort for this report — newly classified this chunk (see Decision 5's cohort-
    /// anchoring fix to this report's query shape).</summary>
    public ReportTypeConstants ReportType { get; set; }

    public int StartedCount { get; set; }
    public int SubmittedCount { get; set; }

    /// <summary>SubmittedCount / StartedCount, suppressed under MinimumSampleSize on
    /// StartedCount.</summary>
    public decimal? SubmittedRate { get; set; }

    /// <summary>In the job's actual application-form order (JobCustomField.DisplayOrder for
    /// this job — not CustomField's tenant-wide default DisplayOrder).</summary>
    public List<QuestionDropOffRowModel> Questions { get; set; } = [];
}

public class TimeToFirstPostedReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) —
    /// always Activity for this report.</summary>
    public ReportTypeConstants ReportType { get; set; }

    public int PostedJobCount { get; set; }
    public double? MedianDaysToFirstPosted { get; set; }
}

/// <summary>One row of GetReportCatalog's fixed list (TIER0-CHUNK20-SPEC.md §4/§5) —
/// ReportName is the AnalyticsController path segment ("funnel", "time-in-stage", etc.), so a
/// caller can build the report's own URL without a second hardcoded map. RequiresJobId is true
/// only for application-drop-off (Chunk 12 Decision 9) — every other report's jobId is
/// optional.</summary>
public class AnalyticsReportCatalogEntryModel : AbstractValidatableModel, IModel
{
    [Required]
    public string ReportName { get; set; } = string.Empty;

    [Required]
    public string DisplayName { get; set; } = string.Empty;

    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public bool RequiresJobId { get; set; }

    [Required]
    public string Description { get; set; } = string.Empty;
}

/// <summary>
/// Chunk 27 — the two §5.2 metrics Chunk 12/20 each explicitly deferred (their own ROADMAP.md
/// entries: "offer-acceptance/decline-reason breakdown" and "interviewer load/calibration"),
/// implemented on the exact same report-catalog/suppression/median architecture as the eight
/// fixed reports above. No new entities, no migration.
/// </summary>
public class OfferDeclineReasonBreakdownRowModel
{
    /// <summary>"(unspecified)" when OfferDeclineReasonId is null, matching
    /// SourceEffectivenessRowModel's own convention for an unset grouping value.</summary>
    public string ReasonName { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class OfferAcceptanceReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) --
    /// always Cohort for this report.</summary>
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>N — offers with ExtendedAt within the requested window.</summary>
    public int ExtendedCount { get; set; }

    /// <summary>Offers extended in range that haven't reached a terminal outcome yet (Status is
    /// still Extended) — excluded from every count/rate below, shown for transparency (this
    /// chunk's own maturity-gate analogue to Funnel/SourceEffectiveness's day-window version;
    /// "resolved or not" is the natural gate here, not a fixed day count).</summary>
    public int ExcludedForMaturity { get; set; }

    public int AcceptedCount { get; set; }
    public int DeclinedCount { get; set; }

    /// <summary>Company-initiated withdrawal before the candidate responded — not a candidate
    /// decision, so excluded from AcceptanceRate's denominator and reported as its own count.</summary>
    public int RescindedCount { get; set; }

    /// <summary>AcceptedCount / (AcceptedCount + DeclinedCount), suppressed under
    /// MinimumSampleSize on (AcceptedCount + DeclinedCount).</summary>
    public decimal? AcceptanceRate { get; set; }

    public List<OfferDeclineReasonBreakdownRowModel> DeclineReasons { get; set; } = [];
}

public class InterviewerLoadRowModel
{
    public Guid InterviewerUserId { get; set; }

    /// <summary>Resolved via UserAccount.FullName; "(unknown user)" if no UserAccount row exists
    /// — InterviewerUserId is a bare Guid with no FK, same reasoning
    /// TicketStageTransition.ActorUserId already uses.</summary>
    public string InterviewerDisplayName { get; set; } = string.Empty;

    /// <summary>N — this interviewer's Submitted-status scorecards with SubmittedAt in the
    /// requested window.</summary>
    public int SubmittedCount { get; set; }

    /// <summary>Median OverallRecommendation (StrongNo=0..StrongYes=3) across this interviewer's
    /// own submissions in range, suppressed under MinimumSampleSize on SubmittedCount. Compare
    /// against the report-level TenantMedianOverallRating for calibration — a large deviation
    /// flags an interviewer whose bar is systematically harder/easier than their peers'.</summary>
    public double? MedianOverallRating { get; set; }

    /// <summary>Current load, NOT date-ranged: Scheduled panels with ScheduledStart in the
    /// future that this interviewer participates in, right now.</summary>
    public int UpcomingPanelCount { get; set; }
}

public class InterviewerLoadReportModel
{
    /// <summary>Cohort/Activity/Snapshot classification (TIER0-CHUNK20-SPEC.md §0 Decision 3) --
    /// always Activity for this report (see this chunk's own AGENTS.md note on why the embedded
    /// UpcomingPanelCount snapshot field doesn't change that).</summary>
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>N — every Submitted-status scorecard in range, across all interviewers; the
    /// denominator behind TenantMedianOverallRating.</summary>
    public int SubmittedCount { get; set; }

    /// <summary>Median OverallRecommendation across every submitted scorecard in range,
    /// tenant-wide — the calibration baseline each row is compared against. Null when
    /// SubmittedCount is 0.</summary>
    public double? TenantMedianOverallRating { get; set; }

    public List<InterviewerLoadRowModel> Interviewers { get; set; } = [];
}
