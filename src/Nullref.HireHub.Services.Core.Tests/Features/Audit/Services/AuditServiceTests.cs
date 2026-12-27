using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Audit.Services;

/// <summary>
/// Covers IAuditService.Log/Search directly (TIER0-CHUNK3-SPEC.md §10). The EF Core InMemory
/// provider used by every test here has no transactions or raw SQL, so AuditService.Log's
/// pg_advisory_xact_lock serialization is never exercised (TenantContext.Database.IsRelational()
/// is false) — these tests cover the hash-chain LOGIC (what gets computed and linked), not the
/// concurrent-write-under-real-Postgres GUARANTEE, which needs an integration test against a real
/// tenant schema and does not exist in this repo (no such harness/project exists yet — flagged
/// here rather than silently skipped).
/// </summary>
public class AuditServiceTests : TestBase
{
    [Fact]
    public async Task Log_WritesExactlyOneRowPerCall()
    {
        var service = GetService<AuditService>();

        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.View,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        using var context = OpenTenantContext();
        Assert.Single(context.AuditEntry);
    }

    [Fact]
    public async Task Log_ComputesANonEmptyHashAndLeavesNoPlaceholder()
    {
        var service = GetService<AuditService>();
        var subjectId = Guid.NewGuid();

        await service.Log(AuditSubjectTypeConstants.Candidate, subjectId, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        using var context = OpenTenantContext();
        var entry = context.AuditEntry.Single();
        Assert.False(string.IsNullOrEmpty(entry.Hash));
        Assert.Equal(64, entry.Hash.Length); // SHA-256, hex-encoded
    }

    [Fact]
    public async Task Log_FirstEntryInAFreshTenantHasNullPreviousHash()
    {
        var service = GetService<AuditService>();

        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        using var context = OpenTenantContext();
        Assert.Null(context.AuditEntry.Single().PreviousHash);
    }

    [Fact]
    public async Task Log_SecondEntryChainsToTheFirstEntrysHash()
    {
        var service = GetService<AuditService>();
        var candidateId = Guid.NewGuid();

        await service.Log(AuditSubjectTypeConstants.Candidate, candidateId, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await service.Log(AuditSubjectTypeConstants.Candidate, candidateId, AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        using var context = OpenTenantContext();
        var entries = context.AuditEntry.OrderBy(x => x.OccurredAt).ToList();
        Assert.Equal(2, entries.Count);
        Assert.Equal(entries[0].Hash, entries[1].PreviousHash);
        Assert.NotEqual(entries[0].Hash, entries[1].Hash);
    }

    [Fact]
    public async Task Log_RecordsTheSuppliedSubjectActionDataClassAndPurposeCode()
    {
        var service = GetService<AuditService>();
        var subjectId = Guid.NewGuid();

        await service.Log(AuditSubjectTypeConstants.CandidateDemographic, subjectId, AuditActionConstants.ListView,
            DataClassConstants.DemographicSelfId, PurposeCodeConstants.ComplianceReview);

        using var context = OpenTenantContext();
        var entry = context.AuditEntry.Single();
        Assert.Equal(AuditSubjectTypeConstants.CandidateDemographic, entry.SubjectType);
        Assert.Equal(subjectId, entry.SubjectId);
        Assert.Equal(AuditActionConstants.ListView, entry.Action);
        Assert.Equal(DataClassConstants.DemographicSelfId, entry.DataClass);
        Assert.Equal(PurposeCodeConstants.ComplianceReview, entry.PurposeCode);
        Assert.Equal(AuditResultConstants.Success, entry.Result);
    }

    [Fact]
    public async Task Log_RecordsTheCallingUserAsActor()
    {
        var userId = SignInAsAdmin();
        var service = GetService<AuditService>();

        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.View,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        using var context = OpenTenantContext();
        Assert.Equal(userId, context.AuditEntry.Single().ActorUserId);
    }

    [Fact]
    public async Task Log_LeavesActorNullForAnAnonymousCaller()
    {
        var service = GetService<AuditService>();

        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.View,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        using var context = OpenTenantContext();
        Assert.Null(context.AuditEntry.Single().ActorUserId);
    }

    [Fact]
    public async Task Search_ReturnsEveryLoggedEntry()
    {
        // Search orders by SequenceNumber DESC (newest first) - not assertable here: SequenceNumber
        // is a Postgres GENERATED ALWAYS AS IDENTITY column (UseIdentityAlwaysColumn), and the EF
        // Core InMemory provider used by this whole test class does not auto-increment a
        // non-key store-generated column the way real Postgres does, so every row's
        // SequenceNumber stays 0 here - the newest-first ordering only holds against a real
        // tenant schema (see this class's own doc comment). This test covers what IS reliable
        // under InMemory: every logged entry comes back, unfiltered.
        var service = GetService<AuditService>();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        await service.Log(AuditSubjectTypeConstants.Candidate, first, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await service.Log(AuditSubjectTypeConstants.Candidate, second, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        var result = await service.Search(new AuditEntrySearchModel());

        Assert.Equal(2, result.TotalItems);
        Assert.Contains(result.Items, x => x.SubjectId == first);
        Assert.Contains(result.Items, x => x.SubjectId == second);
    }

    [Fact]
    public async Task Search_FiltersBySubjectTypeAndSubjectId()
    {
        var service = GetService<AuditService>();
        var candidateId = Guid.NewGuid();

        await service.Log(AuditSubjectTypeConstants.Candidate, candidateId, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await service.Log(AuditSubjectTypeConstants.CandidateDemographic, candidateId, AuditActionConstants.Update,
            DataClassConstants.DemographicSelfId, PurposeCodeConstants.RoutineRecruiting);
        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        var result = await service.Search(new AuditEntrySearchModel { SubjectType = AuditSubjectTypeConstants.Candidate, SubjectId = candidateId });

        var only = Assert.Single(result.Items);
        Assert.Equal(candidateId, only.SubjectId);
        Assert.Equal(AuditSubjectTypeConstants.Candidate, only.SubjectType);
    }
}
