using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 57c: the merge of a job's own credential requirements with its facility's and its client's. The narrowest source wins, and its IsRequired is the one that counts.</summary>
public class CredentialRequirementRulesTests
{
    private static readonly Guid Bls = Guid.NewGuid();
    private static readonly Guid Tb = Guid.NewGuid();
    private static readonly Guid Orientation = Guid.NewGuid();

    private static RequirementClaim Claim(Guid type, bool required, CredentialRequirementSourceConstants source) => new(type, required, source);

    [Fact]
    public void Merge_TypesAskedForByOneSourceOnly_PassThrough()
    {
        var merged = CredentialRequirementRules.Merge([
            Claim(Bls, true, CredentialRequirementSourceConstants.Job),
            Claim(Tb, true, CredentialRequirementSourceConstants.Client),
            Claim(Orientation, false, CredentialRequirementSourceConstants.Facility)]);

        Assert.Equal(3, merged.Count);
        Assert.Equal(CredentialRequirementSourceConstants.Client, merged.Single(x => x.TypeId == Tb).Source);
        Assert.False(merged.Single(x => x.TypeId == Orientation).IsRequired);
    }

    [Fact]
    public void Merge_TheJobsRowWins_EvenWhenItIsNiceToHaveAndTheClientRequiresIt()
    {
        var merged = CredentialRequirementRules.Merge([
            Claim(Tb, true, CredentialRequirementSourceConstants.Client),
            Claim(Tb, false, CredentialRequirementSourceConstants.Job)]);

        var only = Assert.Single(merged);
        Assert.False(only.IsRequired);
        Assert.Equal(CredentialRequirementSourceConstants.Job, only.Source);
    }

    [Fact]
    public void Merge_TheJobsRowWins_WhenItRequiresWhatTheClientMarksNiceToHave()
    {
        var merged = CredentialRequirementRules.Merge([
            Claim(Tb, false, CredentialRequirementSourceConstants.Facility),
            Claim(Tb, true, CredentialRequirementSourceConstants.Job)]);

        Assert.True(Assert.Single(merged).IsRequired);
    }

    [Fact]
    public void Merge_TheFacilitysRowBeatsTheClientsOnTheSameType()
    {
        var merged = CredentialRequirementRules.Merge([
            Claim(Orientation, true, CredentialRequirementSourceConstants.Client),
            Claim(Orientation, false, CredentialRequirementSourceConstants.Facility)]);

        var only = Assert.Single(merged);
        Assert.Equal(CredentialRequirementSourceConstants.Facility, only.Source);
        Assert.False(only.IsRequired);
    }

    [Fact]
    public void Merge_OfNothing_IsEmpty() => Assert.Empty(CredentialRequirementRules.Merge([]));
}
