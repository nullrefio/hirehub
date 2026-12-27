using System.Net.Mime;
using MediatR;
using Microsoft.AspNetCore.RateLimiting;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>
/// Badge scan at events (MOBILE-APP-PLAN.md section 11 phase 3): the recruiter scans a candidate's "My QR" and the server resolves its opaque code to the candidate of this agency. Needs <c>ViewCandidates</c> tenant-wide
/// (the code reveals who somebody is, so a job-grant-only caller does not get it), is limited per address, and answers 404 for an unknown, expired or other agency's code. vCard, MECARD and email badges are handled in the app.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterBadgeScanController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/candidates/scan";

    /// <summary>The per-address limit policy (registered in Program.cs).</summary>
    public const string Policy = "badge-scan";

    [HttpPost]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [EnableRateLimiting(Policy)]
    [Consumes(MediaTypeNames.Application.Json)]
    [SwaggerOperation(Summary = "Resolves a scanned badge code to the candidate (candidateId, fullName, email), or only to the email when the person is not a candidate yet. 404 for an unknown, expired or other agency's code")]
    public async Task<ActionResult<BadgeScanResultModel>> ExecuteScan([FromBody, Required] ScanBadgeModel model)
        => Ok(await mediator.Send(new ResolveRecruiterBadgeScanCommand(model)));
}
