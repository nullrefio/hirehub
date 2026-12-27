using MediatR;
using Nullref.HireHub.Services.Core.Features.UserAccount.Commands;
using Nullref.HireHub.Services.Core.Features.UserAccount.Models;
using Nullref.HireHub.Services.Core.Features.UserAccount.Queries;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class UserAccountController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "users";
    internal const string MePath = "me";
    internal const string DirectoryPath = "directory";

    /// <summary>The caller's own profile + effective permissions — deliberately NOT gated by
    /// [HasPermission(ManageUsers)] (every other action here is): a user must always be able
    /// to ask who they are and what they can do, even before/without any permission grant, so
    /// the frontend can decide what UI to show. See HasPermissionSkipValidateAttribute.</summary>
    [HttpGet($"{MePath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the caller's own profile and effective permissions")]
    public async Task<ActionResult<CurrentUserModel>> GetMe()
    {
        var query = new GetCurrentUserAccountQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The caller edits their own first/last name. Like Me(), deliberately not gated by
    /// ManageUsers: every user may rename themselves, and nothing but the name can change here.</summary>
    [HttpPut($"{MePath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Updates the caller's own first and last name")]
    public async Task<ActionResult<CurrentUserModel>> UpdateMe([FromBody, Required] UpdateCurrentUserModel model)
    {
        try
        {
            var command = new UpdateCurrentUserAccountCommand(model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (UserAccountValidationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Gets the list of user accounts for the tenant")]
    public async Task<ActionResult<ListItemsModel<UserAccountModel>>> GetList()
    {
        var query = new ListUserAccountQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>A minimal id/name lookup (UserDirectoryEntryModel: UserId/FirstName/LastName
    /// only — no Email/RoleList) for resolving ticket-assignee display names on the board.
    /// Deliberately gated on ViewKanbanBoard, not ManageUsers like every other action here:
    /// anyone who can view the board already sees these same users' names on tickets/history,
    /// so this discloses nothing new, while List()'s fuller UserAccountModel (Email, RoleList)
    /// stays ManageUsers-only. See Website's TicketLookupService for the caller.</summary>
    [HttpGet($"{DirectoryPath}")]
    [HasPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a minimal id/name directory of the tenant's users, for resolving assignee display names")]
    public async Task<ActionResult<ListItemsModel<UserDirectoryEntryModel>>> GetListDirectory()
    {
        var query = new ListDirectoryUserAccountQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Gets a user account by id")]
    public async Task<ActionResult<UserAccountModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetUserAccountQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Invites/creates a user within the caller's tenant.</summary>
    [HttpPost]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Invites/creates a user account within the caller's tenant")]
    public async Task<ActionResult<UserAccountModel>> Create([FromBody, Required] CreateUserAccountModel model)
    {
        try
        {
            var command = new CreateUserAccountCommand(model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (UserAccountValidationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (DuplicateUserEmailException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Updates a user account by id")]
    public async Task<ActionResult<UserAccountModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateUserAccountModel model)
    {
        var command = new UpdateUserAccountCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }
}
