using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>My interview schedule. Like the Today feed it needs no permission: it is made of the interviews the caller is a participant of.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
[RequireStaffContext]
public class RecruiterInterviewsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/interviews";

    [HttpGet]
    [SwaggerOperation(Summary = "My interviews that start between from and to (UTC; default: the next 7 days, at most 62) with location or join link, candidate summary and scorecard state, plus the scorecards I still owe")]
    public async Task<ActionResult<RecruiterInterviewsModel>> GetList([FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null)
        => Ok(await mediator.Send(new ListRecruiterInterviewQuery(new MobileInterviewsQueryModel { From = from, To = to })));
}
