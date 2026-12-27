using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.JobMatch.Commands;
using Nullref.HireHub.Services.Core.Features.JobMatch.Models;
using Nullref.HireHub.Services.Core.Features.JobMatch.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>
/// Job matches (MOBILE-APP-PLAN.md section 6.2, phase 2c): the open, posted jobs of the candidate's agency that fit their availability and preferences, and "I'm interested". CandidateBearer only; the
/// candidate is always the session's. A candidate who never filled in their availability gets an empty list with <c>hasAvailability</c> false.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateJobMatchesController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate";
    internal const string MatchesPath = "job-matches";
    internal const string InterestPath = "interest";

    [HttpGet(MatchesPath)]
    [SwaggerOperation(Summary = "Jobs that match my availability and preferences, best first, 25 per page, each with why it matched and whether I am already interested")]
    public async Task<ActionResult<JobMatchPageModel>> GetList([FromQuery] int page = 1)
        => Ok(await mediator.Send(new ListCandidateJobMatchQuery(page)));

    [HttpPost($"jobs/{{{nameof(jobId)}:guid}}/{InterestPath}")]
    [SwaggerOperation(Summary = "\"I'm interested\": applies for the job with the profile and resume on file (idempotent: a live application is returned, never duplicated). 422 resume_required without a resume on file, 422 questions_required when the job asks required questions, 404 when the job is not open and posted")]
    public async Task<ActionResult<JobInterestResultModel>> ExecuteInterest([FromRoute, Required] Guid jobId)
        => Ok(await mediator.Send(new InterestCandidateJobMatchCommand(jobId)));
}
