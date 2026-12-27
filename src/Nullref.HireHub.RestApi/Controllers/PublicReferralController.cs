using MediatR;
using Nullref.HireHub.Services.Core.Features.Referral.Commands;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous referral signal of the public career site (MOBILE-APP-PLAN.md section 11 phase 3): the page that sees <c>?ref={code}</c> in its address reports it here once, so the referrer's link becomes Opened.
/// Always 204 whatever the code is (unknown, expired, malformed), so the endpoint cannot be used to find out which codes exist; the tight "public-application" rate limit applies. The applicant's own code on the apply call is
/// <c>SubmitApplicationModel.ReferralCode</c>.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class PublicReferralController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "referrals";

    [HttpPost("{code}/opened")]
    [SwaggerOperation(Summary = "Records that a referral link was opened on the career site. Always 204, whether or not the code exists")]
    public async Task<IActionResult> UpdateNoReturnOpened([FromRoute, Required, StringLength(40)] string code)
    {
        await mediator.Send(new RecordOpenedPublicReferralCommand(code));
        return NoContent();
    }
}
