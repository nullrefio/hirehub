using MediatR;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.RestApi.ServiceInstallers;
using Nullref.HireHub.Services.Core.Features.Message.Commands;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The candidate side of recruiter &lt;-&gt; candidate messaging (candidate hub), the mirror of
/// <see cref="MessageController"/> with exactly the same sub-routes under
/// <c>api/v1/candidate/messages</c>. Set up like CandidateHubController: the separate
/// "CandidateBearer" scheme only (CandidateContextMiddleware has already answered 401 for anything
/// else and filled ICandidateContextService, the only place the service reads the caller from, so
/// no email or id ever travels in the request), <c>[HasPermissionSkipValidate]</c> because the
/// caller is deliberately not a staff UserAccount (CONVENTIONS.md §9), and the same per-IP
/// "public-application" rate limit. A candidate can only start a conversation on one of their own
/// applications and only ever sees conversations they take part in.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class CandidateMessageController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate/messages";
    internal const string ConversationsPath = "conversations";
    internal const string MessagesPath = "messages";
    internal const string ReadPath = "read";
    internal const string ArchivePath = "archive";
    internal const string UnreadCountPath = "unread-count";

    [HttpGet($"{ConversationsPath}")]
    [SwaggerOperation(Summary = "Gets the signed-in candidate's conversations, most recently active first")]
    public async Task<ActionResult<ListItemsModel<ConversationListModel>>> GetConversations([FromQuery] Guid? ticketId, [FromQuery] bool includeArchived)
    {
        var query = new GetConversationsCandidateMessageQuery(ticketId, includeArchived);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}")]
    [SwaggerOperation(Summary = "Gets one conversation with its messages, oldest first")]
    public async Task<ActionResult<ConversationModel>> GetConversation([FromRoute, Required] Guid conversationId)
    {
        var query = new GetConversationCandidateMessageQuery(conversationId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{ConversationsPath}")]
    [SwaggerOperation(Summary = "Messages the recruiter of one of the candidate's own applications, starting a conversation or posting into the existing one")]
    public async Task<ActionResult<ConversationModel>> CreateConversation([FromBody, Required] CreateConversationModel model)
    {
        var command = new CreateConversationCandidateMessageCommand(model);
        var result = await mediator.Send(command);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{MessagesPath}")]
    [SwaggerOperation(Summary = "Posts a message into a conversation")]
    public async Task<ActionResult<MessageModel>> CreateMessage([FromRoute, Required] Guid conversationId, [FromBody, Required] CreateMessageModel model)
    {
        var command = new PostMessageCandidateMessageCommand(conversationId, model);
        var result = await mediator.Send(command);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPut($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{ReadPath}")]
    [SwaggerOperation(Summary = "Marks a conversation read for the signed-in candidate")]
    public async Task<ActionResult<ConversationModel>> UpdateConversationRead([FromRoute, Required] Guid conversationId)
    {
        var command = new MarkReadCandidateMessageCommand(conversationId);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{ArchivePath}")]
    [SwaggerOperation(Summary = "Archives or restores a conversation for the signed-in candidate only")]
    public async Task<ActionResult<ConversationModel>> UpdateConversationArchive([FromRoute, Required] Guid conversationId, [FromQuery] bool isArchived)
    {
        var command = new ArchiveCandidateMessageCommand(conversationId, isArchived);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{MessagesPath}/{{{nameof(messageId)}:guid}}")]
    [SwaggerOperation(Summary = "Deletes one of the signed-in candidate's own messages")]
    public async Task<IActionResult> DeleteMessage([FromRoute, Required] Guid messageId)
    {
        var command = new DeleteCandidateMessageCommand(messageId);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpGet($"{UnreadCountPath}")]
    [SwaggerOperation(Summary = "Gets the signed-in candidate's unread message count across non-archived conversations")]
    public async Task<ActionResult<UnreadCountModel>> GetUnreadCount()
    {
        var query = new GetUnreadCountCandidateMessageQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }
}
