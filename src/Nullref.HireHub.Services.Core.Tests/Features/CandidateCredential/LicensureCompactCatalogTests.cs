using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 66b: the static compact catalogue (NLC, PT, OT, ASLP-IC, Counseling): real states, a source, a written date asserted per compact, and recognition of the seeded credential type names.</summary>
public class LicensureCompactCatalogTests
{
    private const string StateType = "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)";

    [Fact]
    public void TheCatalogue_ListsFiveCompacts_NlcFirst_WithUniqueKeys()
    {
        Assert.Equal(["NLC", "PT", "OT", "ASLP", "COUNSELING"], LicensureCompactCatalog.All.Select(x => x.Key));
        Assert.Equal(LicensureCompactCatalog.All.Count, LicensureCompactCatalog.All.Select(x => x.Key).Distinct().Count());
        Assert.Equal(CompactModelConstants.Multistate, LicensureCompactCatalog.All[0].Model);
        Assert.All(LicensureCompactCatalog.All.Skip(1), x => Assert.Equal(CompactModelConstants.Privilege, x.Model));
        Assert.Same(LicensureCompactCatalog.All[2], LicensureCompactCatalog.ByKey("ot"));
        Assert.Null(LicensureCompactCatalog.ByKey("PSYPACT"));
        Assert.Null(LicensureCompactCatalog.ByKey(null));
    }

    [Fact]
    public void EveryCompact_HasOnlyRealStates_AnHttpsSource_AndTypeNames()
    {
        foreach (var info in LicensureCompactCatalog.All)
        {
            Assert.All(info.Members, x => Assert.Contains(x, JobLocationState.Codes));
            Assert.All(info.PrivilegeStates, x => Assert.Contains(x, JobLocationState.Codes));
            Assert.All(info.EnactedNotImplemented, x => Assert.Contains(x, JobLocationState.Codes));
            Assert.StartsWith("https://", info.SourceUrl);
            Assert.NotEmpty(info.CredentialTypeNames);
            Assert.NotEmpty(info.PrivilegeStates);
            // A verified list carries the day it was verified; an unverified one does not.
            Assert.Equal(info.VerifiedAgainstSource, info.VerifiedOn != null);
            if (info.Model == CompactModelConstants.Privilege)
                Assert.True(info.PrivilegeStates.IsSubsetOf(info.Members), $"{info.Key}: privilege states must be members");
        }
    }

    [Fact]
    public void WrittenOn_IsAssertedPerCompact_SoReVerifyingForcesADeliberateTestEdit()
    {
        var expected = new DateOnly(2026, 10, 29);
        Assert.Equal(expected, NursingLicensureCompact.WrittenOn);
        Assert.Equal(expected, PhysicalTherapyCompact.WrittenOn);
        Assert.Equal(expected, OccupationalTherapyCompact.WrittenOn);
        Assert.Equal(expected, AudiologySpeechLanguageCompact.WrittenOn);
        Assert.Equal(expected, CounselingCompact.WrittenOn);
    }

    [Fact]
    public void TheListsAreAsReadFromTheOfficialSources_OnTheDay()
    {
        Assert.Equal(40, NursingLicensureCompact.Members.Count);
        Assert.Equal(38, PhysicalTherapyCompact.Members.Count);
        Assert.Equal(["ME", "MI", "RI"], PhysicalTherapyCompact.EnactedNotImplemented.OrderBy(x => x));
        Assert.Equal(37, OccupationalTherapyCompact.Members.Count);
        Assert.Equal(11, OccupationalTherapyCompact.PrivilegeStates.Count);
        Assert.Equal(36, AudiologySpeechLanguageCompact.Members.Count);
        Assert.Equal(["LA", "OH", "TN", "WV"], AudiologySpeechLanguageCompact.PrivilegeStates.OrderBy(x => x));
        Assert.Equal(40, CounselingCompact.Members.Count);
        Assert.Equal(11, CounselingCompact.PrivilegeStates.Count);
        Assert.Contains("DC", PhysicalTherapyCompact.Members);
        Assert.Contains("DC", CounselingCompact.Members);
        Assert.DoesNotContain("OR", CounselingCompact.Members);
        Assert.Contains("OR", PhysicalTherapyCompact.Members);
        Assert.DoesNotContain("OR", NursingLicensureCompact.Members);
    }

    [Theory]
    [InlineData("PT Compact privilege", "PT")]
    [InlineData("pt compact privilege", "PT")]
    [InlineData("OT Compact privilege", "OT")]
    [InlineData("ASLP-IC privilege (audiology, speech-language pathology)", "ASLP")]
    [InlineData("Counseling Compact privilege", "COUNSELING")]
    public void EachSeededTypeName_IsRecognisedByExactlyItsOwnCompact(string typeName, string key)
    {
        Assert.Equal(key, LicensureCompactCatalog.RecognisePrivilege(typeName, null)?.Key);
        Assert.Contains(typeName, CredentialTypeCatalog.Defaults.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
        // The pattern alone (not the exact name) also picks the right compact.
        Assert.Equal(key, LicensureCompactCatalog.RecognisePrivilege($"{typeName} (2026)", "OR")?.Key);
    }

    [Theory]
    [InlineData(StateType, null)]
    [InlineData(StateType, "TX")]
    [InlineData("DEA registration", "TX")]
    [InlineData("Compact (NLC) licence", "Compact (NLC)")]
    [InlineData("Compact (NLC) licence", "TX")]
    [InlineData("Controlled substance (CDS) registration", "OR")]
    [InlineData("PT", "OR")]
    [InlineData("OT", "OR")]
    [InlineData("SLP", "OR")]
    [InlineData("Board certification", null)]
    public void TheGenericStateLicence_AndTheNlcAndOtherTypes_AreRecognisedByNoPrivilegeCompact(string typeName, string? issuingState)
        => Assert.Null(LicensureCompactCatalog.RecognisePrivilege(typeName, issuingState));

    [Theory]
    [InlineData("Physical Therapy Compact privilege", "PT")]
    [InlineData("Occupational Therapy Compact", "OT")]
    [InlineData("ASLPIC privilege", "ASLP")]
    [InlineData("Speech-language pathology compact privilege", "ASLP")]
    [InlineData("Audiology compact", "ASLP")]
    [InlineData("Counselling Compact privilege", "COUNSELING")]
    public void TheCompactsOwnPatterns_RecogniseLooserWriting(string typeName, string key)
        => Assert.Equal(key, LicensureCompactCatalog.RecognisePrivilege(typeName, null)?.Key);

    [Fact]
    public void TheIssuingText_CanNameThePrivilegeCompact_WhenTheTypeNameDoesNot()
        => Assert.Equal("PT", LicensureCompactCatalog.RecognisePrivilege("Other licence", "PT Compact")?.Key);

    [Fact]
    public void ToModel_CarriesTheProvenanceOnly()
    {
        var model = LicensureCompactCatalog.ToModel(PhysicalTherapyCompact.Info);

        Assert.Equal("PT", model.Key);
        Assert.Equal("PT Compact", model.Name);
        Assert.Equal(CompactModelConstants.Privilege, model.Model);
        Assert.Equal(PhysicalTherapyCompact.WrittenOn, model.WrittenOn);
        Assert.True(model.Verified);
        Assert.Equal(PhysicalTherapyCompact.WrittenOn, model.VerifiedOn);
        Assert.Equal(PhysicalTherapyCompact.SourceUrl, model.SourceUrl);
    }
}
