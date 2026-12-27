using Nullref.HireHub.Services.Core.Features.Auth.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;

/// <summary>
/// The one definition of "this candidate owns that application" for the session-authorised (mobile) candidate flows. The candidate is identified only by the
/// session (<see cref="ICandidateContextService"/>: tenant + normalized email), never by anything in the request or by a token; Candidate.Email is not unique, so every
/// Candidate row of the tenant whose lower-cased email matches is the same person (CANDIDATE-HUB-PLAN.md section 2.3). A thing that belongs to someone else, or to no
/// one, is indistinguishable from a missing one (404). Fails closed: no usable identity means "owns nothing".
/// </summary>
internal static class CandidateOwnership
{
    /// <summary>The session's lower-cased email, or null when there is no usable candidate identity (no session, or a session for a different tenant than the
    /// ambient one).</summary>
    public static string? CurrentEmail(ICandidateContextService candidateContext, Guid ambientTenantId)
    {
        if (!candidateContext.HasCandidate || candidateContext.TenantId != ambientTenantId)
            return null;

        return candidateContext.Email!.Trim().ToLowerInvariant();
    }

    /// <summary>The tickets whose candidate carries the (normalized) email.</summary>
    public static IQueryable<TenantEntity.Ticket> Tickets(IQueryable<TenantEntity.Ticket> tickets, string email)
        => tickets.Where(x => x.Candidate!.Email != null && x.Candidate.Email.ToLower() == email);
}
