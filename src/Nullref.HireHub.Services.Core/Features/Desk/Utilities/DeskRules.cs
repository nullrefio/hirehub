using Nullref.HireHub.Services.Core.Features.Desk.Models;

namespace Nullref.HireHub.Services.Core.Features.Desk.Utilities;

/// <summary>One week of the desk: Monday to Sunday in the caller's time zone, as the UTC instants the transitions are compared with (<see cref="EndUtc"/> is exclusive).</summary>
public sealed record DeskWeek(DateOnly StartsOn, DateTime StartUtc, DateTime EndUtc);

/// <summary>
/// The rules of the My Desk page (Chunk 55a), pure so they are testable without a database.
///
/// <b>The milestone mapping.</b> Pipelines are tenant-defined, so the four numbers are mapped onto milestones:
/// <list type="bullet">
/// <item><b>Submittals</b> (Chunk 58a) = the first entry of an application into a <see cref="StageMilestoneConstants.ClientSubmitted"/> ("Submitted to client") stage <b>when the application's pipeline has one</b>.
/// A pipeline without one keeps the old approximation (Chunks 55a/55b): the first entry into any stage past screening, Assessment, Interview, Onsite, Offer or Hired (Sourced, Applied, ApplicationReview and Screen are before the
/// submit; Archived is the end of the pipeline, not a step in it). In the healthcare pipeline that approximation is the credential check, which is why ratios came out near 100% before the milestone existed. The two rules never mix
/// for one application: which applies is decided by the pipeline of the stage entered. <see cref="StepReached"/> is the one query shape both the desk and the leaderboard use.</item>
/// <item><b>Interviews</b> = Interview or Onsite.</item>
/// <item><b>Offers</b> = Offer.</item>
/// <item><b>Starts</b> = Hired, the stage that records the placement (and creates the assignment, Chunk 54a). It is the day the candidate was placed, not the first day on the job; the assignment's start date is not used,
/// so a start in the future is already counted.</item>
/// </list>
///
/// <b>First entry only.</b> Per application (ticket) and per number, only the earliest transition into a mapped milestone counts, so moving back and forth, or re-entering the stage, never counts twice. Synthetic rows
/// written for stages a move jumped over (<c>WasSkipped</c>) are ignored: a candidate who was moved straight to Offer did not have the interview in between. One person with two applications counts twice (one per application).
///
/// <b>Weeks</b> run Monday to Sunday in the time zone the page sends (UTC when none), twelve of them with the current one last. "Vs last week" compares the week so far with last week up to the same point in the week.
/// </summary>
public static class DeskRules
{
    public const int WeekCount = 12;

    /// <summary>The look-ahead of the Expiring credentials tile.</summary>
    public const int CredentialDays = 30;

    /// <summary>The look-ahead of the ending-soon to-do lines (the same default as the ending-soon queue).</summary>
    public const int EndingSoonDays = 28;

    /// <summary>The milestones each number counts. For Submittals these are the old approximation, used only for a pipeline that has no ClientSubmitted stage (see <see cref="StepReached"/>).</summary>
    public static StageMilestoneConstants[] Milestones(DeskMetricConstants metric) => metric switch
    {
        DeskMetricConstants.Submittals =>
        [
            StageMilestoneConstants.Assessment, StageMilestoneConstants.Interview, StageMilestoneConstants.Onsite,
            StageMilestoneConstants.Offer, StageMilestoneConstants.Hired,
        ],
        DeskMetricConstants.Interviews => [StageMilestoneConstants.Interview, StageMilestoneConstants.Onsite],
        DeskMetricConstants.Offers => [StageMilestoneConstants.Offer],
        DeskMetricConstants.Starts => [StageMilestoneConstants.Hired],
        _ => [],
    };

    /// <summary>The non-skipped transitions that count as reaching <paramref name="metric"/>: into one of its milestones, and for Submittals into a ClientSubmitted stage, or into an approximation milestone of a pipeline that has no
    /// ClientSubmitted stage. Callers narrow it to their tickets and take the earliest per ticket ("first entry only"). One query however many pipelines there are.</summary>
    public static IQueryable<TenantDataContext.Entity.TicketStageTransition> StepReached(
        IQueryable<TenantDataContext.Entity.TicketStageTransition> transitions, IQueryable<TenantDataContext.Entity.PipelineStage> stages, DeskMetricConstants metric)
    {
        var milestones = Milestones(metric);
        if (metric != DeskMetricConstants.Submittals)
            return transitions.Where(x => !x.WasSkipped && milestones.Contains(x.ToStage!.Milestone));

        return transitions.Where(x => !x.WasSkipped
            && (x.ToStage!.Milestone == StageMilestoneConstants.ClientSubmitted
                || (milestones.Contains(x.ToStage.Milestone)
                    && !stages.Any(s => s.PipelineId == x.ToStage.PipelineId && s.Milestone == StageMilestoneConstants.ClientSubmitted))));
    }

    /// <summary>The numbers in display order.</summary>
    public static readonly DeskMetricConstants[] Metrics =
        [DeskMetricConstants.Submittals, DeskMetricConstants.Interviews, DeskMetricConstants.Offers, DeskMetricConstants.Starts];

    /// <summary>The caller's time zone by IANA (or Windows) id; unknown, blank or invalid means UTC.</summary>
    public static TimeZoneInfo ResolveZone(string? timeZone)
    {
        if (string.IsNullOrWhiteSpace(timeZone))
            return TimeZoneInfo.Utc;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZone.Trim());
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>The calendar date it is for the caller.</summary>
    public static DateOnly LocalToday(DateTime nowUtc, TimeZoneInfo zone)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone));

    /// <summary>The Monday of the week that contains <paramref name="day"/>.</summary>
    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The UTC instant of local midnight at the start of <paramref name="day"/>. The offset is read at that midnight itself, so a day with a daylight-saving change still starts at midnight (same method as the mobile Today feed).</summary>
    public static DateTime LocalMidnightUtc(DateOnly day, TimeZoneInfo zone)
    {
        var local = DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).UtcDateTime;
    }

    /// <summary>The twelve weeks ending with the current one, oldest first.</summary>
    public static List<DeskWeek> BuildWeeks(DateTime nowUtc, TimeZoneInfo zone)
    {
        var currentMonday = MondayOf(LocalToday(nowUtc, zone));
        var weeks = new List<DeskWeek>(WeekCount);
        for (var i = WeekCount - 1; i >= 0; i--)
        {
            var monday = currentMonday.AddDays(-7 * i);
            weeks.Add(new DeskWeek(monday, LocalMidnightUtc(monday, zone), LocalMidnightUtc(monday.AddDays(7), zone)));
        }

        return weeks;
    }

    /// <summary>The index of the week a moment falls in (start inclusive, end exclusive); -1 when it is before the first week or after the current one.</summary>
    public static int WeekIndex(DateTime atUtc, IReadOnlyList<DeskWeek> weeks)
    {
        for (var i = 0; i < weeks.Count; i++)
        {
            if (atUtc >= weeks[i].StartUtc && atUtc < weeks[i].EndUtc)
                return i;
        }

        return -1;
    }

    /// <summary>Builds one number from the moments its applications first reached the point (each application once).</summary>
    public static DeskMetricModel BuildMetric(DeskMetricConstants metric, IReadOnlyCollection<DateTime> firstEntries, IReadOnlyList<DeskWeek> weeks, DateTime nowUtc)
    {
        var counts = new int[weeks.Count];
        foreach (var at in firstEntries)
        {
            var index = WeekIndex(at, weeks);
            if (index >= 0)
                counts[index]++;
        }

        var current = weeks.Count - 1;
        var previous = current - 1;

        // The current week so far against the previous week up to the same elapsed time (a full week would always look like a drop on a Monday).
        var elapsed = nowUtc - weeks[current].StartUtc;
        var sameElapsed = weeks[previous].StartUtc + elapsed;
        var lastToDate = firstEntries.Count(at => at >= weeks[previous].StartUtc && at <= sameElapsed);

        return new DeskMetricModel
        {
            Metric = metric,
            ThisWeek = counts[current],
            LastWeek = counts[previous],
            LastWeekToDate = lastToDate,
            Trend = TrendOf(counts[current], lastToDate),
            Weeks = weeks.Select((w, i) => new DeskWeekCountModel { StartsOn = w.StartsOn, Count = counts[i], IsCurrentWeek = i == current }).ToList(),
        };
    }

    public static DeskTrendConstants TrendOf(int thisWeek, int lastWeekToDate)
        => thisWeek > lastWeekToDate ? DeskTrendConstants.Up : thisWeek < lastWeekToDate ? DeskTrendConstants.Down : DeskTrendConstants.Level;
}
