using MediatR;
using Nullref.HireHub.Services.Core.Features.Export.Queries;
using Nullref.HireHub.Services.Core.Features.Hotlist.Commands;
using Nullref.HireHub.Services.Core.Features.Hotlist.Models;
using Nullref.HireHub.Services.Core.Features.Hotlist.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Hotlists (Chunk 59b, AGENCY-WORKFLOW-PLAN.md): hand-kept lists of candidates, jobs and client contacts. Like saved views, ownership inside <c>HotlistService</c> is the check on every write (so every action here opts out of
/// the permission filter with <c>[HasPermissionSkipValidate]</c>): anyone signed in may make a list, only its owner changes it, and a list shared with the company can be opened by everyone. What a viewer sees <i>inside</i> a list is
/// limited by what each entry is: a candidate needs ViewCandidates, a job must be one they can open (confidential jobs included), a client contact is a business contact any signed-in staff user may read. The email action needs
/// EditCandidates and is checked again per candidate on the application it is sent from.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class HotlistController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "hotlists";
    internal const string ItemsPath = "items";
    internal const string RemovePath = "remove";
    internal const string OrderPath = "order";
    internal const string EmailPath = "email";
    internal const string ExportPath = "export";

    [HttpGet]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the caller's hotlists and the ones shared with the company, with the counts of entries they may see")]
    public async Task<ActionResult<ListItemsModel<HotlistModel>>> GetList()
        => Ok(await mediator.Send(new ListHotlistQuery()));

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets a hotlist by id")]
    public async Task<ActionResult<HotlistModel>> Get([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetHotlistQuery(id)));

    /// <summary>A page of a hotlist's entries in list order, limited to the entries the caller may see. <c>kind</c> narrows to candidates, jobs or contacts; <c>search</c> matches the name.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{ItemsPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets a page of a hotlist's entries")]
    public async Task<ActionResult<PaginatedResponseModel<HotlistItemModel>>> GetItems([FromRoute, Required] Guid id, [FromQuery, Required] HotlistItemListQueryModel query)
        => Ok(await mediator.Send(new ListItemsHotlistQuery(id, query)));

    [HttpPost]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Creates a hotlist")]
    public async Task<ActionResult<HotlistModel>> Create([FromBody, Required] SaveHotlistModel model)
        => Ok(await mediator.Send(new CreateHotlistCommand(model)));

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Renames, describes or reshares a hotlist the caller owns")]
    public async Task<ActionResult<HotlistModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveHotlistModel model)
        => Ok(await mediator.Send(new UpdateHotlistCommand(id, model)));

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Deletes a hotlist the caller owns, with its entries")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new DeleteHotlistCommand(id));
        return NoContent();
    }

    /// <summary>Adds candidates, jobs, contacts and the candidates of tickets (a board or grid selection) to a hotlist the caller owns, at most 200 at a time. One result row per entry asked for.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{ItemsPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Adds entries to a hotlist in bulk")]
    public async Task<ActionResult<HotlistBulkResultModel>> CreateItems([FromRoute, Required] Guid id, [FromBody, Required] AddHotlistItemsModel model)
        => Ok(await mediator.Send(new AddItemsHotlistCommand(id, model)));

    [HttpPost($"{{{nameof(id)}:guid}}/{ItemsPath}/{RemovePath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Removes entries from a hotlist in bulk")]
    public async Task<ActionResult<HotlistBulkResultModel>> ExecuteRemoveItems([FromRoute, Required] Guid id, [FromBody, Required] RemoveHotlistItemsModel model)
        => Ok(await mediator.Send(new RemoveItemsHotlistCommand(id, model)));

    /// <summary>Moves the chosen entries to the top or bottom of the list, or one place up or down past the neighbour the caller can see.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{ItemsPath}/{OrderPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Reorders entries of a hotlist")]
    public async Task<IActionResult> UpdateItemOrder([FromRoute, Required] Guid id, [FromBody, Required] MoveHotlistItemsModel model)
    {
        await mediator.Send(new MoveItemsHotlistCommand(id, model));
        return NoContent();
    }

    /// <summary>Sends an email template to the candidates among the chosen entries, each from the candidate's newest application the caller may see. EditCandidates (also checked per ticket). One result row per entry.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{EmailPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Emails the candidates on a hotlist with an email template")]
    public async Task<ActionResult<HotlistBulkResultModel>> ExecuteEmail([FromRoute, Required] Guid id, [FromBody, Required] EmailHotlistModel model)
        => Ok(await mediator.Send(new EmailItemsHotlistCommand(id, model)));

    /// <summary>A hotlist as a CSV file in list order, limited to the entries the caller may see. Audited as an export.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{ExportPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Downloads a hotlist as a CSV file")]
    public async Task<IActionResult> GetExport([FromRoute, Required] Guid id)
        => CsvFile(await mediator.Send(new GetHotlistExportQuery(id)));
}
