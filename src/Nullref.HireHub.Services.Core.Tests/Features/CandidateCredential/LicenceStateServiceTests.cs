using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 53c: <see cref="LicenceStateService"/>, "which states can she work in?", over the credential wallet: Verified licences only, compact expanded, expired kept but marked, one answer per candidate.</summary>
public class LicenceStateServiceTests : CredentialReadinessTestBase
{
    private static readonly DateOnly RealToday = DateOnly.FromDateTime(DateTime.UtcNow);

    private LicenceStateService Service() => GetService<LicenceStateService>();

    private Guid LicenceType(string name = "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)", CredentialCategoryConstants category = CredentialCategoryConstants.License)
    {
        using var context = OpenTenantContext();
        var type = new TenantEntity.CredentialType { Name = name, Category = category, RequiresIssuingState = true };
        context.CredentialType.Add(type);
        context.SaveChanges();
        return type.Id;
    }

    /// <summary>A credential in the wallet of <paramref name="email"/> with an issuing state (Verified unless said otherwise).</summary>
    private Guid GiveLicence(string email, Guid typeId, string? issuingState, DateOnly? expiresOn = null, CandidateCredentialStatusConstants status = CandidateCredentialStatusConstants.Verified)
    {
        var id = Give(email, typeId, status, expiresOn);
        using var context = OpenTenantContext();
        context.CandidateCredential.Single(x => x.Id == id).IssuingState = issuingState;
        context.SaveChanges();
        return id;
    }

    private Guid Person(string first, string? email)
    {
        var id = SeedCandidate(first, "Nurse");
        SetEmail(id, email);
        return id;
    }

    [Fact]
    public async Task ForCandidates_AnswersEveryCandidateAskedAbout_FromTheirOwnWalletOnly()
    {
        var licence = LicenceType();
        var compact = LicenceType("Compact (NLC) licence");
        var single = Person("Ann", "ann@candidate.test");
        var multi = Person("Bo", "bo@candidate.test");
        var noWallet = Person("Cy", "cy@candidate.test");
        var noEmail = Person("Di", null);
        GiveLicence("ann@candidate.test", licence, "TX", RealToday.AddDays(300));
        GiveLicence("bo@candidate.test", compact, "FL", RealToday.AddDays(300));

        var result = await Service().ForCandidates([single, multi, noWallet, noEmail]);

        Assert.Equal(4, result.Count);
        Assert.Equal(["TX"], result[single].Select(x => x.State));
        Assert.Equal(40, result[multi].Count);
        Assert.Empty(result[noWallet]);
        Assert.Empty(result[noEmail]);
    }

    [Fact]
    public async Task ForCandidates_FindsTheWalletWhateverTheCaseOfTheCandidatesEmail()
    {
        var licence = LicenceType();
        var ann = Person("Ann", "  Ann@Candidate.TEST ");
        GiveLicence("ann@candidate.test", licence, "TX");

        Assert.Equal(["TX"], (await Service().ForCandidates([ann]))[ann].Select(x => x.State));
    }

    [Theory]
    [InlineData(CandidateCredentialStatusConstants.Submitted)]
    [InlineData(CandidateCredentialStatusConstants.Rejected)]
    public async Task ForCandidates_OnlyAVerifiedLicenceCounts(CandidateCredentialStatusConstants status)
    {
        var licence = LicenceType();
        var ann = Person("Ann", "ann@candidate.test");
        GiveLicence("ann@candidate.test", licence, "TX", status: status);

        Assert.Empty((await Service().ForCandidates([ann]))[ann]);
    }

    [Fact]
    public async Task ForCandidates_OnlyTheLicenceCategoryCounts_NotACertificationWithAnIssuingState()
    {
        var bls = LicenceType("BLS", CredentialCategoryConstants.Certification);
        var dea = LicenceType("DEA registration");
        var ann = Person("Ann", "ann@candidate.test");
        GiveLicence("ann@candidate.test", bls, "TX");
        GiveLicence("ann@candidate.test", dea, "TX");

        Assert.Empty((await Service().ForCandidates([ann]))[ann]);
    }

    [Fact]
    public async Task ForCandidates_AnExpiredLicenceIsStillReturned_MarkedExpired_AndTheExpiryDayIsTheEdge()
    {
        var licence = LicenceType();
        var ann = Person("Ann", "ann@candidate.test");
        GiveLicence("ann@candidate.test", licence, "TX", RealToday.AddDays(-1));
        GiveLicence("ann@candidate.test", licence, "OR", RealToday);

        var map = (await Service().ForCandidates([ann]))[ann];

        Assert.Equal(LicenceStatusConstants.Expired, map.Single(x => x.State == "TX").Status);
        Assert.Equal(LicenceStatusConstants.Valid, map.Single(x => x.State == "OR").Status);
        // The same answer for an explicit day: a week later Oregon has lapsed too.
        var later = (await Service().ForCandidates([ann], RealToday.AddDays(7)))[ann];
        Assert.All(later, x => Assert.Equal(LicenceStatusConstants.Expired, x.Status));
    }

    [Fact]
    public async Task ForCandidates_WithNoIds_ReturnsNothing()
        => Assert.Empty(await Service().ForCandidates([]));

    [Fact]
    public async Task GetForCandidate_ReturnsTheMapAndWhereTheCompactListCameFrom()
    {
        var compact = LicenceType("Compact (NLC) licence");
        var ann = Person("Ann", "ann@candidate.test");
        GiveLicence("ann@candidate.test", compact, "Compact (NLC)", RealToday.AddDays(60));

        var model = await Service().GetForCandidate(ann);

        Assert.Equal(ann, model.CandidateId);
        Assert.Equal(RealToday, model.AsOf);
        Assert.Equal(40, model.States.Count);
        Assert.All(model.States, x => Assert.Equal(LicenceKindConstants.Compact, x.Kind));
        Assert.Equal(new DateOnly(2026, 10, 29), model.CompactListWrittenOn);
        Assert.True(model.CompactListVerified);
        Assert.StartsWith("https://", model.CompactListSource);
        Assert.Equal(["NLC", "PT", "OT", "ASLP", "COUNSELING"], model.Compacts.Select(x => x.Key));
        Assert.All(model.Compacts, x =>
        {
            Assert.StartsWith("https://", x.SourceUrl);
            Assert.Equal(new DateOnly(2026, 10, 29), x.WrittenOn);
            Assert.Equal(x.Verified, x.VerifiedOn != null);
        });
        Assert.Equal(CompactModelConstants.Multistate, model.Compacts[0].Model);
        Assert.All(model.Compacts.Skip(1), x => Assert.Equal(CompactModelConstants.Privilege, x.Model));
        Assert.Equal(model.CompactListVerified, model.Compacts[0].Verified);
    }

    [Fact]
    public async Task GetForCandidate_ACandidateWithNoLicences_HasAnEmptyMap_AndAnUnknownOneIsNotFound()
    {
        var ann = Person("Ann", "ann@candidate.test");

        Assert.Empty((await Service().GetForCandidate(ann)).States);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().GetForCandidate(Guid.NewGuid()));
    }

    [Fact]
    public async Task TheAnswerCarriesNoDocumentNumberOrFile()
    {
        var licence = LicenceType();
        var ann = Person("Ann", "ann@candidate.test");
        GiveLicence("ann@candidate.test", licence, "TX");

        var json = System.Text.Json.JsonSerializer.Serialize(await Service().GetForCandidate(ann));

        Assert.DoesNotContain("doc.pdf", json);
        Assert.DoesNotContain("DocumentId", json);
        Assert.DoesNotContain("Number", json);
    }
}
