using Nullref.HireHub.DataStorage.Domain.Types;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>The Approvals screen: what waits for the caller's decision and the decisions themselves. The permissions are the web's: <c>ApproveOffer</c> for an
/// offer, <c>ApproveOpenings</c> for an opening, and the kickoff sign-off is open to whoever holds the role on the job (the web gates it by ViewCandidates on the
/// job and then by the role). The list itself needs no permission: a section the caller may not decide is empty. A decision on something already decided is a
/// coded 409, a note-less rejection a 422.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterApprovalsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter";
    internal const string ApprovePath = "approve";
    internal const string RejectPath = "reject";

    [HttpGet("approvals")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Offers and openings pending my approval and job kickoffs I still have to sign off (a section I have no right to decide is empty)")]
    public async Task<ActionResult<RecruiterApprovalsModel>> GetList()
        => Ok(await mediator.Send(new ListRecruiterApprovalQuery()));

    [HttpPost($"offers/{{{nameof(offerId)}:guid}}/{ApprovePath}")]
    [HasPermission(PermissionConstants.ApproveOffer)]
    [SwaggerOperation(Summary = "Approves an offer pending approval (separation of duties applies: not for an offer on a candidate I scored)")]
    public async Task<ActionResult<ApprovalDecisionResultModel>> ExecuteApproveOffer([FromRoute, Required] Guid offerId, [FromBody] MobileApproveModel? model)
        => Ok(await mediator.Send(new ApproveOfferRecruiterApprovalCommand(offerId, model ?? new MobileApproveModel())));

    [HttpPost($"offers/{{{nameof(offerId)}:guid}}/{RejectPath}")]
    [HasPermission(PermissionConstants.ApproveOffer)]
    [SwaggerOperation(Summary = "Rejects an offer pending approval; the note is required and becomes its rejection reason")]
    public async Task<ActionResult<ApprovalDecisionResultModel>> ExecuteRejectOffer([FromRoute, Required] Guid offerId, [FromBody, Required] MobileRejectApprovalModel model)
        => Ok(await mediator.Send(new RejectOfferRecruiterApprovalCommand(offerId, model)));

    [HttpPost($"openings/{{{nameof(openingId)}:guid}}/{ApprovePath}")]
    [HasPermission(PermissionConstants.ApproveOpenings)]
    [SwaggerOperation(Summary = "Approves an opening pending approval")]
    public async Task<ActionResult<ApprovalDecisionResultModel>> ExecuteApproveOpening([FromRoute, Required] Guid openingId, [FromBody] MobileApproveModel? model)
        => Ok(await mediator.Send(new ApproveOpeningRecruiterApprovalCommand(openingId, model ?? new MobileApproveModel())));

    [HttpPost($"openings/{{{nameof(openingId)}:guid}}/{RejectPath}")]
    [HasPermission(PermissionConstants.ApproveOpenings)]
    [SwaggerOperation(Summary = "Rejects an opening pending approval; the note is required and becomes its close reason")]
    public async Task<ActionResult<ApprovalDecisionResultModel>> ExecuteRejectOpening([FromRoute, Required] Guid openingId, [FromBody, Required] MobileRejectApprovalModel model)
        => Ok(await mediator.Send(new RejectOpeningRecruiterApprovalCommand(openingId, model)));

    [HttpPost($"kickoffs/{{{nameof(jobId)}:guid}}/sign")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Job, nameof(jobId))]
    [SwaggerOperation(Summary = "Signs off a job kickoff in one of my roles on the job (HiringManager, Recruiter or Coordinator)")]
    public async Task<ActionResult<ApprovalDecisionResultModel>> ExecuteSignKickoff([FromRoute, Required] Guid jobId, [FromBody, Required] MobileSignKickoffModel model)
        => Ok(await mediator.Send(new SignKickoffRecruiterApprovalCommand(jobId, model)));
}
