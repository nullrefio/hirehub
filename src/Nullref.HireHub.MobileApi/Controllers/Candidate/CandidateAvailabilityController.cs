using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>
/// Availability and preferences (MOBILE-APP-PLAN.md section 6.4, phase 2b): when the candidate can work and what they are looking for. CandidateBearer only; the row is always the session's, never named in the
/// request. A save counts as a confirmation, and "Still accurate" confirms without changing anything; after 30 days without either, Home shows "Is this still right?" and one notification is sent.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateAvailabilityController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate/availability";
    internal const string ConfirmPath = "confirm";

    [HttpGet]
    [SwaggerOperation(Summary = "My availability and preferences (exists=false and everything empty until I fill it in), with when I last confirmed it and whether it is stale")]
    public async Task<ActionResult<CandidateAvailabilityModel>> Get()
        => Ok(await mediator.Send(new GetCandidateAvailabilityQuery()));

    [HttpPut]
    [SwaggerOperation(Summary = "Saves my availability and preferences (replaces what was stored); a save also counts as a confirmation")]
    public async Task<ActionResult<CandidateAvailabilityModel>> Update([FromBody, Required] SaveCandidateAvailabilityModel model)
        => Ok(await mediator.Send(new SaveCandidateAvailabilityCommand(model)));

    [HttpPost(ConfirmPath)]
    [SwaggerOperation(Summary = "\"Still accurate\": confirms my availability as it is and restarts the 30-day clock (404 when I never filled it in)")]
    public async Task<ActionResult<CandidateAvailabilityModel>> ExecuteConfirm()
        => Ok(await mediator.Send(new ConfirmCandidateAvailabilityCommand()));
}
