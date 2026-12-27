using MediatR;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Commands;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Queries;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>Admin spam-blocklist CRUD (TIER0-CHUNK22-SPEC.md §10, FEATURES.md §5.10) — the only
/// REST-callable surface of IApplicationIntegrityService; IsBlocklisted/EvaluateHeuristics are
/// internal-caller-only (AnonymousApplicationService), never exposed here (Decision 10).
///
/// The spec's own §10 text describes a single class-level [HasPermission(ManageApplicationIntegrity)]
/// "matching OutcomeReasonController's own class-level shape" — that premise is false and was
/// already caught and resolved in this chunk's Session 0/its lead-session follow-up (see
/// PROGRESS.md): HasPermissionAttribute is [AttributeUsage(AttributeTargets.Method,
/// AllowMultiple = true)], method-only, so a class-level use would not compile.
/// OutcomeReasonController itself repeats [HasPermission(ManageOutcomeReasons)] on every action,
/// not once at class level (confirmed by reading it directly) — this controller does the same,
/// repeating [HasPermission(ManageApplicationIntegrity)] on each of its three actions.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class ApplicationIntegrityController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "application-integrity";
    internal const string BlocklistPath = "blocklist";

    [HttpGet($"{BlocklistPath}")]
    [HasPermission(PermissionConstants.ManageApplicationIntegrity)]
    [SwaggerOperation(Summary = "Gets a list of application-integrity blocklist entries")]
    public async Task<ActionResult<ListItemsModel<SpamBlocklistEntryModel>>> GetListBlocklistEntries()
    {
        var query = new ListBlocklistEntriesApplicationIntegrityQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{BlocklistPath}")]
    [HasPermission(PermissionConstants.ManageApplicationIntegrity)]
    [SwaggerOperation(Summary = "Adds an application-integrity blocklist entry")]
    public async Task<ActionResult<SpamBlocklistEntryModel>> ExecuteAddBlocklistEntry([FromBody, Required] SaveSpamBlocklistEntryModel model)
    {
        try
        {
            var command = new AddBlocklistEntryApplicationIntegrityCommand(model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (DuplicateSpamBlocklistEntryException ex)
        {
            // Same "duplicate -> 409 with message" convention PublicApplicationController.Apply's
            // own catch (DuplicateApplicationException) block already uses, and the same shape
            // TenantController/UserAccountController established first (CONVENTIONS.md §0
            // Decision 11's reused precedent).
            return Conflict(new { error = ex.Message });
        }
    }

    [HttpDelete($"{BlocklistPath}/{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageApplicationIntegrity)]
    [SwaggerOperation(Summary = "Removes an application-integrity blocklist entry by id")]
    public async Task<IActionResult> DeleteBlocklistEntry([FromRoute, Required] Guid id)
    {
        try
        {
            var command = new RemoveBlocklistEntryApplicationIntegrityCommand(id);
            await mediator.Send(command);
            return NoContent();
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }
}
