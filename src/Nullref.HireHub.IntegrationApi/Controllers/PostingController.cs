using MediatR;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Queries;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// HireHub's published jobs, read-only, for syndication (INTEGRATION-API-SPEC.md 6.3, Chunk 46c). Opt-in per client: a
/// client without the postings permission gets 403 <c>postings_not_enabled</c>; one with it sees every publicly visible
/// job (its own, other clients' and HireHub's). Confidential jobs never appear.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class PostingController(IMediator mediator) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "postings";
    internal const string QuestionsPath = "questions";

    [HttpGet]
    [SwaggerOperation(Summary = "The publicly visible jobs as a change feed; with updatedSince it also returns jobs taken down since as tombstones (isAvailable: false, id only)")]
    public async Task<ActionResult<IntegrationFeedModel<IntegrationPostingModel>>> GetList([FromQuery] ListIntegrationPostingsModel query)
        => Ok(await mediator.Send(new ListIntegrationPostingQuery(query)));

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "One publicly visible posting with its description; anything else is a 404 job_not_found")]
    public async Task<ActionResult<IntegrationPostingModel>> Get([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetIntegrationPostingQuery(id)));

    [HttpGet($"{{{nameof(id)}:guid}}/{QuestionsPath}")]
    [SwaggerOperation(Summary = "The posting's screener questions (id is the key of an application's answers), without confidential fields")]
    public async Task<ActionResult<List<IntegrationQuestionModel>>> GetQuestions([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetQuestionsIntegrationPostingQuery(id)));
}
