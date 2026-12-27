using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 70: the pure rules of the personnel-file completeness report (employment-type mapping, month parsing, the worked-days window, "held on every worked day", small-N), without a database.</summary>
public class FileCompletenessRulesTests
{
    private static readonly DateOnly Sep1 = new(2026, 9, 1);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);
    private static readonly DateOnly Today = new(2026, 10, 15);
    private static readonly Guid Bls = Guid.NewGuid();
    private static readonly Guid Competency = Guid.NewGuid();
    private static readonly Guid Background = Guid.NewGuid();

    private static FileCredential Held(DateOnly? expires = null, DateOnly? uploaded = null, CandidateCredentialStatusConstants status = CandidateCredentialStatusConstants.Verified, DateOnly? reviewed = null)
        => new(status, expires, uploaded ?? new DateOnly(2026, 6, 1), reviewed ?? uploaded ?? new DateOnly(2026, 6, 1));

    private static readonly IReadOnlyDictionary<CredentialTypeRoleConstants, IReadOnlyList<FileRoleType>> Roles = new Dictionary<CredentialTypeRoleConstants, IReadOnlyList<FileRoleType>>
    {
        [CredentialTypeRoleConstants.Competency] = [new FileRoleType(Competency, "Skills checklist / competency")],
        [CredentialTypeRoleConstants.BackgroundCheck] = [new FileRoleType(Background, "Background check")],
    };

    private static List<FileGapModel> Judge(
        IEnumerable<FileRequiredItem> required, Dictionary<Guid, List<FileCredential>> wallet, (DateOnly From, DateOnly To)? window = null, IReadOnlyDictionary<CredentialTypeRoleConstants, IReadOnlyList<FileRoleType>>? roles = null)
        => FileCompletenessRules.JudgeFile(window ?? (Sep1, Sep30), required, roles ?? Roles, typeId => wallet.TryGetValue(typeId, out var found) ? found : []);

    private static FileRequiredItem BlsRequired(DateOnly? createdOn = null) => new(Bls, "BLS", createdOn ?? new DateOnly(2026, 1, 1));

    private static Dictionary<Guid, List<FileCredential>> CompleteWallet() => new()
    {
        [Bls] = [Held(new DateOnly(2027, 1, 1))],
        [Competency] = [Held(new DateOnly(2027, 1, 1))],
        [Background] = [Held()],
    };

    // ---------- employment type

    [Theory]
    [InlineData("Per diem", FileCompletenessAssignmentTypeConstants.PerDiem)]
    [InlineData("per-diem", FileCompletenessAssignmentTypeConstants.PerDiem)]
    [InlineData("PRN", FileCompletenessAssignmentTypeConstants.PerDiem)]
    [InlineData("Per diem contract", FileCompletenessAssignmentTypeConstants.PerDiem)]
    [InlineData("Travel Contract", FileCompletenessAssignmentTypeConstants.Travel)]
    [InlineData("Locum Tenens", FileCompletenessAssignmentTypeConstants.Travel)]
    [InlineData("Contract", FileCompletenessAssignmentTypeConstants.Travel)]
    [InlineData("13-week", FileCompletenessAssignmentTypeConstants.Travel)]
    [InlineData("8 weeks", FileCompletenessAssignmentTypeConstants.Travel)]
    [InlineData("Permanent", FileCompletenessAssignmentTypeConstants.Unclassified)]
    [InlineData("Full-time", FileCompletenessAssignmentTypeConstants.Unclassified)]
    [InlineData("Part-time", FileCompletenessAssignmentTypeConstants.Unclassified)]
    [InlineData("  ", FileCompletenessAssignmentTypeConstants.Unclassified)]
    [InlineData(null, FileCompletenessAssignmentTypeConstants.Unclassified)]
    public void AssignmentTypeOf_ReadsTheFreeText(string? text, FileCompletenessAssignmentTypeConstants expected)
        => Assert.Equal(expected, FileCompletenessRules.AssignmentTypeOf(text));

    [Fact]
    public void MeasureIds_AreHcss6ForPerDiem_Hcss7ForTravel_AndNoneForUnclassified()
    {
        Assert.Equal("HCSS-6", FileCompletenessRules.MeasureId(FileCompletenessAssignmentTypeConstants.PerDiem));
        Assert.Equal("HCSS-7", FileCompletenessRules.MeasureId(FileCompletenessAssignmentTypeConstants.Travel));
        Assert.Null(FileCompletenessRules.MeasureId(FileCompletenessAssignmentTypeConstants.Unclassified));
    }

    // ---------- month

    [Fact]
    public void ParseMonth_BlankIsTheLastCompleteMonth()
    {
        Assert.Equal(new DateOnly(2026, 9, 1), FileCompletenessRules.ParseMonth(null, Today, out var error));
        Assert.Null(error);
        Assert.Equal(new DateOnly(2026, 9, 1), FileCompletenessRules.ParseMonth("  ", Today, out _));
        Assert.Equal(new DateOnly(2025, 12, 1), FileCompletenessRules.ParseMonth("", new DateOnly(2026, 1, 3), out _));
    }

    [Fact]
    public void ParseMonth_AcceptsThisAndEarlierMonths()
    {
        Assert.Equal(new DateOnly(2026, 10, 1), FileCompletenessRules.ParseMonth("2026-10", Today, out var thisMonth));
        Assert.Null(thisMonth);
        Assert.Equal(new DateOnly(2025, 3, 1), FileCompletenessRules.ParseMonth(" 2025-03 ", Today, out var earlier));
        Assert.Null(earlier);
    }

    [Theory]
    [InlineData("2026-11")]
    [InlineData("2027-01")]
    [InlineData("2026-13")]
    [InlineData("2026-00")]
    [InlineData("September")]
    [InlineData("2026-09-15")]
    [InlineData("1999-12")]
    public void ParseMonth_RefusesFutureBadAndAncientMonths(string text)
    {
        FileCompletenessRules.ParseMonth(text, Today, out var error);

        Assert.False(string.IsNullOrEmpty(error));
    }

    // ---------- window

    [Fact]
    public void Window_ClipsToTheMonthAndToToday()
    {
        Assert.Equal((Sep1, Sep30), FileCompletenessRules.Window(new DateOnly(2026, 6, 1), new DateOnly(2026, 12, 31), Sep1, Today));
        Assert.Equal((new DateOnly(2026, 9, 12), Sep30), FileCompletenessRules.Window(new DateOnly(2026, 9, 12), new DateOnly(2026, 12, 31), Sep1, Today));
        Assert.Equal((Sep1, new DateOnly(2026, 9, 10)), FileCompletenessRules.Window(new DateOnly(2026, 6, 1), new DateOnly(2026, 9, 10), Sep1, Today));
        // The current month counts only the days up to today.
        Assert.Equal((new DateOnly(2026, 10, 1), Today), FileCompletenessRules.Window(new DateOnly(2026, 6, 1), new DateOnly(2026, 12, 31), new DateOnly(2026, 10, 1), Today));
    }

    [Fact]
    public void Window_IsNullWhenNoDayWasWorkedInTheMonth()
    {
        Assert.Null(FileCompletenessRules.Window(new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31), Sep1, Today));
        Assert.Null(FileCompletenessRules.Window(new DateOnly(2026, 6, 1), new DateOnly(2026, 8, 31), Sep1, Today));
        Assert.Null(FileCompletenessRules.Window(new DateOnly(2026, 10, 20), new DateOnly(2026, 12, 31), new DateOnly(2026, 10, 1), Today));
        // One worked day is enough: a placement that ended on the 1st (an assignment ended early keeps its last day worked).
        Assert.Equal((Sep1, Sep1), FileCompletenessRules.Window(new DateOnly(2026, 6, 1), Sep1, Sep1, Today));
    }

    // ---------- held on every worked day

    [Fact]
    public void ACredentialThatExpiresMidMonth_LapsedDuringTheMonth_AndOneThatExpiresOnTheLastWorkedDayIsFine()
    {
        var lapsed = FileCompletenessRules.Judge([Held(new DateOnly(2026, 9, 15))], Sep1, Sep30);
        Assert.Equal(FileGapConstants.LapsedDuringMonth, lapsed.Gap);
        Assert.Equal(new DateOnly(2026, 9, 15), lapsed.ExpiresOn);

        Assert.Null(FileCompletenessRules.JudgeItem([Held(Sep30)], Sep1, Sep30));
        Assert.Equal(FileGapConstants.LapsedDuringMonth, FileCompletenessRules.JudgeItem([Held(Sep30.AddDays(-1))], Sep1, Sep30));
    }

    [Fact]
    public void ACredentialAlreadyExpiredWhenTheMonthStarted_IsExpired()
    {
        var verdict = FileCompletenessRules.Judge([Held(new DateOnly(2026, 8, 31))], Sep1, Sep30);

        Assert.Equal(FileGapConstants.Expired, verdict.Gap);
        Assert.Equal(new DateOnly(2026, 8, 31), verdict.ExpiresOn);
    }

    [Fact]
    public void ACredentialWithoutAnExpiry_IsHeldForever_AndNoCredentialIsMissing()
    {
        Assert.Null(FileCompletenessRules.JudgeItem([Held()], Sep1, Sep30));
        Assert.Equal(FileGapConstants.Missing, FileCompletenessRules.JudgeItem([], Sep1, Sep30));
    }

    [Fact]
    public void ACredentialUploadedAfterTheWindowStarted_CountsAsMissing_ButOneUploadedOnTheFirstDayCounts()
    {
        Assert.Equal(FileGapConstants.Missing, FileCompletenessRules.JudgeItem([Held(uploaded: new DateOnly(2026, 9, 2))], Sep1, Sep30));
        Assert.Null(FileCompletenessRules.JudgeItem([Held(uploaded: Sep1)], Sep1, Sep30));
    }

    [Fact]
    public void ACredentialVerifiedAfterTheWindowStarted_IsNotVerifiedInTime_ButOneVerifiedOnTheFirstDayIsFine()
    {
        Assert.Equal(FileGapConstants.Unverified, FileCompletenessRules.JudgeItem([Held(uploaded: new DateOnly(2026, 8, 20), reviewed: new DateOnly(2026, 9, 8))], Sep1, Sep30));
        Assert.Null(FileCompletenessRules.JudgeItem([Held(uploaded: new DateOnly(2026, 8, 20), reviewed: Sep1)], Sep1, Sep30));
        Assert.Equal(FileGapConstants.Unverified, FileCompletenessRules.JudgeItem([Held(status: CandidateCredentialStatusConstants.Submitted)], Sep1, Sep30));
    }

    [Fact]
    public void ARejectedCredential_IsIgnored_AndAValidOneBesideIt_Counts()
    {
        Assert.Equal(FileGapConstants.Missing, FileCompletenessRules.JudgeItem([Held(status: CandidateCredentialStatusConstants.Rejected)], Sep1, Sep30));
        Assert.Null(FileCompletenessRules.JudgeItem([Held(status: CandidateCredentialStatusConstants.Rejected), Held()], Sep1, Sep30));
    }

    [Fact]
    public void GapOf_MapsEveryReadinessReason()
    {
        Assert.Equal(FileGapConstants.Missing, FileCompletenessRules.GapOf(CredentialReadinessReasonConstants.Missing));
        Assert.Equal(FileGapConstants.Expired, FileCompletenessRules.GapOf(CredentialReadinessReasonConstants.Expired));
        Assert.Equal(FileGapConstants.Unverified, FileCompletenessRules.GapOf(CredentialReadinessReasonConstants.Unverified));
        Assert.Equal(FileGapConstants.LapsedDuringMonth, FileCompletenessRules.GapOf(CredentialReadinessReasonConstants.ExpiresBeforeEnd));
    }

    // ---------- a whole file

    [Fact]
    public void AFileWithEveryComponentHeldAllMonth_IsComplete()
        => Assert.Empty(Judge([BlsRequired()], CompleteWallet()));

    [Fact]
    public void EachMissingComponent_IsListedWithItsReason_InWords()
    {
        var wallet = CompleteWallet();
        wallet.Remove(Background);
        wallet[Bls] = [Held(new DateOnly(2026, 9, 20))];

        var gaps = Judge([BlsRequired()], wallet);

        Assert.Equal(2, gaps.Count);
        var bls = Assert.Single(gaps, x => x.Component == FileComponentConstants.JobCredentials);
        Assert.Equal((Bls, "BLS", FileGapConstants.LapsedDuringMonth, (DateOnly?)new DateOnly(2026, 9, 20)), (bls.CredentialTypeId, bls.Name, bls.Gap, bls.ExpiresOn));
        var check = Assert.Single(gaps, x => x.Component == FileComponentConstants.BackgroundCheck);
        Assert.Equal((Background, "Background check", FileGapConstants.Missing), (check.CredentialTypeId, check.Name, check.Gap));
        Assert.Equal(["BLS (lapsed during the month)", "Background check (missing)"], gaps.Select(FileCompletenessRules.Describe).ToList());
    }

    [Fact]
    public void AJobWithNoRequiredCredentials_CannotBeJudgedComplete()
    {
        var gaps = Judge([], CompleteWallet());

        var gap = Assert.Single(gaps);
        Assert.Equal((FileComponentConstants.JobCredentials, FileGapConstants.NoRequirementsSet), (gap.Component, gap.Gap));
    }

    [Fact]
    public void ARoleWithNoCredentialType_IsNoTypeConfigured_NotMissing()
    {
        var roles = new Dictionary<CredentialTypeRoleConstants, IReadOnlyList<FileRoleType>> { [CredentialTypeRoleConstants.Competency] = [new FileRoleType(Competency, "Skills checklist / competency")] };

        var gaps = Judge([BlsRequired()], CompleteWallet(), roles: roles);

        var gap = Assert.Single(gaps);
        Assert.Equal((FileComponentConstants.BackgroundCheck, FileGapConstants.NoTypeConfigured, "Background check"), (gap.Component, gap.Gap, gap.Name));
        Assert.Null(gap.CredentialTypeId);
    }

    [Fact]
    public void TwoBackgroundCheckTypes_OneValid_IsComplete_AndNeitherValid_NamesTheComponent()
    {
        var state = Guid.NewGuid();
        var roles = new Dictionary<CredentialTypeRoleConstants, IReadOnlyList<FileRoleType>>
        {
            [CredentialTypeRoleConstants.Competency] = [new FileRoleType(Competency, "Skills checklist / competency")],
            [CredentialTypeRoleConstants.BackgroundCheck] = [new FileRoleType(Background, "Federal background check"), new FileRoleType(state, "State background check")],
        };
        var wallet = CompleteWallet();
        wallet.Remove(Background);
        wallet[state] = [Held()];

        Assert.Empty(Judge([BlsRequired()], wallet, roles: roles));

        wallet.Remove(state);
        var gap = Assert.Single(Judge([BlsRequired()], wallet, roles: roles));
        Assert.Equal(("Background check", (Guid?)null, FileGapConstants.Missing), (gap.Name, gap.CredentialTypeId, gap.Gap));
    }

    [Fact]
    public void ARequirementAddedMidMonth_AppliesFromItsDayOnly()
    {
        // The client added BLS on the 15th. The candidate's BLS was uploaded and verified on the 10th and is held from the 15th: complete.
        var wallet = CompleteWallet();
        wallet[Bls] = [Held(new DateOnly(2027, 1, 1), uploaded: new DateOnly(2026, 9, 10))];
        Assert.Empty(Judge([BlsRequired(new DateOnly(2026, 9, 15))], wallet));

        // Held from the 20th only: it was missing on the 15th, the day the requirement began to apply.
        wallet[Bls] = [Held(new DateOnly(2027, 1, 1), uploaded: new DateOnly(2026, 9, 20))];
        Assert.Equal(FileGapConstants.Missing, Assert.Single(Judge([BlsRequired(new DateOnly(2026, 9, 15))], wallet)).Gap);

        // A BLS that expires on the 12th lapsed before the requirement existed: it does not count against the file.
        wallet[Bls] = [Held(new DateOnly(2026, 9, 12), uploaded: new DateOnly(2026, 6, 1))];
        Assert.Equal(FileGapConstants.Expired, Assert.Single(Judge([BlsRequired(new DateOnly(2026, 9, 15))], wallet)).Gap);
    }

    [Fact]
    public void ARequirementAddedAfterTheMonth_IsNotApplied()
    {
        var wallet = CompleteWallet();
        wallet.Remove(Bls);

        var gaps = Judge([BlsRequired(), new FileRequiredItem(Guid.NewGuid(), "Fit test", new DateOnly(2026, 10, 2))], new Dictionary<Guid, List<FileCredential>>(wallet) { [Bls] = [Held()] });

        Assert.Empty(gaps);
    }

    [Fact]
    public void OnlyARequirementAddedAfterTheMonth_LeavesNoRequirements()
    {
        var gap = Assert.Single(Judge([new FileRequiredItem(Bls, "BLS", new DateOnly(2026, 10, 2))], CompleteWallet()));

        Assert.Equal(FileGapConstants.NoRequirementsSet, gap.Gap);
    }

    [Fact]
    public void AShortPlacement_IsJudgedOnItsOwnDaysOnly()
    {
        // Works the 5th to the 10th; BLS expires the 12th: held on every worked day.
        var wallet = CompleteWallet();
        wallet[Bls] = [Held(new DateOnly(2026, 9, 12))];

        Assert.Empty(Judge([BlsRequired()], wallet, window: (new DateOnly(2026, 9, 5), new DateOnly(2026, 9, 10))));
        Assert.Equal(FileGapConstants.LapsedDuringMonth, Assert.Single(Judge([BlsRequired()], wallet)).Gap);
    }

    // ---------- summary

    private static List<FilePlacement> Placements(DateOnly month, FileCompletenessAssignmentTypeConstants type, int complete, int incomplete)
        => Enumerable.Repeat(new FilePlacement(month, type, true), complete).Concat(Enumerable.Repeat(new FilePlacement(month, type, false), incomplete)).ToList();

    [Fact]
    public void Summarise_IsTwelveMonthsOldestFirst_PerDiemThenTravel_AndTheCurrentMonthIsNotComplete()
    {
        var months = FileCompletenessRules.Summarise([], new DateOnly(2026, 10, 1), Today, showMeasureIds: false);

        Assert.Equal(12, months.Count);
        Assert.Equal(new DateOnly(2025, 11, 1), months[0].Month);
        Assert.Equal(new DateOnly(2026, 10, 1), months[^1].Month);
        Assert.All(months.Take(11), x => Assert.True(x.IsMonthComplete));
        Assert.False(months[^1].IsMonthComplete);
        Assert.All(months, x => Assert.Equal([FileCompletenessAssignmentTypeConstants.PerDiem, FileCompletenessAssignmentTypeConstants.Travel], x.Strata.Select(y => y.AssignmentType)));
    }

    [Fact]
    public void Summarise_AStratumOfFiveShowsItsRate_OneOfFourShowsOnlyItsCount()
    {
        var placements = Placements(Sep1, FileCompletenessAssignmentTypeConstants.Travel, 41, 6)
            .Concat(Placements(Sep1, FileCompletenessAssignmentTypeConstants.PerDiem, 4, 0))
            .ToList();

        var september = FileCompletenessRules.Summarise(placements, Sep1, Today, false)[^1];

        var travel = september.Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.Travel);
        Assert.Equal((47, 41, 0.8723m, false), (travel.Denominator, travel.Numerator, travel.Rate, travel.IsSuppressed));
        var perDiem = september.Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.PerDiem);
        Assert.Equal((4, null, null, true), (perDiem.Denominator, perDiem.Numerator, perDiem.Rate, perDiem.IsSuppressed));
    }

    [Fact]
    public void Summarise_ExactlyFivePlacements_IsShown_AndNoPlacementsIsNotSuppressed()
    {
        var september = FileCompletenessRules.Summarise(Placements(Sep1, FileCompletenessAssignmentTypeConstants.PerDiem, 5, 0), Sep1, Today, false)[^1];

        var perDiem = september.Strata[0];
        Assert.Equal((5, 5, 1m, false), (perDiem.Denominator, perDiem.Numerator, perDiem.Rate, perDiem.IsSuppressed));
        var travel = september.Strata[1];
        Assert.Equal((0, null, null, false), (travel.Denominator, travel.Numerator, travel.Rate, travel.IsSuppressed));
    }

    [Fact]
    public void Summarise_MeasureIdsAndLabels_FollowTheSwitch()
    {
        var off = FileCompletenessRules.Summarise([], Sep1, Today, false)[^1].Strata;
        var on = FileCompletenessRules.Summarise([], Sep1, Today, true)[^1].Strata;

        Assert.Equal(["Per diem", "Travel"], off.Select(x => x.Label));
        Assert.All(off, x => Assert.Null(x.MeasureId));
        Assert.Equal(["HCSS-6", "HCSS-7"], on.Select(x => x.MeasureId));
    }

    [Fact]
    public void Unclassified_CountsPlacements_AndListsTheTextsMostCommonFirst()
    {
        var model = FileCompletenessRules.Unclassified(["Permanent", "permanent", "Full-time", null, "Permanent", " "]);

        Assert.Equal(6, model.Count);
        Assert.Equal(["Permanent (3)", "Not set (2)", "Full-time (1)"], model.EmploymentTypes);
        Assert.Equal((0, 0), (FileCompletenessRules.Unclassified([]).Count, FileCompletenessRules.Unclassified([]).EmploymentTypes.Count));
    }
}
