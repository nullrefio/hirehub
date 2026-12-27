using MediatR;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Queries;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;
using Nullref.HireHub.Services.Core.Features.Client.Commands;
using Nullref.HireHub.Services.Core.Features.Client.Models;
using Nullref.HireHub.Services.Core.Features.Client.Queries;
using Nullref.HireHub.Services.Core.Features.Summary.Models;
using Nullref.HireHub.Services.Core.Features.Summary.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Clients, their facilities and their business contacts (Chunk 57a, AGENCY-WORKFLOW-PLAN.md). Reading needs only a signed-in staff user (like <c>users/me</c> and the desk): the job form and the assignment form
/// pick a facility from it, whoever may edit those. Writing is <c>ManageClients</c>. Nothing is deleted: a client, facility or contact is retired by saving it with <c>isActive</c> false. Open-job and placement counts
/// on a client are limited to jobs the caller may see (a confidential job is never counted for someone who cannot see it). Contacts are business contacts, never candidates.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class ClientController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "clients";
    internal const string FacilitiesPath = "facilities";
    internal const string ContactsPath = "contacts";
    internal const string SummaryPath = "summary";
    internal const string ScorecardPath = "scorecard";
    internal const string CredentialRequirementsPath = "credential-requirements";

    [HttpGet]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets a page of clients by name, with facility, open-job and placement counts")]
    public async Task<ActionResult<PaginatedResponseModel<ClientModel>>> GetList([FromQuery, Required] ClientListQueryModel query)
        => Ok(await mediator.Send(new ListClientQuery(query)));

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets a client by id")]
    public async Task<ActionResult<ClientModel>> Get([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetClientQuery(id)));

    /// <summary>The Summary tab of a client (Chunk 57b): open jobs and openings, live candidates by stage, running placements, those ending within 28 days, the credentials required (its open jobs' and its own) and the submittals still waiting
    /// for the client. Any signed-in staff user may read it; every figure is limited to the jobs and candidates the caller may see (a confidential job is left out for someone who cannot see it). No rates.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{SummaryPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the summary of a client (work in progress at its facilities)")]
    public async Task<ActionResult<SummaryModel>> GetSummary([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetClientSummaryQuery(id)));

    /// <summary>The scorecard of a client (Chunk 65a): how fast it answers, how many submittals become interviews and starts, how often openings fill, how fast we submit, how often assignments extend and, with ViewRates, the gross profit, each beside the agency figure and with weekly trends.
    /// Dates are calendar days (yyyy-MM-dd, UTC); omitted, the trailing 90 days ending today. More than 366 days or from after to is a 422. ViewAnalytics only; without ViewRates the money figures are null (not a 403).</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{ScorecardPath}")]
    [HasPermission(PermissionConstants.ViewAnalytics)]
    [SwaggerOperation(Summary = "Gets the scorecard of a client: response time, conversion, fill rate, speed to submit, extension rate and GP, with the agency figure beside each")]
    public async Task<ActionResult<ClientScorecardReportModel>> GetScorecard([FromRoute, Required] Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var (rangeFrom, rangeTo) = AnalyticsRanges.Days(from, to);
        return Ok(await mediator.Send(new GetClientScorecardAnalyticsQuery(id, rangeFrom, rangeTo)));
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Creates a client")]
    public async Task<ActionResult<ClientModel>> Create([FromBody, Required] SaveClientModel model)
        => Ok(await mediator.Send(new CreateClientCommand(model)));

    /// <summary>Edits a client. Clients are never deleted: save it with <c>isActive</c> false to retire it.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Updates a client by id")]
    public async Task<ActionResult<ClientModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveClientModel model)
        => Ok(await mediator.Send(new UpdateClientCommand(id, model)));

    /// <summary>Every facility of every client, by client then name: what the job form's and assignment form's facility picker lists. Retired facilities (and those of retired clients) only with <c>includeInactive</c>.</summary>
    [HttpGet(FacilitiesPath)]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the facilities of all clients, grouped by client (the facility picker)")]
    public async Task<ActionResult<ListItemsModel<FacilityModel>>> GetAllFacilities([FromQuery] bool includeInactive = false)
        => Ok(await mediator.Send(new ListFacilitiesClientQuery(null, includeInactive)));

    [HttpGet($"{{{nameof(id)}:guid}}/{FacilitiesPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the facilities of one client")]
    public async Task<ActionResult<ListItemsModel<FacilityModel>>> GetFacilities([FromRoute, Required] Guid id, [FromQuery] bool includeInactive = false)
        => Ok(await mediator.Send(new ListFacilitiesClientQuery(id, includeInactive)));

    [HttpPost($"{{{nameof(id)}:guid}}/{FacilitiesPath}")]
    [HasPermission(PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Adds a facility to a client")]
    public async Task<ActionResult<FacilityModel>> CreateFacility([FromRoute, Required] Guid id, [FromBody, Required] SaveFacilityModel model)
        => Ok(await mediator.Send(new CreateFacilityClientCommand(id, model)));

    [HttpPut($"{{{nameof(id)}:guid}}/{FacilitiesPath}/{{{nameof(facilityId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Updates a facility of a client (save it with isActive false to retire it)")]
    public async Task<ActionResult<FacilityModel>> UpdateFacility([FromRoute, Required] Guid id, [FromRoute, Required] Guid facilityId, [FromBody, Required] SaveFacilityModel model)
        => Ok(await mediator.Send(new UpdateFacilityClientCommand(id, facilityId, model)));

    [HttpGet($"{{{nameof(id)}:guid}}/{ContactsPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the business contacts of one client, primary first")]
    public async Task<ActionResult<ListItemsModel<ClientContactModel>>> GetContacts([FromRoute, Required] Guid id, [FromQuery] bool includeInactive = false)
        => Ok(await mediator.Send(new ListContactsClientQuery(id, includeInactive)));

    [HttpPost($"{{{nameof(id)}:guid}}/{ContactsPath}")]
    [HasPermission(PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Adds a business contact to a client")]
    public async Task<ActionResult<ClientContactModel>> CreateContact([FromRoute, Required] Guid id, [FromBody, Required] SaveClientContactModel model)
        => Ok(await mediator.Send(new CreateContactClientCommand(id, model)));

    [HttpPut($"{{{nameof(id)}:guid}}/{ContactsPath}/{{{nameof(contactId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Updates a business contact of a client (save it with isActive false when they leave)")]
    public async Task<ActionResult<ClientContactModel>> UpdateContact([FromRoute, Required] Guid id, [FromRoute, Required] Guid contactId, [FromBody, Required] SaveClientContactModel model)
        => Ok(await mediator.Send(new UpdateContactClientCommand(id, contactId, model)));

    /// <summary>The credential types the client, and each of its facilities, ask for (Chunk 57c): added to the requirements of every job at its facilities when readiness is worked out, so the board card's pill, the move warning,
    /// the Offer block and the ticket drawer all count them. Any signed-in staff user may read it (like the rest of the client page); the facility name is on each facility-scoped row.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{CredentialRequirementsPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the credential types a client and its facilities ask for")]
    public async Task<ActionResult<ListItemsModel<ClientCredentialRequirementModel>>> GetCredentialRequirements([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new ListClientCredentialRequirementQuery(id)));

    /// <summary>Replaces one scope of the client's requirements: the client-wide set, or one facility's when <c>facilityId</c> is given. The other scope is untouched.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{CredentialRequirementsPath}")]
    [HasPermission(PermissionConstants.ManageClients)]
    [SwaggerOperation(Summary = "Replaces the credential types a client (or one of its facilities) asks for with the set given (required or nice to have)")]
    public async Task<ActionResult<ListItemsModel<ClientCredentialRequirementModel>>> UpdateCredentialRequirements([FromRoute, Required] Guid id, [FromBody, Required] SetClientCredentialRequirementsModel model)
        => Ok(await mediator.Send(new ReplaceClientCredentialRequirementCommand(id, model)));
}
