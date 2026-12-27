using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface ILicenceStateService
{
    /// <summary>Each candidate's licence map today: the states they may work in, one entry per state, with whether it comes from a single-state or a compact licence and whether it is Valid or Expired.
    /// Every id asked about is in the answer (an empty list for none). No permission check: the caller must already know the viewer may see these candidates.</summary>
    Task<Dictionary<Guid, List<LicenceStateModel>>> ForCandidates(IReadOnlyCollection<Guid> candidateIds);

    /// <summary>The same with "today" passed in, so the expiry edge is testable.</summary>
    Task<Dictionary<Guid, List<LicenceStateModel>>> ForCandidates(IReadOnlyCollection<Guid> candidateIds, DateOnly today);

    /// <summary>"Which states can she work in?": one candidate's licence map for the profile. Gate: ViewCandidates (the controller's). An unknown candidate is a 404.</summary>
    [QueryMethod]
    Task<CandidateLicenceStatesModel> GetForCandidate(Guid candidateId);
}

/// <summary>
/// Chunk 53c (PLACEMENT-INSIGHTS-PLAN.md): which US states a candidate may work in, from the Verified licences in the credential wallet (single-state licences by issuing state, compact/NLC licences
/// expanded to <see cref="NursingLicensureCompact"/>, and, since Chunk 66b, PT / OT / ASLP-IC / Counseling compact privileges counted for their own state only: see <see cref="LicensureCompactCatalog"/>). The rules are <see cref="LicenceStateRules"/> and the reads <see cref="LicenceStateEngine"/>; this class adds the candidate lookup and the
/// compact-list provenance. Candidates are not job-scoped in this product, so there is no per-candidate visibility rule to add; the ticket filter that uses the same engine is applied to
/// tickets the caller already may see. No demographic data, no document, number or file.
/// </summary>
[ScopedLifetime]
public class LicenceStateService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), ILicenceStateService
{
    public Task<Dictionary<Guid, List<LicenceStateModel>>> ForCandidates(IReadOnlyCollection<Guid> candidateIds)
        => ForCandidates(candidateIds, CredentialMapping.TodayUtc());

    public Task<Dictionary<Guid, List<LicenceStateModel>>> ForCandidates(IReadOnlyCollection<Guid> candidateIds, DateOnly today)
        => LicenceStateEngine.ForCandidates(TenantContext, candidateIds, today);

    public async Task<CandidateLicenceStatesModel> GetForCandidate(Guid candidateId)
    {
        if (!await TenantContext.Candidate.AsNoTracking().AnyAsync(x => x.Id == candidateId))
            throw new KeyNotFoundException($"{nameof(GetForCandidate)}: candidate {candidateId} was not found.");

        var today = CredentialMapping.TodayUtc();
        var states = await LicenceStateEngine.ForCandidates(TenantContext, [candidateId], today);

        return new CandidateLicenceStatesModel
        {
            CandidateId = candidateId,
            AsOf = today,
            States = states[candidateId],
            CompactListWrittenOn = NursingLicensureCompact.WrittenOn,
            CompactListVerified = NursingLicensureCompact.VerifiedAgainstSource,
            CompactListSource = NursingLicensureCompact.SourceUrl,
            Compacts = LicensureCompactCatalog.All.Select(LicensureCompactCatalog.ToModel).ToList(),
        };
    }
}
