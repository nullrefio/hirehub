using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>Chunk 54c: the pure rules of the ending-soon redeployment queue: the look-ahead, the window edges, the 21-day ranking term, the licence term and the staff-facing reasons.</summary>
public class RedeploymentRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 3);
    private static readonly DateOnly End = new(2026, 10, 24);

    private static TenantEntity.Job Job(string? specialty = "ICU", string? location = "Austin, TX", string? shift = "Nights", int? startsAfterEnd = 3, int? weeks = 13)
        => new()
        {
            Title = "ICU RN", Specialty = specialty, Location = location, Shift = shift,
            StartDate = startsAfterEnd == null ? null : End.AddDays(startsAfterEnd.Value).ToDateTime(TimeOnly.MinValue), DurationWeeks = weeks,
        };

    private static RedeployContext Context(TenantEntity.CandidateAvailability? availability = null, IEnumerable<string>? licences = null, bool ownSpecialties = false, CandidateShiftPreferenceConstants? currentShift = null)
        => new(availability ?? RedeploymentRules.EffectiveAvailability(null, "ICU", Today), End, new HashSet<string>(licences ?? [], StringComparer.OrdinalIgnoreCase), ownSpecialties, currentShift);

    private static JobFit? Refined(TenantEntity.Job job, RedeployContext context)
    {
        var fit = JobMatchRules.Evaluate(context.Availability, job, Today);
        Assert.NotNull(fit);
        return RedeploymentRules.Refine(job, fit, context);
    }

    // ---- Chunk 67b: Do Not Return

    private static DoNotReturnHit Hit(DoNotReturnScopeConstants scope, Guid facilityId, Guid? clientId, string facility = "St. Mary's", string? client = "Mercy Health")
        => new(Guid.NewGuid(), scope, facilityId, facility, clientId, client, new DateTime(2026, 9, 12, 0, 0, 0, DateTimeKind.Utc));

    private static RedeployContext WithDoNotReturn(IReadOnlyList<DoNotReturnHit> hits, IReadOnlyDictionary<Guid, Guid>? facilityClient = null)
        => Context() with { DoNotReturn = hits, FacilityClient = facilityClient };

    [Fact]
    public void Refine_AFacilityDoNotReturn_DropsAJobAtThatFacility_AndKeepsOneAtAnother()
    {
        var stMarys = Guid.NewGuid();
        var elsewhere = Guid.NewGuid();
        var context = WithDoNotReturn([Hit(DoNotReturnScopeConstants.Facility, stMarys, Guid.NewGuid())]);
        var barred = Job();
        barred.FacilityId = stMarys;
        var fine = Job();
        fine.FacilityId = elsewhere;

        Assert.Null(Refined(barred, context));
        Assert.NotNull(Refined(fine, context));
    }

    [Fact]
    public void Refine_AClientDoNotReturn_DropsAJobAtAnyFacilityOfTheClient_ThroughTheFacilityClientMap_AndNotAnotherClient()
    {
        var client = Guid.NewGuid();
        var siblingFacility = Guid.NewGuid();
        var otherClientFacility = Guid.NewGuid();
        var context = WithDoNotReturn(
            [Hit(DoNotReturnScopeConstants.Client, Guid.NewGuid(), client)],
            new Dictionary<Guid, Guid> { [siblingFacility] = client, [otherClientFacility] = Guid.NewGuid() });
        var sibling = Job();
        sibling.FacilityId = siblingFacility;
        var other = Job();
        other.FacilityId = otherClientFacility;
        var noFacility = Job();

        Assert.Null(Refined(sibling, context));
        Assert.NotNull(Refined(other, context));
        Assert.NotNull(Refined(noFacility, context));
    }

    [Fact]
    public void DoNotReturnNotes_NameEachHitThatKeptAJobOff_ForStaffOnly()
    {
        var stMarys = Guid.NewGuid();
        var client = Guid.NewGuid();
        var north = Guid.NewGuid();
        var hits = new[]
        {
            Hit(DoNotReturnScopeConstants.Facility, stMarys, client),
            Hit(DoNotReturnScopeConstants.Client, Guid.NewGuid(), client, "Elsewhere", "Mercy Health"),
            Hit(DoNotReturnScopeConstants.Facility, Guid.NewGuid(), Guid.NewGuid(), "Not in play"),
        };
        var atStMarys = Job();
        atStMarys.FacilityId = stMarys;
        var atNorth = Job();
        atNorth.FacilityId = north;

        var notes = RedeploymentRules.DoNotReturnNotes(hits, [atStMarys, atNorth], new Dictionary<Guid, Guid> { [stMarys] = client, [north] = client });

        Assert.Equal(["Not matched at St. Mary's: Do Not Return", "Not matched at any Mercy Health facility: Do Not Return"], notes);
    }

    // ---- the look-ahead

    [Theory]
    [InlineData(1)]
    [InlineData(28)]
    [InlineData(90)]
    public void ValidateDays_AcceptsOneToNinety(int days) => Assert.Equal(days, RedeploymentRules.ValidateDays(days));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(91)]
    public void ValidateDays_RefusesAnythingElse_WithTheCode_InsteadOfClamping(int days)
    {
        var ex = Assert.Throws<CodedUnprocessableException>(() => RedeploymentRules.ValidateDays(days));

        Assert.Equal("invalid_days", ex.Code);
    }

    // ---- the window

    [Fact]
    public void DaysLeft_IsZeroOnTheLastDay()
    {
        Assert.Equal(0, RedeploymentRules.DaysLeft(Today, Today));
        Assert.Equal(21, RedeploymentRules.DaysLeft(End, Today));
        Assert.Equal(-1, RedeploymentRules.DaysLeft(Today.AddDays(-1), Today));
    }

    [Theory]
    [InlineData(0, true)]    // ends today: still working today
    [InlineData(28, true)]   // the last day of a 28-day window
    [InlineData(29, false)]
    [InlineData(-1, false)]  // ended yesterday
    public void IsEndingSoon_CoversTodayThroughTodayPlusDays_BothEdgesIncluded(int endOffset, bool expected)
        => Assert.Equal(expected, RedeploymentRules.IsEndingSoon(Today.AddDays(-30), Today.AddDays(endOffset), null, Today, 28));

    [Theory]
    [InlineData(AssignmentStatusConstants.EndedEarly)]
    [InlineData(AssignmentStatusConstants.Cancelled)]
    public void IsEndingSoon_NeverForAnAssignmentThatEndedEarlyOrWasCancelled(AssignmentStatusConstants stored)
        => Assert.False(RedeploymentRules.IsEndingSoon(Today.AddDays(-30), Today.AddDays(10), stored, Today, 28));

    [Fact]
    public void IsEndingSoon_NotForOneThatHasNotStarted()
        => Assert.False(RedeploymentRules.IsEndingSoon(Today.AddDays(1), Today.AddDays(10), null, Today, 28));

    // ---- the 21-day ranking term

    [Theory]
    [InlineData(null, 0)]
    [InlineData(-3, 0)]
    [InlineData(0, 0)]    // starts the day the assignment ends: no gap to fill, no bonus
    [InlineData(1, 30)]
    [InlineData(3, 28)]
    [InlineData(21, 10)]  // the last day of the window
    [InlineData(22, 0)]
    [InlineData(60, 0)]
    public void StartBonus_IsThirtyForTheDayAfter_OneLessPerDay_AndNothingOutsideOneToTwentyOne(int? daysAfterEnd, int expected)
        => Assert.Equal(expected, RedeploymentRules.StartBonus(daysAfterEnd));

    [Fact]
    public void StartsDaysAfterEnd_IsNullWithoutAStartDate_AndNegativeWhenTheJobStartsFirst()
    {
        Assert.Null(RedeploymentRules.StartsDaysAfterEnd(null, End));
        Assert.Equal(3, RedeploymentRules.StartsDaysAfterEnd(End.AddDays(3).ToDateTime(TimeOnly.MinValue), End));
        Assert.Equal(-2, RedeploymentRules.StartsDaysAfterEnd(End.AddDays(-2).ToDateTime(TimeOnly.MinValue), End));
    }

    [Fact]
    public void Refine_RanksAJobThatStartsSoonAfterTheEndAbove_AnOtherwiseIdenticalJobThatStartsLater()
    {
        var context = Context();
        var soon = Refined(Job(startsAfterEnd: 2), context)!;
        var late = Refined(Job(startsAfterEnd: 40), context)!;

        Assert.Equal(late.Score + 29, soon.Score);   // 40 (specialty) + 29 versus 40
        Assert.Contains("Starts 2 days after the end date", soon.Reasons);
        Assert.DoesNotContain(late.Reasons, x => x.StartsWith("Starts"));
    }

    [Fact]
    public void Refine_SaysTheDayAfterInPlainWords()
        => Assert.Contains("Starts the day after the end date", Refined(Job(startsAfterEnd: 1), Context())!.Reasons);

    // ---- licence

    [Fact]
    public void Refine_AddsTheLicenceBonusAndReason_ForAStateTheWalletHasALicenceFor()
    {
        var withLicence = Refined(Job(location: "Austin, TX", startsAfterEnd: null), Context(licences: ["TX"]))!;
        var without = Refined(Job(location: "Austin, TX", startsAfterEnd: null), Context())!;

        Assert.Equal(without.Score + 20, withLicence.Score);
        Assert.Contains("TX licence", withLicence.Reasons);
        Assert.DoesNotContain("TX licence", without.Reasons);
    }

    [Fact]
    public void Refine_NeverDropsAJobForALicenceTheyLack()
        => Assert.NotNull(Refined(Job(location: "Boise, ID"), Context(licences: ["TX"])));

    private static LicenceStateModel Mapped(string state, LicenceKindConstants kind, LicenceStatusConstants status, DateOnly? expiresOn)
        => new() { State = state, Kind = kind, Status = status, ExpiresOn = expiresOn, CredentialType = "State licence" };

    [Fact]
    public void LicenceStates_KeepsOnlyValidStatesCoveredThroughTheLastDay_CompactStatesIncluded()
    {
        var states = RedeploymentRules.LicenceStates(
        [
            Mapped("TX", LicenceKindConstants.Single, LicenceStatusConstants.Valid, null),
            Mapped("OR", LicenceKindConstants.Single, LicenceStatusConstants.Valid, End),
            Mapped("CA", LicenceKindConstants.Single, LicenceStatusConstants.Valid, End.AddDays(-1)),     // lapses the day before the last day
            Mapped("WA", LicenceKindConstants.Single, LicenceStatusConstants.Expired, End.AddDays(-60)),            // already expired
            Mapped("FL", LicenceKindConstants.Compact, LicenceStatusConstants.Valid, End.AddDays(90)),
        ], End);

        Assert.Equal(new[] {"FL", "OR", "TX"}, states.OrderBy(x => x).ToArray());
    }


    // ---- availability and the other reasons

    [Fact]
    public void EffectiveAvailability_WithNoneOnFile_UsesTheCurrentJobsSpecialty_AndNothingElse()
    {
        var effective = RedeploymentRules.EffectiveAvailability(null, "  ICU ", Today);

        Assert.Equal(new[] {"ICU"}, effective.Specialties.ToArray());
        Assert.Empty(effective.Windows);
        Assert.Empty(effective.PreferredStates);
        Assert.Null(effective.Shift);
    }

    [Fact]
    public void EffectiveAvailability_DropsWindowsThatAreOver_SoOldDatesNeverHideEveryJob()
    {
        var stored = new TenantEntity.CandidateAvailability
        {
            Specialties = ["Telemetry"],
            Windows = [new TenantEntity.AvailabilityWindow { From = Today.AddDays(-90), To = Today.AddDays(-1) }, new TenantEntity.AvailabilityWindow { From = Today, To = Today.AddDays(60) }],
        };

        var effective = RedeploymentRules.EffectiveAvailability(stored, "ICU", Today);

        Assert.Equal(new[] {"Telemetry"}, effective.Specialties.ToArray());   // their own specialty wins over the job's
        Assert.Single(effective.Windows);
        Assert.Equal(Today, effective.Windows[0].From);
    }

    [Fact]
    public void Refine_WritesReasonsForStaff_AndSaysWhenTheSpecialtyIsTakenFromTheCurrentJob()
    {
        var fromJob = Refined(Job(), Context())!;
        Assert.Equal("ICU, same as the current job", fromJob.Reasons[0]);

        var own = Context(new TenantEntity.CandidateAvailability { Specialties = ["ICU"] }, ownSpecialties: true);
        Assert.Equal("ICU", Refined(Job(), own)!.Reasons[0]);
    }

    [Fact]
    public void Refine_ShiftIsAReasonWhenItMatchesWhatTheyWantOrWhatTheyWorkNow()
    {
        var wants = Context(new TenantEntity.CandidateAvailability { Specialties = ["ICU"], Shift = CandidateShiftPreferenceConstants.Night }, ownSpecialties: true);
        Assert.Contains("Nights", Refined(Job(), wants)!.Reasons);

        var worksNow = Context(currentShift: CandidateShiftPreferenceConstants.Night);
        var asNow = Refined(Job(), worksNow)!;
        Assert.Contains("Nights, as now", asNow.Reasons);
        Assert.Equal(Refined(Job(), Context())!.Score + 10, asNow.Score);

        Assert.DoesNotContain(Refined(Job(shift: "Days"), worksNow)!.Reasons, x => x.StartsWith("Nights") || x.StartsWith("Days"));
    }

    [Fact]
    public void TheBaseRules_StillDropAJobOutsideTheirPreferredStates()
    {
        var onlyTexas = new TenantEntity.CandidateAvailability { Specialties = ["ICU"], PreferredStates = ["TX"] };

        Assert.Null(JobMatchRules.Evaluate(onlyTexas, Job(location: "Portland, OR"), Today));
    }

    [Fact]
    public void Refine_AJobWithNoReasonAtAll_IsNotListed()
    {
        // No specialty on the job, no state, no start date, no shift: nothing to say about it.
        var bare = new TenantEntity.Job { Title = "Float", DurationWeeks = null };
        var context = Context();

        Assert.Null(RedeploymentRules.Refine(bare, new JobFit(0, []), context));
    }

    [Fact]
    public void Refine_ReasonsAreAboutWorkAndCredentialsOnly()
    {
        var reasons = Refined(Job(), Context(licences: ["TX"], currentShift: CandidateShiftPreferenceConstants.Night))!.Reasons;

        Assert.NotEmpty(reasons);
        Assert.All(reasons, reason => Assert.Matches(@"^(ICU(, same as the current job)?|[A-Z]{2} licence|Nights(, as now)?|Days|Starts .+ after the end date)$", reason));
    }
}
