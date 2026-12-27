using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Queries;
using Nullref.HireHub.Services.Core.Features.Geography.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>The Profile screen: who I am, my phone (the email is the sign-in identity and read-only) and "Request data deletion" (Apple 5.1.1(v)): a request staff action, never
/// an automatic deletion.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateProfileController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate";

    [HttpGet("profile")]
    [SwaggerOperation(Summary = "My profile: name, email (read-only), phone and the agency")]
    public async Task<ActionResult<CandidateProfileModel>> GetProfile()
        => Ok(await mediator.Send(new GetCandidateProfileQuery()));

    [HttpPut("profile/phone")]
    [SwaggerOperation(Summary = "Changes my phone number (on every record the agency holds for my email)")]
    public async Task<ActionResult<CandidateProfileModel>> UpdatePhone([FromBody, Required] UpdateCandidatePhoneModel model)
        => Ok(await mediator.Send(new UpdatePhoneCandidateProfileCommand(model)));

    [HttpPut("profile/home-location")]
    [SwaggerOperation(Summary = "Changes my home city, state and ZIP (on every record the agency holds for my email); no street address")]
    public async Task<ActionResult<CandidateProfileModel>> UpdateHomeLocation([FromBody, Required] SetCandidateHomeLocationModel model)
        => Ok(await mediator.Send(new UpdateHomeLocationCandidateProfileCommand(model)));

    [HttpPost("data-deletion-request")]
    [SwaggerOperation(Summary = "Asks the agency to delete my data: records a request staff will action (asking again while one is pending returns it)")]
    public async Task<ActionResult<CandidateDataDeletionRequestModel>> ExecuteRequestDataDeletion([FromBody] RequestDataDeletionModel? model)
        => Ok(await mediator.Send(new RequestDataDeletionCandidateProfileCommand(model ?? new RequestDataDeletionModel())));
}
