using MediatR;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Commands;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// What the agency spends per application source per month (Chunk 69, DATA-INSIGHTS-CHUNK69-SPEC.md): the Admin, Source Spend page's data. Money, so every action stacks ManageSourceSpend and ViewRates (both are needed: stacked
/// attributes mean AND), and the service re-checks ViewRates tenant-wide. The Source yield tab reads the spend itself (<c>analytics/source-roi</c>), so no other endpoint is needed.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class SourceSpendController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "source-spend";

    /// <summary>The grid of the months of <c>from</c> to the months of <c>to</c> (at most 24 months, not backwards, else 422): every integration client, every text source seen on tickets in the last 24 months and every source with spend.</summary>
    [HttpGet]
    [HasPermission(PermissionConstants.ManageSourceSpend)]
    [HasPermission(PermissionConstants.ViewRates)]
    [SwaggerOperation(Summary = "Gets the month by source grid of advertising spend")]
    public async Task<ActionResult<SourceSpendGridModel>> GetList([FromQuery, Required] DateOnly from, [FromQuery, Required] DateOnly to)
        => Ok(await mediator.Send(new ListSourceSpendQuery(from, to)));

    /// <summary>Sets one cell (a source, or an integration client, and a month). An amount of null clears it. 422 for both or neither of source and client, the manual label, a month that is not the 1st, a bad amount or currency; 404 for an unknown client.</summary>
    [HttpPut]
    [HasPermission(PermissionConstants.ManageSourceSpend)]
    [HasPermission(PermissionConstants.ViewRates)]
    [SwaggerOperation(Summary = "Sets or clears the advertising spend of one source for one month")]
    public async Task<ActionResult<SourceSpendCellModel>> Update([FromBody, Required] SaveSourceSpendModel model)
        => Ok(await mediator.Send(new SaveSourceSpendCommand(model)));
}
