using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Message.Commands;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>The candidate's messages with their recruiter, re-hosted from the web hub's <c>CandidateMessageController</c> (the same 8 routes, the same sub-paths under
/// <c>api/v1/candidate/messages</c>, the same <c>ICandidateMessageService</c>). CandidateBearer only; the caller is only ever the session, so a candidate can only start a
/// conversation on one of their own applications and only ever sees conversations they take part in. Posting notifies the recruiter (inbox and push) in the service.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateMessagesController(IMediator mediator) : ApiControllerBase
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
        => Ok(await mediator.Send(new GetConversationsCandidateMessageQuery(ticketId, includeArchived)));

    [HttpGet($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}")]
    [SwaggerOperation(Summary = "Gets one conversation with its messages, oldest first")]
    public async Task<ActionResult<ConversationModel>> GetConversation([FromRoute, Required] Guid conversationId)
        => Ok(await mediator.Send(new GetConversationCandidateMessageQuery(conversationId)));

    [HttpPost($"{ConversationsPath}")]
    [SwaggerOperation(Summary = "Messages the recruiter of one of the candidate's own applications, starting a conversation or posting into the existing one")]
    public async Task<ActionResult<ConversationModel>> CreateConversation([FromBody, Required] CreateConversationModel model)
        => StatusCode(StatusCodes.Status201Created, await mediator.Send(new CreateConversationCandidateMessageCommand(model)));

    [HttpPost($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{MessagesPath}")]
    [SwaggerOperation(Summary = "Posts a message into a conversation")]
    public async Task<ActionResult<MessageModel>> CreateMessage([FromRoute, Required] Guid conversationId, [FromBody, Required] CreateMessageModel model)
        => StatusCode(StatusCodes.Status201Created, await mediator.Send(new PostMessageCandidateMessageCommand(conversationId, model)));

    [HttpPut($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{ReadPath}")]
    [SwaggerOperation(Summary = "Marks a conversation read for the signed-in candidate")]
    public async Task<ActionResult<ConversationModel>> UpdateConversationRead([FromRoute, Required] Guid conversationId)
        => Ok(await mediator.Send(new MarkReadCandidateMessageCommand(conversationId)));

    [HttpPut($"{ConversationsPath}/{{{nameof(conversationId)}:guid}}/{ArchivePath}")]
    [SwaggerOperation(Summary = "Archives or restores a conversation for the signed-in candidate only")]
    public async Task<ActionResult<ConversationModel>> UpdateConversationArchive([FromRoute, Required] Guid conversationId, [FromQuery] bool isArchived)
        => Ok(await mediator.Send(new ArchiveCandidateMessageCommand(conversationId, isArchived)));

    [HttpDelete($"{MessagesPath}/{{{nameof(messageId)}:guid}}")]
    [SwaggerOperation(Summary = "Deletes one of the signed-in candidate's own messages")]
    public async Task<IActionResult> DeleteMessage([FromRoute, Required] Guid messageId)
    {
        await mediator.Send(new DeleteCandidateMessageCommand(messageId));
        return NoContent();
    }

    [HttpGet($"{UnreadCountPath}")]
    [SwaggerOperation(Summary = "Gets the signed-in candidate's unread message count across non-archived conversations")]
    public async Task<ActionResult<UnreadCountModel>> GetUnreadCount()
        => Ok(await mediator.Send(new GetUnreadCountCandidateMessageQuery()));
}
