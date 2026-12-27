using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateQr.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterBadgeScanService
{
    /// <summary>Resolves a code read from a candidate's "My QR" to the candidate in this agency. An unknown, expired or other agency's code (codes live in the agency's own schema) is a 404, all alike. The code names a candidate
    /// only through the server: the candidate is the Candidate row with the code's email that the caller may see (the same visibility as the candidate card); when there is none, the result carries only the email, which the app
    /// puts into the capture form. <c>ViewCandidates</c> is enforced at the controller.</summary>
    [CommandMethod]
    Task<BadgeScanResultModel> Resolve(ScanBadgeModel model);
}

/// <summary>The recruiter side of the badge scan (MOBILE-APP-PLAN.md section 11 phase 3). A vCard, MECARD or plain email badge needs no server call: the app searches the candidate list for the email.</summary>
[ScopedLifetime]
public class RecruiterBadgeScanService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IUserAccountService userAccountService)
    : ServiceBase(serviceConfiguration), IRecruiterBadgeScanService
{
    public async Task<BadgeScanResultModel> Resolve(ScanBadgeModel model)
    {
        model.Validate();

        var code = CandidateQrCodes.Normalize(model.Code) ?? throw new EntityNotFoundException(nameof(Resolve));
        var now = DateTime.UtcNow;
        var email = await TenantContext.CandidateQrCode.AsNoTracking()
            .Where(x => x.Code == code && x.ExpiresAt > now)
            .Select(x => x.Party!.CandidateEmail)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(email))
            throw new EntityNotFoundException(nameof(Resolve));

        var userId = UserContextService.UserId;
        var visibility = await RecruiterVisibility.Resolve(jobAuthorizationService, userId, await userAccountService.GetEffectivePermissions(userId));
        var candidate = await visibility.Candidates(TenantContext.Candidate.AsNoTracking(), TenantContext.Ticket.AsNoTracking())
            .Where(x => x.Email != null && x.Email.ToLower() == email)
            .OrderBy(x => x.CreatedTimestamp)
            .Select(x => new { x.Id, x.FirstName, x.LastName })
            .FirstOrDefaultAsync();

        return candidate == null
            ? new BadgeScanResultModel { Email = email }
            : new BadgeScanResultModel { CandidateId = candidate.Id, FullName = $"{candidate.FirstName} {candidate.LastName}".Trim(), Email = email };
    }
}
