using System.Security.Cryptography;
using System.Text;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using AuditEntry = Nullref.HireHub.DataStorage.TenantDataContext.Entity.AuditEntry;

namespace Nullref.HireHub.Services.Core.Tests.Features.Audit.Utilities;

/// <summary>
/// Chunk 46d: the audit log is a tamper-evident hash chain, and the hash input gained the machine-actor columns. These tests
/// pin the back-compatibility rule (see AuditEntryHasher): a row with no machine actor hashes EXACTLY as it did before the
/// change, so every existing row still verifies; a row with an actor has the actor covered by its hash.
/// </summary>
public class AuditEntryHasherTests
{
    private static readonly Guid User = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Subject = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Token = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Client = Guid.Parse("44444444-4444-4444-4444-444444444444");

    /// <summary>The hash algorithm exactly as AuditService.ComputeHash had it before Chunk 46d, copied here verbatim so this
    /// test does not depend on the code it is guarding.</summary>
    private static string LegacyHash(AuditEntry entry)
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

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }

    private static AuditEntry Entry(long sequence, string? previousHash, DateTime? occurredAt = null, Guid? token = null, Guid? client = null,
        Guid? actorUser = null, AuditActionConstants action = AuditActionConstants.Update)
    {
        var entry = new AuditEntry
        {
            ActorUserId = actorUser,
            ActorApiTokenId = token,
            ActorIntegrationClientId = client,
            SubjectType = AuditSubjectTypeConstants.Candidate,
            SubjectId = Subject,
            Action = action,
            DataClass = DataClassConstants.Recruiting,
            PurposeCode = PurposeCodeConstants.RoutineRecruiting,
            OccurredAt = occurredAt ?? new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234560 + sequence * 10),
            RequestId = "-",
            IpAddress = "10.0.0.1",
            Result = AuditResultConstants.Success,
            PreviousHash = previousHash,
            Hash = string.Empty,
        };
        typeof(AuditEntry).GetProperty(nameof(AuditEntry.SequenceNumber))!.SetValue(entry, sequence);
        return entry;
    }

    private static AuditEntry Seal(AuditEntry entry, bool legacy = false)
    {
        entry.Hash = legacy ? LegacyHash(entry) : AuditEntryHasher.Compute(entry);
        return entry;
    }

    /// <summary>A chain of rows written by the pre-46d code: no machine actor, hash by the old algorithm.</summary>
    private static List<AuditEntry> LegacyChain(int count)
    {
        var chain = new List<AuditEntry>();
        for (var i = 1; i <= count; i++)
            chain.Add(Seal(Entry(i, chain.LastOrDefault()?.Hash, actorUser: i % 2 == 0 ? User : null), legacy: true));
        return chain;
    }

    // ---------- old rows keep verifying ----------

    [Fact]
    public void RowWithNoMachineActor_HasExactlyThePre46dPayloadAndHash()
    {
        var entry = Entry(7, "abc", new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234560), actorUser: User);

        Assert.Equal(
            "7|11111111-1111-1111-1111-111111111111|Candidate|22222222-2222-2222-2222-222222222222|Update|Recruiting|RoutineRecruiting|2026-01-02T03:04:05.1234560Z|-|10.0.0.1|Success|abc",
            AuditEntryHasher.Payload(entry));
        // A literal computed once from the original algorithm: guards against the two implementations drifting together.
        Assert.Equal("dda56b9b7dd62defd7f896dbbdc024dfe060eacd5bbefc555b124c0c0198f374", AuditEntryHasher.Compute(entry));
        Assert.Equal(LegacyHash(entry), AuditEntryHasher.Compute(entry));
    }

    [Fact]
    public void ALegacyChain_WrittenByTheOldAlgorithm_StillVerifiesInFull()
    {
        var chain = LegacyChain(25);

        Assert.All(chain, e => Assert.True(AuditEntryHasher.Verifies(e)));
        Assert.Null(AuditEntryHasher.FindFirstBreak(chain));
        Assert.Null(AuditEntryHasher.FindFirstBreak(chain.AsEnumerable().Reverse()));   // order of the input does not matter
    }

    [Fact]
    public void ALegacyChain_NullActorColumnsAreTheOnlyDifference_SoRowsReadBackFromAnOldDatabaseVerify()
    {
        // After the migration the two new columns read back as null for every old row: that is the state of these entries.
        var chain = LegacyChain(5);
        Assert.All(chain, e =>
        {
            Assert.Null(e.ActorApiTokenId);
            Assert.Null(e.ActorIntegrationClientId);
        });

        Assert.Null(AuditEntryHasher.FindFirstBreak(chain));
    }

    [Fact]
    public void AChainThatContinuesAfterTheMigration_MixesOldAndNewRows_AndVerifies()
    {
        var chain = LegacyChain(3);
        chain.Add(Seal(Entry(4, chain[^1].Hash)));                                        // staff action after the migration
        chain.Add(Seal(Entry(5, chain[^1].Hash, token: Token, client: Client)));          // machine action
        chain.Add(Seal(Entry(6, chain[^1].Hash)));                                        // staff action again
        chain.Add(Seal(Entry(7, chain[^1].Hash, token: Token, client: Client, action: AuditActionConstants.Delete)));

        Assert.Null(AuditEntryHasher.FindFirstBreak(chain));
    }

    [Fact]
    public void ARowWithoutActors_HasFewerHashedFieldsThanOneWith()
    {
        var plain = Entry(1, null);
        var machine = Entry(1, null, token: Token, client: Client);

        Assert.Equal(12, AuditEntryHasher.Payload(plain).Split('|').Length);
        Assert.Equal(15, AuditEntryHasher.Payload(machine).Split('|').Length);
        Assert.StartsWith(AuditEntryHasher.Payload(plain) + "|" + AuditEntryHasher.ActorsMarker + "|", AuditEntryHasher.Payload(machine));
    }

    // ---------- new columns are covered by the hash ----------

    [Fact]
    public void TheActorColumns_AreCoveredByTheHash()
    {
        var baseline = Seal(Entry(1, null, token: Token, client: Client));

        Assert.True(AuditEntryHasher.Verifies(baseline));

        var changedToken = Seal(Entry(1, null, token: Guid.NewGuid(), client: Client));
        var changedClient = Seal(Entry(1, null, token: Token, client: Guid.NewGuid()));
        Assert.NotEqual(baseline.Hash, changedToken.Hash);
        Assert.NotEqual(baseline.Hash, changedClient.Hash);
        Assert.NotEqual(baseline.Hash, Seal(Entry(1, null)).Hash);
    }

    [Fact]
    public void TokenOnly_And_ClientOnly_WithTheSameGuid_HashDifferently()
    {
        var tokenOnly = Seal(Entry(1, null, token: Token));
        var clientOnly = Seal(Entry(1, null, client: Token));

        Assert.NotEqual(tokenOnly.Hash, clientOnly.Hash);
        Assert.True(AuditEntryHasher.Verifies(tokenOnly));
        Assert.True(AuditEntryHasher.Verifies(clientOnly));
    }

    [Fact]
    public void EditingAnActorColumn_AfterTheFact_BreaksTheChainAtThatRow()
    {
        var chain = LegacyChain(2);
        chain.Add(Seal(Entry(3, chain[^1].Hash, token: Token, client: Client)));
        chain.Add(Seal(Entry(4, chain[^1].Hash)));

        chain[2].ActorIntegrationClientId = Guid.NewGuid();   // e.g. re-attributing a machine write to another client

        Assert.Same(chain[2], AuditEntryHasher.FindFirstBreak(chain));
    }

    [Fact]
    public void RemovingTheActors_FromAMachineRow_BreaksTheChain()
    {
        var chain = new List<AuditEntry> { Seal(Entry(1, null, token: Token, client: Client)) };
        chain.Add(Seal(Entry(2, chain[0].Hash)));

        chain[0].ActorApiTokenId = null;
        chain[0].ActorIntegrationClientId = null;   // makes it look like an anonymous / pre-46d row

        Assert.Same(chain[0], AuditEntryHasher.FindFirstBreak(chain));
    }

    [Fact]
    public void GraftingAnActorOntoAnOldRow_BreaksTheChain()
    {
        var chain = LegacyChain(3);

        chain[1].ActorApiTokenId = Token;

        Assert.Same(chain[1], AuditEntryHasher.FindFirstBreak(chain));
    }

    [Fact]
    public void EditingAnyOtherField_StillBreaksTheChain_AndSoDoesARelinkedPreviousHash()
    {
        var chain = LegacyChain(4);
        Assert.Null(AuditEntryHasher.FindFirstBreak(chain));

        chain[2].Action = AuditActionConstants.Delete;
        Assert.Same(chain[2], AuditEntryHasher.FindFirstBreak(chain));

        chain = LegacyChain(4);
        chain[3].PreviousHash = chain[0].Hash;   // a removed row: re-hash the successor so its own hash is consistent
        chain[3].Hash = LegacyHash(chain[3]);
        Assert.Same(chain[3], AuditEntryHasher.FindFirstBreak(chain));
    }

    // ---------- precision ----------

    [Fact]
    public void ALegacyRow_HashedWithSubMicrosecondTicks_StillVerifiesAfterPostgresTruncatedThem()
    {
        // Before 46d OccurredAt had 100 ns ticks when hashed but Postgres keeps microseconds, so the value read back is up to
        // 9 ticks earlier than the hashed one. The verifier retries with the lost ticks.
        for (var lost = 0; lost < 10; lost++)
        {
            var hashedAt = new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc).AddTicks(1234560 + lost);
            var written = Seal(Entry(1, null, hashedAt), legacy: true);

            var readBack = Entry(1, null, new DateTime(hashedAt.Ticks / 10 * 10, DateTimeKind.Utc));
            readBack.Hash = written.Hash;

            Assert.True(AuditEntryHasher.Verifies(readBack), $"lost ticks: {lost}");
            Assert.Equal(hashedAt.Ticks / 10 * 10, readBack.OccurredAt.Ticks);   // the row is left exactly as it was
        }
    }

    [Fact]
    public void ThePrecisionTolerance_DoesNotLetAnEditedRowThrough()
    {
        var hashedAt = new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc).AddTicks(1234567);
        var written = Seal(Entry(1, null, hashedAt), legacy: true);
        var readBack = Entry(1, null, new DateTime(hashedAt.Ticks / 10 * 10, DateTimeKind.Utc));
        readBack.Hash = written.Hash;
        readBack.IpAddress = "10.9.9.9";

        Assert.False(AuditEntryHasher.Verifies(readBack));

        readBack.IpAddress = "10.0.0.1";
        readBack.OccurredAt = readBack.OccurredAt.AddSeconds(1);   // more than a few ticks off
        Assert.False(AuditEntryHasher.Verifies(readBack));
    }

    [Fact]
    public void ARowHashedWithWholeMicroseconds_VerifiesExactlyWithoutTolerance()
    {
        var entry = Seal(Entry(1, null, new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc).AddTicks(1234560)));

        Assert.Equal(entry.Hash, AuditEntryHasher.Compute(entry));
        Assert.True(AuditEntryHasher.Verifies(entry));
    }

    [Fact]
    public void ARowWithTheWrongHash_IsReportedEvenWhenItIsTheFirstOfTheInput()
    {
        var chain = LegacyChain(2);
        chain[0].Hash = new string('0', 64);

        Assert.Same(chain[0], AuditEntryHasher.FindFirstBreak(chain));
    }

    [Fact]
    public void APartialRange_IsVerifiedFromItsFirstRow()
    {
        var chain = LegacyChain(6);

        Assert.Null(AuditEntryHasher.FindFirstBreak(chain.Skip(3)));
    }
}
