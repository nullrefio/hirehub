using System.Globalization;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One non-cancelled assignment as the lifetime table reads it. <see cref="PersonKey"/> is the normalized e-mail, else the candidate id.</summary>
public sealed record LtvAssignment(Guid AssignmentId, string PersonKey, Guid CandidateId, string Name, DateOnly Start, DateOnly End);

/// <summary>The gross profit of one assignment to date: <see cref="Spread"/> over <see cref="RatedDays"/> days that had a weekly margin.</summary>
public readonly record struct LtvSpread(decimal Spread, int RatedDays);

/// <summary>
/// The rules of the clinician lifetime table (Chunk 67c, DATA-INSIGHTS-CHUNK67-SPEC.md C2), pure. One row per person (<see cref="LtvAssignment.PersonKey"/>); an assignment counts from its start to the earlier of its end and today (both days inclusive), and one that has not started is left out.
/// WeeksWorked is the days worked over 7, one decimal. Gross profit (only when the caller holds ViewRates, which is the caller's decision: pass <c>null</c> for <c>spreads</c> otherwise) is the sum of the assignments' <see cref="LtvSpread"/>; a worked day without a weekly margin
/// flags the row <see cref="ClinicianLtvRowModel.HasUnratedAssignments"/>. Ranking: gross profit when shown, else weeks worked; ties by weeks, name, candidate id. A named list, so no small-N rule.
/// </summary>
public static class ClinicianLtvRules
{
    public const int MinTop = 5;
    public const int MaxTop = 100;
    public const int DefaultTop = 20;

    /// <summary>422 <c>invalid_top</c> unless 5 to 100.</summary>
    public static void ValidateTop(int top)
    {
        if (top < MinTop || top > MaxTop)
            throw new CodedUnprocessableException("invalid_top", $"top must be between {MinTop} and {MaxTop}.");
    }

    public static ClinicianLtvReportModel Build(IEnumerable<LtvAssignment> assignments, IReadOnlyDictionary<Guid, LtvSpread>? spreads, DateOnly today, int top)
    {
        var canViewRates = spreads != null;
        var rows = assignments
            .Where(x => x.Start <= today)
            .GroupBy(x => x.PersonKey)
            .Select(g =>
            {
                var items = g.OrderBy(x => x.Start).ThenBy(x => x.AssignmentId).ToList();
                var days = items.Sum(x => DaysWorked(x, today));
                var latest = items[^1];
                var row = new ClinicianLtvRowModel
                {
                    CandidateId = latest.CandidateId,
                    Name = latest.Name,
                    Assignments = items.Count,
                    WeeksWorked = Math.Round(days / 7m, 1, MidpointRounding.AwayFromZero),
                    FirstStart = items[0].Start,
                    LastEnd = items.Max(x => x.End),
                };
                if (spreads != null)
                {
                    decimal gp = 0m;
                    foreach (var item in items)
                    {
                        var found = spreads.TryGetValue(item.AssignmentId, out var spread);
                        if (found)
                            gp += spread.Spread;
                        if (!found || spread.RatedDays < DaysWorked(item, today))
                            row.HasUnratedAssignments = true;
                    }

                    row.GrossProfit = Math.Round(gp, 2, MidpointRounding.AwayFromZero);
                }

                return row;
            })
            .OrderByDescending(x => x.GrossProfit ?? 0m)
            .ThenByDescending(x => x.WeeksWorked)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.CandidateId)
            .Take(top)
            .ToList();

        return new ClinicianLtvReportModel { CanViewRates = canViewRates, Rows = rows, Summary = Summary(rows, canViewRates) };
    }

    /// <summary>Calendar days from the start to the earlier of the end and today, both inclusive; 0 when it has not started.</summary>
    public static int DaysWorked(LtvAssignment assignment, DateOnly today)
    {
        var last = assignment.End < today ? assignment.End : today;
        return last < assignment.Start ? 0 : last.DayNumber - assignment.Start.DayNumber + 1;
    }

    public static string Summary(IReadOnlyList<ClinicianLtvRowModel> rows, bool canViewRates)
    {
        if (rows.Count == 0)
            return "No clinician has started an assignment yet.";

        var lead = rows[0];
        var weeks = lead.WeeksWorked.ToString("0.0", CultureInfo.InvariantCulture);
        if (!canViewRates)
            return $"Ranked by weeks on assignment (gross profit needs the View Rates permission): {lead.Name} leads with {weeks} weeks across {lead.Assignments} {(lead.Assignments == 1 ? "assignment" : "assignments")}.";

        var total = rows.Sum(x => x.GrossProfit ?? 0m).ToString("N0", CultureInfo.InvariantCulture);
        var gp = (lead.GrossProfit ?? 0m).ToString("N0", CultureInfo.InvariantCulture);
        var unrated = rows.Any(x => x.HasUnratedAssignments) ? " Some assignments have no rates, so those figures are a floor." : string.Empty;
        return $"The top {rows.Count} {(rows.Count == 1 ? "clinician" : "clinicians")} have earned {total} in gross profit to date; {lead.Name} leads with {gp} over {weeks} weeks.{unrated}";
    }
}
