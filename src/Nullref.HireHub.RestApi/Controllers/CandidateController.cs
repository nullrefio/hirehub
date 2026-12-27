using MediatR;
using Nullref.HireHub.Services.Core;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Queries;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;
using Nullref.HireHub.Services.Core.Features.Candidate.Commands;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Queries;
using Nullref.HireHub.Services.Core.Features.Export.Queries;
using Nullref.HireHub.Services.Core.Features.Geography.Models;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class CandidateController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidates";
    internal const string SourceHistoryPath = "source-history";
    internal const string SourcePath = "source";
    internal const string HomeLocationPath = "home-location";
    internal const string ResumePath = "resume";
    internal const string TimelinePath = "timeline";
    internal const string NotesPath = "notes";
    internal const string AssignmentsPath = "assignments";
    internal const string EvaluationSummaryPath = "evaluation-summary";
    internal const string TagsPath = "tags";
    internal const string BulkTagPath = "bulk/tag";
    internal const string ImportPath = "import";
    internal const string ExportPath = "export";
    internal const string ReferPath = "refer";

    [HttpGet]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [HasAudited(AuditSubjectTypeConstants.Candidate, AuditActionConstants.ListView, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, routeParam: null)]
    [SwaggerOperation(Summary = "Gets a paged list of candidates")]
    public async Task<ActionResult<PaginatedResponseModel<CandidateModel>>> GetList([FromQuery, Required] CandidateListQueryModel query)
    {
        var query2 = new ListCandidateQuery(query);
        var result = await mediator.Send(query2);
        return Ok(result);
    }

    /// <summary>Every candidate of the list's filter (<c>search</c>, <c>inTalentPoolOnly</c>, <c>licensedIn</c>, the Chunk 66a bench filters <c>availableWithinDays</c>, <c>specialty</c>, <c>benchState</c> and the Chunk 68c radius filter <c>nearFacilityId</c> / <c>nearZip</c> + <c>withinMiles</c>; paging is ignored) as a CSV file in the importer's five columns. Audited as an export (the service writes the entry).</summary>
    [HttpGet(ExportPath)]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Downloads the candidates list as a CSV file")]
    public async Task<IActionResult> GetExport([FromQuery, Required] CandidateListQueryModel query)
        => CsvFile(await mediator.Send(new GetCandidatesExportQuery(query)));

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [HasAudited(AuditSubjectTypeConstants.Candidate, AuditActionConstants.View, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting)]
    [SwaggerOperation(Summary = "Gets a candidate by id")]
    public async Task<ActionResult<CandidateModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetCandidateQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Creates a candidate")]
    public async Task<ActionResult<CandidateModel>> Create([FromBody, Required] CreateCandidateModel model)
    {
        var command = new CreateCandidateCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Updates a candidate by id")]
    public async Task<ActionResult<CandidateModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateCandidateModel model)
    {
        var command = new UpdateCandidateCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}/{SourceHistoryPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the source history for a candidate by id")]
    public async Task<ActionResult<ListItemsModel<CandidateSourceHistoryModel>>> GetSourceHistory([FromRoute, Required] Guid id)
    {
        var query = new GetSourceHistoryCandidateQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 68a: sets a candidate's home city, state and ZIP (the three fields only; blank clears; no street address). The ZIP gives the coordinates used for distances and maps. 422 for a malformed ZIP or unknown state.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{HomeLocationPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Sets a candidate's home city, state and ZIP (no street address)")]
    public async Task<ActionResult<CandidateModel>> UpdateHomeLocation([FromRoute, Required] Guid id, [FromBody, Required] SetCandidateHomeLocationModel model)
    {
        var command = new SetHomeLocationCandidateCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{SourcePath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Sets the source for a candidate by id")]
    public async Task<ActionResult<CandidateModel>> UpdateSource([FromRoute, Required] Guid id, [FromBody, Required] SetCandidateSourceModel model)
    {
        var command = new SetSourceCandidateCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Reads a stored resume back (TIER0-CHUNK7-SPEC.md §0 Decision 7) — reuses
    /// ViewCandidates rather than adding a new permission for a single action. No public read
    /// access to a stored resume ever; this is the only path that reaches
    /// IResumeStorageService.Read. 404s cleanly on a candidate with no resume or an unresolvable
    /// storage key, rather than erroring — this is placeholder storage, and a future migration
    /// to real cloud storage should not need this action to change shape.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{ResumePath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Downloads a candidate's stored resume by id")]
    public async Task<IActionResult> GetResume([FromRoute, Required] Guid id)
    {
        var candidateQuery = new GetCandidateQuery(id);
        var candidate = await mediator.Send(candidateQuery);

        if (string.IsNullOrEmpty(candidate.ResumeUrl))
            return NotFound();

        var resumeQuery = new ReadResumeStorageQuery(candidate.ResumeUrl);
        var stored = await mediator.Send(resumeQuery);
        if (stored == null)
            return NotFound();

        var fileName = string.IsNullOrEmpty(candidate.ResumeFileName) ? "resume" : candidate.ResumeFileName;
        return File(stored.Value.Bytes, stored.Value.ContentType, fileName);
    }

    /// <summary>Candidate-created + source-changed + non-skip stage-transition events, merged and
    /// chronologically ordered (TIER0-CHUNK8-SPEC.md §0 Decisions 6/7). Deliberately never reads
    /// AuditEntry — see CandidateService.GetTimeline's doc comment.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{TimelinePath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the activity timeline for a candidate by id")]
    public async Task<ActionResult<ListItemsModel<CandidateTimelineEventModel>>> GetTimeline([FromRoute, Required] Guid id)
    {
        var query = new GetTimelineCandidateQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The candidate's assignments (Chunk 54a), newest first, limited to tickets on jobs the caller may see. Rates and margin only for a caller who holds ViewRates.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{AssignmentsPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the assignments of a candidate by id")]
    public async Task<ActionResult<ListItemsModel<AssignmentModel>>> GetAssignments([FromRoute, Required] Guid id)
    {
        var query = new ListForCandidateAssignmentQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>What the facilities said about the candidate (Chunk 67b): rating count and average, would-rehire counts and the active Do Not Returns, over tickets the caller may see. Staff-only; never part of the candidate hub or the portal.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{EvaluationSummaryPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the facility evaluation summary of a candidate by id")]
    public async Task<ActionResult<CandidateEvaluationSummaryModel>> GetEvaluationSummary([FromRoute, Required] Guid id)
    {
        var query = new GetCandidateSummaryAssignmentEvaluationQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}/{NotesPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the notes for a candidate by id")]
    public async Task<ActionResult<ListItemsModel<CandidateNoteModel>>> GetNotes([FromRoute, Required] Guid id)
    {
        var query = new GetNotesCandidateQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{NotesPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Adds a note to a candidate by id")]
    public async Task<ActionResult<CandidateNoteModel>> ExecuteAddNote([FromRoute, Required] Guid id, [FromBody, Required] AddCandidateNoteModel model)
    {
        var command = new AddNoteCandidateCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{TagsPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Adds a tag to a candidate by id")]
    public async Task<ActionResult<CandidateModel>> ExecuteAddTag([FromRoute, Required] Guid id, [FromBody, Required] AddCandidateTagModel model)
    {
        var command = new AddTagCandidateCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}/{TagsPath}/{{{nameof(tag)}}}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Removes a tag from a candidate by id")]
    public async Task<ActionResult<CandidateModel>> ExecuteRemoveTag([FromRoute, Required] Guid id, [FromRoute, Required] string tag)
    {
        var command = new RemoveTagCandidateCommand(id, new RemoveCandidateTagModel { Tag = tag });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Closes the Chunk 7 gap where only the public application path could ever set
    /// Candidate.ResumeUrl/ResumeFileName (TIER0-CHUNK8-SPEC.md §0 Decision 4) — a staff member
    /// entering a sourced candidate manually can now attach a resume too. Reuses the same
    /// content-type allow-list/size cap the public upload action uses
    /// (ResumeUploadConstraints), belt-and-suspenders alongside [RequestSizeLimit].</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{ResumePath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [RequestSizeLimit(ResumeUploadConstraints.MaxBytes)]
    [Consumes("multipart/form-data")]
    [SwaggerOperation(Summary = "Uploads a resume file for a candidate by id")]
    public async Task<ActionResult<CandidateResumeUploadResultModel>> UploadResume([FromRoute, Required] Guid id, [Required] IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest("A resume file is required.");

        if (file.Length > ResumeUploadConstraints.MaxBytes)
            return BadRequest($"Resume exceeds the {ResumeUploadConstraints.MaxBytes / (1024 * 1024)} MB limit.");

        if (!ResumeUploadConstraints.AllowedContentTypes.Contains(file.ContentType))
            return BadRequest($"Unsupported content type '{file.ContentType}'. Allowed: PDF, DOC, DOCX.");

        using var stream = new MemoryStream();
        await file.CopyToAsync(stream);

        var fileExtension = Path.GetExtension(file.FileName).TrimStart('.');

        var command = new UploadResumeCandidateCommand(id, new UploadCandidateResumeModel
        {
            FileBytes = stream.ToArray(),
            FileExtension = fileExtension,
            FileName = file.FileName,
        });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Tags a batch of candidates in one call, partial-success/per-item
    /// (TIER0-CHUNK14-SPEC.md §0 Decisions 3/5) — tagging is a Candidate concept, so this lives
    /// here rather than on TicketController (§5's own correction). Plain
    /// [HasPermission(EditCandidates)], same gate AddTag's single-item endpoint already uses — no
    /// job-scoping exists for candidates today, so unlike BulkMoveStage this needs no per-item
    /// authorization exception.</summary>
    [HttpPost($"{BulkTagPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Tags a batch of candidates in one call")]
    public async Task<ActionResult<ListItemsModel<BulkActionResultModel>>> ExecuteBulkTag([FromBody, Required] BulkTagModel model)
    {
        var command = new BulkTagCandidateCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Bulk-imports Candidate rows into the talent pool from a CSV file
    /// (TIER0-CHUNK14-SPEC.md §0 Decisions 2/5/6) — reuses EditCandidates, the same permission
    /// the single-row Create endpoint above already requires, since this is candidate creation.</summary>
    [HttpPost($"{ImportPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [Consumes("multipart/form-data")]
    [SwaggerOperation(Summary = "Bulk-imports candidates from a CSV file")]
    public async Task<ActionResult<ListItemsModel<CsvImportRowResultModel>>> ExecuteImport([Required] IFormFile file)
    {
        var command = new ImportCsvCandidateCommand(file.OpenReadStream());
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>POST /candidates/refer — deliberately open to ANY authenticated user, no
    /// permission required at all (TIER0-CHUNK14-SPEC.md §0 Decision 7). [Authorize] still
    /// requires a real login (this is not a public/anonymous surface, unlike every other
    /// candidate-facing token this project has); [HasPermissionSkipValidate] opts out of the
    /// "every action needs [HasPermission]" convention on top of that, for the first
    /// authenticated-but-deliberately-permission-free case this codebase has — do not add a
    /// permission check back in, that would defeat the entire point of a referral program (any
    /// employee, not just recruiters, can vouch for someone).</summary>
    [HttpPost($"{ReferPath}")]
    [Authorize]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Refers a candidate as any authenticated user, with no permission check")]
    public async Task<ActionResult<CandidateModel>> ExecuteRefer([FromBody, Required] ReferCandidateModel model)
    {
        var command = new ReferCandidateCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }
}
