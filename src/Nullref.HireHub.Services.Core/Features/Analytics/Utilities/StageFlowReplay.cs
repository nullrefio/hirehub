namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One real (not skipped) move of a ticket into a stage.</summary>
public readonly record struct StageMove(Guid TicketId, Guid ToStageId, DateTime OccurredAt);

/// <summary>
/// Chunk 52f: the two pure calculations behind the flow reports, kept away from EF so they are easy to test.
///
/// Both work on the <c>TicketStageTransition</c> rows of ONE job, with the synthetic skip rows (<c>WasSkipped</c>) already removed by the
/// caller. A skip row names a stage the ticket jumped over and shares the timestamp of the real move that caused it, so it says nothing
/// about where the ticket actually was; the real move carries the destination.
/// </summary>
public static class StageFlowReplay
{
    /// <summary>The largest range (in days, both ends counted) either report accepts.</summary>
    public const int MaxRangeDays = 180;

    /// <summary>The window of the rolling average of stage durations.</summary>
    public const int RollingWindow = 10;

    /// <summary>Midnight (UTC) at the start of <paramref name="day"/>, with Kind = Utc: Npgsql refuses an Unspecified DateTime as a
    /// <c>timestamp with time zone</c> parameter, which <c>DateOnly.ToDateTime(TimeOnly)</c> alone would produce (found on a real Postgres in 52f).</summary>
    public static DateTime StartOfDayUtc(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    /// <summary>
    /// Replays the moves day by day. Returns, for each day from <paramref name="from"/> to <paramref name="to"/>, how many tickets sit in each of
    /// <paramref name="stageIds"/> (same order) at the END of that day (UTC): the ticket's latest move before the next midnight decides. A ticket
    /// counts from the day of its first move (created mid-range), moves back and forth (A, B, A) simply end up wherever the last move before
    /// the day's end put them, and a ticket whose latest stage is not one of <paramref name="stageIds"/> is not counted anywhere.
    /// <c>TicketCount</c> is the number of distinct tickets that were counted on at least one day.
    /// </summary>
    public static (List<int[]> Days, int TicketCount) Replay(IEnumerable<StageMove> moves, IReadOnlyList<Guid> stageIds, DateOnly from, DateOnly to)
    {
        var index = new Dictionary<Guid, int>();
        for (var i = 0; i < stageIds.Count; i++)
        {
            index[stageIds[i]] = i;
        }

        var dayCount = to.DayNumber - from.DayNumber + 1;
        var days = new List<int[]>(dayCount);
        for (var d = 0; d < dayCount; d++)
        {
            days.Add(new int[stageIds.Count]);
        }

        var ticketCount = 0;
        foreach (var ticketMoves in moves.GroupBy(x => x.TicketId))
        {
            var ordered = ticketMoves.OrderBy(x => x.OccurredAt).ToList();
            var position = -1;
            var counted = false;

            for (var d = 0; d < dayCount; d++)
            {
                var endOfDay = StartOfDayUtc(from.AddDays(d + 1));

                while (position + 1 < ordered.Count && ordered[position + 1].OccurredAt < endOfDay)
                {
                    position++;
                }

                if (position >= 0 && index.TryGetValue(ordered[position].ToStageId, out var stageIndex))
                {
                    days[d][stageIndex]++;
                    counted = true;
                }
            }

            if (counted)
            {
                ticketCount++;
            }
        }

        return (days, ticketCount);
    }

    /// <summary>
    /// One entry per COMPLETED stay in <paramref name="stageId"/>: a real move into the stage, closed by that ticket's next real move. A ticket
    /// still in the stage has an open stay, which is not a duration yet and is left out; a ticket that went A, B, A has two stays in A.
    /// Returned in exit order (oldest first), then by ticket id so equal times still come out in a fixed order.
    /// </summary>
    public static List<(Guid TicketId, DateTime EnteredAt, DateTime ExitedAt)> CompletedStays(IEnumerable<StageMove> moves, Guid stageId)
    {
        var stays = new List<(Guid TicketId, DateTime EnteredAt, DateTime ExitedAt)>();

        foreach (var ticketMoves in moves.GroupBy(x => x.TicketId))
        {
            var ordered = ticketMoves.OrderBy(x => x.OccurredAt).ToList();
            for (var i = 0; i < ordered.Count - 1; i++)
            {
                if (ordered[i].ToStageId == stageId)
                {
                    stays.Add((ticketMoves.Key, ordered[i].OccurredAt, ordered[i + 1].OccurredAt));
                }
            }
        }

        return stays.OrderBy(x => x.ExitedAt).ThenBy(x => x.TicketId).ToList();
    }

    /// <summary>The mean of each value and the <paramref name="window"/> - 1 before it; null while fewer than <paramref name="window"/> values
    /// exist, so the line only starts once it is a real 10-point average.</summary>
    public static List<double?> RollingAverage(IReadOnlyList<double> values, int window = RollingWindow)
    {
        var result = new List<double?>(values.Count);
        double sum = 0;
        for (var i = 0; i < values.Count; i++)
        {
            sum += values[i];
            if (i >= window)
            {
                sum -= values[i - window];
            }

            result.Add(i + 1 >= window ? sum / window : null);
        }

        return result;
    }
}
