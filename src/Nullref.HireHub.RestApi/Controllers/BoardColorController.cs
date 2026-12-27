using MediatR;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Commands;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>The board's colour settings (Chunk 52d). Anyone who can see the board reads the company's colour mode, pill layout and rules
/// (they need them to draw the cards and the legend); changing the rules is a company-settings action.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class BoardColorController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "board";
    internal const string ColorSettingsPath = "color-settings";
    internal const string ColorRulesPath = "color-rules";

    [HttpGet(ColorSettingsPath)]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the company's default card colour mode, card pill layout and colour rules for the board")]
    public async Task<ActionResult<BoardColorSettingsModel>> GetColorSettings()
    {
        var result = await mediator.Send(new GetSettingsBoardColorRuleQuery());
        return Ok(result);
    }

    [HttpGet(ColorRulesPath)]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Gets the board colour rules in evaluation order")]
    public async Task<ActionResult<ListItemsModel<BoardColorRuleModel>>> GetListColorRules()
    {
        var result = await mediator.Send(new ListBoardColorRuleQuery());
        return Ok(result);
    }

    [HttpPost(ColorRulesPath)]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Adds a board colour rule at the end of the order (at most 10; the saved view must be shared with the whole company)")]
    public async Task<ActionResult<BoardColorRuleModel>> CreateColorRule([FromBody, Required] SaveBoardColorRuleModel model)
    {
        var result = await mediator.Send(new CreateBoardColorRuleCommand(model));
        return Ok(result);
    }

    [HttpPut($"{ColorRulesPath}/{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Changes a board colour rule's saved view and colour")]
    public async Task<ActionResult<BoardColorRuleModel>> UpdateColorRule([FromRoute, Required] Guid id, [FromBody, Required] SaveBoardColorRuleModel model)
    {
        var result = await mediator.Send(new UpdateBoardColorRuleCommand(id, model));
        return Ok(result);
    }

    [HttpDelete($"{ColorRulesPath}/{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Deletes a board colour rule")]
    public async Task<IActionResult> DeleteColorRule([FromRoute, Required] Guid id)
    {
        await mediator.Send(new DeleteBoardColorRuleCommand(id));
        return NoContent();
    }

    [HttpPut($"{ColorRulesPath}/order")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Sets the evaluation order of the board colour rules: every rule id once, first wins")]
    public async Task<ActionResult<ListItemsModel<BoardColorRuleModel>>> UpdateReorderColorRules([FromBody, Required] ReorderBoardColorRulesModel model)
    {
        var result = await mediator.Send(new ReorderBoardColorRuleCommand(model));
        return Ok(result);
    }
}
