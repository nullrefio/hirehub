using Nullref.HireHub.Hosting.Attributes;
using Microsoft.Extensions.Options;
using Nullref.HireHub.MobileApi.Models;
using Nullref.HireHub.MobileApi.Options;

namespace Nullref.HireHub.MobileApi.Controllers;

/// <summary>Anonymous, pre-sign-in app metadata. Reads configuration only (no tenant data), so it takes IOptions rather than IMediator.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
public class MetaController(IOptions<MobileAppOptions> options) : ApiControllerBase
{
    internal const string ControllerMainPath = "meta";
    internal const string AppConfigPath = "app-config";

    [HttpGet(AppConfigPath)]
    [SwaggerOperation(Summary = "Gets the minimum supported app version, feature flags and support email (anonymous)")]
    public ActionResult<AppConfigModel> GetAppConfig()
    {
        var value = options.Value;
        return Ok(new AppConfigModel
        {
            MinSupportedVersion = value.MinSupportedVersion,
            Features = new Dictionary<string, bool>(value.Features),
            SupportEmail = value.SupportEmail,
        });
    }
}
