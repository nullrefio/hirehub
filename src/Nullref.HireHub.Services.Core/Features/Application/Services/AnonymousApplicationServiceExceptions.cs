namespace Nullref.HireHub.Services.Core.Features.Application.Services;

/// <summary>The existing Tier-1 duplicate rule (TIER0-CHUNK7-SPEC.md §0 Decision 4) — unchanged
/// rule, now a typed exception instead of a bare InvalidOperationException, so
/// PublicApplicationController.Apply can actually return 409 (TIER0-CHUNK22-SPEC.md §0 Decision
/// 3/11 — the prior shape was an unhandled exception, not a real 409).</summary>
public class DuplicateApplicationException(string message) : Exception(message);

/// <summary>A SpamBlocklistEntry match (TIER0-CHUNK22-SPEC.md §0 Decisions 8/9/11). Message is
/// for logs only — PublicApplicationController.Apply returns a deliberately generic body, never
/// this exception's own message, so a caller can't learn which of email/domain/IP matched.</summary>
public class ApplicationBlockedException(string message) : Exception(message);
