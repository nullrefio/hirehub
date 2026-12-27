using System.Globalization;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One facility evaluation as the report reads it (Chunk 67b): where it was recorded, what it says and whether a Do Not Return was ever set on it.</summary>
public sealed record EvaluationRow(Guid EvaluationId, Guid? FacilityId, string? FacilityName, string? ClientName, int? Rating, bool? WouldRehire, bool DoNotReturnEver);

/// <summary>One non-cancelled assignment that started in the range, credited to a recruiter (a null key is the "Unassigned" row), and whether any of its evaluations ever had a Do Not Return set.</summary>
public sealed record DnrPlacementRow(Guid AssignmentId, string? RecruiterKey, string RecruiterLabel, bool HasDoNotReturn);

/// <summary>
/// The rules of the evaluation report (Chunk 67b, DATA-INSIGHTS-CHUNK67-SPEC.md B6), pure so they are testable without a database.
///
/// <b>Facilities.</b> One row per facility (evaluations of assignments with no facility record share the single "Unknown facility" row). N is the number of <b>rated</b> evaluations. Average rating has one decimal; the would-rehire rate is the share of "yes" among the evaluations
/// that answered the question. A Do Not Return counts when it was ever set, cleared ones included. Sort: average rating high to low, rows under the minimum sample size last (then by N and name).
/// <b>Recruiters.</b> The Do Not Return rate: placements with a Do Not Return set at any time over the placements that started in the range. "Unassigned" is its own row, after the named recruiters.
/// <b>Small N.</b> A row with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> ratings (facilities) or placements (recruiters) keeps that N and nothing else; the summary says nothing about averages when the whole report is under the minimum.
/// </summary>
public static class EvaluationRules
{
    public const string UnknownFacilityLabel = "Unknown facility";

    public static decimal? Average(IReadOnlyCollection<int> ratings)
        => ratings.Count == 0 ? null : Math.Round((decimal)ratings.Sum() / ratings.Count, 1, MidpointRounding.AwayFromZero);

    public static decimal? Rate(int count, int of)
        => of <= 0 ? null : Math.Round((decimal)count / of, 3, MidpointRounding.AwayFromZero);

    public static EvaluationReportModel Build(IEnumerable<EvaluationRow> evaluations, IEnumerable<DnrPlacementRow> placements, DateOnly from, DateOnly to)
    {
        var minimum = AnalyticsSuppressionHelper.MinimumSampleSize;
        var evaluationList = evaluations.ToList();
        var facilities = Facilities(evaluationList, minimum);
        var recruiters = Recruiters(placements.ToList(), minimum);

        return new EvaluationReportModel
        {
            From = from,
            To = to,
            MinimumSampleSize = minimum,
            Facilities = facilities,
            Recruiters = recruiters,
            Summary = Summary(evaluationList, facilities, recruiters, minimum),
        };
    }

    public static List<FacilityRatingRowModel> Facilities(IReadOnlyCollection<EvaluationRow> evaluations, int minimum)
        => evaluations
            .GroupBy(x => x.FacilityId)
            .Select(g =>
            {
                var list = g.ToList();
                var ratings = list.Where(x => x.Rating != null).Select(x => x.Rating!.Value).ToList();
                var named = list.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.FacilityName));
                var row = new FacilityRatingRowModel
                {
                    FacilityId = g.Key,
                    FacilityName = g.Key == null || named == null ? UnknownFacilityLabel : named.FacilityName!,
                    ClientName = g.Key == null ? null : list.Select(x => x.ClientName).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)),
                    RatedCount = ratings.Count,
                    IsSuppressed = ratings.Count < minimum,
                };
                if (!row.IsSuppressed)
                {
                    var answered = list.Where(x => x.WouldRehire != null).ToList();
                    row.AverageRating = Average(ratings);
                    row.WouldRehireRate = Rate(answered.Count(x => x.WouldRehire == true), answered.Count);
                    row.DoNotReturnCount = list.Count(x => x.DoNotReturnEver);
                }

                return row;
            })
            .OrderBy(x => x.IsSuppressed)
            .ThenByDescending(x => x.AverageRating ?? 0m)
            .ThenByDescending(x => x.RatedCount)
            .ThenBy(x => x.FacilityName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FacilityId)
            .ToList();

    public static List<DnrRateRowModel> Recruiters(IReadOnlyCollection<DnrPlacementRow> placements, int minimum)
        => placements
            .GroupBy(x => x.RecruiterKey)
            .Select(g =>
            {
                var list = g.ToList();
                var row = new DnrRateRowModel
                {
                    RecruiterUserId = g.Key != null && Guid.TryParse(g.Key, out var id) ? id : null,
                    Name = list[0].RecruiterLabel,
                    Placements = list.Count,
                    IsSuppressed = list.Count < minimum,
                };
                if (!row.IsSuppressed)
                {
                    row.DoNotReturns = list.Count(x => x.HasDoNotReturn);
                    row.Rate = Rate(row.DoNotReturns.Value, list.Count);
                }

                return row;
            })
            .OrderBy(x => x.RecruiterUserId == null)
            .ThenBy(x => x.IsSuppressed)
            .ThenByDescending(x => x.Rate ?? 0m)
            .ThenByDescending(x => x.Placements)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.RecruiterUserId)
            .ToList();

    /// <summary>"38 ratings across 9 facilities, 4.3 on average; the facility would take the clinician back in 84% of answers. 3 of 60 placements (5.0%) ended up Do Not Return." Parts that are under the minimum sample size are replaced by a withheld sentence.</summary>
    public static string Summary(IReadOnlyCollection<EvaluationRow> evaluations, IReadOnlyList<FacilityRatingRowModel> facilities, IReadOnlyList<DnrRateRowModel> recruiters, int minimum)
    {
        var parts = new List<string>();
        var ratings = evaluations.Where(x => x.Rating != null).Select(x => x.Rating!.Value).ToList();
        if (ratings.Count < minimum)
        {
            parts.Add($"Fewer than {minimum} ratings were recorded in this range ({ratings.Count}), so averages are withheld.");
        }
        else
        {
            var facilityCount = evaluations.Where(x => x.Rating != null).Select(x => x.FacilityId).Distinct().Count();
            var sentence = $"{ratings.Count} ratings across {facilityCount} {(facilityCount == 1 ? "facility" : "facilities")}, {Average(ratings)!.Value.ToString("0.0", CultureInfo.InvariantCulture)} on average";
            var answered = evaluations.Where(x => x.WouldRehire != null).ToList();
            if (answered.Count >= minimum)
            {
                var share = Rate(answered.Count(x => x.WouldRehire == true), answered.Count)!.Value * 100m;
                sentence += $"; the facility would take the clinician back in {share.ToString("0", CultureInfo.InvariantCulture)}% of answers";
            }

            parts.Add(sentence + ".");
        }

        var placements = recruiters.Sum(x => x.Placements);
        if (placements < minimum)
        {
            parts.Add($"Fewer than {minimum} placements started in this range ({placements}), so the Do Not Return rate is withheld.");
        }
        else
        {
            // Rows under the minimum hide their count, so the total only adds up the rows that show it.
            var shown = recruiters.Where(x => !x.IsSuppressed).ToList();
            var shownPlacements = shown.Sum(x => x.Placements);
            if (shownPlacements >= minimum)
            {
                var count = shown.Sum(x => x.DoNotReturns ?? 0);
                var percent = (Rate(count, shownPlacements)!.Value * 100m).ToString("0.0", CultureInfo.InvariantCulture);
                parts.Add($"{count} of {shownPlacements} placements ({percent}%) ended up Do Not Return.");
            }
        }

        return string.Join(" ", parts);
    }
}
