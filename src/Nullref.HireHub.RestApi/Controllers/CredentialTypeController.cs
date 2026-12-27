using MediatR;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>The document types of the candidate credential wallet (MOBILE-APP-PLAN.md section 6.3): readable by anyone who can see candidates or manage jobs (the job form picks its required types from it), changed by ManageCompanySettings. Types are never deleted,
/// only deactivated, because credentials point at them.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class CredentialTypeController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "credential-types";

    /// <summary>The picker list. Read by anyone who sets requirements: recruiters, job managers, company settings and (Chunk 57c) client managers, whose Credentials tab picks from it.</summary>
    [HttpGet]
    [HasPermission(PermissionConstants.ViewCandidates, PermissionConstants.ManageCompanySettings, PermissionConstants.ManageJobs, PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Gets the credential types in picker order, optionally with the inactive ones")]
    public async Task<ActionResult<ListItemsModel<CredentialTypeModel>>> GetList([FromQuery] bool includeInactive)
        => Ok(await mediator.Send(new ListCredentialTypeQuery(includeInactive)));

    [HttpPost]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Creates a credential type")]
    public async Task<ActionResult<CredentialTypeModel>> Create([FromBody, Required] SaveCredentialTypeModel model)
        => Ok(await mediator.Send(new CreateCredentialTypeCommand(model)));

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Updates a credential type by id (switch IsActive off to retire it)")]
    public async Task<ActionResult<CredentialTypeModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveCredentialTypeModel model)
        => Ok(await mediator.Send(new UpdateCredentialTypeCommand(id, model)));

    [HttpPut($"{{{nameof(id)}:guid}}/role")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Sets or clears what a credential type proves for reports (competency or background check)")]
    public async Task<ActionResult<CredentialTypeModel>> UpdateRole([FromRoute, Required] Guid id, [FromBody, Required] SetCredentialTypeRoleModel model)
        => Ok(await mediator.Send(new UpdateRoleCredentialTypeCommand(id, model)));
}
