using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateQr.Models;
using Nullref.HireHub.Services.Core.Features.CandidateQr.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateQr.Services;

public interface ICandidateQrService
{
    /// <summary>The signed-in candidate's "My QR" code: the current one while it has more than an hour left, otherwise a fresh one valid for 24 hours (expired codes of the candidate are removed). Idempotent, so reopening the
    /// screen shows the same QR. The candidate is identified only by the session.</summary>
    [CommandMethod]
    Task<CandidateQrModel> Create();
}

/// <summary>The candidate side of the badge scan (MOBILE-APP-PLAN.md section 11 phase 3). The recruiter side, which resolves a scanned code, is <c>IRecruiterBadgeScanService</c>.</summary>
[ScopedLifetime]
public class CandidateQrService(IServiceConfiguration serviceConfiguration, ICandidateContextService candidateContext)
    : ServiceBase(serviceConfiguration), ICandidateQrService
{
    private const int CodeAttempts = 5;

    public async Task<CandidateQrModel> Create()
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        var partyId = await MobileSessionEngine.GetOrCreateCandidatePartyId(TenantContext, email);

        var now = DateTime.UtcNow;
        var current = await TenantContext.CandidateQrCode.AsNoTracking()
            .Where(x => x.PartyId == partyId && x.ExpiresAt > now.Add(CandidateQrCodes.RenewWhenLessThan))
            .OrderByDescending(x => x.ExpiresAt)
            .FirstOrDefaultAsync();
        if (current != null)
            return new CandidateQrModel { Code = current.Code, ExpiresAt = current.ExpiresAt };

        var expired = await TenantContext.CandidateQrCode.Where(x => x.PartyId == partyId && x.ExpiresAt <= now).ToListAsync();
        TenantContext.CandidateQrCode.RemoveRange(expired);

        var entity = new TenantEntity.CandidateQrCode { PartyId = partyId, ExpiresAt = now.Add(CandidateQrCodes.Lifetime) };
        for (var attempt = 1; ; attempt++)
        {
            entity.Code = CandidateQrCodes.Generate();
            TenantContext.CandidateQrCode.Add(entity);
            try
            {
                await TenantContext.SaveChangesAsync();
                break;
            }
            catch (DbUpdateException) when (attempt < CodeAttempts)
            {
                // The (astronomically unlikely) duplicate code: draw another.
                TenantContext.Entry(entity).State = EntityState.Detached;
            }
        }

        return new CandidateQrModel { Code = entity.Code, ExpiresAt = entity.ExpiresAt };
    }
}
