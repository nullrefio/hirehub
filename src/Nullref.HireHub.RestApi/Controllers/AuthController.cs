using MediatR;
using Nullref.HireHub.Services.Core.Features.Auth.Models;
using Nullref.HireHub.Services.Core.Features.Auth.Queries;
using Nullref.HireHub.Services.Core.Features.Auth.Services;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
public class AuthController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "auth";
    internal const string LoginPath = "login";

    [HttpPost($"{LoginPath}")]
    [AllowAnonymous]
    [SwaggerOperation(Summary = "Authenticates a user and returns a login token")]
    public async Task<ActionResult<LoginResponseModel>> ExecuteLogin([FromBody, Required] LoginRequestModel request)
    {
        try
        {
            return Ok(await mediator.Send(new LoginAuthQuery(request)));
        }
        catch (InvalidCredentialsException)
        {
            return Unauthorized();
        }
    }
}
