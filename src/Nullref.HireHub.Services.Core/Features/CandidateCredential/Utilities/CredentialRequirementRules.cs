using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>One credential type asked for by one source, before the sources are merged.</summary>
public readonly record struct RequirementClaim(Guid TypeId, bool IsRequired, CredentialRequirementSourceConstants Source);

/// <summary>Chunk 57c: the pure merge of a job's own requirements with its client's and its facility's.</summary>
public static class CredentialRequirementRules
{
    /// <summary>
    /// One claim per credential type: where the same type is asked for more than once the narrowest source wins, in the order Job, Facility, Client, and its <c>IsRequired</c> is the winner's (so a job that
    /// lists a type as nice-to-have overrides a client that requires it, and the other way round). Types asked for by one source only pass through. Order of the result is unspecified.
    /// </summary>
    public static List<RequirementClaim> Merge(IEnumerable<RequirementClaim> claims)
        => claims
            .GroupBy(x => x.TypeId)
            .Select(g => g.OrderBy(x => Precedence(x.Source)).First())
            .ToList();

    private static int Precedence(CredentialRequirementSourceConstants source) => source switch
    {
        CredentialRequirementSourceConstants.Job => 0,
        CredentialRequirementSourceConstants.Facility => 1,
        _ => 2,
    };
}
