using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.MobileApi.Models;

namespace Nullref.HireHub.MobileApi.Controllers;

/// <summary>Anonymous liveness check for the app (and the deploy's smoke test).</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
public class PingController : ApiControllerBase
{
    internal const string ControllerMainPath = "ping";

    [HttpGet]
    [SwaggerOperation(Summary = "Checks that the mobile API is up and returns the server's UTC time")]
    public ActionResult<PingModel> GetPing()
        => Ok(new PingModel { ServerTimeUtc = DateTime.UtcNow });
}
