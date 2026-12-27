using MediatR;
using Nullref.HireHub.Services.Core.Features.Application.Commands;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Queries;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Queries;
using Nullref.HireHub.Services.Core.Features.Job.Commands;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Queries;
using Nullref.HireHub.Services.Core.Features.JobKickoff.Commands;
using Nullref.HireHub.Services.Core.Features.JobKickoff.Models;
using Nullref.HireHub.Services.Core.Features.JobKickoff.Queries;
using Nullref.HireHub.Services.Core.Features.Scorecard.Commands;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Queries;
using Nullref.HireHub.Services.Core.Features.Summary.Models;
using Nullref.HireHub.Services.Core.Features.Summary.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class JobController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "jobs";
    internal const string EventsPath = "events";
    internal const string HistoryPath = "history";
    internal const string PostingHistoryPath = "posting-history";
    internal const string ActorsPath = "actors";
    internal const string RecruiterHistoryPath = "recruiter-history";
    internal const string RecruiterPath = "recruiter";
    internal const string OpeningsPath = "openings";
    internal const string ApprovePath = "approve";
    internal const string SummaryPath = "summary";
    internal const string LicenceReachPath = "licence-reach";
    internal const string NearbyCandidatesPath = "nearby-candidates";
    internal const string RejectPath = "reject";
    internal const string ClosePath = "close";
    internal const string TemplatesPath = "templates";
    internal const string QuestionsPath = "questions";
    internal const string CredentialRequirementsPath = "credential-requirements";
    internal const string ReorderPath = "reorder";
    internal const string ScorecardPath = "scorecard";
    internal const string CategoriesPath = "categories";
    internal const string AttributesPath = "attributes";
    internal const string KickoffPath = "kickoff";
    internal const string SignHiringManagerPath = "sign-hiring-manager";
    internal const string SignRecruiterPath = "sign-recruiter";
    internal const string SignCoordinatorPath = "sign-coordinator";

    // List stays on the plain tenant-wide check (TIER0-CHUNK2-SPEC.md §7 — JobService.List
    // itself handles the confidentiality narrowing for whoever reaches it).
    [HttpGet]
    [HasPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the list of jobs visible to the current tenant")]
    public async Task<ActionResult<ListItemsModel<JobModel>>> GetList()
    {
        var query = new ListJobQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{TemplatesPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Gets the sample jobs offered by the setup wizard")]
    public async Task<ActionResult<ListItemsModel<JobTemplateModel>>> GetListTemplates()
    {
        var query = new ListTemplatesJobQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasJobPermission(PermissionConstants.ViewKanbanBoard, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Gets a job by id")]
    public async Task<ActionResult<JobModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetJobQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The Summary tab of one job (Chunk 57b): the same builder as a client's, for this job. A confidential job the caller cannot see is a 404.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{SummaryPath}")]
    [HasJobPermission(PermissionConstants.ViewKanbanBoard, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Gets the summary of a job (candidates by stage, placements, submittals awaiting the client)")]
    public async Task<ActionResult<SummaryModel>> GetSummary([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetJobSummaryQuery(id)));

    /// <summary>Chunk 68c. Who lives near this job: the candidates whose home ZIP centre is within <c>withinMiles</c> (25, 50, 100 or 250) of the job's facility, nearest 25 plus the total within and the count of candidates with no ZIP. Names are returned, so it needs tenant-wide ViewCandidates; audited like the candidate list. A job the caller cannot see (confidential) is a 404. No money.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{NearbyCandidatesPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [HasAudited(AuditSubjectTypeConstants.Candidate, AuditActionConstants.ListView, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, routeParam: null)]
    [SwaggerOperation(Summary = "Gets the candidates who live near a job's facility")]
    public async Task<ActionResult<NearbyCandidatesModel>> GetNearbyCandidates([FromRoute, Required] Guid id, [FromQuery] int withinMiles = 50)
        => Ok(await mediator.Send(new GetNearbyCandidatesGeographyQuery(id, withinMiles)));

    /// <summary>Chunk 66b. Who could be sent to this job by licence: licensed now, compact privilege, expired but renewable, would need a new licence. Over candidates whose specialty matches the job's. Names are returned, so it needs ViewCandidates as well (the two attributes are ANDed); audited like the candidate list. A confidential job the caller cannot see is a 404.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{LicenceReachPath}")]
    [HasJobPermission(PermissionConstants.ViewKanbanBoard, JobResourceKind.Job)]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [HasAudited(AuditSubjectTypeConstants.Candidate, AuditActionConstants.ListView, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, routeParam: null)]
    [SwaggerOperation(Summary = "Gets the licence reach of a job: candidates by whether they can work in the job's state")]
    public async Task<ActionResult<LicenceReachModel>> GetLicenceReach([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetForJobLicenceReachQuery(id)));

    [HttpPost]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Creates a job")]
    public async Task<ActionResult<JobModel>> Create([FromBody, Required] CreateJobModel model)
    {
        var command = new CreateJobCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Title/Description/Location only — every other Job field is written through its
    /// own purpose-built route (events, recruiter, openings, actors). TIER0-CHUNK6-SPEC.md.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasJobPermission(PermissionConstants.ManageJobs, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Updates a job's title, description, and location by id")]
    public async Task<ActionResult<JobModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateJobModel model)
    {
        var command = new UpdateJobCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Records a lifecycle event (approved, opened, closed, filled...). Time-to-fill is
    /// measured from the Approved event, so it has to be recorded when it happens.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{EventsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Records a lifecycle event for a job by id")]
    public async Task<ActionResult<JobModel>> ExecuteRecordEvent([FromRoute, Required] Guid id, [FromBody, Required] RecordJobEventRequest request)
    {
        var command = new RecordEventJobCommand(id, new RecordEventJobModel { EventType = request.EventType, Note = request.Note });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}/{HistoryPath}")]
    [HasJobPermission(PermissionConstants.ViewKanbanBoard, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Gets the lifecycle event history for a job by id")]
    public async Task<ActionResult<ListItemsModel<JobEventModel>>> GetHistory([FromRoute, Required] Guid id)
    {
        var query = new GetHistoryJobQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The job posting as it appeared each time it went live (TIER0-CHUNK21-SPEC.md §0
    /// Decision 17, §8) -- one JobPostingSnapshot row per Posted JobEvent, never on a plain
    /// content edit. ManageJobs-gated per the spec's own literal route table; note this differs
    /// from GetHistory's own actual current gate above (job-scoped ViewKanbanBoard, not
    /// ManageJobs) -- the spec's parenthetical "matching GetHistory's own gate" no longer matches
    /// the real code (GetRecruiterHistory below is the one actually gated by plain ManageJobs),
    /// flagged in PROGRESS.md's Session 5 entry rather than silently reconciled, since the
    /// spec's literal, decided permission constant (ManageJobs) is unambiguous on its own.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{PostingHistoryPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Gets the job-posting-snapshot history for a job by id")]
    public async Task<ActionResult<ListItemsModel<JobPostingSnapshotModel>>> GetPostingHistory([FromRoute, Required] Guid id)
    {
        var query = new GetPostingHistoryJobQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Who holds a role on this job (TIER0-CHUNK2-SPEC.md). Gated by the existing
    /// ManageJobs — no dedicated permission for managing actors, per the spec's permission
    /// budget.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{ActorsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Gets the list of role actors for a job by id")]
    public async Task<ActionResult<ListItemsModel<JobRoleActorModel>>> GetListActors([FromRoute, Required] Guid id)
    {
        var query = new ListActorsJobQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{ActorsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Assigns a role actor to a job by id")]
    public async Task<ActionResult<JobRoleActorModel>> CreateActor([FromRoute, Required] Guid id, [FromBody, Required] CreateJobRoleActorModel model)
    {
        var command = new CreateActorJobCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}/{ActorsPath}/{{{nameof(actorId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Removes a role actor from a job by id")]
    public async Task<IActionResult> DeleteActor([FromRoute, Required] Guid id, [FromRoute, Required] Guid actorId)
    {
        var command = new DeleteActorJobCommand(id, new DeleteActorJobModel { ActorId = actorId });
        await mediator.Send(command);
        return NoContent();
    }

    [HttpGet($"{{{nameof(id)}:guid}}/{RecruiterHistoryPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Gets the recruiter assignment history for a job by id")]
    public async Task<ActionResult<ListItemsModel<JobRecruiterHistoryModel>>> GetRecruiterHistory([FromRoute, Required] Guid id)
    {
        var query = new GetRecruiterHistoryJobQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{RecruiterPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Sets the recruiter for a job by id")]
    public async Task<ActionResult<JobModel>> UpdateRecruiter([FromRoute, Required] Guid id, [FromBody, Required] SetJobRecruiterModel model)
    {
        var command = new SetRecruiterJobCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}/{OpeningsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Gets the list of openings for a job by id")]
    public async Task<ActionResult<ListItemsModel<OpeningModel>>> GetListOpenings([FromRoute, Required] Guid id)
    {
        var query = new ListOpeningsJobQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OpeningsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Creates an opening for a job by id")]
    public async Task<ActionResult<OpeningModel>> CreateOpening([FromRoute, Required] Guid id, [FromBody, Required] CreateOpeningModel model)
    {
        var command = new CreateOpeningJobCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OpeningsPath}/{{{nameof(openingId)}:guid}}/{ApprovePath}")]
    [HasPermission(PermissionConstants.ApproveOpenings)]
    [SwaggerOperation(Summary = "Approves an opening for a job by id")]
    public async Task<ActionResult<OpeningModel>> ExecuteApproveOpening([FromRoute, Required] Guid id, [FromRoute, Required] Guid openingId)
    {
        var command = new ApproveOpeningJobCommand(id, new ApproveOpeningJobModel { OpeningId = openingId });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OpeningsPath}/{{{nameof(openingId)}:guid}}/{RejectPath}")]
    [HasPermission(PermissionConstants.ApproveOpenings)]
    [SwaggerOperation(Summary = "Rejects an opening for a job by id")]
    public async Task<ActionResult<OpeningModel>> ExecuteRejectOpening([FromRoute, Required] Guid id, [FromRoute, Required] Guid openingId, [FromBody, Required] RejectOpeningModel model)
    {
        model.OpeningId = openingId;
        var command = new RejectOpeningJobCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OpeningsPath}/{{{nameof(openingId)}:guid}}/{ClosePath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Closes an opening for a job by id")]
    public async Task<ActionResult<OpeningModel>> ExecuteCloseOpening([FromRoute, Required] Guid id, [FromRoute, Required] Guid openingId, [FromBody, Required] CloseOpeningModel model)
    {
        model.OpeningId = openingId;
        var command = new CloseOpeningJobCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Screener-question configuration for this job's public application form
    /// (TIER0-CHUNK7-SPEC.md §0 Decision 1/§9) — ManageJobs-gated, same as every other Job/
    /// Opening configuration route on this controller.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{QuestionsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Gets the screener questions for a job by id")]
    public async Task<ActionResult<ListItemsModel<JobQuestionModel>>> GetListQuestions([FromRoute, Required] Guid id)
    {
        var query = new ListJobQuestionQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{QuestionsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Adds a screener question to a job by id")]
    public async Task<ActionResult<JobQuestionModel>> ExecuteAddQuestion([FromRoute, Required] Guid id, [FromBody, Required] AddJobQuestionModel model)
    {
        var command = new AddJobQuestionCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}/{QuestionsPath}/{{{nameof(jobCustomFieldId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Removes a screener question from a job by id")]
    public async Task<IActionResult> DeleteQuestion([FromRoute, Required] Guid id, [FromRoute, Required] Guid jobCustomFieldId)
    {
        var command = new RemoveJobQuestionCommand(id, new RemoveJobQuestionModel { JobCustomFieldId = jobCustomFieldId });
        await mediator.Send(command);
        return NoContent();
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{QuestionsPath}/{ReorderPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Reorders the screener questions for a job by id")]
    public async Task<IActionResult> UpdateNoReturnReorderQuestions([FromRoute, Required] Guid id, [FromBody, Required] ReorderJobQuestionsRequest request)
    {
        var command = new ReorderJobQuestionCommand(id, new ReorderJobQuestionModel { OrderedJobCustomFieldIds = request.OrderedJobCustomFieldIds });
        await mediator.Send(command);
        return NoContent();
    }

    /// <summary>The credential types this job asks for (MOBILE-APP-PLAN.md section 6.3 "Requirements per job"): candidates see them as a checklist on their application, recruiters on the candidate card.
    /// ManageJobs-gated like every other job configuration route here.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{CredentialRequirementsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Gets the credential types a job asks for")]
    public async Task<ActionResult<ListItemsModel<JobCredentialRequirementModel>>> GetListCredentialRequirements([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new ListJobCredentialRequirementQuery(id)));

    [HttpPut($"{{{nameof(id)}:guid}}/{CredentialRequirementsPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Replaces the credential types a job asks for with the set given (required or nice to have)")]
    public async Task<ActionResult<ListItemsModel<JobCredentialRequirementModel>>> UpdateCredentialRequirements([FromRoute, Required] Guid id, [FromBody, Required] SetJobCredentialRequirementsModel model)
        => Ok(await mediator.Send(new ReplaceJobCredentialRequirementCommand(id, model)));

    /// <summary>Scorecard catalog (TIER0-CHUNK11-SPEC.md §0 Decision 1/9, §7) — nested under a
    /// job. Editing (POST/PUT below) is ManageJobs-gated, the same class of action ManageJobs already
    /// gates for Openings/CustomFields on this controller. READING is also open to anyone who can
    /// submit or view scorecards (Interviewer, Hiring Manager): the submission form needs the
    /// template to render. HasPermission ORs its arguments.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{ScorecardPath}")]
    [HasPermission(PermissionConstants.ManageJobs, PermissionConstants.SubmitScorecard, PermissionConstants.ViewScorecards)]
    [SwaggerOperation(Summary = "Gets the scorecard for a job by id")]
    public async Task<ActionResult<ScorecardModel>> GetScorecard([FromRoute, Required] Guid id)
    {
        var query = new GetScorecardQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{ScorecardPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Creates the scorecard for a job by id")]
    public async Task<ActionResult<ScorecardModel>> CreateScorecard([FromRoute, Required] Guid id, [FromBody, Required] SaveScorecardModel model)
    {
        var command = new CreateScorecardCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{ScorecardPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Updates the scorecard for a job by id")]
    public async Task<ActionResult<ScorecardModel>> UpdateScorecard([FromRoute, Required] Guid id, [FromBody, Required] SaveScorecardModel model)
    {
        var command = new UpdateScorecardCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{ScorecardPath}/{CategoriesPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Adds a scorecard category to a job's scorecard by id")]
    public async Task<ActionResult<ScorecardCategoryModel>> ExecuteAddScorecardCategory([FromRoute, Required] Guid id, [FromBody, Required] SaveScorecardCategoryModel model)
    {
        var scorecardQuery = new GetScorecardQuery(id);
        var scorecard = await mediator.Send(scorecardQuery);

        var command = new AddCategoryScorecardCommand(scorecard.Id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{ScorecardPath}/{CategoriesPath}/{{{nameof(categoryId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Updates a scorecard category by id")]
    public async Task<ActionResult<ScorecardCategoryModel>> UpdateScorecardCategory([FromRoute, Required] Guid id, [FromRoute, Required] Guid categoryId, [FromBody, Required] SaveScorecardCategoryModel model)
    {
        var command = new UpdateCategoryScorecardCommand(categoryId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}/{ScorecardPath}/{CategoriesPath}/{{{nameof(categoryId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Deletes a scorecard category by id")]
    public async Task<IActionResult> DeleteScorecardCategory([FromRoute, Required] Guid id, [FromRoute, Required] Guid categoryId)
    {
        var command = new DeleteCategoryScorecardCommand(categoryId);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{ScorecardPath}/{CategoriesPath}/{{{nameof(categoryId)}:guid}}/{AttributesPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Adds an attribute to a scorecard category by id")]
    public async Task<ActionResult<ScorecardAttributeModel>> ExecuteAddScorecardAttribute([FromRoute, Required] Guid id, [FromRoute, Required] Guid categoryId, [FromBody, Required] SaveScorecardAttributeModel model)
    {
        var command = new AddAttributeScorecardCommand(categoryId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{ScorecardPath}/{AttributesPath}/{{{nameof(attributeId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Updates a scorecard attribute by id")]
    public async Task<ActionResult<ScorecardAttributeModel>> UpdateScorecardAttribute([FromRoute, Required] Guid id, [FromRoute, Required] Guid attributeId, [FromBody, Required] SaveScorecardAttributeModel model)
    {
        var command = new UpdateAttributeScorecardCommand(attributeId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}/{ScorecardPath}/{AttributesPath}/{{{nameof(attributeId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Deletes a scorecard attribute by id")]
    public async Task<IActionResult> DeleteScorecardAttribute([FromRoute, Required] Guid id, [FromRoute, Required] Guid attributeId)
    {
        var command = new DeleteAttributeScorecardCommand(attributeId);
        await mediator.Send(command);
        return NoContent();
    }

    /// <summary>JobKickoff (TIER0-CHUNK19-SPEC.md §0 Decision 7) — Get is job-scoped
    /// ViewCandidates, deliberately NOT the plain tenant-wide ManageJobs GetScorecard uses above:
    /// a job-scoped-only Coordinator must be able to read the document they're being asked to
    /// sign off on.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{KickoffPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Gets the kickoff for a job by id")]
    public async Task<ActionResult<JobKickoffModel>> GetKickoff([FromRoute, Required] Guid id)
    {
        var query = new GetJobKickoffQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Create/Update the kickoff's own content — plain tenant-wide ManageJobs, matching
    /// ScorecardService's own catalog actions above (Decision 7: building it is job
    /// configuration).</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{KickoffPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Creates the kickoff for a job by id")]
    public async Task<ActionResult<JobKickoffModel>> CreateKickoff([FromRoute, Required] Guid id, [FromBody, Required] SaveJobKickoffModel model)
    {
        var command = new CreateJobKickoffCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{KickoffPath}")]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Updates the kickoff for a job by id")]
    public async Task<ActionResult<JobKickoffModel>> UpdateKickoff([FromRoute, Required] Guid id, [FromBody, Required] SaveJobKickoffModel model)
    {
        var command = new UpdateJobKickoffCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Sign-off actions (one per role, §0 Decision 7) — job-scoped ViewCandidates is the
    /// coarse gate to reach the action at all; the real authorization is
    /// JobKickoffService's own JobRoleActor membership check for this exact role.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{KickoffPath}/{SignHiringManagerPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Signs the kickoff for a job by id as the hiring manager")]
    public async Task<ActionResult<JobKickoffModel>> ExecuteSignKickoffAsHiringManager([FromRoute, Required] Guid id)
    {
        var command = new SignAsHiringManagerJobKickoffCommand(id);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{KickoffPath}/{SignRecruiterPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Signs the kickoff for a job by id as the recruiter")]
    public async Task<ActionResult<JobKickoffModel>> ExecuteSignKickoffAsRecruiter([FromRoute, Required] Guid id)
    {
        var command = new SignAsRecruiterJobKickoffCommand(id);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{KickoffPath}/{SignCoordinatorPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Job)]
    [SwaggerOperation(Summary = "Signs the kickoff for a job by id as the coordinator")]
    public async Task<ActionResult<JobKickoffModel>> ExecuteSignKickoffAsCoordinator([FromRoute, Required] Guid id)
    {
        var command = new SignAsCoordinatorJobKickoffCommand(id);
        var result = await mediator.Send(command);
        return Ok(result);
    }
}

public class ReorderJobQuestionsRequest
{
    public List<Guid> OrderedJobCustomFieldIds { get; set; } = [];
}

public class RecordJobEventRequest
{
    public JobEventTypeConstants EventType { get; set; }

    public string? Note { get; set; }
}
