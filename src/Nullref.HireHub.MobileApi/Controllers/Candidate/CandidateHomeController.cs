using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>The candidate app's Home and Applications screens (MOBILE-APP-PLAN.md sections 6.2 and 7.5). CandidateBearer only: the candidate context middleware has already
/// answered 401 to anything else (a staff token included) and filled the candidate context, which is the only place the services read the caller from, so no email or id
/// ever travels in the request and a candidate only ever sees their own applications. An application that is not theirs is a 404.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateHomeController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate";

    [HttpGet("home")]
    [SwaggerOperation(Summary = "Home: the agency, what needs my attention (interview times to pick, offers to answer) and my live applications")]
    public async Task<ActionResult<CandidateHomeModel>> GetHome()
        => Ok(await mediator.Send(new GetHomeCandidateApplicationQuery()));

    [HttpGet("applications")]
    [SwaggerOperation(Summary = "All my applications in the agency, newest first, with the candidate-facing stage and pending actions")]
    public async Task<ActionResult<ListItemsModel<CandidateMobileApplicationModel>>> GetListApplications()
        => Ok(await mediator.Send(new ListCandidateApplicationQuery()));

    [HttpGet($"applications/{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "One of my applications: status timeline (candidate-facing stages only), job details, pending actions and booked interviews")]
    public async Task<ActionResult<CandidateApplicationDetailModel>> GetApplication([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetCandidateApplicationQuery(id)));
}
