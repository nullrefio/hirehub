using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers Candidate.Tags (TIER0-CHUNK8-SPEC.md §0 Decisions 9/10) — AddTag/RemoveTag
/// idempotency both directions, the 20-tag cap, and trim/MaxLength enforcement.</summary>
public class CandidateTagTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    [Fact]
    public async Task AddTag_AddsATrimmedTag()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var updated = await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "  Referral  " });

        Assert.Equal(["Referral"], updated.Tags);
    }

    [Fact]
    public async Task AddTag_SameTagTwice_IsIdempotent()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "Referral" });
        var updated = await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "Referral" });

        Assert.Equal(["Referral"], updated.Tags);
    }

    [Fact]
    public async Task AddTag_CaseSensitive_TreatsDifferentCasingAsADifferentTag()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "referral" });
        var updated = await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "Referral" });

        Assert.Equal(2, updated.Tags.Count);
        Assert.Contains("referral", updated.Tags);
        Assert.Contains("Referral", updated.Tags);
    }

    [Fact]
    public async Task AddTag_A21stDistinctTag_IsRejected()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        for (var i = 0; i < 20; i++)
            await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = $"tag-{i}" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "tag-20" }));
    }

    [Fact]
    public async Task AddTag_AlreadyAtTheCap_StillAllowsRe_AddingAnExistingTag()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        for (var i = 0; i < 20; i++)
            await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = $"tag-{i}" });

        // Re-adding an existing tag is still a no-op success even at the cap (Decision 9's
        // duplicate-add rule takes priority over the cap check).
        var updated = await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "tag-0" });
        Assert.Equal(20, updated.Tags.Count);
    }

    [Fact]
    public async Task AddTag_EmptyOrWhitespace_IsRejected()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "   " }));
    }

    [Fact]
    public async Task AddTag_LongerThan50Characters_IsRejected()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var tooLong = new string('x', 51);
        await Assert.ThrowsAnyAsync<Exception>(() => service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = tooLong }));
    }

    [Fact]
    public async Task AddTag_Exactly50Characters_IsAccepted()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var exactly50 = new string('x', 50);
        var updated = await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = exactly50 });

        Assert.Equal([exactly50], updated.Tags);
    }

    [Fact]
    public async Task RemoveTag_RemovesAnExistingTag()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });
        await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "Referral" });

        var updated = await service.RemoveTag(candidate.Id, new RemoveCandidateTagModel { Tag = "Referral" });

        Assert.Empty(updated.Tags);
    }

    [Fact]
    public async Task RemoveTag_ATagThatIsNotPresent_IsIdempotentSuccess()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var updated = await service.RemoveTag(candidate.Id, new RemoveCandidateTagModel { Tag = "NeverAdded" });

        Assert.Empty(updated.Tags);
    }

    [Fact]
    public async Task Update_DoesNotWipeExistingTags()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });
        await service.AddTag(candidate.Id, new AddCandidateTagModel { Tag = "Referral" });

        var updated = await service.Update(candidate.Id, new UpdateCandidateModel { FirstName = "Ada", LastName = "King" });

        Assert.Equal(["Referral"], updated.Tags);
    }
}
