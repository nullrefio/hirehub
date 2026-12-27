using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>Test-only endpoints under <c>/api/v1/probe</c> (inside the ApiToken middleware's "/api"
/// prefix). <c>GET</c> reports everything the middleware put into the request context, so the tests can
/// prove the tenant, the absence of any user, and the exact claims of the token principal; the other
/// actions throw the service exceptions the shared exception handlers must translate.</summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)] // test-only: keep it out of the published OpenAPI document
[Route("api/v1/probe")]
[Authorize(AuthenticationSchemes = "ApiToken")]
public class ProbeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromServices] IApiTokenContextService token, [FromServices] IUserContextService user, [FromServices] IIntegrationClientContextService client)
        => Ok(new ProbeResult(
            token.TokenId, token.TenantId, token.Name, token.HasToken,
            user.HasUserValue, user.UserId, user.TenantId,
            User.Claims.Select(x => x.Type).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
            new ProbeClient(client.HasClient, client.ClientId, client.Name, client.Slug, client.SourceLabel, client.DefaultPipelineId, client.DefaultRecruiterUserId, client.TokenId)));

    [HttpGet("conflict")]
    public IActionResult Conflict409() => throw new ConflictException("duplicate_application", "Already applied.");

    [HttpGet("forbidden")]
    public IActionResult Forbidden403() => throw new CodedForbiddenException("blocked", "Not allowed.");

    [HttpGet("not-found")]
    public IActionResult NotFound404() => throw new KeyNotFoundException("No such thing.");

    [HttpGet("boom")]
    public IActionResult Boom500() => throw new InvalidOperationException("Unexpected failure.");
}

public record ProbeResult(Guid? TokenId, Guid? TokenTenantId, string? Name, bool HasToken, bool HasUserValue, Guid UserId, Guid? UserTenantId, string[] ClaimTypes, ProbeClient Client);

/// <summary>What IntegrationClientMiddleware put into IIntegrationClientContextService.</summary>
public record ProbeClient(bool HasClient, Guid? ClientId, string? Name, string? Slug, string? SourceLabel, Guid? DefaultPipelineId, Guid? DefaultRecruiterUserId, Guid? TokenId);
