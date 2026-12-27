using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>The three facts of an opening the flow chart needs. <see cref="Filled"/> is <c>FilledByTicketId != null</c>.</summary>
public readonly record struct FlowOpening(DateTime? OpenedAt, DateTime? ClosedAt, bool Filled);

/// <summary>
/// The rules of the openings-flow chart (Chunk 55d), pure so they are testable without a database.
///
/// <b>Open.</b> An opening is open from <c>OpenedAt</c> (set when it is approved; an opening that was never approved has none and is ignored) until <c>ClosedAt</c>. A fill sets <c>ClosedAt</c> to the hire time and
/// <c>FilledByTicketId</c> in the same save, so "filled" is a close with a ticket and "closed unfilled" is a close without one.
/// <b>Reopened.</b> An opening keeps a single <c>OpenedAt</c> and a single <c>ClosedAt</c>. If it is opened again after a close, <c>OpenedAt</c> is later than <c>ClosedAt</c>; that close is stale. It is treated as open from its
/// latest <c>OpenedAt</c>, counted once as opened (in that week), its stale close and fill are NOT counted, and it is reported in <c>ReopenedCount</c>. The earlier open and close are not recorded anywhere, so they cannot be shown.
/// <b>Weeks.</b> Monday to Sunday in UTC, like the other weekly analytics. The range is widened back to the Monday of its first day; the last week is the one containing the last day (and is flagged partial while it is still running).
/// <b>Backlog.</b> Openings open at the end of the week: the starting backlog plus everything opened minus everything closed (filled or not) up to then.
/// <b>Age (Chunk 63b).</b> The mean age of the openings open at the end of each week: for every opening still open at that moment (the same test as the backlog), the days from its latest <c>OpenedAt</c> to the end of the week (to now for the
/// week still running), averaged and rounded to one decimal; null for a week with nothing open. A reopened opening ages from its latest open. The gap (opened minus filled) is the difference of two columns, so the model does not repeat it.
/// </summary>
public static class OpeningsFlowRules
{
    public const int MaxRangeDays = 366;
    public const int DefaultWeeks = 26;

    public static DateOnly MondayOf(DateOnly day)
    {
        var diff = ((int)day.DayOfWeek + 6) % 7;
        return day.AddDays(-diff);
    }

    /// <summary>True when the opening was closed and then opened again: a close stamped before its latest open.</summary>
    public static bool IsReopened(FlowOpening opening)
        => opening.OpenedAt != null && opening.ClosedAt != null && opening.ClosedAt < opening.OpenedAt;

    /// <summary>The close that counts: null when the opening is still open (also when it was reopened).</summary>
    public static DateTime? EffectiveClose(FlowOpening opening)
        => opening.OpenedAt != null && opening.ClosedAt != null && opening.ClosedAt >= opening.OpenedAt ? opening.ClosedAt : null;

    /// <summary>Open now: approved and not closed (or reopened after a close).</summary>
    public static bool IsOpen(FlowOpening opening) => opening.OpenedAt != null && EffectiveClose(opening) == null;

    public static OpeningsFlowReportModel Build(IEnumerable<FlowOpening> openings, DateOnly from, DateOnly to, DateTime now)
    {
        var firstWeek = MondayOf(from);
        var weekCount = (MondayOf(to).DayNumber - firstWeek.DayNumber) / 7 + 1;
        var rangeStart = firstWeek.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rangeEnd = rangeStart.AddDays(7 * weekCount);

        var opened = new int[weekCount];
        var filled = new int[weekCount];
        var closedUnfilled = new int[weekCount];
        var startingBacklog = 0;
        var reopened = 0;
        var ageSum = new double[weekCount];
        var ageCount = new int[weekCount];
        var nowUtc = DateTime.SpecifyKind(now, DateTimeKind.Utc);

        int? WeekOf(DateTime at)
        {
            var utc = DateTime.SpecifyKind(at, DateTimeKind.Utc);
            return utc < rangeStart || utc >= rangeEnd ? null : (int)Math.Floor((utc - rangeStart).TotalDays / 7);
        }

        foreach (var opening in openings)
        {
            if (opening.OpenedAt is not { } openedAt)
            {
                continue;
            }

            var openedWeek = WeekOf(openedAt);
            var close = EffectiveClose(opening);
            var closeWeek = close is { } c ? WeekOf(c) : null;
            var openedBeforeRange = DateTime.SpecifyKind(openedAt, DateTimeKind.Utc) < rangeStart;

            if (openedWeek is { } ow)
            {
                opened[ow]++;
                if (IsReopened(opening))
                {
                    reopened++;
                }
            }

            if (openedBeforeRange && (close == null || DateTime.SpecifyKind(close.Value, DateTimeKind.Utc) >= rangeStart))
            {
                startingBacklog++;
            }

            // Chunk 63b: the age of this opening at the end of every week it is still open.
            var openedUtc = DateTime.SpecifyKind(openedAt, DateTimeKind.Utc);
            var closedUtc = close is { } closed ? DateTime.SpecifyKind(closed, DateTimeKind.Utc) : (DateTime?)null;
            for (var i = 0; i < weekCount; i++)
            {
                var weekEnd = rangeStart.AddDays(7 * (i + 1));
                if (openedUtc >= weekEnd)
                {
                    continue;
                }

                if (closedUtc is { } at && at < weekEnd)
                {
                    break;
                }

                var reference = weekEnd < nowUtc ? weekEnd : nowUtc;
                ageSum[i] += Math.Max(0, (reference - openedUtc).TotalDays);
                ageCount[i]++;
            }

            if (closeWeek is { } cw)
            {
                if (opening.Filled)
                {
                    filled[cw]++;
                }
                else
                {
                    closedUnfilled[cw]++;
                }
            }
        }

        var weeks = new List<OpeningsFlowWeekModel>(weekCount);
        var backlog = startingBacklog;
        for (var i = 0; i < weekCount; i++)
        {
            backlog += opened[i] - filled[i] - closedUnfilled[i];
            var start = rangeStart.AddDays(7 * i);
            weeks.Add(new OpeningsFlowWeekModel
            {
                WeekStart = DateOnly.FromDateTime(start),
                OpenedCount = opened[i],
                FilledCount = filled[i],
                ClosedUnfilledCount = closedUnfilled[i],
                OpenBacklog = backlog,
                IsPartial = start.AddDays(7) > now,
                MeanOpenAgeDays = ageCount[i] == 0 ? null : Math.Round(ageSum[i] / ageCount[i], 1),
            });
        }

        return new OpeningsFlowReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = firstWeek,
            To = to,
            StartingBacklog = startingBacklog,
            TotalOpened = opened.Sum(),
            TotalFilled = filled.Sum(),
            TotalClosedUnfilled = closedUnfilled.Sum(),
            ReopenedCount = reopened,
            Weeks = weeks,
        };
    }
}
