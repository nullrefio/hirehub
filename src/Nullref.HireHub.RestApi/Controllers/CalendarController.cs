using MediatR;
using Nullref.HireHub.Services.Core.Features.Calendar.Models;
using Nullref.HireHub.Services.Core.Features.Calendar.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The Calendar (Chunk 61, AGENCY-WORKFLOW-PLAN.md): "what is happening this week?". Same gate as the board (job-scoped ViewKanbanBoard) and the same visibility: the service uses only tickets the caller may see (job access, confidential jobs). Assignment starts and ends and credential
/// expiries are about the clinician and need ViewCandidates tenant-wide; without it they are left out. Never carries a rate. The read-only <c>.ics</c> subscription feed is not built (it needs a public token URL and a decision).
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class CalendarController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "calendar";
    internal const string UnscheduledPath = "unscheduled";

    /// <summary>The events of a window of at most 62 days (422 <c>range_too_large</c>, <c>invalid_range</c>): booked interviews, times offered in open self-scheduling links, assignment starts and ends, credential expiries and submittal sent dates, in start order. <c>from</c> and <c>to</c> are days
    /// in the caller's <c>timeZone</c> (an IANA id, UTC when blank), both included; <c>types</c> is a comma-separated list of event kind names (all when blank; 422 <c>invalid_types</c>); <c>mine</c> keeps the caller's own tickets and the interviews they sit on.
    /// An event with <c>isAllDay</c> true is a date: <c>start</c> is that date at 00:00 UTC and must not be shifted into another time zone.</summary>
    [HttpGet]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the calendar events of a date range")]
    public async Task<ActionResult<CalendarModel>> GetEvents([FromQuery, Required] DateOnly from, [FromQuery, Required] DateOnly to, [FromQuery] string? types = null, [FromQuery] bool mine = false, [FromQuery] string? timeZone = null)
        => Ok(await mediator.Send(new GetEventsCalendarQuery(from, to, types ?? string.Empty, mine, timeZone ?? string.Empty)));

    /// <summary>The candidates in an interview stage with nothing booked and no open slot offer (the "Interviews not scheduled" queue rule), most urgent first, at most 200; <c>total</c> is the whole length. <c>mine</c> keeps the caller's own tickets.</summary>
    [HttpGet(UnscheduledPath)]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the candidates waiting for an interview to be booked")]
    public async Task<ActionResult<UnscheduledInterviewsModel>> GetUnscheduled([FromQuery] bool mine = false)
        => Ok(await mediator.Send(new GetUnscheduledCalendarQuery(mine)));
}
