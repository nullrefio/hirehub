using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Audit.Services;

/// <summary>IAuditService.LogMany: the rows and hash chain N sequential Log calls would write (InMemory provider: the
/// transaction/advisory-lock branch is not exercised, as for Log).</summary>
public class AuditServiceLogManyTests : TestBase
{
    private static AuditLogEntry Item(Guid? subject = null, AuditActionConstants action = AuditActionConstants.Create,
        AuditResultConstants result = AuditResultConstants.Success)
        => new(AuditSubjectTypeConstants.Candidate, subject ?? Guid.NewGuid(), action, DataClassConstants.Recruiting,
            PurposeCodeConstants.RoutineRecruiting, result);

    private List<DataStorage.TenantDataContext.Entity.AuditEntry> Entries()
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.AsNoTracking().OrderBy(x => x.SequenceNumber).ToList();
    }

    [Fact]
    public async Task LogMany_FiveEntries_WritesFiveRowsWithAValidChain()
    {
        var service = GetService<AuditService>();
        var items = Enumerable.Range(0, 5).Select(_ => Item()).ToList();

        await service.LogMany(items);

        var entries = Entries();
        Assert.Equal(5, entries.Count);
        Assert.Null(AuditEntryHasher.FindFirstBreak(entries));
        Assert.Null(entries[0].PreviousHash);
        for (var i = 1; i < entries.Count; i++)
            Assert.Equal(entries[i - 1].Hash, entries[i].PreviousHash);
        Assert.All(entries, e => Assert.Equal(64, e.Hash.Length));
        Assert.Equal(items.Select(x => x.SubjectId).OrderBy(x => x), entries.Select(x => x.SubjectId).OrderBy(x => x));
    }

    [Fact]
    public async Task LogMany_RecordsTheSuppliedFieldsAndTheStaffActor()
    {
        var user = Guid.NewGuid();
        SignInAs(user);
        var service = GetService<AuditService>();
        var subject = Guid.NewGuid();

        await service.LogMany([new AuditLogEntry(AuditSubjectTypeConstants.CandidateDemographic, subject, AuditActionConstants.ListView,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, AuditResultConstants.Success)]);

        var entry = Assert.Single(Entries());
        Assert.Equal(AuditSubjectTypeConstants.CandidateDemographic, entry.SubjectType);
        Assert.Equal(subject, entry.SubjectId);
        Assert.Equal(AuditActionConstants.ListView, entry.Action);
        Assert.Equal(DataClassConstants.Recruiting, entry.DataClass);
        Assert.Equal(PurposeCodeConstants.RoutineRecruiting, entry.PurposeCode);
        Assert.Equal(user, entry.ActorUserId);
        Assert.Equal("-", entry.RequestId);
        Assert.Equal(0, entry.OccurredAt.Ticks % 10);
        Assert.Equal(DateTimeKind.Utc, entry.OccurredAt.Kind);
    }

    [Fact]
    public async Task LogMany_WithABoundClient_RecordsTokenAndClientOnEveryRow()
    {
        var token = Guid.NewGuid();
        var client = Guid.NewGuid();
        var service = GetService<AuditService>(new IntegrationClientContextService { ClientId = client, TokenId = token, Name = "Board A" });

        await service.LogMany([Item(), Item(), Item()]);

        var entries = Entries();
        Assert.Equal(3, entries.Count);
        Assert.All(entries, e =>
        {
            Assert.Equal(token, e.ActorApiTokenId);
            Assert.Equal(client, e.ActorIntegrationClientId);
            Assert.Null(e.ActorUserId);
            Assert.Contains(AuditEntryHasher.ActorsMarker, AuditEntryHasher.Payload(e));
        });
        Assert.Null(AuditEntryHasher.FindFirstBreak(entries));
    }

    [Fact]
    public async Task LogMany_AfterEarlierLogCalls_ContinuesTheChain()
    {
        var service = GetService<AuditService>();
        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        await service.LogMany([Item(), Item(), Item(), Item()]);

        var entries = Entries();
        Assert.Equal(6, entries.Count);
        Assert.Equal(entries[1].Hash, entries[2].PreviousHash);
        Assert.Null(AuditEntryHasher.FindFirstBreak(entries));
    }

    [Fact]
    public async Task Log_AfterLogMany_ContinuesTheChain()
    {
        var service = GetService<AuditService>();
        await service.LogMany([Item(), Item(), Item(), Item(), Item()]);

        await service.Log(AuditSubjectTypeConstants.Candidate, Guid.NewGuid(), AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        var entries = Entries();
        Assert.Equal(6, entries.Count);
        Assert.Equal(entries[4].Hash, entries[5].PreviousHash);
        Assert.Null(AuditEntryHasher.FindFirstBreak(entries));
    }

    [Fact]
    public async Task LogMany_EmptyInput_WritesNothing()
    {
        await GetService<AuditService>().LogMany([]);

        Assert.Empty(Entries());
    }
}
