using System.Globalization;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One non-cancelled assignment as the retention report reads it (any date). <see cref="PersonKey"/> is the normalized e-mail, else the candidate id (the rule of <c>AssignmentTimelineService</c>); the recruiter is already credited at the start date.</summary>
public sealed record RetentionAssignment(Guid AssignmentId, string PersonKey, Guid CandidateId, DateOnly Start, DateOnly End, Guid? RecruiterUserId, string? Specialty);

/// <summary>The three redeploy-rate tables of the retention report.</summary>
public sealed record RedeployRateResult(RedeployRateRowModel Overall, List<RedeployRateGroupRowModel> ByRecruiter, List<RedeployRateGroupRowModel> BySpecialty);

/// <summary>
/// The rules of the retention report (Chunk 67c, DATA-INSIGHTS-CHUNK67-SPEC.md C1), pure so they are testable without a database.
///
/// <b>Person.</b> One clinician is one <see cref="RetentionAssignment.PersonKey"/>. Cancelled assignments never reach these rules.
/// <b>Cohorts.</b> A person's cohort is the calendar month of their earliest start. Only the last <c>months</c> calendar months (the current one included) are returned. Cell <c>n</c> is the share of the cohort with any assignment covering at least one day of
/// month cohort + n, so a gap month followed by a return shows both. Months after the current one are not emitted (the triangle); the current month is partial.
/// <b>Redeploy.</b> An assignment that ended in the range (and before today) is redeployed when the same person has another assignment starting after its start and no later than <c>windowDays</c> after its end (day 30 counts, day 31 does not). An extension changes the same row, so it is never a redeploy.
/// <b>Small N.</b> A cohort under <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> keeps nothing but the flag; a redeploy row under it keeps its Ended only.
/// </summary>
public static class RetentionRules
{
    public const int MinMonths = 3;
    public const int MaxMonths = 24;
    public const int DefaultMonths = 12;
    public const int DefaultWindowDays = 30;
    public const string UnknownLabel = "Unknown";
    public const string UnassignedLabel = "Unassigned";

    /// <summary>422 <c>invalid_months</c> unless 3 to 24.</summary>
    public static void ValidateMonths(int months)
    {
        if (months < MinMonths || months > MaxMonths)
            throw new CodedUnprocessableException("invalid_months", $"months must be between {MinMonths} and {MaxMonths}.");
    }

    public static DateOnly MonthStart(DateOnly day) => new(day.Year, day.Month, 1);

    private static int MonthIndex(DateOnly day) => day.Year * 12 + day.Month - 1;

    public static decimal Rate(int count, int of) => of <= 0 ? 0m : Math.Round((decimal)count / of, 3, MidpointRounding.AwayFromZero);

    public static List<RetentionCohortModel> Cohorts(IEnumerable<RetentionAssignment> assignments, DateOnly today, int months)
    {
        var minimum = AnalyticsSuppressionHelper.MinimumSampleSize;
        var currentIndex = MonthIndex(today);
        var firstIndex = currentIndex - (months - 1);
        var list = assignments.ToList();

        // Each person's cohort month and the months they have an assignment in (a month with at least one covered day).
        var people = list
            .GroupBy(x => x.PersonKey)
            .Select(g => (Cohort: g.Min(x => MonthIndex(x.Start)), Items: g.ToList()))
            .Where(p => p.Cohort >= firstIndex && p.Cohort <= currentIndex)
            .ToList();

        var result = new List<RetentionCohortModel>();
        for (var cohort = firstIndex; cohort <= currentIndex; cohort++)
        {
            var members = people.Where(p => p.Cohort == cohort).ToList();
            if (members.Count == 0)
                continue;

            var model = new RetentionCohortModel
            {
                CohortMonth = new DateOnly(cohort / 12, cohort % 12 + 1, 1),
                IsSuppressed = members.Count < minimum,
            };
            if (!model.IsSuppressed)
            {
                model.Size = members.Count;
                for (var index = cohort; index <= currentIndex; index++)
                {
                    var monthStart = new DateOnly(index / 12, index % 12 + 1, 1);
                    var monthEnd = monthStart.AddMonths(1).AddDays(-1);
                    var retained = members.Count(p => p.Items.Any(x => x.Start <= monthEnd && x.End >= monthStart));
                    model.Cells.Add(new RetentionCellModel { Offset = index - cohort, Retained = retained, Rate = Rate(retained, members.Count), IsPartial = index == currentIndex });
                }
            }

            result.Add(model);
        }

        return result;
    }

    public static RedeployRateResult RedeployRate(IEnumerable<RetentionAssignment> assignments, DateOnly today, DateOnly from, DateOnly to, IReadOnlyDictionary<Guid, string> recruiterNames, int windowDays = DefaultWindowDays)
    {
        var list = assignments.ToList();
        var byPerson = list.GroupBy(x => x.PersonKey).ToDictionary(g => g.Key, g => g.ToList());
        var ended = list
            .Where(x => x.End >= from && x.End <= to && x.End < today)
            .Select(x => (Row: x, Redeployed: byPerson[x.PersonKey].Any(o => o.AssignmentId != x.AssignmentId && o.Start > x.Start && o.Start <= x.End.AddDays(windowDays))))
            .ToList();

        var overall = Row(ended.Count, ended.Count(x => x.Redeployed));
        var byRecruiter = Groups(ended, x => x.Row.RecruiterUserId is { } id ? (id.ToString(), recruiterNames.GetValueOrDefault(id, "Unknown user")) : (null, UnassignedLabel));
        var bySpecialty = Groups(ended, x => string.IsNullOrWhiteSpace(x.Row.Specialty) ? (null, UnknownLabel) : (x.Row.Specialty.Trim(), x.Row.Specialty.Trim()));
        return new RedeployRateResult(overall, byRecruiter, bySpecialty);
    }

    private static RedeployRateRowModel Row(int ended, int redeployed)
    {
        var row = new RedeployRateRowModel { Ended = ended, IsSuppressed = ended < AnalyticsSuppressionHelper.MinimumSampleSize };
        if (!row.IsSuppressed)
        {
            row.Redeployed = redeployed;
            row.Rate = Rate(redeployed, ended);
        }

        return row;
    }

    private static List<RedeployRateGroupRowModel> Groups(List<(RetentionAssignment Row, bool Redeployed)> ended, Func<(RetentionAssignment Row, bool Redeployed), (string? Key, string Label)> groupOf)
        => ended
            .GroupBy(x => groupOf(x).Key, (key, items) => (Key: key, Items: items.ToList()))
            .Select(g =>
            {
                var row = Row(g.Items.Count, g.Items.Count(x => x.Redeployed));
                return new RedeployRateGroupRowModel
                {
                    Key = g.Key,
                    Label = groupOf(g.Items[0]).Label,
                    Ended = row.Ended,
                    Redeployed = row.Redeployed,
                    Rate = row.Rate,
                    IsSuppressed = row.IsSuppressed,
                };
            })
            .OrderBy(x => x.Key == null)
            .ThenBy(x => x.IsSuppressed)
            .ThenByDescending(x => x.Rate ?? 0m)
            .ThenByDescending(x => x.Ended)
            .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .ToList();

    public static RetentionCohortReportModel Build(IEnumerable<RetentionAssignment> assignments, DateOnly today, int months, DateOnly from, DateOnly to, IReadOnlyDictionary<Guid, string> recruiterNames)
    {
        var list = assignments.ToList();
        var cohorts = Cohorts(list, today, months);
        var redeploy = RedeployRate(list, today, from, to, recruiterNames);
        return new RetentionCohortReportModel
        {
            Today = today,
            Months = months,
            WindowDays = DefaultWindowDays,
            From = from,
            To = to,
            MinimumSampleSize = AnalyticsSuppressionHelper.MinimumSampleSize,
            Cohorts = cohorts,
            Redeploy = redeploy.Overall,
            RedeployByRecruiter = redeploy.ByRecruiter,
            RedeployBySpecialty = redeploy.BySpecialty,
            Summary = Summary(cohorts, redeploy.Overall),
        };
    }

    /// <summary>"Of clinicians who first started in May, 62% were still on assignment or re-placed three months later; 41% of ended assignments were followed by another start within 30 days." The cohort is the latest one shown with a complete month 3; a part without enough data says so.</summary>
    public static string Summary(IReadOnlyList<RetentionCohortModel> cohorts, RedeployRateRowModel redeploy)
    {
        var minimum = AnalyticsSuppressionHelper.MinimumSampleSize;
        var parts = new List<string>();
        var pick = cohorts
            .Where(x => !x.IsSuppressed)
            .Select(x => (Cohort: x, Cell: x.Cells.FirstOrDefault(c => c.Offset == 3 && !c.IsPartial)))
            .Where(x => x.Cell != null)
            .OrderByDescending(x => x.Cohort.CohortMonth)
            .FirstOrDefault();
        if (pick.Cell != null)
        {
            var month = pick.Cohort.CohortMonth.ToString("MMMM", CultureInfo.InvariantCulture);
            var percent = (pick.Cell.Rate * 100m).ToString("0", CultureInfo.InvariantCulture);
            parts.Add($"Of clinicians who first started in {month}, {percent}% were still on assignment or re-placed three months later.");
        }
        else
        {
            parts.Add($"No cohort of at least {minimum} clinicians is three months old yet, so retention is withheld.");
        }

        if (redeploy.IsSuppressed)
            parts.Add($"Fewer than {minimum} assignments ended in this range ({redeploy.Ended}), so the redeploy rate is withheld.");
        else
            parts.Add($"{(redeploy.Rate!.Value * 100m).ToString("0", CultureInfo.InvariantCulture)}% of ended assignments were followed by another start within {DefaultWindowDays} days.");

        return string.Join(" ", parts);
    }
}
