using Nullref.HireHub.DataStorage.Domain.Types;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.Message.Commands;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>The staff side of the candidate conversations: the web's <c>MessageController</c> re-hosted for the app, over the same <c>IMessageService</c>, so the
/// threads, the participants, the confidentiality rule and the candidate's email or push are exactly the web's. Reading needs <c>ViewCandidates</c>, writing
/// (reply, new conversation) <c>EditCandidates</c>, as on the web. Marking read is a POST here (the web uses a PUT).</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterConversationsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/conversations";
    internal const string MessagesPath = "messages";
    internal const string ReadPath = "read";
    internal const string UnreadCountPath = "unread-count";

    [HttpGet]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "My conversations with candidates, most recently active first, with the unread count of each (archived ones only on request)")]
    public async Task<ActionResult<ListItemsModel<ConversationListModel>>> GetList([FromQuery] Guid? ticketId = null, [FromQuery] bool includeArchived = false)
        => Ok(await mediator.Send(new GetConversationsMessageQuery(ticketId, includeArchived)));

    [HttpGet(UnreadCountPath)]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Unread messages across my non-archived conversations (the Messages tab badge)")]
    public async Task<ActionResult<UnreadCountModel>> GetUnreadCount()
        => Ok(await mediator.Send(new GetUnreadCountMessageQuery()));

    [HttpGet($"{{{nameof(conversationId)}:guid}}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "One conversation with its messages, oldest first (does not mark it read)")]
    public async Task<ActionResult<ConversationModel>> Get([FromRoute, Required] Guid conversationId)
        => Ok(await mediator.Send(new GetConversationMessageQuery(conversationId)));

    [HttpPost]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Messages a ticket's candidate: starts a conversation, or posts into the existing one for that ticket")]
    public async Task<ActionResult<ConversationModel>> Create([FromBody, Required] CreateConversationModel model)
        => StatusCode(StatusCodes.Status201Created, await mediator.Send(new CreateConversationMessageCommand(model)));

    [HttpPost($"{{{nameof(conversationId)}:guid}}/{MessagesPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Replies in a conversation")]
    public async Task<ActionResult<MessageModel>> CreateReply([FromRoute, Required] Guid conversationId, [FromBody, Required] CreateMessageModel model)
        => StatusCode(StatusCodes.Status201Created, await mediator.Send(new PostMessageMessageCommand(conversationId, model)));

    [HttpPost($"{{{nameof(conversationId)}:guid}}/{ReadPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Marks a conversation read for me")]
    public async Task<ActionResult<ConversationModel>> ExecuteMarkRead([FromRoute, Required] Guid conversationId)
        => Ok(await mediator.Send(new MarkReadMessageCommand(conversationId)));
}
