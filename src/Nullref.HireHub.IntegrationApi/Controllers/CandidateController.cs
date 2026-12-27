using MediatR;
using Microsoft.AspNetCore.RateLimiting;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.IntegrationApi.Limits;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.Integration.Commands;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Queries;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// The candidates an integration client sends (INTEGRATION-API-SPEC.md 6.4, Chunk 46d). The caller is the token's client
/// (IIntegrationClientContextService, filled by the middleware), never something in the body or the route, and a candidate
/// is reachable only through this client's own external id: another client's id is a 404 <c>candidate_not_found</c>, the
/// same as an unknown one. The API never takes a resume URL to fetch (server-side request forgery).
/// Candidates are WRITTEN in batches only (<c>:batch</c>, <c>:unlink</c>, <c>:resumes</c>); there is no single-candidate PUT, resume PUT or DELETE.
/// Only <c>GET /candidates/{externalId}</c> reads one.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class CandidateController(IMediator mediator) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "candidates";
    internal const string BatchPath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:batch";
    internal const string UnlinkPath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:unlink";
    internal const string ResumesPath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:resumes";

    [HttpPost(BatchPath)]
    [SwaggerOperation(Summary = "Creates or updates up to 250 candidates under the client's own ids, looked up and written together; a first write is matched to an existing HireHub candidate by email; always 200 with one result per item, in order (Created, Updated, Ignored for a sourceUpdatedAt older than the stored one, or Failed with a code such as email_belongs_to_another_candidate, validation_failed or duplicate_in_batch), so one bad candidate does not stop the rest; an empty or oversized list is 422")]
    public async Task<ActionResult<IntegrationCandidateBatchResultModel>> ExecuteUpsertBatch([FromBody, Required] BatchUpsertIntegrationCandidatesModel model)
        => Ok(await mediator.Send(new UpsertBatchIntegrationCandidateCommand(model)));

    [HttpGet($"{{{nameof(externalId)}}}")]
    [SwaggerOperation(Summary = "Gets the candidate as this client sent it; any other client's id is a 404 candidate_not_found")]
    public async Task<ActionResult<IntegrationCandidateModel>> Get([FromRoute, Required] string externalId)
        => Ok(await mediator.Send(new GetIntegrationCandidateQuery(externalId)));

    [HttpPost(UnlinkPath)]
    [SwaggerOperation(Summary = "Unlinks this client from up to 250 candidates and audits it; HireHub keeps the candidates, their applications and resumes; always 200 with one result per item, in order (Updated, or Failed with candidate_not_found for an unknown or another client's id)")]
    public async Task<ActionResult<IntegrationCandidateBatchResultModel>> ExecuteUnlinkBatch([FromBody, Required] IntegrationCandidateActionBatchModel model)
        => Ok(await mediator.Send(new UnlinkBatchIntegrationCandidateCommand(model)));

    // The request body limit (up to 20 files of 10 MB plus multipart framing) is RequestBodyLimitMiddleware's, from IntegrationLimitsOptions.MaxBatchResumeBodyBytes;
    // MVC's own multipart limit (128 MB by default) would refuse a full batch, so it is raised to the same number for this action.
    [HttpPost(ResumesPath)]
    [EnableRateLimiting(IntegrationRateLimitExtensions.UploadPolicyName)]
    [Consumes("multipart/form-data")]
    [RequestFormLimits(MultipartBodyLengthLimit = IntegrationLimitsOptions.DefaultMaxBatchResumeBodyBytes)]
    [SwaggerOperation(Summary = "Uploads or replaces the resumes of up to 20 candidates: multipart/form-data with the repeated fields externalIds (text) and files (PDF, DOC or DOCX, at most 10 MB each), paired by position; the two counts must match (422 otherwise); the latest upload wins and nothing is parsed; always 200 with one result per item, in order (Updated, or Failed with candidate_not_found, validation_failed or payload_too_large for a file over 10 MB); one request uses one upload rate-limit permit")]
    public async Task<ActionResult<IntegrationCandidateBatchResultModel>> ExecuteUploadResumeBatch(
        [FromForm(Name = "externalIds"), Required] List<string> externalIds,
        [FromForm(Name = "files"), Required] List<IFormFile> files)
    {
        // The envelope, checked before any file is read into memory.
        if (files.Count == 0 || files.Count > UploadIntegrationCandidateResumesModel.MaxItems)
            throw new RequestValidationException("files", $"files must hold 1 to {UploadIntegrationCandidateResumesModel.MaxItems} resumes.");
        if (externalIds.Count != files.Count)
            throw new RequestValidationException("externalIds", $"externalIds and files are paired by position, so they must have the same count (got {externalIds.Count} externalIds and {files.Count} files).");

        var items = new List<UploadIntegrationCandidateResumeItemModel>(files.Count);
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var item = new UploadIntegrationCandidateResumeItemModel { ExternalId = externalIds[i] ?? string.Empty, FileName = file.FileName, ContentType = file.ContentType };

            // A file over the limit fails its own item (413 payload_too_large) without being read into memory; the others still apply.
            if (file.Length > ResumeUploadConstraints.MaxBytes)
            {
                item.TooLarge = true;
            }
            else
            {
                using var stream = new MemoryStream((int)file.Length);
                await file.CopyToAsync(stream);
                item.FileBytes = stream.ToArray();
            }

            items.Add(item);
        }

        return Ok(await mediator.Send(new UploadResumeBatchIntegrationCandidateCommand(new UploadIntegrationCandidateResumesModel { Items = items })));
    }
}
