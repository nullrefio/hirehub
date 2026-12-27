using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>The Today feed. Like <c>recruiter/me</c> it needs a signed-in staff user and no permission: every section is built from the caller's own
/// assignments (their jobs, interviews, scorecards, approvals, conversations) and the service decides what a user without board access sees (the
/// hiring-manager variant), so a user with a narrow role gets a short feed instead of a 403.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
[RequireStaffContext]
public class RecruiterTodayController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/today";

    [HttpGet]
    [SwaggerOperation(Summary = "The prioritised action list: new applicants, stalled candidates, scorecards owed, offers to approve, today's interviews and unread candidate messages (hiring managers get candidates to review, scorecards and approvals)")]
    public async Task<ActionResult<RecruiterTodayModel>> Get([FromQuery] string? timeZone = null)
        => Ok(await mediator.Send(new GetRecruiterTodayQuery(timeZone ?? string.Empty)));
}
