using Nullref.HireHub.Services.Models;
using Nullref.HireHub.DataStorage.Domain.Types;
using System.Net.Mime;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>
/// Event CV capture (MOBILE-APP-PLAN.md section 11, phase 2c): the recruiter scans a paper CV at an event, reviews what the parsing engine read and creates the candidate, optionally with an application for a
/// job. Both steps need <c>EditCandidates</c>, like the web's candidate creation. Step 1 only stores and parses; nothing is created until step 2.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterCaptureController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/candidates/capture";
    internal const string ConfirmPath = "confirm";

    [HttpPost]
    [HasPermission(PermissionConstants.EditCandidates)]
    [RequestSizeLimit(ResumeUploadConstraints.MaxBytes + 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [SwaggerOperation(Summary = "Uploads a scanned CV (multipart field file: PDF, DOC or DOCX, at most 10 MB) and returns the draft the parser read (name, email, phone, specialty, years) plus the existing candidate with the same email. Nothing is created yet")]
    public async Task<ActionResult<CaptureDraftModel>> ExecuteCapture([FromForm, Required] CaptureUploadForm form)
    {
        if (form.File.Length > ResumeUploadConstraints.MaxBytes)
            throw new CodedUnprocessableException("file_too_large", $"The scan is larger than {ResumeUploadConstraints.MaxBytes / (1024 * 1024)} MB.");

        using var stream = new MemoryStream();
        await form.File.CopyToAsync(stream);
        return Ok(await mediator.Send(new ParseRecruiterCaptureCommand(new CaptureFileModel { FileName = form.File.FileName ?? string.Empty, Content = stream.ToArray() })));
    }

    [HttpPost(ConfirmPath)]
    [HasPermission(PermissionConstants.EditCandidates)]
    [Consumes(MediaTypeNames.Application.Json)]
    [SwaggerOperation(Summary = "Creates the candidate from the reviewed details (source Event, the scan as the resume) and, with jobId, an application for the job. 409 duplicate_candidate (existingCandidateId, existingCandidateName) when the email is already known: repeat with existingCandidateId to use that candidate")]
    public async Task<ActionResult<CaptureResultModel>> ExecuteConfirm([FromBody, Required] CaptureConfirmModel model)
        => Ok(await mediator.Send(new ConfirmRecruiterCaptureCommand(model)));
}

/// <summary>The multipart field of <c>POST recruiter/candidates/capture</c>.</summary>
public class CaptureUploadForm
{
    [Required]
    public IFormFile File { get; set; } = null!;
}
