using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>The recruiter side's own profile. Staff Bearer only: the staff context middlewares resolve the tenant from the token, and a candidate token
/// is rejected by the staff scheme before this runs.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
[RequireStaffContext]
public class RecruiterController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter";
    internal const string MePath = "me";

    [HttpGet(MePath)]
    [SwaggerOperation(Summary = "Gets the signed-in recruiter's profile: name, agency and the permissions that decide which actions the app shows")]
    public async Task<ActionResult<MobileStaffProfileModel>> GetMe()
        => Ok(await mediator.Send(new GetMeRecruiterMobileQuery()));
}
