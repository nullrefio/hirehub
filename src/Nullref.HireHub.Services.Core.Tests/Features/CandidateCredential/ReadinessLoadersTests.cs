using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 70: the loaders of <see cref="CredentialReadinessEngine"/> that the personnel-file completeness report reuses, so "ready" keeps one definition: unmerged requirement rows with their creation time, the merge and the wallet rows.</summary>
public class ReadinessLoadersTests : CredentialReadinessTestBase
{
    private static readonly DateTime Stamped = new(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc);

    private static void Stamp(object entity, DateTime createdAt) => entity.GetType().GetProperty("CreatedTimestamp")!.SetValue(entity, createdAt);

    [Fact]
    public async Task LoadRequirementRows_ReturnsTheJobsAndTheClientsRows_Unmerged_WithTheirCreationTime_OptionalOnesIncluded()
    {
        var world = SeedWorld();
        var bls = SeedType("BLS");
        var fit = SeedType("Fit test");
        var optional = SeedType("Flu shot");
        Require(world.JobId, bls);
        Require(world.JobId, optional, isRequired: false);
        var (clientId, _) = SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        using (var context = OpenTenantContext())
        {
            var jobRow = context.JobCredentialRequirement.Single(x => x.JobId == world.JobId && x.CredentialTypeId == bls);
            Stamp(jobRow, Stamped);
            var clientRows = new[] { new TenantEntity.ClientCredentialRequirement { ClientId = clientId, CredentialTypeId = fit }, new TenantEntity.ClientCredentialRequirement { ClientId = clientId, CredentialTypeId = bls, IsRequired = false } };
            context.ClientCredentialRequirement.AddRange(clientRows);
            context.SaveChanges();
            Stamp(clientRows[0], Stamped.AddDays(10));
            context.SaveChanges();
        }

        using var read = OpenTenantContext();
        var rows = await CredentialReadinessEngine.LoadRequirementRows(read, [world.JobId]);

        Assert.Equal(4, rows.Count);
        Assert.Equal(Stamped, rows.Single(x => x.TypeId == bls && x.Source == CredentialRequirementSourceConstants.Job).CreatedTimestamp);
        Assert.Equal(Stamped.AddDays(10), rows.Single(x => x.TypeId == fit).CreatedTimestamp);
        Assert.Equal(CredentialRequirementSourceConstants.Client, rows.Single(x => x.TypeId == fit).Source);
        Assert.False(rows.Single(x => x.TypeId == optional).IsRequired);

        // The merge: the job's own BLS row beats the client's nice-to-have one; the client's fit test passes through.
        var merged = CredentialReadinessEngine.MergeByJob(rows).ToList();
        Assert.Equal(3, merged.Count);
        Assert.True(merged.Single(x => x.TypeId == bls).IsRequired);
        Assert.Equal(CredentialRequirementSourceConstants.Job, merged.Single(x => x.TypeId == bls).Source);
    }

    [Fact]
    public async Task LoadRequirementRows_WithNoJobs_ReadsNothing()
    {
        using var context = OpenTenantContext();

        Assert.Empty(await CredentialReadinessEngine.LoadRequirementRows(context, []));
    }

    [Fact]
    public async Task LoadWallet_ReturnsTheCredentialsOfTheGivenTypesAndPeople_WithTheirUploadAndReviewTimes()
    {
        var bls = SeedType("BLS");
        var other = SeedType("Fit test");
        var id = Give(AdaEmail, bls, CandidateCredentialStatusConstants.Verified, new DateOnly(2027, 1, 1));
        Give(AdaEmail, other);
        Give("grace@candidate.test", bls);
        using (var context = OpenTenantContext())
        {
            var credential = context.CandidateCredential.Single(x => x.Id == id);
            Stamp(credential, Stamped);
            credential.ReviewedAt = Stamped.AddDays(2);
            context.SaveChanges();
        }

        using var read = OpenTenantContext();
        var rows = await CredentialReadinessEngine.LoadWallet(read, [AdaEmail], [bls]);

        var row = Assert.Single(rows);
        Assert.Equal((AdaEmail, bls, CandidateCredentialStatusConstants.Verified, (DateOnly?)new DateOnly(2027, 1, 1)), (row.Email, row.TypeId, row.Status, row.ExpiresOn));
        Assert.Equal((Stamped, (DateTime?)Stamped.AddDays(2)), (row.CreatedTimestamp, row.ReviewedAt));
        Assert.Empty(await CredentialReadinessEngine.LoadWallet(read, [], [bls]));
        Assert.Empty(await CredentialReadinessEngine.LoadWallet(read, [AdaEmail], []));
    }

    [Theory]
    [InlineData("  Ada@Candidate.TEST ", "ada@candidate.test")]
    [InlineData("ada@candidate.test", "ada@candidate.test")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void NormalizeEmail_IsTheWalletKey(string? email, string? expected)
        => Assert.Equal(expected, CredentialReadinessEngine.NormalizeEmail(email));
}
