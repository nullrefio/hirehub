using MediatR;
using Nullref.HireHub.Services.Core.Features.Application.Commands;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Queries;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous public-application API (TIER0-CHUNK7-SPEC.md §9) — the first anonymous WRITE
/// surface this codebase has, alongside PublicCareerSiteController's read-only anonymous surface
/// from Chunk 6. Same pattern that controller already established: [AllowAnonymous] because
/// there is no authenticated caller at all (IUserContextService.UserId is never set here, only
/// TenantId, via PublicTenantResolutionMiddleware); [HasPermissionSkipValidate] to satisfy the
/// repo-wide "every action opts in or explicitly out" validation (CONVENTIONS.md §9) without
/// silently failing that check. A new, tighter "public-application" rate-limit policy applies
/// here rather than reusing "public-career-site" — this surface writes, that one only reads
/// (TIER0-CHUNK7-SPEC.md §0 Decision 10).
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any
/// action here runs, same as PublicCareerSiteController.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}/{{jobId:guid}}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class PublicApplicationController(IMediator mediator)
    : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "jobs";
    internal const string QuestionsPath = "questions";
    internal const string ResumePath = "resume";
    internal const string ApplyPath = "apply";
    internal const string FunnelEventsPath = "funnel-events";

    [HttpGet($"{QuestionsPath}")]
    [SwaggerOperation(Summary = "Gets the screener questions for a public job posting by job id")]
    public async Task<ActionResult<ListItemsModel<JobQuestionModel>>> GetQuestions([FromRoute, Required] Guid jobId)
    {
        // Same local not-found workaround PublicCareerSiteController.GetJob already uses — no
        // global exception-to-HTTP-status mapping exists anywhere in this project (src/AGENTS.md
        // Known Gaps). ThrowIfNotFound() throws EntityNotFoundException, not
        // System.Collections.Generic.KeyNotFoundException.
        try
        {
            var query = new GetQuestionsAnonymousApplicationQuery(jobId);
            var result = await mediator.Send(query);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost($"{ResumePath}")]
    [RequestSizeLimit(ResumeUploadConstraints.MaxBytes)]
    [Consumes("multipart/form-data")]
    [SwaggerOperation(Summary = "Uploads and parses a candidate's resume for a public job posting by job id")]
    public async Task<ActionResult<UploadResumeResponse>> UploadResume([FromRoute, Required] Guid jobId, [Required] IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest("A resume file is required.");

        if (file.Length > ResumeUploadConstraints.MaxBytes)
            return BadRequest($"Resume exceeds the {ResumeUploadConstraints.MaxBytes / (1024 * 1024)} MB limit.");

        if (!ResumeUploadConstraints.AllowedContentTypes.Contains(file.ContentType))
            return BadRequest($"Unsupported content type '{file.ContentType}'. Allowed: PDF, DOC, DOCX.");

        using var stream = new MemoryStream();
        await file.CopyToAsync(stream);
        var bytes = stream.ToArray();

        var storeCommand = new StoreResumeStorageCommand(bytes, file.ContentType);
        var storageKey = await mediator.Send(storeCommand);

        // TIER0-CHUNK8-SPEC.md §0 Decision 5: purely additive — the storage-key/filename payload
        // this action already returned is unchanged, ParsedFields is new. A parse failure never
        // affects this response beyond ParsedFields being null (Decision 3).
        var fileExtension = Path.GetExtension(file.FileName).TrimStart('.');
        var parseQuery = new ParseResumeParsingQuery(bytes, fileExtension);
        var parsedFields = await mediator.Send(parseQuery);

        return Ok(new UploadResumeResponse { ResumeStorageKey = storageKey, ResumeFileName = file.FileName, ParsedFields = parsedFields });
    }

    [HttpPost($"{ApplyPath}")]
    [SwaggerOperation(Summary = "Submits a candidate's application for a public job posting by job id")]
    public async Task<ActionResult<TicketModel>> ExecuteApply([FromRoute, Required] Guid jobId, [FromBody, Required] SubmitApplicationModel model)
    {
        try
        {
            var command = new SubmitAnonymousApplicationCommand(jobId, model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
        catch (DuplicateApplicationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (ApplicationBlockedException)
        {
            // Deliberately generic (TIER0-CHUNK22-SPEC.md §0 Decision 11) — never reveal which of
            // email/domain/IP matched, or that a blocklist exists at all.
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Unable to process this application." });
        }
    }

    [HttpPost($"{FunnelEventsPath}")]
    [SwaggerOperation(Summary = "Records application-funnel events for a public job posting by job id")]
    public async Task<IActionResult> UpdateNoReturnRecordFunnelEvents([FromRoute, Required] Guid jobId, [FromBody, Required] List<FunnelEventModel> events)
    {
        var command = new RecordFunnelEventsAnonymousApplicationCommand(jobId, new RecordFunnelEventsAnonymousApplicationModel { Events = events });
        await mediator.Send(command);
        return NoContent();
    }
}

public class UploadResumeResponse
{
    public string ResumeStorageKey { get; set; } = string.Empty;

    public string ResumeFileName { get; set; } = string.Empty;

    /// <summary>Additive (TIER0-CHUNK8-SPEC.md §0 Decision 5) — best-effort autofill for the
    /// Angular apply form. Null when parsing failed or wasn't possible; that's success, not
    /// partial failure (Decision 3). The candidate can still see and edit every autofilled value
    /// before submitting — a parsed value only ever reaches Ticket/Candidate data through the
    /// candidate's own confirmed SubmitApplicationModel, exactly as before this chunk.</summary>
    public ParsedResumeFieldsModel? ParsedFields { get; set; }
}
