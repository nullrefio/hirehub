using Microsoft.AspNetCore.RateLimiting;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Referral.Commands;
using Nullref.HireHub.Services.Core.Features.Referral.Models;
using Nullref.HireHub.Services.Core.Features.Referral.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>
/// Candidate referrals (MOBILE-APP-PLAN.md section 11 phase 3): make a share link for one job or the whole career site, and see where each link stands. CandidateBearer only; the referrer is always the session's
/// candidate and only ever sees their own links. Creation is limited per address here and per candidate (20 a day) in the service.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateReferralsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate/referrals";

    /// <summary>The per-address limit policy of link creation (registered in Program.cs).</summary>
    public const string CreatePolicy = "referral-create";

    [HttpPost]
    [EnableRateLimiting(CreatePolicy)]
    [SwaggerOperation(Summary = "Makes a referral link for an open, posted job or, without a job, for the whole career site (idempotent while unused). 422 self_referral when the email hint is my own, 422 referral_limit after 20 links in 24 hours, 404 when the job is not open and posted")]
    public async Task<ActionResult<CandidateReferralModel>> Create([FromBody, Required] CreateCandidateReferralModel model)
        => StatusCode(StatusCodes.Status201Created, await mediator.Send(new CreateCandidateReferralCommand(model)));

    [HttpGet]
    [SwaggerOperation(Summary = "My referral links, newest first (at most 100), each with its share URL and status (Created, Opened, Applied, Hired, Expired)")]
    public async Task<ActionResult<CandidateReferralListModel>> GetList()
        => Ok(await mediator.Send(new ListCandidateReferralQuery()));
}
