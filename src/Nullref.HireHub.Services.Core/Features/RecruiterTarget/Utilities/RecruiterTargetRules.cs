namespace Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;

/// <summary>One stored target row reduced to what the rules need.</summary>
public readonly record struct TargetRow(Guid? UserId, RecruiterTargetMetricConstants Metric, decimal PerWeek, DateOnly EffectiveFrom);

/// <summary>The target that applies to a person on a day: how much a week, and whether it is theirs or the team default.</summary>
public readonly record struct ResolvedTarget(decimal PerWeek, bool IsPersonal);

/// <summary>A target scaled to a range of days: the amount for the whole range, and whether any day of it used the person's own target.</summary>
public readonly record struct RangeTarget(decimal Target, bool IsPersonal);

/// <summary>
/// The pure rules of recruiter targets (Chunk 62b, AGENCY-WORKFLOW-PLAN.md), so each is tested without a database.
///
/// <b>Which row applies.</b> For a person, a metric and a day: the personal row with the latest <c>EffectiveFrom</c> on or before that day; if the person has no row yet, the team default's latest row on or before the day.
/// A personal row therefore overrides the team default for that metric, whatever the dates of the two (a team default that changes later does not undo a personal target; delete the personal row to go back to the default).
/// A row of 0 per week means "no target from that date": it ends a target, or exempts a person from the team default. No row, or a row of 0, means no target at all and the UI stays as it was.
///
/// <b>Days, not weeks.</b> Effective dating is by calendar day. My Desk reads the target in force today; the Team tab's range target is the sum over each day of the range of (target in force that day) / 7, so a
/// 30-day range of a 10-a-week target is 42.9, and a target that changes mid-range counts each part at its own rate.
/// </summary>
public static class RecruiterTargetRules
{
    /// <summary>The most a count target may be per week.</summary>
    public const decimal MaxCountPerWeek = 10_000m;

    /// <summary>The most a spread target may be per week.</summary>
    public const decimal MaxSpreadPerWeek = 10_000_000m;

    /// <summary>The earliest and latest effective date accepted (a typo guard).</summary>
    public static readonly DateOnly EarliestDate = new(2000, 1, 1);
    public static readonly DateOnly LatestDate = new(2100, 1, 1);

    public static bool IsMoney(RecruiterTargetMetricConstants metric) => metric == RecruiterTargetMetricConstants.Spread;

    public static decimal Max(RecruiterTargetMetricConstants metric) => IsMoney(metric) ? MaxSpreadPerWeek : MaxCountPerWeek;

    /// <summary>The value as stored: two decimal places, away from zero.</summary>
    public static decimal Normalise(decimal perWeek) => Math.Round(perWeek, 2, MidpointRounding.AwayFromZero);

    /// <summary>The metric as one of My Desk's counted numbers; null for Spread.</summary>
    public static DeskMetricConstants? AsDeskMetric(RecruiterTargetMetricConstants metric)
        => metric == RecruiterTargetMetricConstants.Spread ? null : (DeskMetricConstants)(int)metric;

    public static RecruiterTargetMetricConstants FromDeskMetric(DeskMetricConstants metric) => (RecruiterTargetMetricConstants)(int)metric;

    /// <summary>The rows grouped by (person or team default, metric), each group newest first, for the lookups below.</summary>
    public sealed class TargetBook
    {
        private readonly Dictionary<(Guid? UserId, RecruiterTargetMetricConstants Metric), List<TargetRow>> groups;

        public TargetBook(IEnumerable<TargetRow> rows)
        {
            groups = rows
                .GroupBy(x => (x.UserId, x.Metric))
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.EffectiveFrom).ToList());
        }

        public bool IsEmpty => groups.Count == 0;

        /// <summary>The target in force for the person on the day, or null when there is none (no row, or the row in force is 0).</summary>
        public ResolvedTarget? Resolve(Guid? userId, RecruiterTargetMetricConstants metric, DateOnly day)
        {
            if (userId != null && Latest(userId, metric, day) is { } personal)
                return personal.PerWeek > 0 ? new ResolvedTarget(personal.PerWeek, true) : null;

            return Latest(null, metric, day) is { PerWeek: > 0 } team ? new ResolvedTarget(team.PerWeek, false) : null;
        }

        /// <summary>The target for a range of days: the sum over each day of (target in force that day) / 7, two decimals; null when no day of the range has a target. IsPersonal when any day used the person's own row.</summary>
        public RangeTarget? ForRange(Guid? userId, RecruiterTargetMetricConstants metric, DateOnly from, DateOnly to)
        {
            decimal total = 0;
            var personal = false;
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                if (Resolve(userId, metric, day) is { } target)
                {
                    total += target.PerWeek / 7m;
                    personal |= target.IsPersonal;
                }
            }

            return total > 0 ? new RangeTarget(Math.Round(total, 2, MidpointRounding.AwayFromZero), personal) : null;
        }

        private TargetRow? Latest(Guid? userId, RecruiterTargetMetricConstants metric, DateOnly day)
        {
            if (!groups.TryGetValue((userId, metric), out var rows))
                return null;
            foreach (var row in rows)
            {
                if (row.EffectiveFrom <= day)
                    return row;
            }

            return null;
        }
    }

    /// <summary>Actual over target as a whole percent (it can pass 100); null when there is no target.</summary>
    public static decimal? PercentOfTarget(decimal actual, decimal? target)
        => target is > 0 ? Math.Round(actual * 100m / target.Value, 0, MidpointRounding.AwayFromZero) : null;

    /// <summary>The status of every row: per (person or team default, metric), the latest row on or before the day is in force, later rows are upcoming, earlier ones replaced.</summary>
    public static Dictionary<Guid, RecruiterTargetStatusConstants> Statuses(IEnumerable<(Guid Id, TargetRow Row)> rows, DateOnly today)
    {
        var result = new Dictionary<Guid, RecruiterTargetStatusConstants>();
        foreach (var group in rows.GroupBy(x => (x.Row.UserId, x.Row.Metric)))
        {
            var ordered = group.OrderByDescending(x => x.Row.EffectiveFrom).ToList();
            var inForce = ordered.FirstOrDefault(x => x.Row.EffectiveFrom <= today);
            foreach (var (id, row) in ordered)
            {
                result[id] = row.EffectiveFrom > today
                    ? RecruiterTargetStatusConstants.Upcoming
                    : id == inForce.Id ? RecruiterTargetStatusConstants.InForce : RecruiterTargetStatusConstants.Replaced;
            }
        }

        return result;
    }
}
