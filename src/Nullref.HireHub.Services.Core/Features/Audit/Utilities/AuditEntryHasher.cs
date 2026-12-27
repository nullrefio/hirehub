using System.Security.Cryptography;
using System.Text;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Audit.Utilities;

/// <summary>
/// The one definition of an <see cref="AuditEntry"/>'s hash and of chain verification (TIER0-CHUNK3-SPEC.md 4;
/// Chunk 46d added the machine-actor columns).
///
/// <b>Versioning rule (append-only).</b> The hash is SHA-256 over the pipe-joined payload below. The payload of a row whose
/// <see cref="AuditEntry.ActorApiTokenId"/> and <see cref="AuditEntry.ActorIntegrationClientId"/> are BOTH null is exactly the
/// original twelve fields, byte for byte, so every row written before 46d (the columns did not exist; they read back as null)
/// keeps verifying against the hash it was stored with, and so does every later row written by staff or the public site. A row
/// with either actor set appends <c>|actors-v1|{tokenId}|{clientId}</c> (a missing one is empty). The two shapes cannot be
/// confused: the original has twelve fields and the extended one fifteen, and no field can contain a pipe. NEVER reorder,
/// rename or re-format the original fields, and add any future column the same way (a new marker, appended only when set).
/// </summary>
public static class AuditEntryHasher
{
    /// <summary>Marks the appended machine-actor fields (see the class comment).</summary>
    public const string ActorsMarker = "actors-v1";

    /// <summary>What is hashed. Requires <see cref="AuditEntry.SequenceNumber"/> (known only after the first insert).</summary>
    public static string Payload(AuditEntry entry)
    {
        var payload = string.Join('|',
            entry.SequenceNumber,
            entry.ActorUserId,
            entry.SubjectType,
            entry.SubjectId,
            entry.Action,
            entry.DataClass,
            entry.PurposeCode,
            entry.OccurredAt.ToString("O"),
            entry.RequestId,
            entry.IpAddress,
            entry.Result,
            entry.PreviousHash);

        if (entry.ActorApiTokenId == null && entry.ActorIntegrationClientId == null)
            return payload;

        return string.Join('|', payload, ActorsMarker, entry.ActorApiTokenId, entry.ActorIntegrationClientId);
    }

    /// <summary>SHA-256 of <see cref="Payload"/>, lower-case hex.</summary>
    public static string Compute(AuditEntry entry)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Payload(entry))));

    /// <summary>True when the row's stored hash matches its own fields.
    ///
    /// <b>Legacy sub-microsecond tolerance.</b> Before 46d the hash was computed over <c>OccurredAt</c> as it was in memory
    /// (100 ns ticks), but Postgres <c>timestamptz</c> keeps microseconds only, so re-reading such a row gives a time
    /// that is 0-9 ticks earlier than the one that was hashed and the hash can no longer be reproduced from the stored
    /// column. Rows written since 46d truncate to whole microseconds before hashing and verify exactly. For every row a
    /// mismatch is retried with the 1-9 possible lost ticks added back, so old rows verify too; the search space is nine
    /// SHA-256 evaluations and cannot be used to forge anything a plain row edit would not already break (every other field
    /// still has to match).</summary>
    public static bool Verifies(AuditEntry entry)
    {
        if (string.Equals(entry.Hash, Compute(entry), StringComparison.Ordinal))
            return true;

        if (entry.OccurredAt.Ticks % 10 != 0)
            return false;   // a value with sub-microsecond ticks was not read back from Postgres: no tolerance applies

        var original = entry.OccurredAt;
        try
        {
            for (var lostTicks = 1; lostTicks < 10; lostTicks++)
            {
                entry.OccurredAt = original.AddTicks(lostTicks);
                if (string.Equals(entry.Hash, Compute(entry), StringComparison.Ordinal))
                    return true;
            }
        }
        finally
        {
            entry.OccurredAt = original;
        }

        return false;
    }

    /// <summary>Walks rows in <see cref="AuditEntry.SequenceNumber"/> order and returns the first one that does not
    /// <see cref="Verifies"/>, or whose <see cref="AuditEntry.PreviousHash"/> is not the previous row's hash (the very first
    /// row of the input is only checked against its own hash, so a partial range can be verified). Null when the chain holds.</summary>
    public static AuditEntry? FindFirstBreak(IEnumerable<AuditEntry> entries)
    {
        AuditEntry? previous = null;
        foreach (var entry in entries.OrderBy(x => x.SequenceNumber))
        {
            if (!Verifies(entry))
                return entry;
            if (previous != null && !string.Equals(entry.PreviousHash, previous.Hash, StringComparison.Ordinal))
                return entry;
            previous = entry;
        }

        return null;
    }
}
