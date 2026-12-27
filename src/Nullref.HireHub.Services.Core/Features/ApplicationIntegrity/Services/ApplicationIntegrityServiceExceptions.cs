namespace Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;

/// <summary>Thrown by ApplicationIntegrityService.AddBlocklistEntry when a SpamBlocklistEntry
/// with the same (Type, Value) already exists (TIER0-CHUNK22-SPEC.md §0 Decision 8's unique
/// (Type, Value) index). Enforced here at the service write path rather than relying on the
/// database: this project's own Chunk 22 Session 1 finding confirmed the generated migration's
/// composite index came out non-unique despite the entity's [Indexed(..., isUnique: true)]
/// attributes — the same pre-existing Nullref.EFCore.Extensions composite-index limitation
/// already documented for JobCustomField (the "Chunk 16 follow-up" issue) — and the test
/// suite's EF Core InMemory provider does not enforce a unique index at all regardless. Follows
/// this codebase's own established Duplicate*Exception shape (DuplicateTenantException,
/// DuplicateUserEmailException) exactly — a plain, message-only exception a controller can
/// later catch and map to 409.</summary>
public class DuplicateSpamBlocklistEntryException(string message) : Exception(message);
