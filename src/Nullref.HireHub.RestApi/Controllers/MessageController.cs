using MediatR;
using Nullref.HireHub.Services.Core.Features.Message.Commands;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The recruiter side of recruiter &lt;-&gt; candidate messaging. Every conversation is about one
/// ticket and has exactly one recruiter and one candidate; a recruiter only ever sees the
/// conversations they are a participant of (positional authorization lives in the service).
/// Plain <c>[HasPermission]</c> gates, not <c>[HasJobPermission]</c>: the routes carry a
/// conversation id, not a ticket/job id, so a caller holding only a job-scoped grant cannot reach
/// them yet (the same known gap TicketController.SendEmail documents). Confidential jobs are
/// enforced in the service (404-shaped), like TicketEmailService. The candidate's mirror of this
/// API is <see cref="CandidateMessageController"/> under <c>api/v1/candidate/messages</c>.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class MessageController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "messages";
    internal const string ConversationsPath = "conversations";
    internal const string MessagesPath = "messages";
    internal const string ReadPath = "read";
    internal const string ArchivePath = "archive";
    internal const string UnreadCountPath = "unread-count";

    [HttpGet($"{ConversationsPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the signed-in recruiter's conversations, most recently active first")]
    public async Task<ActionResult<ListItemsModel<ConversationListModel>>> GetConversations([FromQuery] Guid? ticketId, [FromQuery] bool includeArchived)
    {
        var query = new GetConversationsMessageQuery(ticketId, includeArchived);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets one conversation with its messages, oldest first")]
    public async Task<ActionResult<ConversationModel>> GetConversation([FromRoute, Required] Guid conversationId)
    {
        var query = new GetConversationMessageQuery(conversationId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{ConversationsPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Messages a ticket's candidate, starting a conversation or posting into the existing one for that ticket")]
    public async Task<ActionResult<ConversationModel>> CreateConversation([FromBody, Required] CreateConversationModel model)
    {
        var command = new CreateConversationMessageCommand(model);
        var result = await mediator.Send(command);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{MessagesPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Posts a message into a conversation")]
    public async Task<ActionResult<MessageModel>> CreateMessage([FromRoute, Required] Guid conversationId, [FromBody, Required] CreateMessageModel model)
    {
        var command = new PostMessageMessageCommand(conversationId, model);
        var result = await mediator.Send(command);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPut($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{ReadPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Marks a conversation read for the signed-in recruiter")]
    public async Task<ActionResult<ConversationModel>> UpdateConversationRead([FromRoute, Required] Guid conversationId)
    {
        var command = new MarkReadMessageCommand(conversationId);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{ArchivePath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Archives or restores a conversation for the signed-in recruiter only")]
    public async Task<ActionResult<ConversationModel>> UpdateConversationArchive([FromRoute, Required] Guid conversationId, [FromQuery] bool isArchived)
    {
        var command = new ArchiveMessageCommand(conversationId, isArchived);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{MessagesPath}/{{{nameof(messageId)}:guid}}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Deletes one of the signed-in recruiter's own messages")]
    public async Task<IActionResult> DeleteMessage([FromRoute, Required] Guid messageId)
    {
        var command = new DeleteMessageCommand(messageId);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpGet($"{UnreadCountPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the signed-in recruiter's unread message count across non-archived conversations")]
    public async Task<ActionResult<UnreadCountModel>> GetUnreadCount()
    {
        var query = new GetUnreadCountMessageQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }
}
