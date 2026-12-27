using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Export;

/// <summary>Chunk 59c: how every analytics report becomes a table (headers, units, the small-N notes) and the report-key rules. Pure, no database.</summary>
public class AnalyticsReportTablesTests
{
    [Fact]
    public void Keys_AreAppendOnly_BecauseTheirPositionIsPartOfTheAuditId()
        => Assert.Equal(
            ["funnel", "source-effectiveness", "application-drop-off", "offer-acceptance", "hires-over-time", "interviewer-load", "pipeline-counts", "time-in-stage", "stalled-tickets", "stage-flow", "stage-durations", "source-yield", "recruiter-conversion", "demand", "openings-flow", "spread", "cross-tab", "time-to-fill-chart", "booked-gp", "heads-on-billing", "client-scorecard", "client-scorecards", "gp-concentration", "supply-demand", "fall-offs", "fall-off-reasons", "evaluation-facilities", "evaluation-recruiters", "retention-cohorts", "redeploy-rate", "clinician-ltv", "placement-map", "source-roi", "file-completeness", "incomplete-files"],
            AnalyticsReportTables.Keys);

    [Fact]
    public void AuditId_IsTheOneBasedPositionInTheLastGroup_AndEmptyForAnUnknownKey()
    {
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000001"), AnalyticsReportTables.AuditId("funnel"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000000f"), AnalyticsReportTables.AuditId("OPENINGS-FLOW"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000010"), AnalyticsReportTables.AuditId("spread"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000011"), AnalyticsReportTables.AuditId("cross-tab"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000012"), AnalyticsReportTables.AuditId("time-to-fill-chart"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000013"), AnalyticsReportTables.AuditId("booked-gp"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000014"), AnalyticsReportTables.AuditId("heads-on-billing"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000015"), AnalyticsReportTables.AuditId("client-scorecard"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000016"), AnalyticsReportTables.AuditId("client-scorecards"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000017"), AnalyticsReportTables.AuditId("gp-concentration"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000018"), AnalyticsReportTables.AuditId("supply-demand"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000019"), AnalyticsReportTables.AuditId("fall-offs"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000001a"), AnalyticsReportTables.AuditId("fall-off-reasons"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000001b"), AnalyticsReportTables.AuditId("evaluation-facilities"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000001c"), AnalyticsReportTables.AuditId("evaluation-recruiters"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000001d"), AnalyticsReportTables.AuditId("retention-cohorts"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000001e"), AnalyticsReportTables.AuditId("redeploy-rate"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000001f"), AnalyticsReportTables.AuditId("clinician-ltv"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000020"), AnalyticsReportTables.AuditId("placement-map"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000021"), AnalyticsReportTables.AuditId("source-roi"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000022"), AnalyticsReportTables.AuditId("file-completeness"));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000023"), AnalyticsReportTables.AuditId("incomplete-files"));
        Assert.Equal(35, AnalyticsReportTables.Keys.Count);
        Assert.Equal(AnalyticsReportTables.Keys.Count, AnalyticsReportTables.Keys.Select(AnalyticsReportTables.AuditId).Distinct().Count());
        Assert.Equal(Guid.Empty, AnalyticsReportTables.AuditId("nope"));
    }

    [Fact]
    public void Funnel_WritesReachedAndTheWithheldRateAsBlank_AndRatesAsPercentages()
    {
        var table = AnalyticsReportTables.ForFunnel(new FunnelReportModel
        {
            Stages = [new() { StageName = "Applied", ReachedCount = 3 }, new() { StageName = "Screen", ReachedCount = 2, PassThroughRate = 0.6667m }],
        });

        Assert.Equal(["Stage", "Reached (N)", "Pass-through rate (%)"], table.Headers);
        Assert.Equal(new object?[] { "Applied", 3, null }, table.Rows[0]);
        Assert.Equal(new object?[] { "Screen", 2, 66.7m }, table.Rows[1]);
    }

    [Fact]
    public void SmallTables_HaveTheirHeadersAndRows()
    {
        var sources = AnalyticsReportTables.ForSourceEffectiveness(new SourceEffectivenessReportModel { Sources = [new() { Source = "Indeed", ApplicationCount = 10, HireCount = 2, PassThroughToHiredRate = 0.2m }] });
        Assert.Equal(["Source", "Applications (N)", "Hires (N)", "Pass-through to hired (%)"], sources.Headers);
        Assert.Equal(new object?[] { "Indeed", 10, 2, 20m }, sources.Rows.Single());

        var dropOff = AnalyticsReportTables.ForApplicationDropOff(new ApplicationDropOffReportModel { Questions = [new() { QuestionLabel = "Licence?", ViewedCount = 4, AnsweredRate = null }] });
        Assert.Equal(["Question", "Viewed (N)", "Answered rate (%)"], dropOff.Headers);
        Assert.Equal(new object?[] { "Licence?", 4, null }, dropOff.Rows.Single());

        var offers = AnalyticsReportTables.ForOfferAcceptance(new OfferAcceptanceReportModel { DeclineReasons = [new() { ReasonName = "", Count = 2 }, new() { ReasonName = "Pay", Count = 1 }] });
        Assert.Equal(["Decline reason", "Count (N)"], offers.Headers);
        Assert.Equal(["(unspecified)", "Pay"], offers.Rows.Select(r => r[0]));

        var hires = AnalyticsReportTables.ForHiresOverTime(new HiresOverTimeReportModel { Buckets = [new() { BucketStart = new DateOnly(2026, 9, 28), HireCount = 3 }] });
        Assert.Equal(["Period starting", "Hires (N)"], hires.Headers);
        Assert.Equal(new object?[] { new DateOnly(2026, 9, 28), 3 }, hires.Rows.Single());

        var load = AnalyticsReportTables.ForInterviewerLoad(new InterviewerLoadReportModel { Interviewers = [new() { InterviewerDisplayName = "Sam Lee", SubmittedCount = 6, MedianOverallRating = 3.5, UpcomingPanelCount = 1 }] });
        Assert.Equal(["Interviewer", "Scorecards submitted (N)", "Median overall rating", "Upcoming panels (N)"], load.Headers);
        Assert.Equal(new object?[] { "Sam Lee", 6, 3.5, 1 }, load.Rows.Single());

        var counts = AnalyticsReportTables.ForPipelineCounts(new PipelineStageCountsReportModel { Stages = [new() { StageName = "Hired", Kind = StageKindConstants.Hired, Count = 4 }] });
        Assert.Equal(["Stage", "Kind", "Candidates (N)"], counts.Headers);
        Assert.Equal(new object?[] { "Hired", StageKindConstants.Hired, 4 }, counts.Rows.Single());
    }

    [Fact]
    public void TimeInStage_IsTwoTables_TheStageQueueAndTheStalledCandidates()
    {
        var report = new TimeInStageReportModel
        {
            Stages = [new() { StageName = "Screen", CurrentCount = 5, MedianHistoricalDays = 2.5, StalledCount = 1 }],
            StalledTickets = [new() { CandidateDisplayName = "Ada Lovelace", JobTitle = "ICU RN", StageName = "Screen", DaysInStage = 9, TargetDays = 3 }],
        };

        var stages = AnalyticsReportTables.ForTimeInStage(report);
        var stalled = AnalyticsReportTables.ForStalledTickets(report);

        Assert.Equal(["Stage", "In the stage now (N)", "Median days in stage (history)", "Stalled (N)"], stages.Headers);
        Assert.Equal(new object?[] { "Screen", 5, 2.5, 1 }, stages.Rows.Single());
        Assert.Equal(["Candidate", "Job", "Stage", "Days in stage", "Target (days)"], stalled.Headers);
        Assert.Equal(new object?[] { "Ada Lovelace", "ICU RN", "Screen", 9, 3 }, stalled.Rows.Single());
        Assert.NotEqual(stages.FileBase, stalled.FileBase);
    }

    [Fact]
    public void StageFlow_HasOneColumnPerStageAndATotal()
    {
        var table = AnalyticsReportTables.ForStageFlow(new StageFlowReportModel
        {
            TicketCount = 6,
            Stages = [new() { StageName = "Applied" }, new() { StageName = "Screen" }],
            Days = [new() { Date = new DateOnly(2026, 10, 1), Counts = [4, 2] }],
        });

        Assert.Equal(["Day", "Applied", "Screen", "Total"], table.Headers);
        Assert.Equal(new object?[] { new DateOnly(2026, 10, 1), 4, 2, 6 }, table.Rows.Single());
    }

    [Fact]
    public void StageFlow_BelowTheSmallN_IsOneNoteRowWithTheNAndNoCounts()
    {
        var table = AnalyticsReportTables.ForStageFlow(new StageFlowReportModel
        {
            IsSuppressed = true, TicketCount = 3, MinimumSampleSize = 5,
            Stages = [new() { StageName = "Applied" }],
            Days = [new() { Date = new DateOnly(2026, 10, 1), Counts = [3] }],
        });

        Assert.Equal(["Note", "Tickets (N)"], table.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 3 }, table.Rows.Single());
    }

    [Fact]
    public void StageDurations_WritesThePointsOrTheWithheldNote()
    {
        var ticket = Guid.NewGuid();
        var shown = AnalyticsReportTables.ForStageDurations(new StageDurationsReportModel
        {
            TargetDays = 3, StayCount = 6, MinimumSampleSize = 5,
            Points = [new() { TicketId = ticket, ExitDate = new DateOnly(2026, 10, 2), DaysInStage = 2.26, RollingAverageDays = null }],
        });
        Assert.Equal(["Left the stage", "Days in stage", "Rolling average (days)", "Target (days)", "Ticket"], shown.Headers);
        Assert.Equal(new object?[] { new DateOnly(2026, 10, 2), 2.3, null, 3, ticket.ToString() }, shown.Rows.Single());

        var withheld = AnalyticsReportTables.ForStageDurations(new StageDurationsReportModel { IsSuppressed = true, StayCount = 2, MinimumSampleSize = 5, Points = [new() { DaysInStage = 1 }] });
        Assert.Equal(["Note", "Stays (N)"], withheld.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 2 }, withheld.Rows.Single());
    }

    [Fact]
    public void SourceYield_ASuppressedSourceKeepsItsNAndGetsTheNote_NeverZeros()
    {
        var table = AnalyticsReportTables.ForSourceYield(new SourceYieldReportModel
        {
            MinimumSampleSize = 5,
            Stages = [new() { Name = "Screened" }, new() { Name = "Placed" }],
            Sources =
            [
                new() { Name = "Indeed", TicketCount = 10, StageCounts = [6, 4], PlacedCount = 4, PlacementRate = 0.4m },
                new() { Name = "Walk-in", TicketCount = 2, IsSuppressed = true },
            ],
        });

        Assert.Equal(["Source", "Tickets (N)", "Screened", "Placed", "Placed (N)", "Placement rate (%)", "Note"], table.Headers);
        Assert.Equal(new object?[] { "Indeed", 10, 6, 4, 4, 40m, null }, table.Rows[0]);
        Assert.Equal(new object?[] { "Walk-in", 2, null, null, null, null, "Fewer than 5: counts withheld" }, table.Rows[1]);
    }

    [Fact]
    public void RecruiterConversion_ASuppressedRecruiterKeepsOnlyTheSubmittalCount_AndTheTeamRowIsLast()
    {
        var table = AnalyticsReportTables.ForRecruiterConversion(new RecruiterConversionReportModel
        {
            MinimumSampleSize = 5,
            Steps = [new() { Name = "Submittals" }, new() { Name = "Interviews" }, new() { Name = "Offers" }, new() { Name = "Starts" }],
            TeamStepCounts = [14, 8, 4, 3],
            TeamSubmitToInterviewRatio = 0.571m,
            TeamSpeedToSubmitDays = 3.1m,
            Recruiters =
            [
                new() { Name = "Sam Lee", SubmittalCount = 12, StepCounts = [12, 7, 3, 2], SubmitToInterviewRatio = 0.583m, SpeedToSubmitDays = 2.5m, SpeedToSubmitCount = 9 },
                new() { Name = "Kim Park", SubmittalCount = 2, IsSuppressed = true },
            ],
        });

        Assert.Equal(["Recruiter", "Submittals", "Interviews", "Offers", "Starts", "Submit to interview (%)", "Note", "Speed to submit (median days)"], table.Headers);
        Assert.Equal(new object?[] { "Sam Lee", 12, 7, 3, 2, 58.3m, null, 2.5m }, table.Rows[0]);
        Assert.Equal(new object?[] { "Kim Park", 2, null, null, null, null, "Fewer than 5: counts withheld", null }, table.Rows[1]);
        Assert.Equal(new object?[] { "Whole team", 14, 8, 4, 3, 57.1m, null, 3.1m }, table.Rows[2]);
    }

    [Fact]
    public void Demand_ListsTheNonEmptyCellsBiggestFirst_WithNames()
    {
        var table = AnalyticsReportTables.ForDemand(new DemandReportModel
        {
            Rows = [new() { Key = "ICU", Name = "ICU" }, new() { Key = "~none~", Name = "No specialty" }],
            Columns = [new() { Key = "TX", Name = "TX" }, new() { Key = "unknown", Name = "Unknown state" }],
            Cells =
            [
                new() { RowKey = "ICU", ColumnKey = "TX", OpenOpenings = 2, JobCount = 1 },
                new() { RowKey = "~none~", ColumnKey = "unknown", OpenOpenings = 5, JobCount = 2 },
            ],
        });

        Assert.Equal(["Specialty", "State", "Open openings (N)", "Open jobs (N)"], table.Headers);
        Assert.Equal(new object?[] { "No specialty", "Unknown state", 5, 2 }, table.Rows[0]);
        Assert.Equal(new object?[] { "ICU", "TX", 2, 1 }, table.Rows[1]);
    }

    [Fact]
    public void OpeningsFlow_WritesOneRowPerWeek_WithTheNotOverFlag()
    {
        var table = AnalyticsReportTables.ForOpeningsFlow(new OpeningsFlowReportModel { Weeks = [new() { WeekStart = new DateOnly(2026, 10, 5), OpenedCount = 3, FilledCount = 1, ClosedUnfilledCount = 0, OpenBacklog = 9, IsPartial = true, MeanOpenAgeDays = 21.5 }] });

        Assert.Equal(["Week starting", "Opened (N)", "Filled (N)", "Closed without a hire (N)", "Open at week end (N)", "Week not over", "Gap: opened minus filled (N)", "Mean age of open openings (days)"], table.Headers);
        Assert.Equal(new object?[] { new DateOnly(2026, 10, 5), 3, 1, 0, 9, true, 2, 21.5 }, table.Rows.Single());
    }

    private static CrossTabReportModel CrossTabReport(bool suppressed = false) => new()
    {
        RowDimension = "specialty",
        ColumnDimension = "state",
        MinimumSampleSize = 5,
        TicketCount = suppressed ? 3 : 20,
        IsSuppressed = suppressed,
        Rows =
        [
            new() { Key = "icu", Name = "ICU", Total = 14 },
            new() { Key = "er", Name = "ER", Total = 6 },
            new() { Key = "~none~", Name = "No specialty", IsCatchAll = true, IsSuppressed = true },
        ],
        Columns =
        [
            new() { Key = "TX", Name = "TX", Total = 12 },
            new() { Key = "OR", Name = "OR", Total = 8 },
        ],
        Cells =
        [
            new() { RowKey = "icu", ColumnKey = "TX", Count = 10 },
            new() { RowKey = "icu", ColumnKey = "OR", IsSuppressed = true },
            new() { RowKey = "er", ColumnKey = "TX", IsSuppressed = true },
            new() { RowKey = "er", ColumnKey = "OR", Count = 6 },
        ],
    };

    [Fact]
    public void CrossTab_IsTheGridOnScreen_WithdrawnCellsEmptyAndANoteOnTheirRow_ZerosAsZero_AndATotalsRow()
    {
        var table = AnalyticsReportTables.ForCrossTab(CrossTabReport());

        Assert.Equal("cross-tab-specialty-state", table.FileBase);
        Assert.Equal(["Specialty", "TX", "OR", "Total", "Note"], table.Headers);
        Assert.Equal(new object?[] { "ICU", 10, null, 14, "Fewer than 5: counts withheld" }, table.Rows[0]);
        Assert.Equal(new object?[] { "ER", null, 6, 6, "Fewer than 5: counts withheld" }, table.Rows[1]);
        Assert.Equal(new object?[] { "No specialty", 0, 0, null, "Fewer than 5: counts withheld" }, table.Rows[2]);
        Assert.Equal(new object?[] { "All", 12, 8, 20, null }, table.Rows[3]);
    }

    [Fact]
    public void CrossTab_NamesTheRowDimensionInTheFirstHeader_AndASuppressedReportIsOneNoteRow()
    {
        var byRecruiter = CrossTabReport();
        byRecruiter.RowDimension = "recruiter";
        byRecruiter.ColumnDimension = "stage";
        Assert.Equal("Recruiter", AnalyticsReportTables.ForCrossTab(byRecruiter).Headers[0]);

        var withheld = AnalyticsReportTables.ForCrossTab(CrossTabReport(suppressed: true));
        Assert.Equal(["Note", "Tickets (N)"], withheld.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 3 }, withheld.Rows.Single());
    }

    private static TimeToFillChartReportModel TimeToFillReport(bool suppressed = false) => new()
    {
        MinimumSampleSize = 5,
        HireCount = suppressed ? 3 : 2,
        IsSuppressed = suppressed,
        Points =
        [
            new() { TicketId = Guid.Parse("00000000-0000-0000-0000-0000000000a1"), HireDate = new DateOnly(2026, 9, 3), Days = 21.25, Basis = "Applied" },
            new() { TicketId = Guid.Parse("00000000-0000-0000-0000-0000000000a2"), HireDate = new DateOnly(2026, 9, 9), Days = 90.04, Basis = "Submitted", IsOutlier = true, RollingAverageDays = 30.55, RollingStdDevDays = 12.34 },
        ],
    };

    [Fact]
    public void TimeToFillChart_IsOneRowPerHire_WithTheClockTheRollingFiguresAndTheOutlierFlag()
    {
        var table = AnalyticsReportTables.ForTimeToFillChart(TimeToFillReport());

        Assert.Equal("time-to-fill-chart", table.FileBase);
        Assert.Equal(["Hire date", "Days to fill", "Counted from", "Rolling average (days)", "Rolling standard deviation (days)", "Outlier", "Ticket"], table.Headers);
        Assert.Equal(new object?[] { new DateOnly(2026, 9, 3), 21.2, "Applied", null, null, "No", "00000000-0000-0000-0000-0000000000a1" }, table.Rows[0]);
        Assert.Equal(new object?[] { new DateOnly(2026, 9, 9), 90.0, "Submitted", 30.6, 12.3, "Yes", "00000000-0000-0000-0000-0000000000a2" }, table.Rows[1]);
    }

    [Fact]
    public void TimeToFillChart_BelowTheSmallN_IsOneNoteRow()
    {
        var withheld = AnalyticsReportTables.ForTimeToFillChart(TimeToFillReport(suppressed: true));

        Assert.Equal(["Note", "Hires (N)"], withheld.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 3 }, withheld.Rows.Single());
    }

    private static BookedGpReportModel BookedGpReport(bool suppressed = false, bool ratesHidden = false, decimal? rate = 0.4m) => new()
    {
        Today = new DateOnly(2026, 3, 4),
        WeekCount = 2,
        MinimumSampleSize = 5,
        AssignmentCount = suppressed ? 3 : 8,
        IsSuppressed = suppressed,
        RatesHidden = ratesHidden,
        EndingCount = 2,
        EndedCount = 5,
        ExtendedCount = 2,
        ExtensionRate = rate,
        TotalContracted = ratesHidden ? null : 5000m,
        TotalUpside = ratesHidden ? null : 800m,
        TotalExpected = ratesHidden || rate == null ? null : 5320m,
        Weeks =
        [
            new() { WeekStart = new DateOnly(2026, 3, 2), WeekEnd = new DateOnly(2026, 3, 8), ContractedCount = 8, EndingCount = 0, Contracted = ratesHidden ? null : 2400m, Upside = ratesHidden ? null : 0m, Expected = ratesHidden || rate == null ? null : 2400m },
            new() { WeekStart = new DateOnly(2026, 3, 9), WeekEnd = new DateOnly(2026, 3, 15), ContractedCount = 7, EndingCount = 2, Contracted = ratesHidden ? null : 2600m, Upside = ratesHidden ? null : 800m, Expected = ratesHidden || rate == null ? null : 2920m },
        ],
    };

    [Fact]
    public void BookedGp_IsOneRowPerWeek_ThenAnAllRow_ThenTheExtensionRateSentence()
    {
        var table = AnalyticsReportTables.ForBookedGp(BookedGpReport());

        Assert.Equal("booked-gp", table.FileBase);
        Assert.Equal(["Week starting", "Week ending", "Assignments contracted (N)", "Contracted GP", "Assignments ending (N)", "Upside if extended", "Expected GP", "Note"], table.Headers);
        Assert.Equal(4, table.Rows.Count);
        Assert.Equal(new object?[] { new DateOnly(2026, 3, 9), new DateOnly(2026, 3, 15), 7, 2600m, 2, 800m, 2920m, null }, table.Rows[1]);
        Assert.Equal(new object?[] { "All", null, 8, 5000m, 2, 800m, 5320m, null }, table.Rows[2]);
        Assert.Equal("Expected uses a 12-month extension rate of 40% (2 of 5 ended assignments were extended).", table.Rows[3][0]);
    }

    [Fact]
    public void BookedGp_WithoutAnExtensionRate_HasEmptyExpectedCells_AndSaysWhy()
    {
        var table = AnalyticsReportTables.ForBookedGp(BookedGpReport(rate: null));

        Assert.All(table.Rows.Take(3), row => Assert.Null(row[6]));
        Assert.StartsWith("No expected line", (string)table.Rows[3][0]!);
    }

    [Fact]
    public void BookedGp_WithRatesHidden_HasEmptyMoneyCells_NotZero_AndANote()
    {
        var table = AnalyticsReportTables.ForBookedGp(BookedGpReport(ratesHidden: true));

        Assert.All(table.Rows.Take(3), row =>
        {
            Assert.Null(row[3]);
            Assert.Null(row[5]);
            Assert.Null(row[6]);
            Assert.Equal("Rates hidden", row[7]);
        });
        Assert.Equal(8, table.Rows[0][2]);
    }

    [Fact]
    public void BookedGp_BelowTheSmallN_IsOneNoteRow()
    {
        var withheld = AnalyticsReportTables.ForBookedGp(BookedGpReport(suppressed: true));

        Assert.Equal(["Note", "Assignments (N)"], withheld.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 3 }, withheld.Rows.Single());
    }

    private static HeadsOnBillingReportModel HeadsReport(bool suppressed = false) => new()
    {
        MinimumSampleSize = 5,
        CandidateCount = suppressed ? 3 : 9,
        IsSuppressed = suppressed,
        Weeks =
        [
            new() { WeekStart = new DateOnly(2026, 3, 2), WeekEnd = new DateOnly(2026, 3, 8), IsCurrent = true, Heads = suppressed ? null : 6 },
            new() { WeekStart = new DateOnly(2026, 3, 9), WeekEnd = new DateOnly(2026, 3, 15), IsFuture = true, Heads = suppressed ? null : 8 },
        ],
    };

    [Fact]
    public void HeadsOnBilling_IsOneRowPerWeek_WithWorkedOrBooked()
    {
        var table = AnalyticsReportTables.ForHeadsOnBilling(HeadsReport());

        Assert.Equal("heads-on-billing", table.FileBase);
        Assert.Equal(["Week starting", "Week ending", "Heads on billing (N)", "Booked or worked"], table.Headers);
        Assert.Equal(new object?[] { new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 8), 6, "Worked" }, table.Rows[0]);
        Assert.Equal(new object?[] { new DateOnly(2026, 3, 9), new DateOnly(2026, 3, 15), 8, "Booked" }, table.Rows[1]);
    }

    [Fact]
    public void HeadsOnBilling_BelowTheSmallN_IsOneNoteRow()
    {
        var withheld = AnalyticsReportTables.ForHeadsOnBilling(HeadsReport(suppressed: true));

        Assert.Equal(["Note", "Clinicians (N)"], withheld.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 3 }, withheld.Rows.Single());
    }

    [Fact]
    public void ExportQuery_WeeksMustBeOneToTwentySix_WhenSet()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "booked-gp" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "booked-gp", Weeks = 26 }));
        Assert.Equal(["Weeks"], Errors(new AnalyticsExportQueryModel { Report = "booked-gp", Weeks = 0 }));
        Assert.Equal(["Weeks"], Errors(new AnalyticsExportQueryModel { Report = "booked-gp", Weeks = 27 }));
    }

    private static ClientScorecardFigureModel Fig(ClientScorecardFigureConstants figure, decimal? value, int n, decimal? agency, int agencyN, bool suppressed = false)
        => new()
        {
            Figure = figure, Name = ClientScorecardRules.Name(figure), IsMoney = ClientScorecardRules.IsMoney(figure), HigherIsBetter = ClientScorecardRules.HigherIsBetter(figure),
            Value = value, SampleSize = n, IsSuppressed = suppressed, AgencyValue = agency, AgencySampleSize = agencyN,
        };

    private static ClientScorecardModel ScorecardRow(string name, bool unassigned = false) => new()
    {
        Name = name, IsUnassigned = unassigned, SubmittalCount = 14, UnansweredCount = 1, StartCount = 3, StartsWithoutSubmittal = 1, AwaitingFirstSubmittalCount = 2, ActiveHeads = 4,
        Figures =
        [
            Fig(ClientScorecardFigureConstants.ResponseDays, 1.4m, 12, 2.1m, 40),
            Fig(ClientScorecardFigureConstants.SubmitToInterview, 0.5m, 8, 0.4m, 30),
            Fig(ClientScorecardFigureConstants.SubmitToStart, null, 3, 0.2m, 30, suppressed: true),
            Fig(ClientScorecardFigureConstants.FillRate, 0.75m, 8, 0.6m, 20),
            Fig(ClientScorecardFigureConstants.SpeedToSubmitDays, 2.5m, 6, 3m, 25),
            Fig(ClientScorecardFigureConstants.ExtensionRate, 0.4m, 10, 0.3m, 50),
            Fig(ClientScorecardFigureConstants.GpPerHour, 14.2m, 9, 12.8m, 40),
            Fig(ClientScorecardFigureConstants.TotalGp, 8800.5m, 9, 41000m, 40),
            Fig(ClientScorecardFigureConstants.SubmittalsPerStart, 4.7m, 14, 6m, 60),
            Fig(ClientScorecardFigureConstants.GpPerStart, null, 3, 2900m, 12, suppressed: true),
        ],
    };

    [Fact]
    public void ClientScorecard_IsOneRowPerFigure_WithUnitsInTheLabel_AndANoteWhenWithheld()
    {
        var table = AnalyticsReportTables.ForClientScorecard(new ClientScorecardReportModel { MinimumSampleSize = 5, CanViewRates = true, Client = ScorecardRow("Cedar Grove") });

        Assert.Equal("client-scorecard", table.FileBase);
        Assert.Equal(["Figure", "Client value", "Client N", "Agency value", "Agency N", "Note"], table.Headers);
        Assert.Equal(10, table.Rows.Count);
        Assert.Equal(new object?[] { "Client response time (median days)", 1.4m, 12, 2.1m, 40, null }, table.Rows[0]);
        Assert.Equal(new object?[] { "Submittal to interview (%)", 50m, 8, 40m, 30, null }, table.Rows[1]);
        Assert.Equal(new object?[] { "Submittal to start (%)", null, 3, 20m, 30, "Fewer than 5: counts withheld" }, table.Rows[2]);
        Assert.Equal(new object?[] { "GP per hour", 14.2m, 9, 12.8m, 40, null }, table.Rows[6]);
    }

    [Fact]
    public void ClientScorecard_WithoutViewRates_HasEmptyMoneyCells_AndSaysWhy()
    {
        var row = ScorecardRow("Cedar Grove");
        foreach (var figure in row.Figures.Where(x => x.IsMoney))
        {
            figure.Value = null;
            figure.AgencyValue = null;
            figure.SampleSize = 0;
            figure.AgencySampleSize = 0;
            figure.IsSuppressed = false;
        }

        var table = AnalyticsReportTables.ForClientScorecard(new ClientScorecardReportModel { MinimumSampleSize = 5, CanViewRates = false, Client = row });

        Assert.Equal(new object?[] { "GP per hour", null, 0, null, 0, "Needs the View Rates permission" }, table.Rows[6]);
        Assert.Equal(new object?[] { "Total GP", null, 0, null, 0, "Needs the View Rates permission" }, table.Rows[7]);
    }

    [Fact]
    public void ClientScorecards_IsOneRowPerClient_ThenAnAgencyRow_WithValuesAndNs()
    {
        var list = new ClientScorecardListModel { MinimumSampleSize = 5, CanViewRates = true, Agency = ScorecardRow("Agency"), Clients = [ScorecardRow("Cedar Grove"), ScorecardRow("No client", unassigned: true)] };

        var table = AnalyticsReportTables.ForClientScorecards(list);

        Assert.Equal("client-scorecards", table.FileBase);
        Assert.Equal(3, table.Rows.Count);
        Assert.Equal(["Client", "Submittals (N)", "Unanswered (N)", "Starts (N)", "Starts without a submittal (N)", "Awaiting first submittal (N)", "Active heads (N)"], table.Headers.Take(7));
        Assert.Equal(7 + 20 + 1, table.Headers.Count);
        Assert.Equal(["Client response time (median days)", "Client response time N", "Submittal to interview (%)"], table.Headers.Skip(7).Take(3));
        Assert.Equal("Note", table.Headers[^1]);
        Assert.Equal(new object?[] { "Cedar Grove", 14, 1, 3, 1, 2, 4, 1.4m, 12, 50m, 8 }, table.Rows[0].Take(11));
        Assert.Equal("Agency", table.Rows[2][0]);
        Assert.Equal("Figures with fewer than 5 are withheld", table.Rows[0][^1]);
    }

    [Fact]
    public void ClientScorecards_WithoutViewRates_LeavesTheMoneyColumnsEmpty()
    {
        var row = ScorecardRow("Cedar Grove");
        foreach (var figure in row.Figures.Where(x => x.IsMoney))
        {
            figure.Value = null;
            figure.SampleSize = 0;
            figure.IsSuppressed = false;
        }

        var table = AnalyticsReportTables.ForClientScorecards(new ClientScorecardListModel { MinimumSampleSize = 5, CanViewRates = false, Agency = row, Clients = [row] });

        var gpPerHour = table.Headers.ToList().IndexOf("GP per hour");
        Assert.Null(table.Rows[0][gpPerHour]);
        Assert.Equal(0, table.Rows[0][gpPerHour + 1]);
    }

    [Fact]
    public void ExportQuery_TheClientScorecard_NeedsAClientId()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.True(AnalyticsReportTables.NeedsClient("client-scorecard"));
        Assert.False(AnalyticsReportTables.NeedsClient("client-scorecards"));
        Assert.Equal(["ClientId"], Errors(new AnalyticsExportQueryModel { Report = "client-scorecard" }));
        Assert.Equal(["ClientId"], Errors(new AnalyticsExportQueryModel { Report = "client-scorecard", ClientId = Guid.Empty }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "client-scorecard", ClientId = Guid.NewGuid() }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "client-scorecards" }));
    }

    private static SpreadReportModel SpreadReport(bool suppressed = false) => new()
    {
        GroupBy = "client",
        MinimumSampleSize = 5,
        AssignmentCount = suppressed ? 3 : 8,
        IsSuppressed = suppressed,
        Bands = [new() { Band = MarginBandConstants.Thin, Name = "Thin" }, new() { Band = MarginBandConstants.Healthy, Name = "Healthy" }, new() { Band = MarginBandConstants.Strong, Name = "Strong" }],
        TotalSpread = 5000m,
        TotalSpreadPerWeek = 2500m,
        TotalMarginShare = 0.2m,
        BandCounts = [1, 4, 3],
        Rows =
        [
            new() { Key = "a", Name = "Mercy Health", AssignmentCount = 6, Spread = 4200m, SpreadPerWeek = 2100m, MarginShare = 0.214m, BandCounts = [1, 3, 2], BandSpreadPerWeek = [100m, 900m, 1100m] },
            new() { Key = "b", Name = "Kaiser", AssignmentCount = 2, IsSuppressed = true },
        ],
    };

    [Fact]
    public void Spread_WritesOneRowPerGroup_PercentagesForTheShare_AndANoteForAWithheldRow()
    {
        var table = AnalyticsReportTables.ForSpread(SpreadReport());

        Assert.Equal("spread", table.FileBase);
        Assert.Equal(["Client", "Assignments (N)", "Spread in range", "Spread per week", "Margin of bill (%)", "Thin (N)", "Healthy (N)", "Strong (N)", "Note"], table.Headers);
        Assert.Equal(new object?[] { "Mercy Health", 6, 4200m, 2100m, 21.4m, 1, 3, 2, null }, table.Rows[0]);
        Assert.Equal(new object?[] { "Kaiser", 2, null, null, null, null, null, null, "Fewer than 5: counts withheld" }, table.Rows[1]);
        Assert.Equal(new object?[] { "All", 8, 5000m, 2500m, 20m, 1, 4, 3, null }, table.Rows[2]);
    }

    [Fact]
    public void Spread_NamesTheGroupingInTheFirstHeader_AndASuppressedReportIsOneNoteRow()
    {
        var byRecruiter = SpreadReport();
        byRecruiter.GroupBy = "recruiter";
        Assert.Equal("Recruiter", AnalyticsReportTables.ForSpread(byRecruiter).Headers[0]);
        byRecruiter.GroupBy = "facility";
        Assert.Equal("Facility", AnalyticsReportTables.ForSpread(byRecruiter).Headers[0]);

        var withheld = AnalyticsReportTables.ForSpread(SpreadReport(suppressed: true));
        Assert.Equal(["Note", "Assignments (N)"], withheld.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 3 }, withheld.Rows.Single());
    }

    [Fact]
    public void GpConcentration_WritesAClientRowPerFacility_TheOtherBlocksAsOneRow_AndATotalRow()
    {
        var report = new GpConcentrationReportModel
        {
            MinimumSampleSize = 5, AssignmentCount = 16, TotalGp = 1000m,
            Clients =
            [
                new GpConcentrationClientModel { Name = "Cedar Grove", AssignmentCount = 10, Gp = 750m, Share = 0.75m, Facilities = [new GpConcentrationFacilityModel { Name = "Riverside", AssignmentCount = 6, Gp = 500m, ShareOfClient = 0.667m }, new GpConcentrationFacilityModel { Name = "Other facilities", IsOther = true, AssignmentCount = 4, Gp = 250m, ShareOfClient = 0.333m }] },
                new GpConcentrationClientModel { Name = "Other clients", IsOther = true, AssignmentCount = 6, Gp = 250m, Share = 0.25m },
            ],
        };

        var table = AnalyticsReportTables.ForGpConcentration(report);

        Assert.Equal("gp-concentration", table.FileBase);
        Assert.Equal(["Client", "Facility", "Assignments (N)", "GP", "Share of client (%)", "Share of total (%)"], table.Headers);
        Assert.Equal(new object?[] { "Cedar Grove", "Riverside", 6, 500m, 66.7m, 50m }, table.Rows[0]);
        Assert.Equal(new object?[] { "Cedar Grove", "Other facilities", 4, 250m, 33.3m, 25m }, table.Rows[1]);
        Assert.Equal(new object?[] { "Other clients", null, 6, 250m, null, 25m }, table.Rows[2]);
        Assert.Equal(new object?[] { "All", null, 16, 1000m, null, 100m }, table.Rows[3]);
    }

    [Fact]
    public void GpConcentration_ASuppressedReportIsOneNoteRow()
    {
        var table = AnalyticsReportTables.ForGpConcentration(new GpConcentrationReportModel { MinimumSampleSize = 5, AssignmentCount = 3, IsSuppressed = true });

        Assert.Equal(["Note", "Assignments (N)"], table.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 3 }, table.Rows.Single());
    }

    [Fact]
    public void SupplyDemand_WritesOneRowPerCell_BiggestGapFirst_AWithheldSupplyIsEmptyWithANote()
    {
        var report = new SupplyDemandReportModel
        {
            MinimumSampleSize = 5, BenchCount = 12,
            Rows = [new SupplyDemandRowModel { Key = "Critical Care (ICU)", Name = "Critical Care (ICU)" }, new SupplyDemandRowModel { Key = "Med/Surg", Name = "Med/Surg" }, new SupplyDemandRowModel { Key = "~none~", Name = "No specialty", IsUnspecified = true }],
            Columns = [new SupplyDemandColumnModel { Key = "TX", Name = "TX" }, new SupplyDemandColumnModel { Key = "WA", Name = "WA" }, new SupplyDemandColumnModel { Key = "unknown", Name = "Unknown state", IsUnknown = true }],
            Cells =
            [
                new SupplyDemandCellModel { RowKey = "Med/Surg", ColumnKey = "WA", Supply = 0, Demand = 4, DemandJobs = 1, Gap = -4, GapRatio = -1m, Band = SupplyDemandBandConstants.StrongUnmet },
                new SupplyDemandCellModel { RowKey = "Critical Care (ICU)", ColumnKey = "TX", Supply = 7, Demand = 0, Gap = 7, GapRatio = 1m, Band = SupplyDemandBandConstants.StrongSurplus },
                new SupplyDemandCellModel { RowKey = "Med/Surg", ColumnKey = "TX", Supply = null, SupplyWithheld = true, Demand = 1, DemandJobs = 1, Band = SupplyDemandBandConstants.Withheld },
                new SupplyDemandCellModel { RowKey = "~none~", ColumnKey = "unknown", Supply = 5, Demand = 2, Gap = 3, GapRatio = 0.6m, Band = SupplyDemandBandConstants.NotCompared },
            ],
        };

        var table = AnalyticsReportTables.ForSupplyDemand(report);

        Assert.Equal("supply-demand", table.FileBase);
        Assert.Equal(["Specialty", "State", "On the bench (N)", "Open openings (N)", "Gap (N)", "Gap ratio (%)", "Reading", "Note"], table.Headers);
        Assert.Equal(new object?[] { "Critical Care (ICU)", "TX", 7, 0, 7, 100m, "Strong surplus", null }, table.Rows[0]);
        Assert.Equal(new object?[] { "Med/Surg", "WA", 0, 4, -4, -100m, "Strong unmet", null }, table.Rows[1]);
        Assert.Equal(new object?[] { "No specialty", "Unknown state", 5, 2, 3, 60m, "Not compared", null }, table.Rows[2]);
        Assert.Equal(new object?[] { "Med/Surg", "TX", null, 1, null, null, "Withheld", "Fewer than 5: counts withheld" }, table.Rows[3]);
    }

    [Fact]
    public void SupplyDemand_ASuppressedReportIsOneNoteRow()
    {
        var table = AnalyticsReportTables.ForSupplyDemand(new SupplyDemandReportModel { MinimumSampleSize = 5, OpenOpeningCount = 9, IsSuppressed = true });

        Assert.Equal(["Note", "Open openings (N)"], table.Headers);
        Assert.Equal(new object?[] { "Fewer than 5: counts withheld", 9 }, table.Rows.Single());
    }

    [Fact]
    public void FallOffs_WritesOneRowPerGroup_APercentageForTheRate_TheWithheldNoteOnASmallGroup_AndATotalRow()
    {
        var report = new FallOffReportModel
        {
            GroupBy = "client", MinimumSampleSize = 5, DueToStart = 20, FallOffs = 3, BeforeStart = 2, AfterStart = 1, Rate = 0.15m,
            Groups =
            [
                new() { Key = "a", Label = "Mercy Health", DueToStart = 12, BeforeStart = 2, AfterStart = 1, Rate = 0.25m },
                new() { Key = null, Label = "Unknown", DueToStart = 3, IsSuppressed = true },
            ],
        };

        var table = AnalyticsReportTables.ForFallOffs(report);

        Assert.Equal("fall-offs", table.FileBase);
        Assert.Equal(["Client", "Placements due to start (N)", "Cancelled before start (N)", "Ended early (N)", "Fall-off rate (%)", "Note"], table.Headers);
        Assert.Equal(["Mercy Health", 12, 2, 1, 25m, null], table.Rows[0]);
        Assert.Equal(["Unknown", 3, null, null, null, "Fewer than 5: counts withheld"], table.Rows[1]);
        Assert.Equal(["All", 20, 2, 1, 15m, null], table.Rows[2]);
    }

    [Theory]
    [InlineData("recruiter", "Recruiter")]
    [InlineData("client", "Client")]
    [InlineData("specialty", "Specialty")]
    public void FallOffs_TheFirstHeaderNamesTheGrouping(string groupBy, string header)
        => Assert.Equal(header, AnalyticsReportTables.ForFallOffs(new FallOffReportModel { GroupBy = groupBy }).Headers[0]);

    [Fact]
    public void FallOffReasons_WritesOneRowPerPartyAndReason_WithUnknownKept()
    {
        var report = new FallOffReportModel
        {
            MinimumSampleSize = 5, DueToStart = 20,
            ByParty =
            [
                new() { CancelledBy = AssignmentCancelledByConstants.Facility, Label = "Facility", ReasonName = "Census low", BeforeStart = 1, AfterStart = 2 },
                new() { Label = "Unknown", ReasonName = "Unknown", AfterStart = 1 },
            ],
        };

        var table = AnalyticsReportTables.ForFallOffReasons(report);

        Assert.Equal("fall-off-reasons", table.FileBase);
        Assert.Equal(["Called off by", "Reason", "Cancelled before start (N)", "Ended early (N)", "Total (N)"], table.Headers);
        Assert.Equal(["Facility", "Census low", 1, 2, 3], table.Rows[0]);
        Assert.Equal(["Unknown", "Unknown", 0, 1, 1], table.Rows[1]);
    }

    [Fact]
    public void FallOffs_ASuppressedReportIsOneNoteRow_ForBothTables()
    {
        var report = new FallOffReportModel { MinimumSampleSize = 5, DueToStart = 3, IsSuppressed = true };

        foreach (var table in new[] { AnalyticsReportTables.ForFallOffs(report), AnalyticsReportTables.ForFallOffReasons(report) })
        {
            Assert.Equal(["Note", "Placements due to start (N)"], table.Headers);
            Assert.Equal(["Fewer than 5: counts withheld", 3], Assert.Single(table.Rows));
        }
    }

    [Fact]
    public void EvaluationFacilities_WritesOneRowPerFacility_InTheReportsOrder_APercentageForTheShare_AndTheWithheldNoteOnASmallOne()
    {
        var report = new EvaluationReportModel
        {
            MinimumSampleSize = 5,
            Facilities =
            [
                new FacilityRatingRowModel { FacilityName = "Oak Valley", ClientName = "Mercy Health", RatedCount = 12, AverageRating = 4.6m, WouldRehireRate = 0.9167m, DoNotReturnCount = 1 },
                new FacilityRatingRowModel { FacilityName = "Unknown facility", RatedCount = 2, IsSuppressed = true },
            ],
        };

        var table = AnalyticsReportTables.ForEvaluationFacilities(report);

        Assert.Equal("evaluation-facilities", table.FileBase);
        Assert.Equal(["Facility", "Client", "Ratings (N)", "Average rating", "Would take back (%)", "Do Not Return (N)", "Note"], table.Headers);
        Assert.Equal(["Oak Valley", "Mercy Health", 12, 4.6m, 91.7m, 1, null], table.Rows[0]);
        Assert.Equal(["Unknown facility", null, 2, null, null, null, "Fewer than 5: counts withheld"], table.Rows[1]);
    }

    [Fact]
    public void EvaluationRecruiters_WritesTheDoNotReturnRatePerRecruiter_WithTheWithheldNoteOnASmallRow()
    {
        var report = new EvaluationReportModel
        {
            MinimumSampleSize = 5,
            Recruiters =
            [
                new DnrRateRowModel { Name = "Rita User", Placements = 20, DoNotReturns = 3, Rate = 0.15m },
                new DnrRateRowModel { Name = "Unassigned", Placements = 3, IsSuppressed = true },
            ],
        };

        var table = AnalyticsReportTables.ForEvaluationRecruiters(report);

        Assert.Equal("evaluation-recruiters", table.FileBase);
        Assert.Equal(["Recruiter", "Placements (N)", "Do Not Return (N)", "Do Not Return rate (%)", "Note"], table.Headers);
        Assert.Equal(["Rita User", 20, 3, 15m, null], table.Rows[0]);
        Assert.Equal(["Unassigned", 3, null, null, "Fewer than 5: counts withheld"], table.Rows[1]);
        Assert.Empty(AnalyticsReportTables.ForEvaluationFacilities(report).Rows);
    }

    [Fact]
    public void ExportQuery_EvaluationKeysNeedNothingElse()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "evaluation-facilities" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "evaluation-recruiters" }));
    }

    [Fact]
    public void RetentionCohorts_WritesOneRowPerCohortAndOffset_TheCurrentMonthSaysToDate_AndASmallCohortIsOneNoteRow()
    {
        var report = new RetentionCohortReportModel
        {
            MinimumSampleSize = 5,
            Cohorts =
            [
                new RetentionCohortModel { CohortMonth = new DateOnly(2026, 8, 1), Size = 8, Cells = [new RetentionCellModel { Offset = 0, Retained = 8, Rate = 1m }, new RetentionCellModel { Offset = 1, Retained = 5, Rate = 0.625m, IsPartial = true }] },
                new RetentionCohortModel { CohortMonth = new DateOnly(2026, 9, 1), IsSuppressed = true },
            ],
        };

        var table = AnalyticsReportTables.ForRetentionCohorts(report);

        Assert.Equal("retention-cohorts", table.FileBase);
        Assert.Equal(["Cohort month", "Months after first start", "Cohort size (N)", "Retained (N)", "Retained (%)", "Note"], table.Headers);
        Assert.Equal(3, table.Rows.Count);
        Assert.Equal([new DateOnly(2026, 8, 1), 0, 8, 8, 100m, null], table.Rows[0]);
        Assert.Equal([new DateOnly(2026, 8, 1), 1, 8, 5, 62.5m, "To date"], table.Rows[1]);
        Assert.Equal([new DateOnly(2026, 9, 1), null, null, null, null, "Fewer than 5: counts withheld"], table.Rows[2]);
    }

    [Fact]
    public void RedeployRate_WritesTheOverallRowThenRecruitersThenSpecialties_WithTheWithheldNoteOnASmallRow()
    {
        var report = new RetentionCohortReportModel
        {
            MinimumSampleSize = 5,
            Redeploy = new RedeployRateRowModel { Ended = 20, Redeployed = 8, Rate = 0.4m },
            RedeployByRecruiter = [new RedeployRateGroupRowModel { Key = "k", Label = "Rita User", Ended = 12, Redeployed = 6, Rate = 0.5m }, new RedeployRateGroupRowModel { Label = "Unassigned", Ended = 3, IsSuppressed = true }],
            RedeployBySpecialty = [new RedeployRateGroupRowModel { Key = "ICU", Label = "ICU", Ended = 9, Redeployed = 3, Rate = 0.333m }],
        };

        var table = AnalyticsReportTables.ForRedeployRate(report);

        Assert.Equal("redeploy-rate", table.FileBase);
        Assert.Equal(["Group", "Name", "Ended (N)", "Redeployed (N)", "Redeploy rate (%)", "Note"], table.Headers);
        Assert.Equal(["All", "All", 20, 8, 40m, null], table.Rows[0]);
        Assert.Equal(["Recruiter", "Rita User", 12, 6, 50m, null], table.Rows[1]);
        Assert.Equal(["Recruiter", "Unassigned", 3, null, null, "Fewer than 5: counts withheld"], table.Rows[2]);
        Assert.Equal(["Specialty", "ICU", 9, 3, 33.3m, null], table.Rows[3]);
    }

    [Fact]
    public void ClinicianLtv_WritesTheGrossProfit_OrLeavesItEmptyWithTheRatesNote()
    {
        var rows = new List<ClinicianLtvRowModel>
        {
            new() { Name = "Ann Lee", Assignments = 3, WeeksWorked = 39m, FirstStart = new DateOnly(2025, 10, 1), LastEnd = new DateOnly(2026, 7, 1), GrossProfit = 12345.5m },
            new() { Name = "Bo Ray", Assignments = 1, WeeksWorked = 13m, FirstStart = new DateOnly(2026, 1, 1), LastEnd = new DateOnly(2026, 4, 1), GrossProfit = 100m, HasUnratedAssignments = true },
        };

        var withRates = AnalyticsReportTables.ForClinicianLtv(new ClinicianLtvReportModel { CanViewRates = true, Rows = rows });
        var without = AnalyticsReportTables.ForClinicianLtv(new ClinicianLtvReportModel { CanViewRates = false, Rows = rows.Select(x => new ClinicianLtvRowModel { Name = x.Name, Assignments = x.Assignments, WeeksWorked = x.WeeksWorked, FirstStart = x.FirstStart, LastEnd = x.LastEnd }).ToList() });

        Assert.Equal("clinician-ltv", withRates.FileBase);
        Assert.Equal(["Clinician", "Assignments (N)", "Weeks worked", "First start", "Last end", "Gross profit", "Note"], withRates.Headers);
        Assert.Equal(["Ann Lee", 3, 39m, new DateOnly(2025, 10, 1), new DateOnly(2026, 7, 1), 12345.5m, null], withRates.Rows[0]);
        Assert.Equal("Includes assignments without rates", withRates.Rows[1][6]);
        Assert.Equal(["Ann Lee", 3, 39m, new DateOnly(2025, 10, 1), new DateOnly(2026, 7, 1), null, "Needs the View Rates permission"], without.Rows[0]);
    }

    [Fact]
    public void PlacementMap_WritesOneRowPerFacility_TheGrossProfitEmptyWithoutRates_AndTheWithheldNote()
    {
        var facilities = new List<PlacementMapFacilityModel>
        {
            new() { Name = "Riverside", ClientName = "Cedar Grove", State = "OR", Latitude = 45.5, Longitude = -122.6, HeadsNow = 6, SoonestEndDate = new DateOnly(2026, 10, 5), EndingBand = PlacementEndingBandConstants.Within14Days, OpenOpenings = 1, GrossProfitPerWeek = 4320m },
            new() { Name = "Summit", ClientName = "Summit Travel", State = "WA", Latitude = 47.6, Longitude = -122.3, HeadsNow = 2, SoonestEndDate = new DateOnly(2026, 12, 1), EndingBand = PlacementEndingBandConstants.Later, GrossProfitSuppressed = true },
            new() { Name = "Mobile Clinic Unit", ClientName = "Summit Travel", State = "OR", HeadsNow = 0, EndingBand = PlacementEndingBandConstants.NoneOnAssignment, OpenOpenings = 2 },
        };

        var withRates = AnalyticsReportTables.ForPlacementMap(new PlacementMapReportModel { CanViewRates = true, Facilities = facilities });
        var without = AnalyticsReportTables.ForPlacementMap(new PlacementMapReportModel { CanViewRates = false, Facilities = facilities.Select(x => new PlacementMapFacilityModel { Name = x.Name, ClientName = x.ClientName, State = x.State, Latitude = x.Latitude, Longitude = x.Longitude, HeadsNow = x.HeadsNow, SoonestEndDate = x.SoonestEndDate, EndingBand = x.EndingBand, OpenOpenings = x.OpenOpenings }).ToList() });

        Assert.Equal("placement-map", withRates.FileBase);
        Assert.Equal(["Facility", "Client", "State", "On the map", "On assignment today (N)", "Soonest end", "Ending band", "Open orders (N)", "GP per week"], withRates.Headers);
        Assert.Equal(new object?[] { "Riverside", "Cedar Grove", "OR", "Yes", 6, new DateOnly(2026, 10, 5), "Within 14 days", 1, 4320m }, withRates.Rows[0]);
        Assert.Equal("Fewer than 5: GP withheld", withRates.Rows[1][8]);
        Assert.Equal(new object?[] { "Mobile Clinic Unit", "Summit Travel", "OR", "No", 0, null, "None on assignment", 2, null }, withRates.Rows[2]);
        Assert.All(without.Rows, row => Assert.Null(row[8]));
    }

    [Fact]
    public void SourceRoi_WritesOneRowPerSource_MoneyCellsEmptyWhenNull_AndTheNoteSaysWhy()
    {
        var report = new SourceRoiReportModel
        {
            CanViewMoney = true,
            From = new DateOnly(2026, 5, 1),
            To = new DateOnly(2026, 10, 31),
            MinimumSampleSize = 5,
            Rows =
            [
                new() { Name = "Northwind Therapy", ApplicationCount = 40, SubmittalCount = 22, StartCount = 6, Spend = 2460m, MonthsWithSpend = 6, CostPerApplication = 61.5m, CostPerSubmittal = 111.82m, CostPerStart = 410m, GrossProfit = 9000m, GpPerDollar = 3.66m },
                new() { Name = "Referral", ApplicationCount = 12, SubmittalCount = 5, StartCount = 0 },
                new() { Name = "Small Board", ApplicationCount = 3, IsSuppressed = true, Spend = 600m, MonthsWithSpend = 2 },
                new() { Name = "Dice", ApplicationCount = 9, SubmittalCount = 2, StartCount = 1, MonthsWithSpend = 2, HasMixedCurrency = true },
            ],
        };

        var table = AnalyticsReportTables.ForSourceRoi(report);

        Assert.Equal("source-roi-2026-05-2026-10", table.FileBase);
        Assert.Equal(["Source", "Applications (N)", "Submittals (N)", "Starts (N)", "Spend", "Months with spend", "Cost per application", "Cost per submittal", "Cost per start", "Gross profit to date", "GP per $1", "Note"], table.Headers);
        Assert.Equal(new object?[] { "Northwind Therapy", 40, 22, 6, 2460m, 6, 61.5m, 111.82m, 410m, 9000m, 3.66m, null }, table.Rows[0]);
        Assert.Equal(new object?[] { "Referral", 12, 5, 0, null, 0, null, null, null, null, null, "No spend entered" }, table.Rows[1]);
        Assert.Equal(new object?[] { "Small Board", 3, null, null, 600m, 2, null, null, null, null, null, "Fewer than 5: counts withheld" }, table.Rows[2]);
        Assert.Equal("Mixed currencies", table.Rows[3][11]);
        Assert.Null(table.Rows[3][4]);
    }

    [Fact]
    public void SourceRoi_WithoutViewRates_HasNoMoneyAndNoMisleadingNote()
    {
        var table = AnalyticsReportTables.ForSourceRoi(new SourceRoiReportModel
        {
            CanViewMoney = false,
            From = new DateOnly(2026, 5, 1),
            To = new DateOnly(2026, 10, 31),
            MinimumSampleSize = 5,
            Rows = [new() { Name = "Indeed", ApplicationCount = 10, SubmittalCount = 4, StartCount = 1 }],
        });

        Assert.Equal(new object?[] { "Indeed", 10, 4, 1, null, null, null, null, null, null, null, null }, table.Rows[0]);
    }

    [Fact]
    public void ExportQuery_SourceRoiKeyNeedsNothingElse()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "source-roi" }));
    }

    [Fact]
    public void ExportQuery_PlacementMapKeyNeedsNothingElse()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "placement-map" }));
    }

    [Fact]
    public void ExportQuery_RetentionAndLtvKeysNeedNothingElse()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "retention-cohorts" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "redeploy-rate" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "clinician-ltv" }));
    }

    [Fact]
    public void ExportQuery_FallOffKeysNeedNothingElse()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "fall-offs" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "fall-off-reasons", GroupBy = "specialty" }));
    }

    [Fact]
    public void ExportQuery_HorizonDaysIsOneTo180()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "supply-demand" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "supply-demand", HorizonDays = 180 }));
        Assert.Equal(["HorizonDays"], Errors(new AnalyticsExportQueryModel { Report = "supply-demand", HorizonDays = 0 }));
        Assert.Equal(["HorizonDays"], Errors(new AnalyticsExportQueryModel { Report = "supply-demand", HorizonDays = 181 }));
    }

    [Theory]
    [InlineData("funnel", false, false)]
    [InlineData("application-drop-off", true, false)]
    [InlineData("stage-flow", true, false)]
    [InlineData("stage-durations", true, true)]
    [InlineData("demand", false, false)]
    public void ReportKeys_SayWhichJobOrStageTheyNeed(string key, bool needsJob, bool needsStage)
    {
        Assert.Equal(needsJob, AnalyticsReportTables.NeedsJob(key));
        Assert.Equal(needsStage, AnalyticsReportTables.NeedsStage(key));
    }

    [Fact]
    public void ExportQuery_ValidatesTheReportKeyAndTheRequiredIds()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Equal(["Report"], Errors(new AnalyticsExportQueryModel()));
        Assert.Equal(["Report"], Errors(new AnalyticsExportQueryModel { Report = "nope" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "Funnel" }));
        Assert.Equal(["JobId"], Errors(new AnalyticsExportQueryModel { Report = "stage-flow" }));
        Assert.Equal(["JobId", "StageId"], Errors(new AnalyticsExportQueryModel { Report = "stage-durations" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "stage-durations", JobId = Guid.NewGuid(), StageId = Guid.NewGuid() }));
    }

    private static FileCompletenessReportModel FileCompleteness(bool showMeasureIds)
    {
        FileCompletenessStratumModel Stratum(FileCompletenessAssignmentTypeConstants type, int n, int? complete, decimal? rate, bool suppressed) => new()
        {
            AssignmentType = type, Label = FileCompletenessRules.Label(type), MeasureId = showMeasureIds ? FileCompletenessRules.MeasureId(type) : null, Denominator = n, Numerator = complete, Rate = rate, IsSuppressed = suppressed,
        };

        return new FileCompletenessReportModel
        {
            Month = new DateOnly(2026, 10, 1),
            ShowMeasureIds = showMeasureIds,
            MinimumSampleSize = 5,
            Unclassified = new FileCompletenessUnclassifiedModel { Count = 4, EmploymentTypes = ["Permanent (3)", "Not set (1)"] },
            Trend =
            [
                new FileCompletenessMonthModel
                {
                    Month = new DateOnly(2026, 9, 1), IsMonthComplete = true,
                    Strata = [Stratum(FileCompletenessAssignmentTypeConstants.PerDiem, 21, 18, 0.8571m, false), Stratum(FileCompletenessAssignmentTypeConstants.Travel, 47, 41, 0.8723m, false)],
                },
                new FileCompletenessMonthModel
                {
                    Month = new DateOnly(2026, 10, 1), IsMonthComplete = false,
                    Strata = [Stratum(FileCompletenessAssignmentTypeConstants.PerDiem, 3, null, null, true), Stratum(FileCompletenessAssignmentTypeConstants.Travel, 0, null, null, false)],
                },
            ],
        };
    }

    [Fact]
    public void FileCompleteness_WritesOneRowPerMonthAndType_ThenTheUnclassifiedRow()
    {
        var table = AnalyticsReportTables.ForFileCompleteness(FileCompleteness(showMeasureIds: false));

        Assert.Equal("file-completeness-2026-10", table.FileBase);
        Assert.Equal(["Month", "Assignment type", "Complete files (N)", "Placements (N)", "Complete (%)", "Note"], table.Headers);
        Assert.Equal(5, table.Rows.Count);
        Assert.Equal(new object?[] { "2026-09", "Per diem", 18, 21, 85.7m, null }, table.Rows[0]);
        Assert.Equal(new object?[] { "2026-09", "Travel", 41, 47, 87.2m, null }, table.Rows[1]);
        Assert.Equal(new object?[] { "2026-10", "Per diem", null, 3, null, "Fewer than 5: counts withheld; Month not over" }, table.Rows[2]);
        Assert.Equal(new object?[] { "2026-10", "Travel", null, 0, null, "Month not over" }, table.Rows[3]);
        Assert.Equal(new object?[] { "2026-10", "Unclassified placements (N)", null, 4, null, "Not counted in either measure: Permanent (3), Not set (1)" }, table.Rows[4]);
    }

    [Fact]
    public void FileCompleteness_HasAMeasureColumnOnlyWhenTheCompanyShowsTheIds()
    {
        var table = AnalyticsReportTables.ForFileCompleteness(FileCompleteness(showMeasureIds: true));

        Assert.Equal(["Month", "Assignment type", "Measure", "Complete files (N)", "Placements (N)", "Complete (%)", "Note"], table.Headers);
        Assert.Equal(new object?[] { "2026-09", "Per diem", "HCSS-6", 18, 21, 85.7m, null }, table.Rows[0]);
        Assert.Equal("HCSS-7", table.Rows[1][2]);
        Assert.All(table.Rows, row => Assert.Equal(table.Headers.Count, row.Count));
    }

    [Fact]
    public void FileCompleteness_WithNoUnclassifiedPlacements_HasNoNote()
    {
        var report = FileCompleteness(false);
        report.Unclassified = new FileCompletenessUnclassifiedModel();

        var table = AnalyticsReportTables.ForFileCompleteness(report);

        Assert.Null(table.Rows[^1][5]);
        Assert.Equal(0, table.Rows[^1][3]);
    }

    [Fact]
    public void IncompleteFiles_WritesOneRowPerPlacement_WithEachGapInWords_AndIsHeaderOnlyWithoutFiles()
    {
        var report = new FileCompletenessReportModel
        {
            Month = new DateOnly(2026, 9, 1),
            IncompleteFiles =
            [
                new IncompleteFileModel
                {
                    CandidateName = "Ada Lovelace", JobTitle = "Travel RN", FacilityName = "Mercy North", AssignmentType = FileCompletenessAssignmentTypeConstants.Travel, StartDate = new DateOnly(2026, 8, 3), EndDate = new DateOnly(2026, 11, 1),
                    Gaps =
                    [
                        new FileGapModel { Component = FileComponentConstants.BackgroundCheck, Name = "Background check", Gap = FileGapConstants.Missing },
                        new FileGapModel { Component = FileComponentConstants.JobCredentials, Name = "BLS", Gap = FileGapConstants.LapsedDuringMonth },
                    ],
                },
                new IncompleteFileModel { CandidateName = "Grace Hopper", JobTitle = "PRN RN", AssignmentType = FileCompletenessAssignmentTypeConstants.PerDiem, StartDate = new DateOnly(2026, 9, 2), EndDate = new DateOnly(2026, 9, 9), Gaps = [new FileGapModel { Name = "Job credentials", Gap = FileGapConstants.NoRequirementsSet }] },
            ],
        };

        var table = AnalyticsReportTables.ForIncompleteFiles(report);

        Assert.Equal("incomplete-files-2026-09", table.FileBase);
        Assert.Equal(["Candidate", "Job", "Facility", "Assignment type", "Start", "End", "Missing"], table.Headers);
        Assert.Equal(new object?[] { "Ada Lovelace", "Travel RN", "Mercy North", "Travel", new DateOnly(2026, 8, 3), new DateOnly(2026, 11, 1), "Background check (missing); BLS (lapsed during the month)" }, table.Rows[0]);
        Assert.Equal(new object?[] { "Grace Hopper", "PRN RN", null, "Per diem", new DateOnly(2026, 9, 2), new DateOnly(2026, 9, 9), "Job credentials (job lists no required credentials)" }, table.Rows[1]);

        var empty = AnalyticsReportTables.ForIncompleteFiles(new FileCompletenessReportModel { Month = new DateOnly(2026, 9, 1) });
        Assert.Empty(empty.Rows);
        Assert.Equal(7, empty.Headers.Count);
    }

    [Fact]
    public void ExportQuery_FileCompletenessKeysNeedNothingElse()
    {
        static List<string> Errors(AnalyticsExportQueryModel q) => q.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(q)).SelectMany(x => x.MemberNames).ToList();

        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "file-completeness" }));
        Assert.Empty(Errors(new AnalyticsExportQueryModel { Report = "incomplete-files" }));
    }
}
