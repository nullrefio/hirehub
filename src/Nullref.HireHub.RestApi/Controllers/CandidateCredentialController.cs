using MediatR;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Staff view of a candidate's credential wallet (MOBILE-APP-PLAN.md section 6.3): list, view, open the file, verify, reject. Reached through the candidate's id, and the credential must belong to
/// that candidate's email. Reading needs ViewCandidates; verifying or rejecting needs EditCandidates. Viewing a credential or its file and verifying or rejecting are written to the audit log by the
/// service. A rejection tells the candidate (DocumentReviewed) with the reason. The file is only served here, to an authenticated user holding the permission, never by a public URL.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}/{{candidateId:guid}}/{CredentialsPath}")]
[Authorize]
public class CandidateCredentialController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidates";
    internal const string CredentialsPath = "credentials";
    internal const string FilePath = "file";
    internal const string VerifyPath = "verify";
    internal const string RejectPath = "reject";

    [HttpGet]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the credentials in a candidate's wallet, newest first")]
    public async Task<ActionResult<ListItemsModel<CandidateCredentialModel>>> GetList([FromRoute, Required] Guid candidateId)
        => Ok(await mediator.Send(new ListStaffCredentialQuery(candidateId)));

    [HttpGet($"{{{nameof(credentialId)}:guid}}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets one credential of a candidate (audited as a view)")]
    public async Task<ActionResult<CandidateCredentialModel>> Get([FromRoute, Required] Guid candidateId, [FromRoute, Required] Guid credentialId)
        => Ok(await mediator.Send(new GetStaffCredentialQuery(candidateId, credentialId)));

    [HttpGet($"{{{nameof(credentialId)}:guid}}/{FilePath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Downloads the file of a candidate's credential (audited as a view)")]
    public async Task<IActionResult> GetFile([FromRoute, Required] Guid candidateId, [FromRoute, Required] Guid credentialId)
    {
        var file = await mediator.Send(new GetFileStaffCredentialQuery(candidateId, credentialId));
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    [HttpPost($"{{{nameof(credentialId)}:guid}}/{VerifyPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Marks a candidate's credential as verified and tells the candidate")]
    public async Task<ActionResult<CandidateCredentialModel>> ExecuteVerify([FromRoute, Required] Guid candidateId, [FromRoute, Required] Guid credentialId)
        => Ok(await mediator.Send(new VerifyStaffCredentialCommand(candidateId, credentialId)));

    [HttpPost($"{{{nameof(credentialId)}:guid}}/{RejectPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Rejects a candidate's credential with a reason the candidate will read, and tells the candidate")]
    public async Task<ActionResult<CandidateCredentialModel>> ExecuteReject([FromRoute, Required] Guid candidateId, [FromRoute, Required] Guid credentialId, [FromBody, Required] RejectCredentialModel model)
        => Ok(await mediator.Send(new RejectStaffCredentialCommand(candidateId, credentialId, model)));
}
