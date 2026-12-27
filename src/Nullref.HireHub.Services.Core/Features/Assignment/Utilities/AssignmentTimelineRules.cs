namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>
/// The pure rules of the assignment timeline (Chunk 54b), testable without a database. Dates are <see cref="DateOnly"/> and "today" is the UTC date, passed in.
///
/// <b>Limits.</b> The window is at most <see cref="MaxWindowMonths"/> calendar months long (from + 18 months at the latest); a longer or reversed window is a 422 (<c>window_too_large</c>, <c>invalid_window</c>),
/// not a silent clamp, so the page never claims to show a period it does not. At most <see cref="MaxRows"/> clinicians and <see cref="MaxBars"/> assignments are returned; beyond that the answer says it was truncated.
/// With no window given, it runs from one month before today for <see cref="DefaultWindowMonths"/> months.
/// </summary>
public static class AssignmentTimelineRules
{
    public const int MaxWindowMonths = 18;

    public const int DefaultMonthsBack = 1;

    public const int DefaultWindowMonths = 9;

    public const int MaxRows = 200;

    public const int MaxBars = 1000;

    /// <summary>The most facility names or recruiters listed for the filters.</summary>
    public const int MaxFilterEntries = 100;

    /// <summary>The window to use: both ends given are checked; one end given derives the other (<see cref="DefaultWindowMonths"/> months after <paramref name="from"/>, or before <paramref name="to"/>); none given
    /// gives the default around today. Throws 422 <c>invalid_window</c> when <paramref name="to"/> is before <paramref name="from"/> and 422 <c>window_too_large</c> past <see cref="MaxWindowMonths"/> months.</summary>
    public static (DateOnly From, DateOnly To) ResolveWindow(DateOnly? from, DateOnly? to, DateOnly today)
    {
        DateOnly start;
        DateOnly end;
        if (from is { } f && to is { } t)
        {
            start = f;
            end = t;
        }
        else if (from is { } onlyFrom)
        {
            start = onlyFrom;
            end = onlyFrom.AddMonths(DefaultWindowMonths);
        }
        else if (to is { } onlyTo)
        {
            end = onlyTo;
            start = onlyTo.AddMonths(-DefaultWindowMonths);
        }
        else
        {
            start = today.AddMonths(-DefaultMonthsBack);
            end = start.AddMonths(DefaultWindowMonths);
        }

        if (end < start)
            throw new CodedUnprocessableException("invalid_window", "The end of the window cannot be before its start.");
        if (end > start.AddMonths(MaxWindowMonths))
            throw new CodedUnprocessableException("window_too_large", $"The window can be at most {MaxWindowMonths} months long.");

        return (start, end);
    }

    /// <summary>True when the assignment (both ends inclusive) touches the window (both ends inclusive).</summary>
    public static bool Overlaps(DateOnly startDate, DateOnly endDate, DateOnly windowFrom, DateOnly windowTo) => startDate <= windowTo && endDate >= windowFrom;

    /// <summary>Whole days from <paramref name="markerDate"/> to the last day of the bar (0 on the last day itself).</summary>
    public static int DaysBeforeEnd(DateOnly markerDate, DateOnly endDate) => endDate.DayNumber - markerDate.DayNumber;

    /// <summary>True when a date falls on a day of the assignment, first and last day included.</summary>
    public static bool IsInside(DateOnly date, DateOnly startDate, DateOnly endDate) => date >= startDate && date <= endDate;

    /// <summary>The end date before the first extension: the smallest previous end date of the extensions (they only move forward), or null when there are none.</summary>
    public static DateOnly? OriginalEnd(IEnumerable<DateOnly> previousEndDates)
    {
        DateOnly? original = null;
        foreach (var date in previousEndDates)
            original = original is { } current && current <= date ? current : date;

        return original;
    }

    /// <summary>Credential expiries only matter on a Scheduled or Active bar (the same rule as the expiry radar's OnAssignment); a finished or ended-early one no longer needs protecting.</summary>
    public static bool ShowsCredentialMarkers(AssignmentStatusConstants status) => status is AssignmentStatusConstants.Scheduled or AssignmentStatusConstants.Active;

    /// <summary>A Scheduled bar also shows the job's start date, when it falls on a day of the assignment.</summary>
    public static bool ShowsJobStart(AssignmentStatusConstants status, DateOnly? jobStart, DateOnly startDate, DateOnly endDate)
        => status == AssignmentStatusConstants.Scheduled && jobStart is { } date && IsInside(date, startDate, endDate);

    /// <summary>The first day of the extension tail: the day after <paramref name="originalEnd"/>, or null when there is no tail (never extended, or ended early before the original end).</summary>
    public static DateOnly? TailStart(DateOnly? originalEnd, DateOnly endDate) => originalEnd is { } original && original < endDate ? original.AddDays(1) : null;
}
