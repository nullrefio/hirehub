using System.Globalization;
using System.Text;
using Nullref.HireHub.Services.Core.Features.Chat.Utilities;
using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using Nullref.HireHub.Services.Core.Features.Queue.Models;

namespace Nullref.HireHub.Services.Core.Features.ScheduledDigest.Utilities;

/// <summary>One label and value of a digest ("Submittals" / "7 this week, target 10").</summary>
public sealed record DigestLine(string Label, string Value);

/// <summary>A titled group of lines: one digest section.</summary>
public sealed record DigestBlock(DigestSectionConstants Section, string Heading, IReadOnlyList<DigestLine> Lines);

/// <summary>What a digest says, before it is shaped for e-mail or chat. Counts, targets and (e-mail only) the owner's spread: never a candidate name, a rate of a person, a note or anything demographic.</summary>
public sealed record DigestContent(DateOnly WeekStartsOn, IReadOnlyList<DigestBlock> Blocks);

/// <summary>
/// The pure half of the weekly digest (Chunk 63d, AGENCY-WORKFLOW-PLAN.md): which week slot a digest is due for, how a schedule is checked, and how the numbers are worded for an e-mail and for a Slack / Teams post.
/// <list type="bullet">
/// <item><b>Slot.</b> A digest is due on <c>DayOfWeek</c> at <c>Hour</c> o'clock in its own time zone. The slot is the latest such instant at or before now; it is sent once (<c>LastSlotStartUtc</c>), only when it is not older than
/// <see cref="CatchUpWindow"/> (a restart or a deploy that missed the tick still sends it, a week-old one is never sent late). Saving a digest marks the current slot as passed, so one made on Wednesday does not send Monday's.</item>
/// <item><b>Wording.</b> Plain words and numbers, the same lines in the e-mail and the post. Nothing relies on colour. The chat post carries at most eight fields, so the queue counts share one field.</item>
/// </list>
/// </summary>
public static class ScheduledDigestRules
{
    /// <summary>How long after its slot a digest may still be sent (the loop ticks every few minutes; this only covers downtime).</summary>
    public static readonly TimeSpan CatchUpWindow = TimeSpan.FromHours(12);

    /// <summary>The most digests one user may keep.</summary>
    public const int MaxPerUser = 10;

    public static IEnumerable<ValidationResult> CheckSchedule(int dayOfWeek, int hour, string? timeZone, DigestChannelConstants channel, Guid? chatChannelId, IReadOnlyCollection<DigestSectionConstants> sections)
    {
        if (dayOfWeek is < 0 or > 6)
            yield return new ValidationResult("Pick a day of the week.", ["DayOfWeek"]);

        if (hour is < 0 or > 23)
            yield return new ValidationResult("The hour must be between 0 and 23.", ["Hour"]);

        if (!IsKnownZone(timeZone))
            yield return new ValidationResult("That time zone is not known.", ["TimeZone"]);

        if (!Enum.IsDefined(channel))
            yield return new ValidationResult("Pick e-mail or a chat channel.", ["Channel"]);
        else if (channel == DigestChannelConstants.Chat && chatChannelId == null)
            yield return new ValidationResult("Pick the chat channel.", ["ChatChannelId"]);

        if (sections.Count == 0)
            yield return new ValidationResult("Pick at least one section.", ["Sections"]);
        else if (sections.Any(x => !Enum.IsDefined(x)))
            yield return new ValidationResult("Sections contains an unknown section.", ["Sections"]);
        else if (sections.Distinct().Count() != sections.Count)
            yield return new ValidationResult("A section can be picked once.", ["Sections"]);
        else if (channel == DigestChannelConstants.Chat && (sections.Contains(DigestSectionConstants.Spread) || sections.Contains(DigestSectionConstants.BookedGp)))
            yield return new ValidationResult("Money (the spread and the GP booked) is only sent by e-mail, never to a chat channel.", ["Sections"]);
    }

    /// <summary>"UTC", or an id the server knows. A blank id is not known (the page always sends one).</summary>
    public static bool IsKnownZone(string? timeZone)
    {
        if (string.IsNullOrWhiteSpace(timeZone))
            return false;
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(timeZone.Trim());
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }

    /// <summary>The start (UTC) of the latest slot at or before <paramref name="nowUtc"/>: the most recent <paramref name="day"/> at <paramref name="hour"/>:00 on the zone's own clock (a time the clocks skip is taken an hour later).</summary>
    public static DateTime CurrentSlotStartUtc(DayOfWeek day, int hour, TimeZoneInfo zone, DateTime nowUtc)
    {
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone);
        var back = ((int)localNow.DayOfWeek - (int)day + 7) % 7;
        var candidate = DateTime.SpecifyKind(localNow.Date.AddDays(-back).AddHours(hour), DateTimeKind.Unspecified);
        if (ToUtc(candidate, zone) > nowUtc)
            candidate = candidate.AddDays(-7);
        return ToUtc(candidate, zone);
    }

    /// <summary>The slot after <paramref name="slotStartUtc"/>, a week later on the zone's own clock.</summary>
    public static DateTime NextSlotStartUtc(DayOfWeek day, int hour, TimeZoneInfo zone, DateTime slotStartUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(slotStartUtc, DateTimeKind.Utc), zone);
        return ToUtc(DateTime.SpecifyKind(local.Date.AddDays(7).AddHours(hour), DateTimeKind.Unspecified), zone);
    }

    private static DateTime ToUtc(DateTime unspecifiedLocal, TimeZoneInfo zone)
    {
        if (zone.IsInvalidTime(unspecifiedLocal))
            unspecifiedLocal = unspecifiedLocal.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(unspecifiedLocal, zone);
    }

    /// <summary>The slot a digest is due for now, or null: not yet sent, not older than the catch-up window. (A new or changed digest starts with the current slot already marked passed, so it never sends a slot from before it existed.)</summary>
    public static DateTime? DueSlot(DayOfWeek day, int hour, TimeZoneInfo zone, DateTime nowUtc, DateTime? lastSlotStartUtc)
    {
        var slot = CurrentSlotStartUtc(day, hour, zone, nowUtc);
        if (lastSlotStartUtc is { } last && slot <= last)
            return null;
        if (nowUtc - slot > CatchUpWindow)
            return null;
        return slot;
    }

    /// <summary>When the next scheduled send happens: the pending slot when one is due right now, else the following one.</summary>
    public static DateTime NextSendUtc(DayOfWeek day, int hour, TimeZoneInfo zone, DateTime nowUtc, DateTime? lastSlotStartUtc)
    {
        if (DueSlot(day, hour, zone, nowUtc, lastSlotStartUtc) is { } due)
            return due;

        var current = CurrentSlotStartUtc(day, hour, zone, nowUtc);
        var next = NextSlotStartUtc(day, hour, zone, current);
        // One that already sent (or passed) the latest slot waits for the next one.
        return next > nowUtc ? next : NextSlotStartUtc(day, hour, zone, next);
    }

    // ---------- wording ----------

    public static string MetricLabel(DeskMetricConstants metric) => metric switch
    {
        DeskMetricConstants.Submittals => "Submittals",
        DeskMetricConstants.Interviews => "Interviews",
        DeskMetricConstants.Offers => "Offers",
        DeskMetricConstants.Starts => "Starts",
        _ => metric.ToString(),
    };

    public static string QueueLabel(QueueKindConstants kind) => kind switch
    {
        QueueKindConstants.NotContacted => "Not contacted",
        QueueKindConstants.AwaitingClient => "Awaiting client",
        QueueKindConstants.PastTarget => "Past target",
        QueueKindConstants.InterviewsNotScheduled => "Interviews not scheduled",
        QueueKindConstants.FeedbackOwed => "Feedback owed",
        QueueKindConstants.CredentialsExpiring => "Credentials expiring",
        QueueKindConstants.EndingSoon => "Ending soon",
        QueueKindConstants.ClearToStart => "Not clear to start",
        _ => kind.ToString(),
    };

    public static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Money(decimal value) => (value < 0 ? "-$" : "$") + Math.Abs(value).ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>The "My desk" section: this week so far, the target when there is one and last week at the same point.</summary>
    public static DigestBlock DeskBlock(DeskModel desk)
    {
        var lines = new List<DigestLine>();
        foreach (var metric in desk.Metrics)
        {
            var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{metric.ThisWeek} this week"));
            if (metric.Target is { } target && target > 0)
            {
                var whose = metric.TargetIsPersonal ? "your target" : "team target";
                text.Append(CultureInfo.InvariantCulture, $" ({whose} {Number(target)}, {Percent(metric.ThisWeek, target)}% of it)");
            }

            text.Append(CultureInfo.InvariantCulture, $"; {metric.LastWeekToDate} at this point last week");
            lines.Add(new DigestLine(MetricLabel(metric.Metric), text.ToString()));
        }

        return new DigestBlock(DigestSectionConstants.Desk, "My desk", lines);
    }

    private static int Percent(decimal actual, decimal target) => target <= 0 ? 0 : (int)Math.Round(actual * 100 / target, MidpointRounding.AwayFromZero);

    /// <summary>The queue section: one line per queue the owner may work, in the order the Queues page shows them. The heading says whose tickets are counted: "Team queue counts" (everyone's, the default) or "Your queue counts" (Mine).</summary>
    public static DigestBlock QueuesBlock(QueueCountsModel counts)
        => new(DigestSectionConstants.Queues, counts.Mine ? "Your queue counts" : "Team queue counts", counts.Items.Select(x => new DigestLine(QueueLabel(x.Kind), x.Count.ToString(CultureInfo.InvariantCulture))).ToList());

    /// <summary>The "Spread" section. Only built for an owner who holds View Rates and View Analytics, and only ever e-mailed.</summary>
    public static DigestBlock SpreadBlock(DeskSpreadModel spread)
    {
        var mine = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{Money(spread.MySpread)} across {spread.MyAssignmentCount} assignment{(spread.MyAssignmentCount == 1 ? string.Empty : "s")}"));
        if (spread.Target is { } target && target > 0)
            mine.Append(CultureInfo.InvariantCulture, $" ({(spread.TargetIsPersonal ? "your target" : "team target")} {Money(target)})");
        if (spread.MyThinCount > 0)
            mine.Append(CultureInfo.InvariantCulture, $"; {spread.MyThinCount} thin");

        var lines = new List<DigestLine> { new("My spread this week", mine.ToString()) };
        if (spread.TeamSpread is { } team)
            lines.Add(new DigestLine("The agency's spread this week", Money(team)));

        return new DigestBlock(DigestSectionConstants.Spread, "Spread", lines);
    }

    /// <summary>The "GP booked" section (Chunk 64a). Built from the desk tile for an owner who holds View Rates and View Analytics, and only ever e-mailed.</summary>
    public static DigestBlock BookedGpBlock(DeskBookedGpModel booked)
    {
        var mine = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{Money(booked.MyContracted)} across {booked.MyAssignmentCount} assignment{(booked.MyAssignmentCount == 1 ? string.Empty : "s")}"));
        if (booked.MyEndingCount > 0)
            mine.Append(CultureInfo.InvariantCulture, $"; {Money(booked.MyUpside)} more if the {booked.MyEndingCount} ending {(booked.MyEndingCount == 1 ? "is" : "are")} extended");

        var lines = new List<DigestLine> { new("Booked, my assignments", mine.ToString()) };
        if (booked.TeamContracted is { } team)
        {
            var agency = new StringBuilder(Money(team));
            if (booked.TeamUpside is { } upside)
                agency.Append(CultureInfo.InvariantCulture, $"; {Money(upside)} more if the ones ending are extended");
            if (booked.TeamExpected is { } expected)
                agency.Append(CultureInfo.InvariantCulture, $"; expected {Money(expected)}");
            lines.Add(new DigestLine("Booked, the agency", agency.ToString()));
        }

        return new DigestBlock(DigestSectionConstants.BookedGp, $"GP booked, next {booked.Weeks} weeks", lines);
    }

    public static string Subject(DateOnly weekStartsOn) => $"Your HireHub digest for the week of {weekStartsOn.ToString("MMMM d", CultureInfo.InvariantCulture)}";

    /// <summary>The e-mail: a greeting, each section as a heading and indented label/value lines, and a link to the desk. Staff e-mail, so the body is code and not a tenant template.</summary>
    public static string EmailBody(string firstName, DigestContent content, string? deskLink)
    {
        var lines = new List<string>
        {
            $"Hello {firstName},",
            string.Empty,
            $"Here are your numbers for the week of {content.WeekStartsOn.ToString("MMMM d", CultureInfo.InvariantCulture)}.",
        };

        foreach (var block in content.Blocks)
        {
            lines.Add(string.Empty);
            lines.Add(block.Heading);
            if (block.Lines.Count == 0)
                lines.Add("  Nothing to show.");
            foreach (var line in block.Lines)
                lines.Add($"  {line.Label}: {line.Value}");
        }

        lines.Add(string.Empty);
        lines.Add(deskLink == null ? "Open HireHub for the detail." : $"Open your desk: {deskLink}");
        lines.Add("You get this because you scheduled it under your profile settings; change or stop it there.");
        return string.Join("\n", lines);
    }

    /// <summary>The Slack / Teams post: the title names the owner, desk lines become fields, the queue counts share one field. The spread is never part of a post (the section is dropped before this is called, and ignored here).</summary>
    public static ChatMessage ChatMessageFor(string ownerName, DigestContent content, string? deskLink)
    {
        var fields = new List<ChatField>();
        foreach (var block in content.Blocks)
        {
            switch (block.Section)
            {
                case DigestSectionConstants.Desk:
                    fields.AddRange(block.Lines.Select(x => new ChatField(x.Label, x.Value)));
                    break;
                case DigestSectionConstants.Queues:
                    fields.Add(new ChatField(block.Heading, block.Lines.Count == 0 ? "Nothing to show" : string.Join(", ", block.Lines.Select(x => $"{x.Label} {x.Value}"))));
                    break;
            }
        }

        return new ChatMessage($"Weekly digest: {ownerName}", fields, deskLink, $"Week of {content.WeekStartsOn.ToString("MMMM d", CultureInfo.InvariantCulture)}");
    }
}
