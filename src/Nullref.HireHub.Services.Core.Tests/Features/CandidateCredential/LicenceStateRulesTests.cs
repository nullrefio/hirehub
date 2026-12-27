using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 53c: the pure licence-map rules (single-state and compact/NLC licences, valid and expired) and the one compact member list they expand.</summary>
public class LicenceStateRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 3);
    private const string StateType = "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)";
    private const string CompactType = "Compact (NLC) licence";

    private static LicenceFact Fact(string type, string? state, DateOnly? expiresOn = null) => new(type, state, expiresOn);

    private static LicenceStateModel Only(IEnumerable<LicenceStateModel> map, string state) => Assert.Single(map, x => x.State == state);

    // ---- the member list

    [Fact]
    public void TheCompactMemberList_IsOneListOfRealStates_WithItsSourceAndDate_AndSaysItWasVerified()
    {
        Assert.Equal(40, NursingLicensureCompact.Members.Count);
        Assert.All(NursingLicensureCompact.Members, x => Assert.Contains(x, JobLocationState.Codes));
        Assert.StartsWith("https://", NursingLicensureCompact.SourceUrl);
        Assert.Equal(new DateOnly(2026, 10, 29), NursingLicensureCompact.WrittenOn);
        // Honesty guard: true only because the list was compared state by state with the official implementation table on WrittenOn (Chunk 66b: Rhode Island and Washington were added).
        Assert.True(NursingLicensureCompact.VerifiedAgainstSource);
        Assert.Equal(NursingLicensureCompact.WrittenOn, NursingLicensureCompact.Info.VerifiedOn);
    }

    [Theory]
    [InlineData("TX", true)]
    [InlineData("FL", true)]
    [InlineData("ID", true)]
    [InlineData("VA", true)]
    [InlineData("OR", false)]
    [InlineData("WA", true)]    // implemented 2024-01-31 (missing from the 53c list)
    [InlineData("RI", true)]    // implemented 2024-01-08 (missing from the 53c list)
    [InlineData("CA", false)]
    [InlineData("NY", false)]
    [InlineData("DC", false)]
    [InlineData("MA", false)]   // enacted, not implemented when the list was written
    [InlineData("ZZ", false)]
    [InlineData(null, false)]
    public void IsMember_FollowsTheList(string? state, bool member)
        => Assert.Equal(member, NursingLicensureCompact.IsMember(state));

    [Fact]
    public void AnEnactedButNotImplementedState_IsNotExpanded()
    {
        Assert.Contains("MA", NursingLicensureCompact.EnactedNotImplemented);
        Assert.DoesNotContain("MA", NursingLicensureCompact.Members);
    }

    // ---- single-state licences

    [Fact]
    public void ASingleStateLicence_GivesThatOneState_ByCodeOrByName()
    {
        var map = LicenceStateRules.Resolve([Fact(StateType, "tx"), Fact(StateType, "Oregon")], Today);

        Assert.Equal(new[] {"OR", "TX"}, map.Select(x => x.State).ToArray());
        Assert.All(map, x =>
        {
            Assert.Equal(LicenceKindConstants.Single, x.Kind);
            Assert.Equal(LicenceStatusConstants.Valid, x.Status);
            Assert.Equal(StateType, x.CredentialType);
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Atlantis")]
    [InlineData("Ontario")]
    public void ALicenceWithNoRecognisableState_IsNeverGuessed(string? issuingState)
        => Assert.Empty(LicenceStateRules.Resolve([Fact(StateType, issuingState)], Today));

    [Fact]
    public void ThePrescribingRegistrations_AreNotLicences()
    {
        var map = LicenceStateRules.Resolve(
            [Fact("DEA registration", "TX"), Fact("Controlled substance (CDS) registration", "OR"), Fact("Controlled Substances registration", "WA")], Today);

        Assert.Empty(map);
        Assert.True(LicenceStateRules.IsLicenceType(StateType));
        Assert.True(LicenceStateRules.IsLicenceType("Nursing licence"));
        Assert.False(LicenceStateRules.IsLicenceType("DEA registration"));
    }

    // ---- compact (NLC) licences

    [Fact]
    public void ACompactLicence_ExpandsToEveryMemberState()
    {
        var map = LicenceStateRules.Resolve([Fact(CompactType, "TX", Today.AddDays(300))], Today);

        Assert.Equal(NursingLicensureCompact.Members.OrderBy(x => x, StringComparer.Ordinal).ToArray(), map.Select(x => x.State).ToArray());
        Assert.All(map, x =>
        {
            Assert.Equal(LicenceKindConstants.Compact, x.Kind);
            Assert.Equal(LicenceStatusConstants.Valid, x.Status);
            Assert.Equal(Today.AddDays(300), x.ExpiresOn);
        });
        Assert.DoesNotContain(map, x => x.State is "OR" or "CA" or "DC");
    }

    [Theory]
    [InlineData("Compact (NLC)")]
    [InlineData("NLC")]
    [InlineData(null)]
    public void ACompactLicenceWithNoHomeState_StillExpands(string? issuingState)
        => Assert.Equal(NursingLicensureCompact.Members.Count, LicenceStateRules.Resolve([Fact(CompactType, issuingState)], Today).Count);

    [Fact]
    public void ACompactIssuingText_OnAnOrdinaryTypeName_CountsAsCompact()
    {
        var map = LicenceStateRules.Resolve([Fact(StateType, "Compact (NLC)")], Today);

        Assert.Equal(NursingLicensureCompact.Members.Count, map.Count);
        Assert.All(map, x => Assert.Equal(LicenceKindConstants.Compact, x.Kind));
    }

    [Fact]
    public void ACompactLicenceWhoseHomeStateIsNotAMember_IsOnlyThatOneState()
    {
        var map = LicenceStateRules.Resolve([Fact(CompactType, "CA")], Today);

        var california = Assert.Single(map);
        Assert.Equal("CA", california.State);
        Assert.Equal(LicenceKindConstants.Single, california.Kind);
    }

    // ---- valid and expired

    [Fact]
    public void AnExpiredLicence_StaysOnTheMapAsExpired_ButIsNotInTheValidStates()
    {
        var facts = new[] { Fact(StateType, "OR", Today.AddDays(-1)), Fact(StateType, "WA", Today), Fact(StateType, "ID", null) };

        var map = LicenceStateRules.Resolve(facts, Today);

        Assert.Equal(LicenceStatusConstants.Expired, Only(map, "OR").Status);
        Assert.Equal(LicenceStatusConstants.Valid, Only(map, "WA").Status);     // expires today: still valid today
        Assert.Equal(LicenceStatusConstants.Valid, Only(map, "ID").Status);     // never expires
        Assert.Equal(new[] {"ID", "WA"}, LicenceStateRules.ValidStates(facts, Today).OrderBy(x => x).ToArray());
    }

    [Fact]
    public void AnExpiredCompactLicence_IsDrawnForEveryMemberState_AsExpired()
    {
        var map = LicenceStateRules.Resolve([Fact(CompactType, "AZ", Today.AddDays(-20))], Today);

        Assert.Equal(NursingLicensureCompact.Members.Count, map.Count);
        Assert.All(map, x =>
        {
            Assert.Equal(LicenceStatusConstants.Expired, x.Status);
            Assert.Equal(LicenceKindConstants.Compact, x.Kind);
        });
        Assert.Empty(LicenceStateRules.ValidStates([Fact(CompactType, "AZ", Today.AddDays(-20))], Today));
    }

    // ---- one entry per state

    [Fact]
    public void WhenASingleStateAndACompactLicenceBothCoverAState_TheSingleStateOneWins()
    {
        var map = LicenceStateRules.Resolve([Fact(CompactType, "FL", Today.AddDays(400)), Fact(StateType, "TX", Today.AddDays(100))], Today);

        var texas = Only(map, "TX");
        Assert.Equal(LicenceKindConstants.Single, texas.Kind);
        Assert.Equal(StateType, texas.CredentialType);
        Assert.Equal(Today.AddDays(400), texas.ExpiresOn);     // covered until the later of the two
        Assert.Equal(LicenceKindConstants.Compact, Only(map, "GA").Kind);
        Assert.Equal(NursingLicensureCompact.Members.Count, map.Count);
    }

    [Fact]
    public void AValidLicenceBeatsAnExpiredOne_WhicheverComesFirst()
    {
        var expiredSingle = Fact(StateType, "TX", Today.AddDays(-30));
        var validCompact = Fact(CompactType, "FL", Today.AddDays(90));

        foreach (var facts in new[] { new[] { expiredSingle, validCompact }, new[] { validCompact, expiredSingle } })
        {
            var texas = Only(LicenceStateRules.Resolve(facts, Today), "TX");
            Assert.Equal(LicenceStatusConstants.Valid, texas.Status);
            Assert.Equal(LicenceKindConstants.Compact, texas.Kind);
            Assert.Equal(Today.AddDays(90), texas.ExpiresOn);     // the expired one's date does not count towards coverage
        }
    }

    [Fact]
    public void ALicenceThatNeverExpires_MeansNoEndDate()
    {
        var map = LicenceStateRules.Resolve([Fact(StateType, "TX", Today.AddDays(40)), Fact(StateType, "tx", null)], Today);

        Assert.Null(Only(map, "TX").ExpiresOn);
    }

    [Fact]
    public void TheMapIsInStateCodeOrder_AndHasNoDuplicates()
    {
        var map = LicenceStateRules.Resolve([Fact(StateType, "WY"), Fact(StateType, "AL"), Fact(StateType, "WY"), Fact(CompactType, "TX")], Today);

        Assert.Equal(map.Select(x => x.State).OrderBy(x => x, StringComparer.Ordinal).ToArray(), map.Select(x => x.State).ToArray());
        Assert.Equal(map.Count, map.Select(x => x.State).Distinct().Count());
    }

    // ---- jobs and states

    [Theory]
    [InlineData("Austin, TX", "TX")]
    [InlineData("Austin, TX 78701", "TX")]
    [InlineData("Portland, OR", "OR")]
    [InlineData("Remote - US", null)]
    [InlineData("Portland, Oregon", null)]
    [InlineData(null, null)]
    public void AJobsState_IsReadWith55dsHelper_AndAJobWithoutOneIsSkipped(string? location, string? state)
        => Assert.Equal(state, JobLocationState.Parse(location));

    [Fact]
    public void EveryStateTheJobHelperCanReturn_IsAValidLicensedInCode()
    {
        foreach (var code in JobLocationState.Codes)
        {
            var query = new Nullref.HireHub.Services.Core.Features.Candidate.Models.CandidateListQueryModel { LicensedIn = code };
            Assert.Empty(query.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(query)));
        }
    }

    // ---- compact privileges (Chunk 66b)

    private const string PtPrivilege = "PT Compact privilege";

    [Fact]
    public void APtPrivilege_CountsForItsOwnStateOnly_AndIsNeverExpanded()
    {
        var map = LicenceStateRules.Resolve([Fact(PtPrivilege, "OR", Today.AddDays(200))], Today);

        var or = Assert.Single(map);
        Assert.Equal("OR", or.State);
        Assert.Equal(LicenceKindConstants.CompactPrivilege, or.Kind);
        Assert.Equal("PT", or.CompactKey);
        Assert.Equal(LicenceStatusConstants.Valid, or.Status);
        Assert.Equal(Today.AddDays(200), or.ExpiresOn);
        Assert.Null(or.Warning);
        Assert.Equal(["OR"], LicenceStateRules.ValidStates([Fact(PtPrivilege, "OR")], Today));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Nowhere")]
    [InlineData("Compact (NLC)")]
    public void APrivilegeWithNoRecognisableState_GivesNothing_AndDoesNotFallThroughToTheNlc(string? issuingState)
        => Assert.Empty(LicenceStateRules.Resolve([Fact(PtPrivilege, issuingState)], Today));

    [Fact]
    public void APrivilegeForAStateNotOnTheList_StillCounts_WithAWarning()
    {
        var notListed = PhysicalTherapyCompact.PrivilegeStates.Contains("CA") ? "NY" : "CA";

        var entry = Assert.Single(LicenceStateRules.Resolve([Fact(PtPrivilege, notListed)], Today));

        Assert.Equal(LicenceStatusConstants.Valid, entry.Status);
        Assert.Equal(LicenceKindConstants.CompactPrivilege, entry.Kind);
        Assert.Equal($"{notListed} is not on the PT Compact list written 2026-10-29; check the privilege", entry.Warning);
    }

    [Fact]
    public void APrivilegeForAListedState_HasNoWarning_ButOneForAMemberThatIsNotIssuingYet()
    {
        // OT: Alaska is an enacted member that does not accept applications yet; Maryland does.
        var notYet = Assert.Single(LicenceStateRules.Resolve([Fact("OT Compact privilege", "AK")], Today));
        var issuing = Assert.Single(LicenceStateRules.Resolve([Fact("OT Compact privilege", "MD")], Today));

        Assert.NotNull(notYet.Warning);
        Assert.Null(issuing.Warning);
    }

    [Fact]
    public void AnOtPrivilege_DoesNotExpandForPtTypes_AndViceVersa()
    {
        var map = LicenceStateRules.Resolve([Fact("OT Compact privilege", "MD"), Fact(PtPrivilege, "OR")], Today);

        Assert.Equal(2, map.Count);
        Assert.Equal("OT", Only(map, "MD").CompactKey);
        Assert.Equal("PT", Only(map, "OR").CompactKey);
        Assert.DoesNotContain(map, x => x.State is not ("MD" or "OR"));
    }

    [Fact]
    public void AnExpiredPrivilege_IsExpired_AndNeverCounted()
    {
        var facts = new[] { Fact(PtPrivilege, "OR", Today.AddDays(-5)) };

        var entry = Assert.Single(LicenceStateRules.Resolve(facts, Today));

        Assert.Equal(LicenceStatusConstants.Expired, entry.Status);
        Assert.Equal(LicenceKindConstants.CompactPrivilege, entry.Kind);
        Assert.Empty(LicenceStateRules.ValidStates(facts, Today));
    }

    [Fact]
    public void ASingleStateLicence_BeatsAPrivilege_ForTheSameState_AndACompactBeatsAPrivilege()
    {
        var single = Only(LicenceStateRules.Resolve([Fact(PtPrivilege, "OR", Today.AddDays(900)), Fact(StateType, "OR", Today.AddDays(30))], Today), "OR");
        Assert.Equal(LicenceKindConstants.Single, single.Kind);
        Assert.Null(single.CompactKey);

        var compact = Only(LicenceStateRules.Resolve([Fact(PtPrivilege, "TX", Today.AddDays(900)), Fact(CompactType, "TX", Today.AddDays(30))], Today), "TX");
        Assert.Equal(LicenceKindConstants.Compact, compact.Kind);
        Assert.Equal("NLC", compact.CompactKey);
    }

    [Fact]
    public void TheGenericStateLicenceNamingPtOtSlp_StaysSingle_AndABarePtIssuingTextNeverMatches()
    {
        var map = LicenceStateRules.Resolve([Fact(StateType, "OR"), Fact(StateType, "PT")], Today);

        var or = Assert.Single(map);
        Assert.Equal(LicenceKindConstants.Single, or.Kind);
        Assert.Null(or.CompactKey);
    }

    [Fact]
    public void AnNlcLicence_NowCarriesTheNlcKey_AndASingleStateLicenceNone()
    {
        var map = LicenceStateRules.Resolve([Fact(CompactType, "TX"), Fact(StateType, "OR")], Today);

        Assert.Equal("NLC", Only(map, "TX").CompactKey);
        Assert.Null(Only(map, "OR").CompactKey);
    }
}
