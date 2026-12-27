using Nullref.HireHub.DataStorage.Domain.Types;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>Candidate search, the candidate card, notes and the contact log. Reading follows the web (ViewCandidates; a caller who has it only through a
/// job grant sees the candidates on those jobs), writing a note or a contact needs EditCandidates like the web.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterCandidatesController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/candidates";
    internal const string TimelinePath = "timeline";
    internal const string NotesPath = "notes";
    internal const string ContactLogPath = "contact-log";
    internal const string ResumePath = "resume";

    [HttpGet]
    [HasJobListPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Searches candidates by name, email, phone or tag, 25 per page (no query: the newest candidates)")]
    public async Task<ActionResult<RecruiterCandidatePageModel>> GetSearch([FromQuery] string? q = null, [FromQuery] int page = 1)
        => Ok(await mediator.Send(new SearchRecruiterCandidateQuery(q ?? string.Empty, page)));

    [HttpGet($"{{{nameof(candidateId)}:guid}}")]
    [HasJobListPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "The candidate card: header, applications, notes and contact log, resume info")]
    public async Task<ActionResult<RecruiterCandidateCardModel>> Get([FromRoute, Required] Guid candidateId)
        => Ok(await mediator.Send(new GetRecruiterCandidateQuery(candidateId)));

    [HttpGet($"{{{nameof(candidateId)}:guid}}/{TimelinePath}")]
    [HasJobListPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "The candidate's timeline (stage moves, notes, logged calls and texts, emails, messages), newest first, 25 per page")]
    public async Task<ActionResult<RecruiterTimelineModel>> GetTimeline([FromRoute, Required] Guid candidateId, [FromQuery] int page = 1)
        => Ok(await mediator.Send(new GetTimelineRecruiterCandidateQuery(candidateId, page)));

    [HttpPost($"{{{nameof(candidateId)}:guid}}/{NotesPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Adds a note to a candidate")]
    public async Task<ActionResult<RecruiterNoteModel>> ExecuteAddNote([FromRoute, Required] Guid candidateId, [FromBody, Required] MobileAddNoteModel model)
        => Ok(await mediator.Send(new AddNoteRecruiterCandidateCommand(candidateId, model)));

    [HttpPost($"{{{nameof(candidateId)}:guid}}/{ContactLogPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Logs a call, text or email with the candidate and its outcome (Connected, Voicemail, NoAnswer, Texted)")]
    public async Task<ActionResult<RecruiterNoteModel>> ExecuteLogContact([FromRoute, Required] Guid candidateId, [FromBody, Required] MobileContactLogModel model)
        => Ok(await mediator.Send(new LogContactRecruiterCandidateCommand(candidateId, model)));

    [HttpGet($"{{{nameof(candidateId)}:guid}}/{ResumePath}")]
    [HasJobListPermission(PermissionConstants.ViewCandidates)]
    [Produces("application/pdf", "application/msword", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/octet-stream")]
    [SwaggerOperation(Summary = "Streams the candidate's resume (checked per request, written to the audit log, never cached)")]
    public async Task<IActionResult> GetResume([FromRoute, Required] Guid candidateId)
    {
        var resume = await mediator.Send(new GetResumeRecruiterCandidateQuery(candidateId));

        // A resume is personal data: never stored by an intermediary or the device's HTTP cache, and never sniffed into another type.
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(new MemoryStream(resume.Content, writable: false), resume.ContentType, resume.FileName);
    }
}
