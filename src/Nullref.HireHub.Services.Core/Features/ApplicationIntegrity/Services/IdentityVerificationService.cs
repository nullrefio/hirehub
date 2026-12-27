using Microsoft.Extensions.Logging;

namespace Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;

public interface IIdentityVerificationService
{
    /// <summary>Always returns NotSupported this chunk (TIER0-CHUNK22-SPEC.md §0 Decision 16) —
    /// NoopIdentityVerificationService makes no network call and persists nothing beyond the
    /// returned status. Swapping in a real vendor later touches only this implementation.</summary>
    Task<IdentityVerificationStatusConstants> RequestVerification(Guid candidateId);
}

/// <summary>
/// A STATED PLACEHOLDER (TIER0-CHUNK22-SPEC.md §0 Decision 16) — explicitly not a real
/// third-party identity-verification vendor call. No KYC/identity-verification SDK exists in this
/// solution's local NuGet feed the way Nullref.Docuparse.* did for resume parsing
/// (TIER0-CHUNK8-SPEC.md), so — mirroring NoopCalendarSyncService's own precedent
/// (TIER0-CHUNK10-SPEC.md §0 Decision 7) as closely as possible — this makes no network call
/// and persists nothing beyond the status value it returns. Swapping in a real vendor later only
/// ever touches this one implementation, never IIdentityVerificationService's shape or any
/// caller.
///
/// The simplest of this codebase's placeholder services, same as NoopCalendarSyncService: it
/// cannot fail in a way worth modelling, so its own unit test only needs to assert it doesn't
/// throw, returns NotSupported, and calls the logger.
/// </summary>
[ScopedLifetime]
public class NoopIdentityVerificationService(ILogger<NoopIdentityVerificationService> logger) : IIdentityVerificationService
{
    public Task<IdentityVerificationStatusConstants> RequestVerification(Guid candidateId)
    {
        logger.LogInformation(
            "Identity verification placeholder: would verify Candidate {CandidateId}. No real identity-verification vendor is wired in (TIER0-CHUNK22-SPEC.md §0 Decision 16).",
            candidateId);

        return Task.FromResult(IdentityVerificationStatusConstants.NotSupported);
    }
}
