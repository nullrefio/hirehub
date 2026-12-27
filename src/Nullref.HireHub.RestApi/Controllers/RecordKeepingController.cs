using MediatR;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Commands;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Models;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Legal-hold and retention-policy administration, plus the "comparable position" compliance
/// lookup (TIER0-CHUNK21-SPEC.md §0 Decision 16, §10). Deliberately mixes two different
/// permissions across its actions — every hold/retention-policy CRUD route is gated by the new
/// ManageRecordRetention (Decision 16: holds and retention policy are two halves of exactly one
/// capability, matching ManageCompanySettings/ManageCustomFields/ManageOutcomeReasons's own "one
/// small admin surface, one permission" precedent) while GetComparablePositions reuses
/// ViewAuditLog (Decision 15 — this is the same "answer a charge after the fact" capability
/// TIER0-CHUNK3-SPEC.md created that permission for, not a new one). Per-action [HasPermission] is
/// therefore required here, not a class-level attribute, the same shape AnalyticsController's own
/// doc comment already establishes for this codebase's [HasPermission]
/// ([AttributeUsage(AttributeTargets.Method, ...)] does not allow a class-level attribute at all)
/// — but here the per-action requirement isn't just mechanical, since the two permissions genuinely
/// differ action to action.
///
/// IRecordKeepingService's interface methods carry [QueryMethod]/[CommandMethod]
/// (Nullref.Analyzers.CommandQueryGenerator, Session 3) so this controller dispatches through
/// IMediator the same way every other controller in this project calls its own feature service.
/// IRetentionPurgeService is deliberately NOT exposed here or anywhere else in RestApi — it is
/// background-only (Decision 16, confirmed unchanged by Session 4/4b), called only from
/// AutomationPollingBackgroundService's third loop.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class RecordKeepingController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "record-keeping";
    internal const string LegalHoldsPath = "legal-holds";
    internal const string ClosePath = "close";
    internal const string RetentionPoliciesPath = "retention-policies";
    internal const string HistoryPath = "history";
    internal const string ComparablePositionsPath = "comparable-positions";
    internal const string DataDeletionRequestsPath = "data-deletion-requests";

    [HttpPost($"{LegalHoldsPath}")]
    [HasPermission(PermissionConstants.ManageRecordRetention)]
    [SwaggerOperation(Summary = "Opens a legal hold on a ticket or a job")]
    public async Task<ActionResult<LegalHoldModel>> ExecuteOpenHold([FromBody, Required] OpenLegalHoldModel model)
    {
        var result = await mediator.Send(new OpenHoldRecordKeepingCommand(model));
        return Ok(result);
    }

    [HttpPost($"{LegalHoldsPath}/{{{nameof(holdId)}:guid}}/{ClosePath}")]
    [HasPermission(PermissionConstants.ManageRecordRetention)]
    [SwaggerOperation(Summary = "Closes an open legal hold by id")]
    public async Task<ActionResult<LegalHoldModel>> ExecuteCloseHold([FromRoute, Required] Guid holdId)
    {
        var result = await mediator.Send(new CloseHoldRecordKeepingCommand(holdId));
        return Ok(result);
    }

    [HttpGet($"{LegalHoldsPath}")]
    [HasPermission(PermissionConstants.ManageRecordRetention)]
    [SwaggerOperation(Summary = "Lists legal holds, optionally filtered by scope and/or scope id")]
    public async Task<ActionResult<ListItemsModel<LegalHoldModel>>> GetListHolds([FromQuery] LegalHoldScopeConstants? scope, [FromQuery] Guid? scopeId)
    {
        var result = await mediator.Send(new ListHoldsRecordKeepingQuery(scope, scopeId));
        return Ok(result);
    }

    /// <summary>Sets (rotates) the current retention policy for a record class — closes whatever
    /// row is currently open and opens a new one (RecordKeepingService.SetRetentionPolicy).</summary>
    [HttpPost($"{RetentionPoliciesPath}")]
    [HasPermission(PermissionConstants.ManageRecordRetention)]
    [SwaggerOperation(Summary = "Sets the current retention policy for a record class")]
    public async Task<ActionResult<RetentionPolicyModel>> ExecuteSetRetentionPolicy([FromBody, Required] SetRetentionPolicyModel model)
    {
        var result = await mediator.Send(new SetRetentionPolicyRecordKeepingCommand(model));
        return Ok(result);
    }

    [HttpGet($"{RetentionPoliciesPath}/{{{nameof(recordClass)}}}")]
    [HasPermission(PermissionConstants.ManageRecordRetention)]
    [SwaggerOperation(Summary = "Gets the current retention policy for a record class, if one has been set")]
    public async Task<ActionResult<RetentionPolicyModel?>> GetCurrentRetentionPolicy([FromRoute, Required] RecordClassConstants recordClass)
    {
        var result = await mediator.Send(new GetCurrentRetentionPolicyRecordKeepingQuery(recordClass));
        return Ok(result);
    }

    [HttpGet($"{RetentionPoliciesPath}/{{{nameof(recordClass)}}}/{HistoryPath}")]
    [HasPermission(PermissionConstants.ManageRecordRetention)]
    [SwaggerOperation(Summary = "Gets the full effective-dated history of retention policies for a record class")]
    public async Task<ActionResult<ListItemsModel<RetentionPolicyModel>>> GetRetentionPolicyHistory([FromRoute, Required] RecordClassConstants recordClass)
    {
        var result = await mediator.Send(new GetRetentionPolicyHistoryRecordKeepingQuery(recordClass));
        return Ok(result);
    }

    /// <summary>The candidates' data-deletion requests made in the mobile app (MOBILE-APP-PLAN.md section 8, Apple 5.1.1(v)): the to-do list for staff, who carry the
    /// deletion out with the existing tools. ManageRecordRetention, like the holds that may forbid a deletion.</summary>
    [HttpGet($"{DataDeletionRequestsPath}")]
    [HasPermission(PermissionConstants.ManageRecordRetention)]
    [SwaggerOperation(Summary = "Lists candidates' data-deletion requests from the mobile app, oldest first, optionally by status")]
    public async Task<ActionResult<ListItemsModel<DataDeletionRequestModel>>> GetListDataDeletionRequests([FromQuery] CandidateDataDeletionStatusConstants? status)
    {
        var result = await mediator.Send(new ListDataDeletionRequestsRecordKeepingQuery(status));
        return Ok(result);
    }

    /// <summary>Reconstructs every candidate's stage on a job as of a past date, alongside their
    /// current stage (TIER0-CHUNK21-SPEC.md §0 Decision 15) — reuses TicketStageTransition
    /// verbatim, no new table. ViewAuditLog-gated, not ManageRecordRetention: this is a
    /// compliance/audit read of existing candidate pipeline history, the same "investigate
    /// something after the fact" capability AuditController.Search already uses this permission
    /// for, not the hold/retention-policy administration surface the rest of this controller
    /// gates.</summary>
    [HttpGet($"{ComparablePositionsPath}")]
    [HasPermission(PermissionConstants.ViewAuditLog)]
    [SwaggerOperation(Summary = "Reconstructs each candidate's pipeline stage on a job as of a past date, alongside their current stage")]
    public async Task<ActionResult<ListItemsModel<ComparablePositionModel>>> GetComparablePositions([FromQuery, Required] Guid jobId, [FromQuery, Required] DateTime asOfDate)
    {
        var result = await mediator.Send(new GetComparablePositionsRecordKeepingQuery(jobId, asOfDate));
        return Ok(result);
    }
}
