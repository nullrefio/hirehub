using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>
/// The rules of the placement map (Chunk 68d), pure so they are testable without a database.
///
/// <b>Rows.</b> One per facility that has someone on assignment today or an open order. <c>HeadsNow</c> counts distinct clinicians; <c>OpenOpenings</c> counts open orders of the facility's jobs. An assignment or opening with no facility goes to a single
/// "No facility recorded" row (<c>FacilityId</c> null), never guessed from the free-text facility name. A facility's point is its stored point, else its ZIP's (<see cref="GeoPoints.ForFacility"/>); with neither, the row stays on the list with null coordinates
/// and counts toward <c>UnmappedFacilityCount</c>.
///
/// <b>Ending band.</b> From the soonest end date among the facility's assignments today: up to <see cref="SoonDays"/> days ahead is <c>Within14Days</c>, up to <see cref="MonthDays"/> <c>Within30Days</c>, else <c>Later</c>; nobody on assignment is <c>NoneOnAssignment</c>.
///
/// <b>Gross profit.</b> Only when a rate function is passed (the caller may see money). A facility with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments (and at least one) shows no figure and is flagged <c>GrossProfitSuppressed</c>;
/// the map total is shown when the whole map has at least that many assignments.
///
/// <b>Flows.</b> Home state to the state of the facility worked at, counted per clinician. Offered only when at least <see cref="CoverageNeeded"/> of the clinicians on assignment have a home state. Pairs under the minimum sample size are not drawn, only counted;
/// a clinician working in their own home state is a number, not an arc.
/// </summary>
public static class PlacementMapRules
{
    public const int SoonDays = 14;
    public const int MonthDays = 30;

    /// <summary>The share of clinicians on assignment that must have a home state before flows are offered.</summary>
    public const decimal CoverageNeeded = 0.60m;

    public const string NoFacilityName = "No facility recorded";

    public static PlacementEndingBandConstants BandOf(DateOnly? soonestEnd, DateOnly today)
    {
        if (soonestEnd is not { } end)
            return PlacementEndingBandConstants.NoneOnAssignment;

        var days = end.DayNumber - today.DayNumber;
        return days <= SoonDays ? PlacementEndingBandConstants.Within14Days : days <= MonthDays ? PlacementEndingBandConstants.Within30Days : PlacementEndingBandConstants.Later;
    }

    /// <summary>A two-letter state code upper-cased, or null.</summary>
    public static string? StateOf(string? value)
    {
        var text = value?.Trim().ToUpperInvariant();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <param name="gpPerWeek">The gross profit of the next seven days of one assignment; null when the caller may not see money.</param>
    public static PlacementMapReportModel Build(PlacementMapSource source, DateOnly today, IZipCentroids centroids, Func<PlacementAssignmentRow, decimal>? gpPerWeek)
    {
        var facilities = source.Facilities.ToDictionary(x => x.Id);
        var rows = new List<PlacementMapFacilityModel>();

        // Facilities with a record; anything pointing at a facility that was not loaded (cannot happen with a foreign key) falls to "No facility recorded".
        var assignmentsByFacility = source.Assignments.GroupBy(x => x.FacilityId is { } id && facilities.ContainsKey(id) ? id : (Guid?)null).ToDictionary(g => g.Key ?? Guid.Empty, g => g.ToList());
        var openingsByFacility = source.Openings.GroupBy(x => x.FacilityId is { } id && facilities.ContainsKey(id) ? id : (Guid?)null).ToDictionary(g => g.Key ?? Guid.Empty, g => g.Count());

        foreach (var id in assignmentsByFacility.Keys.Concat(openingsByFacility.Keys).Distinct())
        {
            var assignments = assignmentsByFacility.GetValueOrDefault(id) ?? [];
            var row = new PlacementMapFacilityModel
            {
                HeadsNow = assignments.Select(x => x.CandidateId).Distinct().Count(),
                SoonestEndDate = assignments.Count == 0 ? null : assignments.Min(x => x.EndDate),
                OpenOpenings = openingsByFacility.GetValueOrDefault(id),
            };
            row.EndingBand = BandOf(row.SoonestEndDate, today);

            if (id == Guid.Empty)
            {
                row.Name = NoFacilityName;
            }
            else
            {
                var facility = facilities[id];
                row.FacilityId = facility.Id;
                row.ClientId = facility.ClientId;
                row.Name = facility.Name;
                row.ClientName = facility.ClientName;
                row.State = StateOf(facility.State);
                if (GeoPoints.ForFacility(facility.Latitude, facility.Longitude, facility.PostalCode, centroids) is { } point)
                {
                    row.Latitude = point.Latitude;
                    row.Longitude = point.Longitude;
                }
            }

            if (gpPerWeek != null && assignments.Count > 0)
            {
                if (assignments.Count < AnalyticsSuppressionHelper.MinimumSampleSize)
                    row.GrossProfitSuppressed = true;
                else
                    row.GrossProfitPerWeek = assignments.Sum(gpPerWeek);
            }

            rows.Add(row);
        }

        var report = new PlacementMapReportModel
        {
            Today = today,
            CanViewRates = gpPerWeek != null,
            TotalHeads = source.Assignments.Select(x => x.CandidateId).Distinct().Count(),
            TotalOpenOpenings = source.Openings.Count,
            UnmappedFacilityCount = rows.Count(x => x.Latitude == null || x.Longitude == null),
            Facilities = rows
                .OrderBy(x => x.FacilityId == null)
                .ThenByDescending(x => x.HeadsNow)
                .ThenByDescending(x => x.OpenOpenings)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.FacilityId)
                .ToList(),
        };

        if (gpPerWeek != null && source.Assignments.Count >= AnalyticsSuppressionHelper.MinimumSampleSize)
            report.TotalGrossProfitPerWeek = source.Assignments.Sum(gpPerWeek);

        return report;
    }

    public static PlacementFlowsModel Flows(PlacementMapSource source)
    {
        var facilityState = source.Facilities.ToDictionary(x => x.Id, x => StateOf(x.State));

        // One entry per clinician: the first assignment's facility is used when somebody is on two at once (rare), so a person is counted once.
        var clinicians = source.Assignments
            .GroupBy(x => x.CandidateId)
            .Select(g =>
            {
                var first = g.OrderBy(x => x.EndDate).ThenBy(x => x.AssignmentId).First();
                var home = StateOf(first.HomeState) ?? g.Select(x => StateOf(x.HomeState)).FirstOrDefault(x => x != null);
                var work = first.FacilityId is { } id ? facilityState.GetValueOrDefault(id) : null;
                return (Home: home, Work: work);
            })
            .ToList();

        var withHome = clinicians.Count(x => x.Home != null);
        var coverage = clinicians.Count == 0 ? 0m : Math.Round((decimal)withHome / clinicians.Count, 3);
        var flows = new PlacementFlowsModel { HomeStateCoverage = coverage };

        // Compare as integers so 59.9% is never rounded up to the 60% line.
        flows.Available = clinicians.Count > 0 && withHome * 100 >= (int)(CoverageNeeded * 100) * clinicians.Count;
        if (!flows.Available)
        {
            flows.UnavailableReason = clinicians.Count == 0
                ? "Nobody is on assignment today."
                : $"Only {(int)Math.Floor(withHome * 100m / clinicians.Count)}% of clinicians on assignment have a home state ({(int)(CoverageNeeded * 100)}% needed).";
            return flows;
        }

        var pairs = clinicians.Where(x => x.Home != null && x.Work != null).ToList();
        flows.SameStateCount = pairs.Count(x => x.Home == x.Work);
        var groups = pairs.Where(x => x.Home != x.Work).GroupBy(x => (x.Home!, x.Work!)).Select(g => (From: g.Key.Item1, To: g.Key.Item2, Count: g.Count())).ToList();
        flows.Arcs = groups
            .Where(x => x.Count >= AnalyticsSuppressionHelper.MinimumSampleSize)
            .OrderByDescending(x => x.Count).ThenBy(x => x.From, StringComparer.Ordinal).ThenBy(x => x.To, StringComparer.Ordinal)
            .Select(x => new PlacementFlowArcModel { FromState = x.From, ToState = x.To, Count = x.Count })
            .ToList();
        flows.WithheldArcCount = groups.Count(x => x.Count < AnalyticsSuppressionHelper.MinimumSampleSize);
        return flows;
    }
}
