using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Export.Utilities;

/// <summary>One table ready to be written: a file base name, the header row and the rows.</summary>
public sealed record CsvTable(string FileBase, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<object?>> Rows);

/// <summary>
/// Chunk 59c: how each analytics report's table is laid out as CSV. Pure: a report model in, a <see cref="CsvTable"/> out, so every header and every small-N rule is testable without a database.
/// <list type="bullet">
/// <item>The models already carry the server's small-N result (a rate the service withheld is null; a row or a whole report reduced to its N says so with <c>IsSuppressed</c>). A null cell is written empty, and a suppressed
/// row or report gets a note ("Fewer than 5: counts withheld") beside its N, so a blank is never mistaken for zero.</item>
/// <item>Rates are written as percentages with one decimal (<c>Pass-through rate (%)</c>), counts as whole numbers, days as numbers, dates as <c>yyyy-MM-dd</c>.</item>
/// <item>Only reports that draw a table are here. The tile-only reports (time to fill and hire, time to first posted) have none and are not offered.</item>
/// <item><see cref="Keys"/> is append-only: a report's position in it is the last part of the id its export is audited under (<see cref="AuditId"/>).</item>
/// </list>
/// </summary>
public static class AnalyticsReportTables
{
    public const string Funnel = "funnel";
    public const string SourceEffectiveness = "source-effectiveness";
    public const string ApplicationDropOff = "application-drop-off";
    public const string OfferAcceptance = "offer-acceptance";
    public const string HiresOverTime = "hires-over-time";
    public const string InterviewerLoad = "interviewer-load";
    public const string PipelineCounts = "pipeline-counts";
    public const string TimeInStage = "time-in-stage";
    public const string StalledTickets = "stalled-tickets";
    public const string StageFlow = "stage-flow";
    public const string StageDurations = "stage-durations";
    public const string SourceYield = "source-yield";
    public const string RecruiterConversion = "recruiter-conversion";
    public const string Demand = "demand";
    public const string OpeningsFlow = "openings-flow";
    public const string Spread = "spread";
    public const string CrossTab = "cross-tab";
    public const string TimeToFillChart = "time-to-fill-chart";
    public const string BookedGp = "booked-gp";
    public const string HeadsOnBilling = "heads-on-billing";
    public const string ClientScorecard = "client-scorecard";
    public const string ClientScorecards = "client-scorecards";
    public const string GpConcentration = "gp-concentration";
    public const string SupplyDemand = "supply-demand";
    public const string FallOffs = "fall-offs";
    public const string FallOffReasons = "fall-off-reasons";
    public const string EvaluationFacilities = "evaluation-facilities";
    public const string EvaluationRecruiters = "evaluation-recruiters";
    public const string RetentionCohorts = "retention-cohorts";
    public const string RedeployRate = "redeploy-rate";
    public const string ClinicianLtv = "clinician-ltv";
    public const string PlacementMap = "placement-map";
    public const string SourceRoi = "source-roi";
    public const string FileCompleteness = "file-completeness";
    public const string IncompleteFiles = "incomplete-files";

    /// <summary>Every exportable table, in a fixed order that is never rearranged (see the class comment).</summary>
    public static readonly IReadOnlyList<string> Keys =
    [
        Funnel, SourceEffectiveness, ApplicationDropOff, OfferAcceptance, HiresOverTime, InterviewerLoad, PipelineCounts, TimeInStage, StalledTickets, StageFlow, StageDurations, SourceYield, RecruiterConversion, Demand, OpeningsFlow, Spread, CrossTab, TimeToFillChart, BookedGp, HeadsOnBilling, ClientScorecard, ClientScorecards, GpConcentration, SupplyDemand, FallOffs, FallOffReasons, EvaluationFacilities, EvaluationRecruiters, RetentionCohorts, RedeployRate, ClinicianLtv, PlacementMap, SourceRoi, FileCompleteness, IncompleteFiles,
    ];

    /// <summary>The note written beside a row or a report that was reduced to its N.</summary>
    public static string SuppressedNote(int minimum) => $"Fewer than {minimum}: counts withheld";

    public static bool NeedsJob(string key) => key.Equals(ApplicationDropOff, StringComparison.OrdinalIgnoreCase) || key.Equals(StageFlow, StringComparison.OrdinalIgnoreCase) || key.Equals(StageDurations, StringComparison.OrdinalIgnoreCase);

    /// <summary>Chunk 65a: the one-client scorecard needs the client.</summary>
    public static bool NeedsClient(string key) => key.Equals(ClientScorecard, StringComparison.OrdinalIgnoreCase);

    public static bool NeedsStage(string key) => key.Equals(StageDurations, StringComparison.OrdinalIgnoreCase);

    /// <summary>The id an export of this report is audited under: all zeros but the report's 1-based position in <see cref="Keys"/> (so the funnel is <c>00000000-0000-0000-0000-000000000001</c>).</summary>
    public static Guid AuditId(string key)
    {
        var index = Keys.ToList().FindIndex(x => x.Equals(key, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? Guid.Empty : new Guid(0, 0, 0, [0, 0, 0, 0, 0, 0, 0, (byte)(index + 1)]);
    }

    private static IReadOnlyList<object?> Row(params object?[] cells) => cells;

    public static CsvTable ForFunnel(FunnelReportModel report) => new(
        "funnel",
        ["Stage", "Reached (N)", "Pass-through rate (%)"],
        report.Stages.Select(x => Row(x.StageName, x.ReachedCount, CsvExportWriter.Percent(x.PassThroughRate))).ToList());

    public static CsvTable ForSourceEffectiveness(SourceEffectivenessReportModel report) => new(
        "source-effectiveness",
        ["Source", "Applications (N)", "Hires (N)", "Pass-through to hired (%)"],
        report.Sources.Select(x => Row(x.Source, x.ApplicationCount, x.HireCount, CsvExportWriter.Percent(x.PassThroughToHiredRate))).ToList());

    public static CsvTable ForApplicationDropOff(ApplicationDropOffReportModel report) => new(
        "application-drop-off",
        ["Question", "Viewed (N)", "Answered rate (%)"],
        report.Questions.Select(x => Row(x.QuestionLabel, x.ViewedCount, CsvExportWriter.Percent(x.AnsweredRate))).ToList());

    public static CsvTable ForOfferAcceptance(OfferAcceptanceReportModel report) => new(
        "offer-acceptance",
        ["Decline reason", "Count (N)"],
        report.DeclineReasons.Select(x => Row(string.IsNullOrWhiteSpace(x.ReasonName) ? "(unspecified)" : x.ReasonName, x.Count)).ToList());

    public static CsvTable ForHiresOverTime(HiresOverTimeReportModel report) => new(
        "hires-over-time",
        ["Period starting", "Hires (N)"],
        report.Buckets.Select(x => Row(x.BucketStart, x.HireCount)).ToList());

    public static CsvTable ForInterviewerLoad(InterviewerLoadReportModel report) => new(
        "interviewer-load",
        ["Interviewer", "Scorecards submitted (N)", "Median overall rating", "Upcoming panels (N)"],
        report.Interviewers.Select(x => Row(x.InterviewerDisplayName, x.SubmittedCount, x.MedianOverallRating, x.UpcomingPanelCount)).ToList());

    public static CsvTable ForPipelineCounts(PipelineStageCountsReportModel report) => new(
        "pipeline-counts",
        ["Stage", "Kind", "Candidates (N)"],
        report.Stages.Select(x => Row(x.StageName, x.Kind, x.Count)).ToList());

    public static CsvTable ForTimeInStage(TimeInStageReportModel report) => new(
        "time-in-stage",
        ["Stage", "In the stage now (N)", "Median days in stage (history)", "Stalled (N)"],
        report.Stages.Select(x => Row(x.StageName, x.CurrentCount, x.MedianHistoricalDays, x.StalledCount)).ToList());

    public static CsvTable ForStalledTickets(TimeInStageReportModel report) => new(
        "stalled-candidates",
        ["Candidate", "Job", "Stage", "Days in stage", "Target (days)"],
        report.StalledTickets.Select(x => Row(x.CandidateDisplayName, x.JobTitle, x.StageName, x.DaysInStage, x.TargetDays)).ToList());

    public static CsvTable ForStageFlow(StageFlowReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("stage-flow", "Tickets (N)", report.TicketCount, report.MinimumSampleSize);

        var headers = new List<string> { "Day" };
        headers.AddRange(report.Stages.Select(x => x.StageName));
        headers.Add("Total");
        var rows = report.Days
            .Select(day =>
            {
                var cells = new List<object?> { day.Date };
                cells.AddRange(report.Stages.Select((_, i) => (object?)(i < day.Counts.Count ? day.Counts[i] : 0)));
                cells.Add(day.Counts.Sum());
                return (IReadOnlyList<object?>)cells;
            })
            .ToList();
        return new CsvTable("stage-flow", headers, rows);
    }

    public static CsvTable ForStageDurations(StageDurationsReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("stage-durations", "Stays (N)", report.StayCount, report.MinimumSampleSize);

        return new CsvTable(
            "stage-durations",
            ["Left the stage", "Days in stage", "Rolling average (days)", "Target (days)", "Ticket"],
            report.Points.Select(x => Row(x.ExitDate, Math.Round(x.DaysInStage, 1), x.RollingAverageDays is { } avg ? Math.Round(avg, 1) : null, report.TargetDays, x.TicketId.ToString())).ToList());
    }

    /// <summary>Chunk 63c: the control chart's points as a table: hire day, days, which clock (Applied or Submitted), the rolling average and standard deviation, whether it is an outlier, and the ticket id. A report under the minimum is reduced to its N.</summary>
    public static CsvTable ForTimeToFillChart(TimeToFillChartReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("time-to-fill-chart", "Hires (N)", report.HireCount, report.MinimumSampleSize);

        return new CsvTable(
            "time-to-fill-chart",
            ["Hire date", "Days to fill", "Counted from", "Rolling average (days)", "Rolling standard deviation (days)", "Outlier", "Ticket"],
            report.Points.Select(x => Row(x.HireDate, Math.Round(x.Days, 1), x.Basis, x.RollingAverageDays is { } avg ? Math.Round(avg, 1) : null, x.RollingStdDevDays is { } sd ? Math.Round(sd, 1) : null, x.IsOutlier ? "Yes" : "No", x.TicketId.ToString())).ToList());
    }

    /// <summary>Chunk 64a: the booked-GP table, one row per week plus a total row and a last row with the extension-rate sentence. Money is in the currency of the rates (no symbol), rounded to cents; a null money cell (rates hidden, or no extension rate for Expected) is empty, never zero.
    /// A report under the minimum is reduced to its N.</summary>
    public static CsvTable ForBookedGp(BookedGpReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("booked-gp", "Assignments (N)", report.AssignmentCount, report.MinimumSampleSize);

        var note = report.RatesHidden ? "Rates hidden" : null;
        var rows = report.Weeks
            .Select(x => Row(x.WeekStart, x.WeekEnd, x.ContractedCount, x.Contracted, x.EndingCount, x.Upside, x.Expected, note))
            .ToList();
        rows.Add(Row("All", null, report.AssignmentCount, report.TotalContracted, report.EndingCount, report.TotalUpside, report.TotalExpected, note));
        rows.Add(Row(
            report.ExtensionRate is { } rate
                ? $"Expected uses a 12-month extension rate of {Math.Round(rate * 100m, 0, MidpointRounding.AwayFromZero):0}% ({report.ExtendedCount} of {report.EndedCount} ended assignments were extended)."
                : $"No expected line: fewer than {report.MinimumSampleSize} assignments ended in the last 12 months ({report.EndedCount}).",
            null, null, null, null, null, null, null));
        return new CsvTable(
            "booked-gp",
            ["Week starting", "Week ending", "Assignments contracted (N)", "Contracted GP", "Assignments ending (N)", "Upside if extended", "Expected GP", "Note"],
            rows);
    }

    /// <summary>Chunk 64a: heads on billing per week, with whether the week was worked or is booked. A report under the minimum is reduced to its N.</summary>
    public static CsvTable ForHeadsOnBilling(HeadsOnBillingReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("heads-on-billing", "Clinicians (N)", report.CandidateCount, report.MinimumSampleSize);

        return new CsvTable(
            "heads-on-billing",
            ["Week starting", "Week ending", "Heads on billing (N)", "Booked or worked"],
            report.Weeks.Select(x => Row(x.WeekStart, x.WeekEnd, x.Heads, x.IsFuture ? "Booked" : "Worked")).ToList());
    }

    /// <summary>Chunk 67a: the fall-off table, one row per recruiter, client or specialty (the report's grouping) plus a total row. A group under the minimum keeps its N and carries the withheld note; a report under the minimum is reduced to its N.</summary>
    public static CsvTable ForFallOffs(FallOffReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("fall-offs", "Placements due to start (N)", report.DueToStart, report.MinimumSampleSize);

        var label = report.GroupBy switch { FallOffRules.GroupByClient => "Client", FallOffRules.GroupBySpecialty => "Specialty", _ => "Recruiter" };
        var rows = report.Groups
            .Select(x => Row(x.Label, x.DueToStart, x.BeforeStart, x.AfterStart, CsvExportWriter.Percent(x.Rate), x.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null))
            .ToList();
        rows.Add(Row("All", report.DueToStart, report.BeforeStart, report.AfterStart, CsvExportWriter.Percent(report.Rate), null));
        return new CsvTable(
            "fall-offs",
            [label, "Placements due to start (N)", "Cancelled before start (N)", "Ended early (N)", "Fall-off rate (%)", "Note"],
            rows);
    }

    /// <summary>Chunk 67a: who called it off and why, one row per party and reason ("Unknown" for rows from before the chunk). A report under the minimum is reduced to its N.</summary>
    public static CsvTable ForFallOffReasons(FallOffReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("fall-off-reasons", "Placements due to start (N)", report.DueToStart, report.MinimumSampleSize);

        return new CsvTable(
            "fall-off-reasons",
            ["Called off by", "Reason", "Cancelled before start (N)", "Ended early (N)", "Total (N)"],
            report.ByParty.Select(x => Row(x.Label, x.ReasonName, x.BeforeStart, x.AfterStart, x.BeforeStart + x.AfterStart)).ToList());
    }

    /// <summary>Chunk 67b: facilities by average clinician rating, in the report's order (best first, rows under the minimum last). A row under the minimum keeps its N and carries the withheld note.</summary>
    public static CsvTable ForEvaluationFacilities(EvaluationReportModel report)
        => new(
            "evaluation-facilities",
            ["Facility", "Client", "Ratings (N)", "Average rating", "Would take back (%)", "Do Not Return (N)", "Note"],
            report.Facilities
                .Select(x => Row(x.FacilityName, x.ClientName, x.RatedCount, x.AverageRating, CsvExportWriter.Percent(x.WouldRehireRate), x.DoNotReturnCount, x.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null))
                .ToList());

    /// <summary>Chunk 67b: the Do Not Return rate by recruiter ("Unassigned" is its own row). A row under the minimum keeps its N and carries the withheld note.</summary>
    public static CsvTable ForEvaluationRecruiters(EvaluationReportModel report)
        => new(
            "evaluation-recruiters",
            ["Recruiter", "Placements (N)", "Do Not Return (N)", "Do Not Return rate (%)", "Note"],
            report.Recruiters
                .Select(x => Row(x.Name, x.Placements, x.DoNotReturns, CsvExportWriter.Percent(x.Rate), x.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null))
                .ToList());

    /// <summary>Chunk 67c: the retention triangle as a table, one row per cohort and month offset (the current month says "To date"). A cohort under the minimum is one row with the withheld note and no counts.</summary>
    public static CsvTable ForRetentionCohorts(RetentionCohortReportModel report)
    {
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var cohort in report.Cohorts)
        {
            if (cohort.IsSuppressed)
            {
                rows.Add(Row(cohort.CohortMonth, null, null, null, null, SuppressedNote(report.MinimumSampleSize)));
                continue;
            }

            rows.AddRange(cohort.Cells.Select(x => Row(cohort.CohortMonth, x.Offset, cohort.Size, x.Retained, CsvExportWriter.Percent(x.Rate), x.IsPartial ? "To date" : null)));
        }

        return new CsvTable(
            "retention-cohorts",
            ["Cohort month", "Months after first start", "Cohort size (N)", "Retained (N)", "Retained (%)", "Note"],
            rows);
    }

    /// <summary>Chunk 67c: the redeploy rate, overall then by recruiter and by specialty ("Unassigned" and "Unknown" are their own rows). A row under the minimum keeps its N and carries the withheld note.</summary>
    public static CsvTable ForRedeployRate(RetentionCohortReportModel report)
    {
        var rows = new List<IReadOnlyList<object?>>
        {
            Row("All", "All", report.Redeploy.Ended, report.Redeploy.Redeployed, CsvExportWriter.Percent(report.Redeploy.Rate), report.Redeploy.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null),
        };
        rows.AddRange(report.RedeployByRecruiter.Select(x => Row("Recruiter", x.Label, x.Ended, x.Redeployed, CsvExportWriter.Percent(x.Rate), x.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null)));
        rows.AddRange(report.RedeployBySpecialty.Select(x => Row("Specialty", x.Label, x.Ended, x.Redeployed, CsvExportWriter.Percent(x.Rate), x.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null)));
        return new CsvTable(
            "redeploy-rate",
            ["Group", "Name", "Ended (N)", "Redeployed (N)", "Redeploy rate (%)", "Note"],
            rows);
    }

    /// <summary>Chunk 67c: the top clinicians in the report's order. The gross profit column is empty without ViewRates (and the rows are then ranked by weeks).</summary>
    public static CsvTable ForClinicianLtv(ClinicianLtvReportModel report)
        => new(
            "clinician-ltv",
            ["Clinician", "Assignments (N)", "Weeks worked", "First start", "Last end", "Gross profit", "Note"],
            report.Rows
                .Select(x => Row(x.Name, x.Assignments, x.WeeksWorked, x.FirstStart, x.LastEnd, x.GrossProfit, !report.CanViewRates ? "Needs the View Rates permission" : x.HasUnratedAssignments ? "Includes assignments without rates" : null))
                .ToList());

    /// <summary>Chunk 68d: one row per facility in the map's order (the "No facility recorded" row last). The GP column is empty without ViewRates, and for a facility under the minimum sample size it says why. Flows are not exported: they are a toggle view whose table is on screen.</summary>
    public static CsvTable ForPlacementMap(PlacementMapReportModel report)
        => new(
            "placement-map",
            ["Facility", "Client", "State", "On the map", "On assignment today (N)", "Soonest end", "Ending band", "Open orders (N)", "GP per week"],
            report.Facilities
                .Select(x => Row(
                    x.Name,
                    x.ClientName,
                    x.State,
                    x.Latitude != null && x.Longitude != null ? "Yes" : "No",
                    x.HeadsNow,
                    x.SoonestEndDate,
                    EndingBandText(x.EndingBand),
                    x.OpenOpenings,
                    x.GrossProfitSuppressed ? $"Fewer than {AnalyticsSuppressionHelper.MinimumSampleSize}: GP withheld" : report.CanViewRates ? x.GrossProfitPerWeek : null))
                .ToList());

    private static string EndingBandText(PlacementEndingBandConstants band) => band switch
    {
        PlacementEndingBandConstants.Within14Days => "Within 14 days",
        PlacementEndingBandConstants.Within30Days => "Within 30 days",
        PlacementEndingBandConstants.Later => "Later",
        _ => "None on assignment",
    };

    public static CsvTable ForSourceYield(SourceYieldReportModel report)
    {
        var headers = new List<string> { "Source", "Tickets (N)" };
        headers.AddRange(report.Stages.Select(x => x.Name));
        headers.AddRange(["Placed (N)", "Placement rate (%)", "Note"]);
        var rows = report.Sources
            .Select(source =>
            {
                var cells = new List<object?> { source.Name, source.TicketCount };
                cells.AddRange(report.Stages.Select((_, i) => source.IsSuppressed || i >= source.StageCounts.Count ? null : (object?)source.StageCounts[i]));
                cells.Add(source.PlacedCount);
                cells.Add(CsvExportWriter.Percent(source.PlacementRate));
                cells.Add(source.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null);
                return (IReadOnlyList<object?>)cells;
            })
            .ToList();
        return new CsvTable("source-yield", headers, rows);
    }

    /// <summary>Chunk 69: one row per source of the cost-per-source report, in the report's order. Money cells (spend, the costs, gross profit) are empty when the report withheld them: without ViewRates, no spend entered, mixed currencies, or a source under the minimum sample size. The note says which.</summary>
    public static CsvTable ForSourceRoi(SourceRoiReportModel report)
        => new(
            $"source-roi-{report.From:yyyy-MM}-{report.To:yyyy-MM}",
            ["Source", "Applications (N)", "Submittals (N)", "Starts (N)", "Spend", "Months with spend", "Cost per application", "Cost per submittal", "Cost per start", "Gross profit to date", "GP per $1", "Note"],
            report.Rows
                .Select(x =>
                {
                    var notes = new List<string>();
                    if (x.IsSuppressed)
                        notes.Add(SuppressedNote(report.MinimumSampleSize));
                    if (report.CanViewMoney && x.HasMixedCurrency)
                        notes.Add("Mixed currencies");
                    else if (report.CanViewMoney && x.Spend == null)
                        notes.Add("No spend entered");

                    return Row(
                        x.Name,
                        x.ApplicationCount,
                        x.SubmittalCount,
                        x.StartCount,
                        x.Spend,
                        report.CanViewMoney ? x.MonthsWithSpend : null,
                        x.CostPerApplication,
                        x.CostPerSubmittal,
                        x.CostPerStart,
                        x.GrossProfit,
                        x.GpPerDollar,
                        notes.Count == 0 ? null : string.Join("; ", notes));
                })
                .ToList());

    public static CsvTable ForRecruiterConversion(RecruiterConversionReportModel report)
    {
        var headers = new List<string> { "Recruiter" };
        headers.AddRange(report.Steps.Select(x => x.Name));
        headers.AddRange(["Submit to interview (%)", "Note", "Speed to submit (median days)"]);
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var recruiter in report.Recruiters)
        {
            var cells = new List<object?> { recruiter.Name };
            // A suppressed recruiter keeps only the submittal count (the first step); the other steps are withheld.
            cells.AddRange(report.Steps.Select((_, i) => recruiter.IsSuppressed ? (i == 0 ? recruiter.SubmittalCount : null) : (object?)(i < recruiter.StepCounts.Count ? recruiter.StepCounts[i] : 0)));
            cells.Add(CsvExportWriter.Percent(recruiter.SubmitToInterviewRatio));
            cells.Add(recruiter.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null);
            cells.Add(recruiter.SpeedToSubmitDays);
            rows.Add(cells);
        }

        var team = new List<object?> { "Whole team" };
        team.AddRange(report.Steps.Select((_, i) => (object?)(i < report.TeamStepCounts.Count ? report.TeamStepCounts[i] : 0)));
        team.Add(CsvExportWriter.Percent(report.TeamSubmitToInterviewRatio));
        team.Add(null);
        team.Add(report.TeamSpeedToSubmitDays);
        rows.Add(team);
        return new CsvTable("recruiter-conversion", headers, rows);
    }

    public static CsvTable ForDemand(DemandReportModel report)
    {
        var rowNames = report.Rows.ToDictionary(x => x.Key, x => x.Name);
        var columnNames = report.Columns.ToDictionary(x => x.Key, x => x.Name);
        var rows = report.Cells
            .Select(cell => (Specialty: rowNames.GetValueOrDefault(cell.RowKey, cell.RowKey), State: columnNames.GetValueOrDefault(cell.ColumnKey, cell.ColumnKey), cell.OpenOpenings, cell.JobCount))
            .OrderByDescending(x => x.OpenOpenings)
            .ThenBy(x => x.Specialty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.State, StringComparer.OrdinalIgnoreCase)
            .Select(x => Row(x.Specialty, x.State, x.OpenOpenings, x.JobCount))
            .ToList();
        return new CsvTable("demand", ["Specialty", "State", "Open openings (N)", "Open jobs (N)"], rows);
    }

    public static CsvTable ForOpeningsFlow(OpeningsFlowReportModel report) => new(
        "openings-flow",
        ["Week starting", "Opened (N)", "Filled (N)", "Closed without a hire (N)", "Open at week end (N)", "Week not over", "Gap: opened minus filled (N)", "Mean age of open openings (days)"],
        report.Weeks.Select(x => Row(x.WeekStart, x.OpenedCount, x.FilledCount, x.ClosedUnfilledCount, x.OpenBacklog, x.IsPartial, x.OpenedCount - x.FilledCount, x.MeanOpenAgeDays)).ToList());

    /// <summary>Chunk 62a: the spread table. Money is in the currency of the rates (no symbol), rounded to cents; a suppressed row keeps its N and a note, and a suppressed report is one note row (the service already refused the caller without ViewRates).</summary>
    public static CsvTable ForSpread(SpreadReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("spread", "Assignments (N)", report.AssignmentCount, report.MinimumSampleSize);

        var label = report.GroupBy switch { SpreadRules.GroupByFacility => "Facility", SpreadRules.GroupByRecruiter => "Recruiter", _ => "Client" };
        var headers = new List<string> { label, "Assignments (N)", "Spread in range", "Spread per week" };
        headers.AddRange(["Margin of bill (%)"]);
        headers.AddRange(report.Bands.Select(x => $"{x.Name} (N)"));
        headers.Add("Note");
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var row in report.Rows)
        {
            var cells = new List<object?> { row.Name, row.AssignmentCount, row.Spread, row.SpreadPerWeek, CsvExportWriter.Percent(row.MarginShare) };
            cells.AddRange(report.Bands.Select((_, i) => row.IsSuppressed ? null : (object?)(i < row.BandCounts.Count ? row.BandCounts[i] : 0)));
            cells.Add(row.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null);
            rows.Add(cells);
        }

        var total = new List<object?> { "All", report.AssignmentCount, report.TotalSpread, report.TotalSpreadPerWeek, CsvExportWriter.Percent(report.TotalMarginShare) };
        total.AddRange(report.Bands.Select((_, i) => (object?)(i < report.BandCounts.Count ? report.BandCounts[i] : 0)));
        total.Add(null);
        rows.Add(total);
        return new CsvTable("spread", headers, rows);
    }

    /// <summary>
    /// Chunk 63a: the cross-tab as the grid on screen: one row per row value, one column per column value, then the row total, then a note, and a last row of column totals. A withheld cell and a withheld total are empty, never zero,
    /// and the note says how many cells of the row were withheld; a suppressed report is one note row.
    /// </summary>
    public static CsvTable ForCrossTab(CrossTabReportModel report)
    {
        var fileBase = $"cross-tab-{report.RowDimension}-{report.ColumnDimension}";
        if (report.IsSuppressed)
            return Withheld(fileBase, "Tickets (N)", report.TicketCount, report.MinimumSampleSize);

        var headers = new List<string> { CrossTabRules.NameOf(report.RowDimension) };
        headers.AddRange(report.Columns.Select(x => x.Name));
        headers.AddRange(["Total", "Note"]);

        var cells = report.Cells.ToDictionary(x => (x.RowKey, x.ColumnKey));
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var row in report.Rows)
        {
            var line = new List<object?> { row.Name };
            var withheld = 0;
            foreach (var column in report.Columns)
            {
                if (!cells.TryGetValue((row.Key, column.Key), out var cell))
                {
                    line.Add(0);
                }
                else if (cell.IsSuppressed)
                {
                    withheld++;
                    line.Add(null);
                }
                else
                {
                    line.Add(cell.Count);
                }
            }

            line.Add(row.Total);
            line.Add(row.IsSuppressed || withheld > 0 ? SuppressedNote(report.MinimumSampleSize) : null);
            rows.Add(line);
        }

        var totals = new List<object?> { "All" };
        totals.AddRange(report.Columns.Select(x => (object?)x.Total));
        totals.Add(report.TicketCount);
        totals.Add(null);
        rows.Add(totals);
        return new CsvTable(fileBase, headers, rows);
    }

    /// <summary>Chunk 65a: a scorecard figure's column label with its unit (days, %), so a bare number is never ambiguous.</summary>
    private static string ScorecardLabel(ClientScorecardFigureModel figure) => figure.Figure switch
    {
        ClientScorecardFigureConstants.ResponseDays or ClientScorecardFigureConstants.SpeedToSubmitDays => $"{figure.Name} (median days)",
        ClientScorecardFigureConstants.SubmitToInterview or ClientScorecardFigureConstants.SubmitToStart or ClientScorecardFigureConstants.FillRate or ClientScorecardFigureConstants.ExtensionRate => $"{figure.Name} (%)",
        _ => figure.Name,
    };

    /// <summary>Chunk 65a: the figure as a cell: shares as percentages, everything else as is; a withheld value is null (empty).</summary>
    private static object? ScorecardCell(ClientScorecardFigureConstants figure, decimal? value)
        => figure is ClientScorecardFigureConstants.SubmitToInterview or ClientScorecardFigureConstants.SubmitToStart or ClientScorecardFigureConstants.FillRate or ClientScorecardFigureConstants.ExtensionRate
            ? CsvExportWriter.Percent(value)
            : value;

    /// <summary>Chunk 65a: one client's scorecard, one row per figure: the client's value and N, the agency's value and N, and a note when the client's figure is withheld (fewer than the minimum) or is money without View Rates.</summary>
    public static CsvTable ForClientScorecard(ClientScorecardReportModel report) => new(
        "client-scorecard",
        ["Figure", "Client value", "Client N", "Agency value", "Agency N", "Note"],
        report.Client.Figures.Select(x => Row(
            ScorecardLabel(x),
            ScorecardCell(x.Figure, x.Value),
            x.SampleSize,
            ScorecardCell(x.Figure, x.AgencyValue),
            x.AgencySampleSize,
            x.IsMoney && !report.CanViewRates ? "Needs the View Rates permission" : x.IsSuppressed ? SuppressedNote(report.MinimumSampleSize) : null)).ToList());

    /// <summary>Chunk 65b: the GP concentration as the treemap's table: one row per client, then one per facility under it (the Other blocks as one row each), with the shares as percentages and a final total row. Money is in the currency of the rates (no symbol); a suppressed report is one note row (the service already refused the caller without ViewRates).</summary>
    public static CsvTable ForGpConcentration(GpConcentrationReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("gp-concentration", "Assignments (N)", report.AssignmentCount, report.MinimumSampleSize);

        var rows = new List<IReadOnlyList<object?>>();
        foreach (var client in report.Clients)
        {
            if (client.Facilities.Count == 0)
            {
                rows.Add(Row(client.Name, null, client.AssignmentCount, client.Gp, null, CsvExportWriter.Percent(client.Share)));
                continue;
            }

            foreach (var facility in client.Facilities)
                rows.Add(Row(client.Name, facility.Name, facility.AssignmentCount, facility.Gp, CsvExportWriter.Percent(facility.ShareOfClient), CsvExportWriter.Percent(report.TotalGp is > 0 ? Math.Round(facility.Gp / report.TotalGp.Value, 3, MidpointRounding.AwayFromZero) : 0m)));
        }

        rows.Add(Row("All", null, report.AssignmentCount, report.TotalGp, null, CsvExportWriter.Percent(1m)));
        return new CsvTable("gp-concentration", ["Client", "Facility", "Assignments (N)", "GP", "Share of client (%)", "Share of total (%)"], rows);
    }

    /// <summary>Chunk 65a: every client's scorecard, one row per client (the No-client row last) and an Agency row; each figure as a value and its N, and the counts. Money columns are empty without View Rates; a withheld figure is empty and the note says so.</summary>
    public static CsvTable ForClientScorecards(ClientScorecardListModel report)
    {
        var headers = new List<string> { "Client", "Submittals (N)", "Unanswered (N)", "Starts (N)", "Starts without a submittal (N)", "Awaiting first submittal (N)", "Active heads (N)" };
        foreach (var figure in report.Agency.Figures)
        {
            headers.Add(ScorecardLabel(figure));
            headers.Add($"{figure.Name} N");
        }

        headers.Add("Note");
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var client in report.Clients.Append(report.Agency))
        {
            var cells = new List<object?> { client.Name, client.SubmittalCount, client.UnansweredCount, client.StartCount, client.StartsWithoutSubmittal, client.AwaitingFirstSubmittalCount, client.ActiveHeads };
            foreach (var figure in client.Figures)
            {
                cells.Add(ScorecardCell(figure.Figure, figure.Value));
                cells.Add(figure.SampleSize);
            }

            cells.Add(client.Figures.Any(x => x.IsSuppressed && x.SampleSize > 0) ? $"Figures with fewer than {report.MinimumSampleSize} are withheld" : null);
            rows.Add(cells);
        }

        return new CsvTable("client-scorecards", headers, rows);
    }

    /// <summary>Chunk 66a: the supply-vs-demand grid as a table, one row per non-empty cell, the biggest gap either way first. Supply counts people, demand counts open openings. A withheld supply (1 to 4 people) leaves supply, gap and ratio empty and says so in the note; a suppressed report (a bench of fewer than the minimum) is one note row.</summary>
    public static CsvTable ForSupplyDemand(SupplyDemandReportModel report)
    {
        if (report.IsSuppressed)
            return Withheld("supply-demand", "Open openings (N)", report.OpenOpeningCount, report.MinimumSampleSize);

        var rowNames = report.Rows.ToDictionary(x => x.Key, x => x.Name);
        var columnNames = report.Columns.ToDictionary(x => x.Key, x => x.Name);
        var rows = report.Cells
            .Select(cell => (Cell: cell, Specialty: rowNames.GetValueOrDefault(cell.RowKey, cell.RowKey), State: columnNames.GetValueOrDefault(cell.ColumnKey, cell.ColumnKey)))
            .OrderByDescending(x => Math.Abs(x.Cell.Gap ?? 0))
            .ThenByDescending(x => x.Cell.Demand)
            .ThenBy(x => x.Specialty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.State, StringComparer.OrdinalIgnoreCase)
            .Select(x => Row(
                x.Specialty,
                x.State,
                x.Cell.Supply,
                x.Cell.Demand,
                x.Cell.Gap,
                CsvExportWriter.Percent(x.Cell.GapRatio),
                SupplyDemandReading(x.Cell.Band),
                x.Cell.SupplyWithheld ? SuppressedNote(report.MinimumSampleSize) : null))
            .ToList();
        return new CsvTable("supply-demand", ["Specialty", "State", "On the bench (N)", "Open openings (N)", "Gap (N)", "Gap ratio (%)", "Reading", "Note"], rows);
    }

    /// <summary>Chunk 70: the 12-month trend of the personnel-file completeness report, one row per month and assignment type (oldest month first, per diem before travel), then one row for the selected month's unclassified placements. The Measure column (HCSS-6 / HCSS-7) is
    /// only there when the company shows the measure IDs. A stratum under the minimum sample size has its counts withheld (empty cells) and says so; the current month is marked "Month not over".</summary>
    public static CsvTable ForFileCompleteness(FileCompletenessReportModel report)
    {
        var headers = new List<string> { "Month", "Assignment type" };
        if (report.ShowMeasureIds)
            headers.Add("Measure");
        headers.AddRange(["Complete files (N)", "Placements (N)", "Complete (%)", "Note"]);

        object?[] Build(string month, string type, string? measure, int? complete, int placements, decimal? rate, string? note)
            => report.ShowMeasureIds
                ? [month, type, measure, complete, placements, CsvExportWriter.Percent(rate), note]
                : [month, type, complete, placements, CsvExportWriter.Percent(rate), note];

        var rows = new List<IReadOnlyList<object?>>();
        foreach (var month in report.Trend)
        {
            foreach (var x in month.Strata)
            {
                var notes = new List<string>();
                if (x.IsSuppressed)
                    notes.Add(SuppressedNote(report.MinimumSampleSize));
                if (!month.IsMonthComplete)
                    notes.Add("Month not over");

                rows.Add(Build($"{month.Month:yyyy-MM}", x.Label, x.MeasureId, x.Numerator, x.Denominator, x.Rate, notes.Count == 0 ? null : string.Join("; ", notes)));
            }
        }

        rows.Add(Build($"{report.Month:yyyy-MM}", "Unclassified placements (N)", null, null, report.Unclassified.Count, null,
            report.Unclassified.Count == 0 ? null : $"Not counted in either measure: {string.Join(", ", report.Unclassified.EmploymentTypes)}"));
        return new CsvTable($"file-completeness-{report.Month:yyyy-MM}", headers, rows);
    }

    /// <summary>Chunk 70: the incomplete files of the selected month, one row per placement, with each gap as words ("Background check (missing); BLS (lapsed during the month)"). Header-only for a caller who may not view candidates, because the list names people.</summary>
    public static CsvTable ForIncompleteFiles(FileCompletenessReportModel report)
        => new(
            $"incomplete-files-{report.Month:yyyy-MM}",
            ["Candidate", "Job", "Facility", "Assignment type", "Start", "End", "Missing"],
            report.IncompleteFiles
                .Select(x => Row(x.CandidateName, x.JobTitle, x.FacilityName, FileCompletenessRules.Label(x.AssignmentType), x.StartDate, x.EndDate, string.Join("; ", x.Gaps.Select(FileCompletenessRules.Describe))))
                .ToList());

    private static string SupplyDemandReading(SupplyDemandBandConstants band) => band switch
    {
        SupplyDemandBandConstants.Balanced => "Balanced",
        SupplyDemandBandConstants.Surplus => "Surplus",
        SupplyDemandBandConstants.StrongSurplus => "Strong surplus",
        SupplyDemandBandConstants.Unmet => "Unmet",
        SupplyDemandBandConstants.StrongUnmet => "Strong unmet",
        SupplyDemandBandConstants.Withheld => "Withheld",
        _ => "Not compared",
    };

    /// <summary>A whole report reduced to its N: one note row instead of the counts.</summary>
    private static CsvTable Withheld(string fileBase, string countHeader, int count, int minimumSampleSize)
        => new(fileBase, ["Note", countHeader], [Row(SuppressedNote(minimumSampleSize), count)]);
}
