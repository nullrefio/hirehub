using MediatR;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>
/// The credential wallet (MOBILE-APP-PLAN.md section 6.3, phase 2): the document types the agency accepts, and the candidate's own documents. CandidateBearer only; the wallet is always the
/// session's, never named in the request, and a credential of someone else is a 404. The file is only ever returned by <c>GET .../{id}/file</c> after the ownership check, never by a URL. Uploads
/// are multipart: the details as form fields and the file as <c>file</c>; the service enforces 15 MB, the content-type allow-list and the magic-byte check.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateCredentialsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate";
    internal const string TypesPath = "credential-types";
    internal const string CredentialsPath = "credentials";
    internal const string FilePath = "file";

    /// <summary>The request body is the file plus a few small fields; the size limit leaves room for the form framing around the largest allowed file.</summary>
    private const long RequestLimit = CredentialFileRules.MaxBytes + 1024 * 1024;

    [HttpGet(TypesPath)]
    [SwaggerOperation(Summary = "The document types the agency accepts in the wallet, in picker order, with what each one's details form must ask for")]
    public async Task<ActionResult<ListItemsModel<CredentialTypeModel>>> GetListTypes()
        => Ok(await mediator.Send(new ListTypesCandidateCredentialQuery()));

    [HttpGet(CredentialsPath)]
    [SwaggerOperation(Summary = "My wallet: every document I uploaded, newest first, with its review status and expiry state")]
    public async Task<ActionResult<ListItemsModel<CandidateCredentialModel>>> GetList()
        => Ok(await mediator.Send(new ListCandidateCredentialQuery()));

    [HttpPost(CredentialsPath)]
    [RequestSizeLimit(RequestLimit)]
    [Consumes("multipart/form-data")]
    [SwaggerOperation(Summary = "Adds a document to my wallet (multipart: credentialTypeId, number, issuingState, issuedOn, expiresOn and the file); it starts as Submitted")]
    public async Task<ActionResult<CandidateCredentialModel>> Create([FromForm, Required] CredentialUploadForm form)
    {
        var model = new CreateCandidateCredentialModel
        {
            CredentialTypeId = form.CredentialTypeId,
            Details = form.ToDetails(),
            File = await ReadFile(form.File),
            UploadedVia = CredentialUploadSourceConstants.Mobile,
        };
        return StatusCode(StatusCodes.Status201Created, await mediator.Send(new CreateCandidateCredentialCommand(model)));
    }

    [HttpGet($"{CredentialsPath}/{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "One of my documents")]
    public async Task<ActionResult<CandidateCredentialModel>> Get([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetCandidateCredentialQuery(id)));

    [HttpPut($"{CredentialsPath}/{{{nameof(id)}:guid}}")]
    [RequestSizeLimit(RequestLimit)]
    [Consumes("multipart/form-data")]
    [SwaggerOperation(Summary = "Changes a document's details and optionally replaces its file (multipart; the file is optional); a change sends it back to Submitted")]
    public async Task<ActionResult<CandidateCredentialModel>> Update([FromRoute, Required] Guid id, [FromForm, Required] CredentialUpdateForm form)
    {
        var model = new UpdateCandidateCredentialModel
        {
            Details = form.ToDetails(),
            File = form.File == null ? null : await ReadFile(form.File),
        };
        return Ok(await mediator.Send(new UpdateCandidateCredentialCommand(id, model)));
    }

    [HttpDelete($"{CredentialsPath}/{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "Removes one of my documents and its file")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new DeleteCandidateCredentialCommand(id));
        return NoContent();
    }

    [HttpGet($"{CredentialsPath}/{{{nameof(id)}:guid}}/{FilePath}")]
    [SwaggerOperation(Summary = "Downloads the file of one of my documents (never a public URL: ownership is checked on every request)")]
    public async Task<IActionResult> GetFile([FromRoute, Required] Guid id)
    {
        var file = await mediator.Send(new GetFileCandidateCredentialQuery(id));
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    private static async Task<CredentialFileUploadModel> ReadFile(IFormFile file)
    {
        // The early check keeps an oversize file out of memory; the service re-checks the bytes it is given.
        if (file.Length > CredentialFileRules.MaxBytes)
            throw new CodedUnprocessableException("file_too_large", $"The file is larger than {CredentialFileRules.MaxBytes / (1024 * 1024)} MB.");

        using var stream = new MemoryStream();
        await file.CopyToAsync(stream);
        return new CredentialFileUploadModel { FileName = file.FileName ?? string.Empty, ContentType = file.ContentType ?? string.Empty, Content = stream.ToArray() };
    }
}

/// <summary>The multipart fields of <c>POST candidate/credentials</c>.</summary>
public class CredentialUploadForm
{
    [Required]
    public Guid CredentialTypeId { get; set; }

    public string? Number { get; set; }

    public string? IssuingState { get; set; }

    public DateOnly? IssuedOn { get; set; }

    public DateOnly? ExpiresOn { get; set; }

    [Required]
    public IFormFile File { get; set; } = null!;

    internal CredentialDetailsModel ToDetails() => new() { Number = Number, IssuingState = IssuingState, IssuedOn = IssuedOn, ExpiresOn = ExpiresOn };
}

/// <summary>The multipart fields of <c>PUT candidate/credentials/{id}</c>: the new details, and a replacement file only when there is one.</summary>
public class CredentialUpdateForm
{
    public string? Number { get; set; }

    public string? IssuingState { get; set; }

    public DateOnly? IssuedOn { get; set; }

    public DateOnly? ExpiresOn { get; set; }

    public IFormFile? File { get; set; }

    internal CredentialDetailsModel ToDetails() => new() { Number = Number, IssuingState = IssuingState, IssuedOn = IssuedOn, ExpiresOn = ExpiresOn };
}
