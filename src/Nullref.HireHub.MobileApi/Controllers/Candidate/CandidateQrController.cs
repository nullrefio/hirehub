using MediatR;
using Microsoft.AspNetCore.RateLimiting;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.CandidateQr.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateQr.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>
/// "My QR" (MOBILE-APP-PLAN.md section 11 phase 3, badge scan at events): the candidate shows a QR at an event and a recruiter scans it. CandidateBearer only; the code is for the session's candidate in this agency.
/// The QR encodes <c>https://hirehub.cc/app/badge/{code}</c> (also <c>hirehub://badge/{code}</c>): an opaque 12-character code, valid 24 hours, with no personal data in it.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateQrController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate/qr";

    /// <summary>The per-address limit policy (registered in Program.cs).</summary>
    public const string Policy = "candidate-qr";

    [HttpPost]
    [EnableRateLimiting(Policy)]
    [SwaggerOperation(Summary = "My QR code: the current opaque badge code (idempotent while it has more than an hour left), otherwise a fresh one valid for 24 hours")]
    public async Task<ActionResult<CandidateQrModel>> Create()
        => StatusCode(StatusCodes.Status201Created, await mediator.Send(new CreateCandidateQrCommand()));
}
