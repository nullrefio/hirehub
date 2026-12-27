using Nullref.HireHub.IntegrationApi.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// The token self-check (INTEGRATION-API-SPEC.md 6.1), moved from RestApi's `machine/ping` (Chunk 45).
/// ApiTokenContextMiddleware has already answered 401 for anything but a valid token and filled
/// IApiTokenContextService; IntegrationClientMiddleware then filled IIntegrationClientContextService, or left it
/// empty for a legacy token bound to no client (ping is the one route such a token may call, so a board can test
/// its connection before the token is bound; the client fields are then null). An inactive client gets 403 here too.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class PingController(IApiTokenContextService apiTokenContext, IIntegrationClientContextService clientContext) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "ping";

    [HttpGet]
    [SwaggerOperation(Summary = "Checks that the presented API token is valid and returns the integration client it acts as, and the token's name and expiry")]
    public ActionResult<PingModel> GetPing()
        => Ok(new PingModel
        {
            ClientName = clientContext.HasClient ? clientContext.Name : null,
            ClientSlug = clientContext.HasClient ? clientContext.Slug : null,
            TokenName = apiTokenContext.Name ?? string.Empty,
            TokenExpiresAt = apiTokenContext.ExpiresAt,
        });
}
