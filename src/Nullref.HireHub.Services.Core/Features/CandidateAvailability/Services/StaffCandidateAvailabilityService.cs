using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.CandidateAvailability.Services;

public interface IStaffCandidateAvailabilityService
{
    /// <summary>The candidate's availability and preferences, read-only (people with the same email share one, like the wallet). <c>Exists</c> false when the person never filled it in; an unknown candidate is a 404.</summary>
    [QueryMethod]
    Task<CandidateAvailabilityModel> Get(Guid candidateId);
}

/// <summary>The staff read of a candidate's availability (web candidate page, via ViewCandidates at the controller). Staff never write it: only the candidate does, so "Last confirmed" always means the candidate said so.</summary>
[ScopedLifetime]
public class StaffCandidateAvailabilityService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IStaffCandidateAvailabilityService
{
    public async Task<CandidateAvailabilityModel> Get(Guid candidateId)
    {
        var email = await TenantContext.Candidate.AsNoTracking().Where(x => x.Id == candidateId).Select(x => x.Email).FirstOrDefaultAsync();
        if (email == null && !await TenantContext.Candidate.AsNoTracking().AnyAsync(x => x.Id == candidateId))
            throw new EntityNotFoundException(nameof(Get));

        return await ForEmail(TenantContext, email, DateTime.UtcNow);
    }

    /// <summary>The availability of the person with this email (null or blank: none). Shared with the recruiter card.</summary>
    internal static async Task<CandidateAvailabilityModel> ForEmail(TenantDataContextType context, string? email, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(email))
            return AvailabilityRules.Empty();

        var partyId = await MobileSessionEngine.FindCandidatePartyId(context, email.Trim().ToLowerInvariant());
        if (partyId == null)
            return AvailabilityRules.Empty();

        var row = await context.CandidateAvailability.AsNoTracking().FirstOrDefaultAsync(x => x.PartyId == partyId);
        return row == null ? AvailabilityRules.Empty() : row.ToModel(nowUtc);
    }
}
