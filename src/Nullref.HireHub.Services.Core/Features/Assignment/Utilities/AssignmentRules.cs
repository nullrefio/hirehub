namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>
/// The date rules of an assignment (Chunk 54a), pure so they are testable without a database. Dates are <see cref="DateOnly"/> throughout; "today" is the UTC date, passed in.
///
/// <b>Status is derived on read</b>, never by a job: a stored <see cref="AssignmentStatusConstants.EndedEarly"/> or <see cref="AssignmentStatusConstants.Cancelled"/> wins, otherwise today before the
/// start date is Scheduled, today from the start date to the end date (both included) is Active, and today after the end date is Completed. So an assignment is still Active on its last day
/// and Completed the next day, and Active on its first day.
/// </summary>
public static class AssignmentRules
{
    public static DateOnly TodayUtc() => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>The status to show: the stored one when the assignment was ended early or cancelled, else the one the dates give.</summary>
    public static AssignmentStatusConstants Derive(DateOnly startDate, DateOnly endDate, AssignmentStatusConstants? stored, DateOnly today)
    {
        if (stored is AssignmentStatusConstants.EndedEarly or AssignmentStatusConstants.Cancelled)
            return stored.Value;

        if (today < startDate)
            return AssignmentStatusConstants.Scheduled;

        return today <= endDate ? AssignmentStatusConstants.Active : AssignmentStatusConstants.Completed;
    }

    /// <summary>True once the assignment was ended early or cancelled: it can no longer be edited, extended or ended again.</summary>
    public static bool IsClosed(AssignmentStatusConstants? stored) => stored is AssignmentStatusConstants.EndedEarly or AssignmentStatusConstants.Cancelled;

    /// <summary>Chunk 67a: the one rule for booked GP and heads on billing (Chunk 64a, deviation P2 of the 67 spec). An assignment counts on <paramref name="day"/> only when it was not cancelled and the day is between its start and end dates, both included. An ended-early assignment stops
    /// through its new <c>EndDate</c> (the last day worked); a cancelled one never ran. <c>CancelledAt</c> is when the fall-off was recorded and is never a billing date. The report queries apply the same two tests in SQL (<c>Status != Cancelled</c>, dates overlapping the range) because they cannot call this method.</summary>
    public static bool CountsOn(DateOnly day, DateOnly startDate, DateOnly endDate, AssignmentStatusConstants? stored)
        => stored != AssignmentStatusConstants.Cancelled && day >= startDate && day <= endDate;

    /// <summary>Chunk 67a: a fall-off is an assignment cancelled before it started or ended early (the stored statuses), whoever called it off.</summary>
    public static bool IsFallOff(AssignmentStatusConstants? stored) => IsClosed(stored);

    /// <summary>Chunk 67a: the fall-off happened before the start (Cancelled), as opposed to during the assignment (EndedEarly). Taken from the status, never from <c>CancelledAt</c> against the start date.</summary>
    public static bool FellOffBeforeStart(AssignmentStatusConstants? stored) => stored == AssignmentStatusConstants.Cancelled;

    /// <summary>Scheduled or Active today: the assignments a credential expiry can still hurt (an expiry inside the dates of a Completed, Ended-early or Cancelled one does not matter any more).</summary>
    public static bool IsLive(DateOnly endDate, AssignmentStatusConstants? stored, DateOnly today) => !IsClosed(stored) && endDate >= today;

    /// <summary>The last day worked, inclusive: the start date plus <paramref name="durationWeeks"/> weeks, less one day (13 weeks from Oct 6 end on Jan 4).</summary>
    public static DateOnly EndFromWeeks(DateOnly startDate, int durationWeeks) => startDate.AddDays(durationWeeks * 7 - 1);

    /// <summary>The dates a job gives its assignment: its start date and start plus duration. Null when the job has no start date or no positive duration, because dates are never invented.</summary>
    public static (DateOnly Start, DateOnly End)? FromJob(DateTime? jobStartDate, int? jobDurationWeeks)
    {
        if (jobStartDate is not { } start || jobDurationWeeks is not > 0)
            return null;

        var startDate = DateOnly.FromDateTime(start);
        return (startDate, EndFromWeeks(startDate, jobDurationWeeks.Value));
    }

    /// <summary>The length in days, both ends counted.</summary>
    public static int DurationDays(DateOnly startDate, DateOnly endDate) => endDate.DayNumber - startDate.DayNumber + 1;

    /// <summary>Margin (bill rate minus pay rate) per hour and for the whole assignment. Both are null unless both rates and their period are known. For an hourly period the
    /// per-assignment figure also needs the guaranteed hours; for a weekly one the per-hour figure needs them. It is an estimate from the guaranteed hours, not from hours worked.</summary>
    public static (decimal? PerHour, decimal? PerAssignment) Margin(decimal? payRate, decimal? billRate, AssignmentRatePeriodConstants? period, decimal? hoursPerWeek, DateOnly startDate, DateOnly endDate)
    {
        if (payRate is not { } pay || billRate is not { } bill || period is not { } ratePeriod)
            return (null, null);

        var difference = bill - pay;
        var weeks = DurationDays(startDate, endDate) / 7m;
        var hours = hoursPerWeek is > 0 ? hoursPerWeek : null;

        return ratePeriod switch
        {
            AssignmentRatePeriodConstants.Hourly => (Round(difference), hours is { } h ? Round(difference * h * weeks) : null),
            _ => (hours is { } h2 ? Round(difference / h2) : null, Round(difference * weeks)),
        };
    }

    /// <summary>Chunk 62a: the margin of one week of work at these rates: for an hourly period (bill minus pay) times the guaranteed hours per week (null without hours), for a weekly one bill minus pay. Null unless both rates and the period are known.
    /// It is <see cref="Margin"/> over a one-week window, so the two never disagree.</summary>
    public static decimal? WeeklyMargin(decimal? payRate, decimal? billRate, AssignmentRatePeriodConstants? period, decimal? hoursPerWeek)
    {
        var start = new DateOnly(2000, 1, 1);
        return Margin(payRate, billRate, period, hoursPerWeek, start, start.AddDays(6)).PerAssignment;
    }

    /// <summary>Chunk 62a: what one week of work bills at these rates (hourly: bill rate times guaranteed hours, null without hours; weekly: the bill rate). Null without a bill rate or period.</summary>
    public static decimal? WeeklyBill(decimal? billRate, AssignmentRatePeriodConstants? period, decimal? hoursPerWeek)
    {
        if (billRate is not { } bill || period is not { } ratePeriod)
            return null;

        return ratePeriod == AssignmentRatePeriodConstants.Hourly ? (hoursPerWeek is > 0 ? Round(bill * hoursPerWeek.Value) : null) : Round(bill);
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
