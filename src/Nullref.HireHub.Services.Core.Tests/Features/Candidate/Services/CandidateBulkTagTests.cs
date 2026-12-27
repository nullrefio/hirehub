using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers CandidateService.BulkTag (TIER0-CHUNK14-SPEC.md §0 Decisions 3/5/6) — the
/// partial-success/per-item shape shared with TicketService.BulkMoveStage, and AddTag's own
/// idempotency preserved through the bulk path.</summary>
public class CandidateBulkTagTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    [Fact]
    public async Task BulkTag_AllCandidatesValid_AllSucceedAndAreTagged()
    {
        var service = BuildService();
        var a = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });
        var b = await service.Create(new CreateCandidateModel { FirstName = "Grace", LastName = "Hopper" });

        var results = (await service.BulkTag(new BulkTagModel { CandidateIds = [a.Id, b.Id], Tag = "Referral" })).Items;

        Assert.All(results, r => Assert.True(r.Succeeded));

        var updatedA = await service.Get(a.Id);
        var updatedB = await service.Get(b.Id);
        Assert.Contains("Referral", updatedA.Tags);
        Assert.Contains("Referral", updatedB.Tags);
    }

    [Fact]
    public async Task BulkTag_OneCandidateDoesNotExist_IsAPerItemFailure_OthersStillSucceed()
    {
        var service = BuildService();
        var a = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });
        var missingId = Guid.NewGuid();

        var results = (await service.BulkTag(new BulkTagModel { CandidateIds = [a.Id, missingId], Tag = "Referral" })).Items;

        Assert.Equal(2, results.Count);
        var succeeded = results.Single(r => r.TicketId == a.Id);
        var failed = results.Single(r => r.TicketId == missingId);
        Assert.True(succeeded.Succeeded);
        Assert.False(failed.Succeeded);
        Assert.NotNull(failed.Error);

        var updatedA = await service.Get(a.Id);
        Assert.Contains("Referral", updatedA.Tags);
    }

    [Fact]
    public async Task BulkTag_TaggingAnAlreadyTaggedCandidate_IsAnIdempotentSuccess()
    {
        var service = BuildService();
        var a = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });
        await service.AddTag(a.Id, new AddCandidateTagModel { Tag = "Referral" });

        var results = (await service.BulkTag(new BulkTagModel { CandidateIds = [a.Id], Tag = "Referral" })).Items;

        Assert.True(Assert.Single(results).Succeeded);
        var updated = await service.Get(a.Id);
        Assert.Equal(["Referral"], updated.Tags);
    }

    [Fact]
    public async Task BulkTag_ExceedingBulkActionMaxItems_RejectedUpFront_NoPartialWrites()
    {
        var service = BuildService();
        var tooMany = Enumerable.Range(0, CandidateService.BulkActionMaxItems + 1).Select(_ => Guid.NewGuid()).ToList();

        await Assert.ThrowsAsync<ArgumentException>(() => service.BulkTag(new BulkTagModel { CandidateIds = tooMany, Tag = "x" }));
    }

    [Fact]
    public async Task BulkTag_NoCandidateIds_IsRejected()
    {
        var service = BuildService();
        await Assert.ThrowsAnyAsync<Exception>(() => service.BulkTag(new BulkTagModel { CandidateIds = [], Tag = "x" }));
    }
}
