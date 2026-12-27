using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 67a: the pure rules of the fall-off report. A fall-off is Cancelled or EndedEarly; the rate is fall-offs over the assignments due to start; Unknown is never guessed; small groups show only their N.</summary>
public class FallOffRulesTests
{
    private static readonly DateOnly Today = new(2026, 9, 30);
    private static readonly DateOnly From = new(2026, 7, 1);
    private static readonly DateOnly To = new(2026, 9, 30);

    private static readonly Dictionary<string, Guid> ReasonIds = [];

    private static FallOffRow Row(string start, AssignmentStatusConstants? status = null, AssignmentCancelledByConstants? by = null, string? reason = null, string? group = "g1", string label = "Group 1")
    {
        Guid? reasonId = null;
        if (reason != null)
        {
            lock (ReasonIds)
            {
                if (!ReasonIds.TryGetValue(reason, out var id))
                    ReasonIds[reason] = id = Guid.NewGuid();
                reasonId = id;
            }
        }

        return new(Guid.NewGuid(), DateOnly.Parse(start), status, by, reasonId, reason, group, label);
    }

    private static List<FallOffRow> Normal(int count, string start = "2026-08-10", string? group = "g1", string label = "Group 1")
        => Enumerable.Range(0, count).Select(_ => Row(start, group: group, label: label)).ToList();

    [Fact]
    public void TheDenominator_IsEveryAssignmentDueToStart_ACancelledOneCountsOnce_AFutureOneNotAtAll()
    {
        var rows = Normal(5);
        rows.Add(Row("2026-08-15", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Facility, "Census low"));
        rows.Add(Row("2026-10-05")); // starts after today: not due yet
        rows.Add(Row("2026-10-05", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Clinician, "Did not show")); // cancelled but its planned start is still ahead: not due either

        var report = FallOffRules.Build(rows, From, To, Today, "recruiter");

        Assert.Equal(6, report.DueToStart);
        Assert.Equal(1, report.FallOffs);
        Assert.Equal(0.167m, report.Rate);
    }

    [Fact]
    public void TheRange_IsByPlannedStartDate_BothEndsIncluded()
    {
        var rows = Normal(5, "2026-07-01");
        rows.AddRange(Normal(1, "2026-06-30"));
        rows.AddRange(Normal(1, "2026-09-30"));

        var report = FallOffRules.Build(rows, From, To, Today, "recruiter");

        Assert.Equal(6, report.DueToStart);
    }

    [Fact]
    public void TheSplit_IsFromTheStatus_CancelledBeforeTheStart_EndedEarlyDuring()
    {
        var rows = Normal(9);
        rows.Add(Row("2026-08-01", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Clinician, "Found another job"));
        rows.Add(Row("2026-08-02", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Clinician, "Found another job"));
        rows.Add(Row("2026-08-03", AssignmentStatusConstants.EndedEarly, AssignmentCancelledByConstants.Facility, "Census low"));

        var report = FallOffRules.Build(rows, From, To, Today, "recruiter");

        Assert.Equal((3, 2, 1), (report.FallOffs, report.BeforeStart, report.AfterStart));
        Assert.Equal(0.25m, report.Rate);
        Assert.Equal("3 of 12 placements due to start fell off (25.0%): 2 before the start, 1 during. Clinicians called off the most (2).", report.Summary);
    }

    [Fact]
    public void ByParty_HasOneRowPerPartyAndReason_AndAnOldRowIsUnknownNeverGuessed()
    {
        var rows = Normal(5);
        rows.Add(Row("2026-08-01", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Facility, "Census low"));
        rows.Add(Row("2026-08-02", AssignmentStatusConstants.EndedEarly, AssignmentCancelledByConstants.Facility, "Census low"));
        rows.Add(Row("2026-08-03", AssignmentStatusConstants.EndedEarly)); // from before the chunk: no who, no reason
        rows.Add(Row("2026-08-04", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Agency, "Failed compliance"));

        var report = FallOffRules.Build(rows, From, To, Today, "recruiter");

        Assert.Equal(3, report.ByParty.Count);
        var facility = report.ByParty[0];
        Assert.Equal(("Facility", "Census low", 1, 1), (facility.Label, facility.ReasonName, facility.BeforeStart, facility.AfterStart));
        var unknown = Assert.Single(report.ByParty, x => x.CancelledBy == null);
        Assert.Equal(("Unknown", "Unknown", 0, 1), (unknown.Label, unknown.ReasonName, unknown.BeforeStart, unknown.AfterStart));
        Assert.Null(unknown.ReasonId);
        Assert.Contains("Facilities called off the most (2).", report.Summary);
    }

    [Fact]
    public void TheMonths_AreTheTwelveCalendarMonthsEndingWithTheMonthOfTo_WhateverFromIs_AndACancelledOneCountsInTheMonthOfItsPlannedStart()
    {
        var rows = new List<FallOffRow>();
        rows.AddRange(Normal(5, "2026-03-10"));
        rows.Add(Row("2026-03-31", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Clinician, "Did not show")); // the 31st: still March
        rows.AddRange(Normal(5, "2026-04-01"));
        rows.AddRange(Normal(2, "2025-10-05")); // the first month of the trend, too few

        var report = FallOffRules.Build(rows, new DateOnly(2026, 9, 1), To, Today, "recruiter");

        Assert.Equal(12, report.Months.Count);
        Assert.Equal(new DateOnly(2025, 10, 1), report.Months[0].MonthStart);
        Assert.Equal(new DateOnly(2026, 9, 1), report.Months[^1].MonthStart);
        var march = report.Months.Single(x => x.MonthStart == new DateOnly(2026, 3, 1));
        Assert.Equal((6, 1), (march.DueToStart, march.FallOffs));
        Assert.Equal(0.167m, march.Rate);
        var april = report.Months.Single(x => x.MonthStart == new DateOnly(2026, 4, 1));
        Assert.Equal((5, 0), (april.DueToStart, april.FallOffs));
        var october = report.Months[0];
        Assert.True(october.IsSuppressed);
        Assert.Equal(2, october.DueToStart);
        Assert.Null(october.FallOffs);
        Assert.Null(october.Rate);
    }

    [Fact]
    public void TheTrendWindow_IsWholeMonths_AndNeverLongerThan366Days()
    {
        Assert.Equal(new DateOnly(2025, 10, 1), FallOffRules.TrendStart(new DateOnly(2026, 9, 30)));
        Assert.Equal(new DateOnly(2026, 9, 30), FallOffRules.TrendEnd(new DateOnly(2026, 9, 3)));
        var (from, to) = Nullref.HireHub.Services.Core.Features.Analytics.Utilities.AnalyticsRanges.Months(null, new DateOnly(2028, 2, 29), FallOffRules.TrendMonths);
        Assert.Equal(new DateOnly(2027, 3, 1), from);
        FallOffRules.ValidateRange(from, to);
    }

    [Fact]
    public void SmallN_AGroupUnderTheMinimumKeepsOnlyItsN_AndTheGroupsAreOrdered()
    {
        var rows = new List<FallOffRow>();
        rows.AddRange(Normal(4, group: "small", label: "Small"));
        rows.Add(Row("2026-08-01", AssignmentStatusConstants.EndedEarly, AssignmentCancelledByConstants.Facility, "Census low", group: "small", label: "Small"));
        rows.AddRange(Normal(5, group: "big", label: "Big"));
        rows.Add(Row("2026-08-02", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Agency, "Failed compliance", group: "big", label: "Big"));
        rows.AddRange(Normal(5, group: null, label: "Unassigned"));

        var report = FallOffRules.Build(rows, From, To, Today, "recruiter");

        Assert.Equal(["Big", "Small", "Unassigned"], report.Groups.Select(x => x.Label));
        var big = report.Groups[0];
        Assert.Equal((6, 1, 0, 0.167m, false), (big.DueToStart, big.BeforeStart, big.AfterStart, big.Rate, big.IsSuppressed));
        var small = report.Groups[1];
        Assert.Equal((5, false), (small.DueToStart, small.IsSuppressed)); // 5 is the minimum: shown
        Assert.Null(report.Groups[2].Key);
    }

    [Fact]
    public void SmallN_AGroupWithFewerThanFive_IsReducedToItsN()
    {
        var rows = Normal(6, group: "big", label: "Big");
        rows.AddRange(Normal(3, group: "small", label: "Small"));
        rows.Add(Row("2026-08-02", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Agency, "Failed compliance", group: "small", label: "Small"));

        var report = FallOffRules.Build(rows, From, To, Today, "recruiter");

        var small = Assert.Single(report.Groups, x => x.Label == "Small");
        Assert.Equal(4, small.DueToStart);
        Assert.True(small.IsSuppressed);
        Assert.Null(small.BeforeStart);
        Assert.Null(small.AfterStart);
        Assert.Null(small.Rate);
        Assert.Equal(10, report.DueToStart);
        Assert.Equal(1, report.FallOffs);
    }

    [Fact]
    public void SmallN_AWholeReportUnderTheMinimum_KeepsOnlyItsN_AndHasNoPartyRows()
    {
        var rows = Normal(3);
        rows.Add(Row("2026-08-02", AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Agency, "Failed compliance"));

        var report = FallOffRules.Build(rows, From, To, Today, "client");

        Assert.True(report.IsSuppressed);
        Assert.Equal(4, report.DueToStart);
        Assert.Null(report.FallOffs);
        Assert.Null(report.BeforeStart);
        Assert.Null(report.AfterStart);
        Assert.Null(report.Rate);
        Assert.Empty(report.ByParty);
        Assert.Contains("Fewer than 5", report.Summary);
        Assert.Equal("client", report.GroupBy);
        Assert.Equal(12, report.Months.Count);
    }

    [Fact]
    public void AReportWithNoFallOffs_SaysSo_AndHasARateOfZero()
    {
        var report = FallOffRules.Build(Normal(7), From, To, Today, "specialty");

        Assert.Equal(0, report.FallOffs);
        Assert.Equal(0m, report.Rate);
        Assert.Empty(report.ByParty);
        Assert.Equal("None of the 7 placements due to start fell off.", report.Summary);
    }

    [Theory]
    [InlineData(null, "recruiter")]
    [InlineData("", "recruiter")]
    [InlineData("  Client ", "client")]
    [InlineData("SPECIALTY", "specialty")]
    [InlineData("facility", null)]
    [InlineData("recruiter,client", null)]
    public void ParseGroupBy_DefaultsToRecruiter_AndRefusesAnythingElse(string? input, string? expected)
        => Assert.Equal(expected, FallOffRules.ParseGroupBy(input));

    [Fact]
    public void ValidateRange_RefusesFromAfterTo_AndMoreThan366Days()
    {
        FallOffRules.ValidateRange(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1));
        FallOffRules.ValidateRange(new DateOnly(2025, 9, 30), new DateOnly(2026, 9, 30)); // 366 days
        Assert.Throws<RequestValidationException>(() => FallOffRules.ValidateRange(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1)));
        Assert.Throws<RequestValidationException>(() => FallOffRules.ValidateRange(new DateOnly(2025, 9, 29), new DateOnly(2026, 9, 30))); // 367 days
    }

    [Fact]
    public void Rate_IsRoundedToThreePlaces_AndNullWithNothingDue()
    {
        Assert.Equal(0.086m, FallOffRules.Rate(12, 140));
        Assert.Null(FallOffRules.Rate(0, 0));
    }
}
