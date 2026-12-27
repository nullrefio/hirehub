using MediatR;
using Nullref.HireHub.Services.Core.Features.Integration.Commands;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Queries;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// The staff users an integration client pushes (INTEGRATION-API-SPEC.md 6.7, M20): the board's user list comes FIRST, then jobs, then
/// candidates and applications. The caller is the token's client (IIntegrationClientContextService), never something in the body or the
/// route, and a user is reachable only through this client's own external id: another client's id is a 404 <c>user_not_found</c>, the same
/// as an unknown one. Off until staff tick "manage users" on the client (403 <c>users_not_enabled</c>). Writes are batch-only (no single-user
/// write route): <c>POST /users:batch</c> creates and updates, and <c>POST /users:deactivate</c>, <c>:reactivate</c> and <c>:invite</c> change state;
/// each answers 200 with one result per item. There is no hard delete: deactivating switches the account off (and ends its sessions), and
/// reactivating switches it back on.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class UserController(IMediator mediator) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "users";
    internal const string BatchPath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:batch";
    internal const string DeactivatePath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:deactivate";
    internal const string ReactivatePath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:reactivate";
    internal const string InvitePath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:invite";

    [HttpPost(BatchPath)]
    [SwaggerOperation(Summary = "Creates or updates up to 100 users in order (the only way to write users); a first write is matched by email, otherwise a HireHub account without a password is created and the person is emailed a link to choose one; always 200 with one result per item (Created, Updated, Ignored when the payload is older than the stored sourceUpdatedAt, or Failed with a code and status such as 409 email_belongs_to_non_integration_user), so one bad user does not stop the rest")]
    public async Task<ActionResult<IntegrationUserBatchResultModel>> ExecuteUpsertBatch([FromBody, Required] BatchUpsertIntegrationUsersModel model)
        => Ok(await mediator.Send(new UpsertBatchIntegrationUserCommand(model)));

    [HttpGet($"{{{nameof(externalId)}}}")]
    [SwaggerOperation(Summary = "Gets the user as this client sent it, with the account's state; any other client's id is a 404 user_not_found")]
    public async Task<ActionResult<IntegrationUserModel>> Get([FromRoute, Required] string externalId)
        => Ok(await mediator.Send(new GetIntegrationUserQuery(externalId)));

    [HttpGet]
    [SwaggerOperation(Summary = "This client's users as a change feed, oldest change first: updatedSince (inclusive), isActive, page (from 1), pageSize (default 50, max 200); nextUpdatedSince is the cursor for the next poll")]
    public async Task<ActionResult<IntegrationFeedModel<IntegrationUserModel>>> GetList([FromQuery] ListIntegrationUsersModel query)
        => Ok(await mediator.Send(new ListIntegrationUserQuery(query)));

    [HttpPost(DeactivatePath)]
    [SwaggerOperation(Summary = "Deactivates up to 250 users named by external id (never deletes): each account stops working and every web and mobile session ends; work assigned to the person is not reassigned; always 200 with one result per item (Updated, Ignored when already inactive, or Failed such as 404 user_not_found or 409 user_is_privileged for an administrator)")]
    public async Task<ActionResult<IntegrationUserBatchResultModel>> ExecuteDeactivateBatch([FromBody, Required] IntegrationUserActionBatchModel model)
        => Ok(await mediator.Send(new DeactivateBatchIntegrationUserCommand(model)));

    [HttpPost(ReactivatePath)]
    [SwaggerOperation(Summary = "Switches up to 250 users the integration deactivated back on; always 200 with one result per item (Updated, Ignored when already active, or Failed such as 409 user_disabled_in_hirehub for an account a HireHub administrator disabled)")]
    public async Task<ActionResult<IntegrationUserBatchResultModel>> ExecuteReactivateBatch([FromBody, Required] IntegrationUserActionBatchModel model)
        => Ok(await mediator.Send(new ReactivateBatchIntegrationUserCommand(model)));

    [HttpPost(InvitePath)]
    [SwaggerOperation(Summary = "Emails the set-password link again to up to 250 users who have not chosen a password yet; always 200 with one result per item (Updated when a link was sent, Ignored when none was needed because a password is set, or Failed such as 409 user_inactive or invites_disabled)")]
    public async Task<ActionResult<IntegrationUserBatchResultModel>> ExecuteSendInviteBatch([FromBody, Required] IntegrationUserActionBatchModel model)
        => Ok(await mediator.Send(new SendInviteBatchIntegrationUserCommand(model)));
}
