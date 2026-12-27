using MediatR;
using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>Read-only search over AuditEntry (TIER0-CHUNK3-SPEC.md §0/§6). Nothing in this chunk
/// can edit or delete an entry - there is no corresponding write action to gate, only this one.
/// Not itself audited: searching the audit log doesn't write to it (that would make the chain
/// grow every time someone reads it), consistent with the audit log's own reads not counting as
/// "recruiting activity" the way a Candidate read does.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class AuditController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "audit";

    [HttpGet]
    [HasPermission(PermissionConstants.ViewAuditLog)]
    [SwaggerOperation(Summary = "Searches the audit log")]
    public async Task<ActionResult<PaginatedResponseModel<AuditEntryModel>>> GetSearch([FromQuery, Required] AuditEntrySearchModel query)
    {
        var searchQuery = new SearchAuditQuery(query);
        var result = await mediator.Send(searchQuery);
        return Ok(result);
    }
}
