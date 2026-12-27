using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Audit.Services;

/// <summary>Chunk 46d: AuditService records the machine actor (API token and integration client) of the request, and the
/// hash it writes covers them. See AuditEntryHasherTests for the back-compatibility rule.</summary>
public class AuditServiceActorTests : TestBase
{
    private static readonly Guid Token = Guid.NewGuid();
    private static readonly Guid Client = Guid.NewGuid();

    private static Task Log(AuditService service, Guid? subject = null)
        => service.Log(AuditSubjectTypeConstants.Candidate, subject ?? Guid.NewGuid(), AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

    private List<DataStorage.TenantDataContext.Entity.AuditEntry> Entries()
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.AsNoTracking().ToList();
    }

    [Fact]
    public async Task Log_WithABoundClient_RecordsTokenAndClient_AndTheHashCoversThem()
    {
        var service = GetService<AuditService>(new IntegrationClientContextService { ClientId = Client, TokenId = Token, Name = "Board A" });

        await Log(service);

        var entry = Assert.Single(Entries());
        Assert.Equal(Token, entry.ActorApiTokenId);
        Assert.Equal(Client, entry.ActorIntegrationClientId);
        Assert.Null(entry.ActorUserId);
        Assert.True(AuditEntryHasher.Verifies(entry));
        Assert.Contains(AuditEntryHasher.ActorsMarker, AuditEntryHasher.Payload(entry));

        entry.ActorIntegrationClientId = Guid.NewGuid();
        Assert.False(AuditEntryHasher.Verifies(entry));
    }

    [Fact]
    public async Task Log_WithoutAClientContext_LeavesTheActorColumnsNull_AndWritesTheOriginalHashFormat()
    {
        await Log(GetService<AuditService>());

        var entry = Assert.Single(Entries());
        Assert.Null(entry.ActorApiTokenId);
        Assert.Null(entry.ActorIntegrationClientId);
        Assert.DoesNotContain(AuditEntryHasher.ActorsMarker, AuditEntryHasher.Payload(entry));
        Assert.Equal(12, AuditEntryHasher.Payload(entry).Split('|').Length);
        Assert.True(AuditEntryHasher.Verifies(entry));
    }

    [Fact]
    public async Task Log_WithAnEmptyClientContext_IsNotAMachineWrite()
    {
        // The middleware leaves the context empty for a token bound to no client (ping only): nothing to attribute.
        var service = GetService<AuditService>(new IntegrationClientContextService { TokenId = Token });

        await Log(service);

        var entry = Assert.Single(Entries());
        Assert.Null(entry.ActorApiTokenId);
        Assert.Null(entry.ActorIntegrationClientId);
    }

    [Fact]
    public async Task Log_AStaffUserOnAClientlessRequest_KeepsActorUserId()
    {
        var user = Guid.NewGuid();
        SignInAs(user);

        await Log(GetService<AuditService>(new IntegrationClientContextService()));

        Assert.Equal(user, Assert.Single(Entries()).ActorUserId);
    }

    [Fact]
    public async Task Log_ContinuesAChainOfRowsWrittenBeforeTheMigration()
    {
        // Rows as the pre-46d code wrote them: both new columns null, hash over the original twelve fields.
        var old = new DataStorage.TenantDataContext.Entity.AuditEntry
        {
            SubjectType = AuditSubjectTypeConstants.Candidate,
            SubjectId = Guid.NewGuid(),
            Action = AuditActionConstants.Create,
            DataClass = DataClassConstants.Recruiting,
            PurposeCode = PurposeCodeConstants.RoutineRecruiting,
            OccurredAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            RequestId = "-",
            Result = AuditResultConstants.Success,
        };
        typeof(DataStorage.TenantDataContext.Entity.AuditEntry).GetProperty("SequenceNumber")!.SetValue(old, 1L);
        old.Hash = AuditEntryHasher.Compute(old);
        using (var context = OpenTenantContext())
        {
            context.AuditEntry.Add(old);
            context.SaveChanges();
        }

        await Log(GetService<AuditService>(new IntegrationClientContextService { ClientId = Client, TokenId = Token }));

        var entries = Entries();
        var added = entries.Single(x => x.Id != old.Id);
        Assert.Equal(old.Hash, added.PreviousHash);
        Assert.True(AuditEntryHasher.Verifies(entries.Single(x => x.Id == old.Id)));
        Assert.True(AuditEntryHasher.Verifies(added));
    }

    [Fact]
    public async Task Log_TruncatesOccurredAtToWholeMicroseconds_SoTheHashSurvivesAPostgresRoundTrip()
    {
        var service = GetService<AuditService>();
        for (var i = 0; i < 20; i++)
            await Log(service);

        Assert.All(Entries(), e =>
        {
            Assert.Equal(0, e.OccurredAt.Ticks % 10);
            Assert.Equal(DateTimeKind.Utc, e.OccurredAt.Kind);
        });
    }

    [Fact]
    public async Task Search_ExposesTheActorColumns()
    {
        var service = GetService<AuditService>(new IntegrationClientContextService { ClientId = Client, TokenId = Token });
        await Log(service);

        var model = Assert.Single((await service.Search(new Nullref.HireHub.Services.Core.Features.Audit.Models.AuditEntrySearchModel())).Items);
        Assert.Equal(Token, model.ActorApiTokenId);
        Assert.Equal(Client, model.ActorIntegrationClientId);
    }
}
