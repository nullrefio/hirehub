namespace Nullref.HireHub.Services.Core.Features.Calendar.Models;

/// <summary>
/// One entry on the Calendar (Chunk 61). Timed events (interviews, offered times, submittals) are UTC instants; <see cref="IsAllDay"/> events (assignment start and end, credential expiry) are a calendar date, carried as that date at 00:00 UTC, and the page must
/// place them on the same date, not convert them to its own time zone. <see cref="Title"/> is one plain sentence fragment naming the candidate and what is happening. No rate, document, number or file is ever in an event. Response-only.
/// </summary>
public class CalendarEventModel : IModel
{
    [Required]
    public CalendarEventKindConstants Kind { get; set; }

    [Required]
    public DateTime Start { get; set; }

    /// <summary>The end of a timed event (interview, offered time); null for a point in time or an all-day event.</summary>
    public DateTime? End { get; set; }

    /// <summary>True when only the date of <see cref="Start"/> means anything (the UTC date).</summary>
    [Required]
    public bool IsAllDay { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    /// <summary>The application the event is about, when it has one (always set for interviews, offered times, submittals and assignments).</summary>
    public Guid? TicketId { get; set; }

    public Guid? AssignmentId { get; set; }

    public Guid? CandidateId { get; set; }
}

/// <summary>Response of <c>GET calendar</c> (Chunk 61): the events of the window in start order. <see cref="Truncated"/> is true when a source had more than <c>CalendarRules.MaxEventsPerSource</c> events and some were left out. Response-only.</summary>
public class CalendarModel : IModel
{
    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>True when the events are limited to the caller's own tickets (and the interviews they are on).</summary>
    [Required]
    public bool Mine { get; set; }

    [Required]
    public bool Truncated { get; set; }

    /// <summary>The kinds that were asked for and that this caller may see, in enum order. A kind the caller cannot see (assignments and credential expiries need ViewCandidates tenant-wide) is not listed, so the page can hide its toggle.</summary>
    [Required]
    public List<CalendarEventKindConstants> Kinds { get; set; } = [];

    [Required]
    public List<CalendarEventModel> Events { get; set; } = [];
}

/// <summary>One candidate in an interview stage with nothing booked, for the Calendar's Unscheduled panel (Chunk 61): the 60b "Interviews not scheduled" rule. Response-only.</summary>
public class UnscheduledInterviewModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public string StageName { get; set; } = string.Empty;

    /// <summary>When the ticket entered its stage.</summary>
    [Required]
    public DateTime Since { get; set; }

    /// <summary>The stage clock's due moment (60a); null for a stage with no target.</summary>
    public DateTime? DueAt { get; set; }

    [Required]
    public string Detail { get; set; } = string.Empty;
}

/// <summary>Response of <c>GET calendar/unscheduled</c> (Chunk 61): at most 200 candidates, most urgent first (the queue's order); <see cref="Total"/> is the length of the whole list. Response-only.</summary>
public class UnscheduledInterviewsModel : IModel
{
    [Required]
    public DateTime GeneratedAt { get; set; }

    [Required]
    public bool Mine { get; set; }

    [Required]
    public int Total { get; set; }

    [Required]
    public List<UnscheduledInterviewModel> Items { get; set; } = [];
}
