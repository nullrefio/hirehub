using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>
/// Covers the effective-dated Candidate.Source dimension (TIER0-CHUNK4-SPEC.md §3.5/§5) —
/// CandidateSourceHistory rows, the Candidate.Source cache, and that Create/Update route through
/// the same history-writing path SetSource itself uses rather than assigning Source directly.
/// </summary>
public class CandidateSourceHistoryTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    [Fact]
    public async Task Create_WithASource_OpensTheFirstHistoryRow()
    {
        var service = BuildService();

        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "LinkedIn" });

        var history = (await service.GetSourceHistory(candidate.Id)).Items;
        var only = Assert.Single(history);
        Assert.Equal("LinkedIn", only.Source);
        Assert.Null(only.ValidTo);
    }

    [Fact]
    public async Task Create_WithNoSource_WritesNoHistoryRow()
    {
        var service = BuildService();

        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        Assert.Empty((await service.GetSourceHistory(candidate.Id)).Items);
    }

    [Fact]
    public async Task SetSource_ChangedValue_ClosesThePriorRowAndOpensANewOne()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "LinkedIn" });

        var updated = await service.SetSource(candidate.Id, new SetCandidateSourceModel { Source = "Referral" });

        Assert.Equal("Referral", updated.Source);

        var history = (await service.GetSourceHistory(candidate.Id)).Items;
        Assert.Equal(2, history.Count);
        var current = history.Single(x => x.ValidTo == null);
        var previous = history.Single(x => x.ValidTo != null);
        Assert.Equal("Referral", current.Source);
        Assert.Equal("LinkedIn", previous.Source);
        Assert.Equal(previous.ValidTo, current.ValidFrom);
    }

    [Fact]
    public async Task SetSource_SameValue_WritesNoNewHistoryRow()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "LinkedIn" });

        await service.SetSource(candidate.Id, new SetCandidateSourceModel { Source = "LinkedIn" });

        Assert.Single((await service.GetSourceHistory(candidate.Id)).Items);
    }

    [Fact]
    public async Task Update_ChangingSource_WritesHistoryTheSameWaySetSourceDoes()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "LinkedIn" });

        await service.Update(candidate.Id, new UpdateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "Referral" });

        var history = (await service.GetSourceHistory(candidate.Id)).Items;
        Assert.Equal(2, history.Count);
        Assert.Equal("Referral", history.Single(x => x.ValidTo == null).Source);
    }

    [Fact]
    public async Task Update_SameSource_WritesNoNewHistoryRow()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "LinkedIn" });

        await service.Update(candidate.Id, new UpdateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Source = "LinkedIn" });

        Assert.Single((await service.GetSourceHistory(candidate.Id)).Items);
    }
}
