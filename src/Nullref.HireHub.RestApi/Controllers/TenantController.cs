using MediatR;
using Nullref.HireHub.Services.Core.Features.Tenant.Commands;
using Nullref.HireHub.Services.Core.Features.Tenant.Models;
using Nullref.HireHub.Services.Core.Features.Tenant.Services;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Tenant self-service signup — anonymous by design (a brand-new customer has no tenant/token
/// yet). Hardened for Phase 2: TenantProvisioningService validates the request (name/email
/// format, PasswordPolicy) and rejects a duplicate tenant-name+admin-email pair instead of
/// silently creating a second tenant on a retried/double-submitted request, and the route is
/// rate-limited (policy "tenant-creation", RestApi/Program.cs) since it is the one endpoint in
/// the API a caller can hit with no credentials at all. Locking it down further (invite-only /
/// admin-only signup) remains a product decision for a later pass — flagged here rather than
/// silently done.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
[EnableRateLimiting("tenant-creation")]
public class TenantController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "tenants";

    [HttpPost]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    [SwaggerOperation(Summary = "Self-service signup that creates a new tenant")]
    public async Task<ActionResult<IdResponseModel>> Create([FromBody, Required] CreateTenantModel model)
    {
        try
        {
            var command = new CreateTenantTenantProvisioningCommand(model);
            var result = await mediator.Send(command);
            return Ok(new IdResponseModel { Id = result });
        }
        catch (TenantValidationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (DuplicateTenantException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }
}
