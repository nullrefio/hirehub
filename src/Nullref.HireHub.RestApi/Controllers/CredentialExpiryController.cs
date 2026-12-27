using MediatR;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The credential expiry radar (Chunk 53b, PLACEMENT-INSIGHTS-PLAN.md): which candidates' credentials expire in the coming weeks (the chart's weekly buckets plus the rows), and the recruiter's
/// "Send renewal reminder". Reading needs ViewCandidates and applies the caller's job visibility inside the service (a confidential job is never named to someone who cannot see it); sending a
/// reminder contacts the candidate, so it needs EditCandidates. No document, number or file is returned. (Staff open one candidate's own wallet through <c>candidates/{id}/credentials</c>.)
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class CredentialExpiryController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "credentials";
    internal const string ExpiringPath = "expiring";
    internal const string RenewalReminderPath = "renewal-reminder";

    /// <summary>Days outside 7 to 182 are clamped to that range, not rejected; the answer says the horizon it used.</summary>
    [HttpGet(ExpiringPath)]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the credentials expiring in the next N days (weekly buckets and rows), plus recently expired ones")]
    public async Task<ActionResult<CredentialExpiryRadarModel>> GetExpiring([FromQuery] int days = 90, [FromQuery] Guid? recruiterUserId = null)
        => Ok(await mediator.Send(new GetExpiringCredentialExpiryRadarQuery(days, recruiterUserId)));

    [HttpPost($"{{{nameof(credentialId)}:guid}}/{RenewalReminderPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Sends the candidate a reminder to renew one credential and records when")]
    public async Task<ActionResult<RenewalReminderResultModel>> ExecuteSendRenewalReminder([FromRoute, Required] Guid credentialId)
        => Ok(await mediator.Send(new SendRenewalReminderCredentialExpiryCommand(credentialId)));
}
