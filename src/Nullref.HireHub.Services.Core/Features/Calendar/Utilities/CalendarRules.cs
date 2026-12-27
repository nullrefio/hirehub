using Nullref.HireHub.Services.Core.Features.Calendar.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Calendar.Utilities;

/// <summary>
/// The pure half of the Calendar (Chunk 61, AGENCY-WORKFLOW-PLAN.md): the window limit, the time zone arithmetic, the type filter and the titles.
/// <list type="bullet">
/// <item>The window is <c>from</c> to <c>to</c>, both days included, in the caller's time zone, at most <see cref="MaxRangeDays"/> days (a month grid is 42): longer or reversed is a 422 (<c>range_too_large</c>, <c>invalid_range</c>).</item>
/// <item>Interviews and submittals are instants, so they are selected by the UTC span of those local days; assignments and credential expiries are dates, selected by the dates themselves.</item>
/// <item><c>types</c> is a comma-separated list of kind names or numbers; none means every kind; an unknown name is a 422 <c>invalid_types</c>.</item>
/// </list>
/// </summary>
public static class CalendarRules
{
    /// <summary>The longest window, in days (both ends included).</summary>
    public const int MaxRangeDays = 62;

    /// <summary>The most events one source adds to an answer; above it the answer says it was truncated.</summary>
    public const int MaxEventsPerSource = 2000;

    /// <summary>The most candidates the Unscheduled panel lists.</summary>
    public const int MaxUnscheduled = 200;

    public static readonly CalendarEventKindConstants[] AllKinds = Enum.GetValues<CalendarEventKindConstants>();

    /// <summary>Checks the window and returns it with the UTC span of its days (<c>EndUtc</c> exclusive).</summary>
    public static CalendarWindow ResolveWindow(DateOnly from, DateOnly to, string? timeZone)
    {
        if (to < from)
            throw new CodedUnprocessableException("invalid_range", "The end of the range cannot be before its start.");
        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
            throw new CodedUnprocessableException("range_too_large", $"The range can be at most {MaxRangeDays} days long.");

        var zone = DeskRules.ResolveZone(timeZone);
        return new CalendarWindow(from, to, DeskRules.LocalMidnightUtc(from, zone), DeskRules.LocalMidnightUtc(to.AddDays(1), zone), zone);
    }

    /// <summary>The kinds asked for: every kind when <paramref name="types"/> is blank, else the distinct listed ones in enum order. Names are case-insensitive; a number must be a defined value.</summary>
    public static List<CalendarEventKindConstants> ParseTypes(string? types)
    {
        if (string.IsNullOrWhiteSpace(types))
            return [.. AllKinds];

        var wanted = new HashSet<CalendarEventKindConstants>();
        foreach (var part in types.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<CalendarEventKindConstants>(part, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
                throw new CodedUnprocessableException("invalid_types", $"'{part}' is not an event type.");
            wanted.Add(kind);
        }

        return AllKinds.Where(wanted.Contains).ToList();
    }

    /// <summary>A date as the all-day event carries it: that date at 00:00 UTC.</summary>
    public static DateTime DayStartUtc(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    public static string InterviewTitle(string candidate, string job) => $"Interview: {candidate}, {job}";

    public static string OfferedTimeTitle(string candidate, string job) => $"Times offered to {candidate}, {job}";

    public static string AssignmentStartTitle(string candidate, string place) => $"Starts: {candidate} at {place}";

    public static string AssignmentEndTitle(string candidate, string place) => $"Ends: {candidate} at {place}";

    public static string CredentialTitle(string candidate, string credential, bool expired) => expired ? $"{credential} expired: {candidate}" : $"{credential} expires: {candidate}";

    public static string SubmittalTitle(string candidate, string job, string? contact)
        => string.IsNullOrWhiteSpace(contact) ? $"Sent to client: {candidate}, {job}" : $"Sent to {contact.Trim()}: {candidate}, {job}";

    /// <summary>The order of a day's events: start, kind, title, then ticket and assignment so two calls never differ.</summary>
    public static List<CalendarEventModel> Sort(IEnumerable<CalendarEventModel> events)
        => events.OrderBy(x => x.Start).ThenBy(x => (int)x.Kind).ThenBy(x => x.Title, StringComparer.Ordinal).ThenBy(x => x.TicketId).ThenBy(x => x.AssignmentId).ToList();

    /// <summary>"First Last", trimmed.</summary>
    public static string PersonName(string? first, string? last) => $"{first} {last}".Trim();
}

/// <summary>A resolved window: the days, the UTC span of those days (end exclusive) and the zone they were counted in.</summary>
public sealed record CalendarWindow(DateOnly From, DateOnly To, DateTime StartUtc, DateTime EndUtc, TimeZoneInfo Zone);
