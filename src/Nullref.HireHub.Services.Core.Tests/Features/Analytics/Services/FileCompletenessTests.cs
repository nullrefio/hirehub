using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 70: <c>GetFileCompleteness</c> end to end on the in-memory database. The clock is fixed at 2026-10-15, so the default month is September 2026 (30 days) and every date below is relative to it. Every credential is stamped as uploaded on
/// 2026-01-15 (the in-memory insert stamps the wall clock, which the "held on every worked day" rule would read as "uploaded after the month") unless a test says otherwise. The two role credential types (competency, background check) come from the tenant
/// seed like in a real tenant.
/// </summary>
public class FileCompletenessTests : CredentialReadinessTestBase
{
    private static readonly DateTime Clock = new(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Sep1 = new(2026, 9, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);
    private static readonly DateOnly LongAgo = new(2026, 1, 15);

    private sealed class ClockedAnalytics(IServiceConfiguration configuration, Nullref.HireHub.Services.Core.Features.Authorization.Services.IJobAuthorizationService auth) : AnalyticsService(configuration, auth)
    {
        protected override DateTime NowUtc() => new(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
    }

    private AnalyticsService Analytics() => GetService<ClockedAnalytics>(GetJobAuthorizationService());

    private Task<FileCompletenessReportModel> Report(string month = "2026-09") => Analytics().GetFileCompleteness(month);

    private Guid RoleType(CredentialTypeRoleConstants role)
    {
        using var context = OpenTenantContext();
        return context.CredentialType.Where(x => x.Role == role).OrderBy(x => x.SortOrder).Select(x => x.Id).First();
    }

    private static void Stamp(object entity, DateTime createdAt) => entity.GetType().GetProperty("CreatedTimestamp")!.SetValue(entity, createdAt);

    private static DateTime At(DateOnly day) => day.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);

    /// <summary>A credential in the wallet of <paramref name="email"/>, uploaded on <paramref name="uploaded"/> and (when verified) reviewed on <paramref name="reviewed"/> (default: the upload day).</summary>
    private void Hold(string email, Guid typeId, DateOnly? expires = null, DateOnly? uploaded = null, DateOnly? reviewed = null, CandidateCredentialStatusConstants status = CandidateCredentialStatusConstants.Verified)
    {
        var id = Give(email, typeId, status, expires);
        using var context = OpenTenantContext();
        var credential = context.CandidateCredential.Single(x => x.Id == id);
        Stamp(credential, At(uploaded ?? LongAgo));
        credential.ReviewedAt = status == CandidateCredentialStatusConstants.Submitted ? null : At(reviewed ?? uploaded ?? LongAgo);
        context.SaveChanges();
    }

    private void StampRequirement(Guid jobId, Guid typeId, DateOnly createdOn)
    {
        using var context = OpenTenantContext();
        var row = context.JobCredentialRequirement.Single(x => x.JobId == jobId && x.CredentialTypeId == typeId);
        Stamp(row, At(createdOn));
        context.SaveChanges();
    }

    private sealed record Placed(Guid JobId, Guid TicketId, Guid CandidateId, string Email, Guid AssignmentId);

    /// <summary>One placement: a candidate with its own email, a job of the given employment type requiring BLS (the requirement row dated January), a ticket and an assignment. With <paramref name="complete"/> the candidate holds BLS, a competency record
    /// and a background check, all verified, none expiring.</summary>
    private Placed Place(World world, Guid bls, string employmentType = "Travel Contract", bool complete = true, DateOnly? start = null, DateOnly? end = null, string first = "Grace", string last = "Hopper",
        bool confidential = false, AssignmentStatusConstants? status = null, string? email = "default")
    {
        email = email == "default" ? $"{Guid.NewGuid():N}@candidate.test" : email;
        var jobId = SeedJob(world, confidential, $"{employmentType} RN");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == jobId).EmploymentType = employmentType;
            context.SaveChanges();
        }

        var candidateId = SeedCandidate(first, last);
        SetEmail(candidateId, email);
        Require(jobId, bls);
        StampRequirement(jobId, bls, LongAgo);
        var ticketId = SeedTicket(world, jobId: jobId, candidateId: candidateId);
        var assignmentId = SeedAssignment(ticketId, start ?? new DateOnly(2026, 8, 1), end ?? Dec31, status);
        if (complete && email != null)
        {
            Hold(email, bls);
            Hold(email, RoleType(CredentialTypeRoleConstants.Competency));
            Hold(email, RoleType(CredentialTypeRoleConstants.BackgroundCheck));
        }

        return new Placed(jobId, ticketId, candidateId, email ?? string.Empty, assignmentId);
    }

    private static FileCompletenessStratumModel Travel(FileCompletenessReportModel report) => report.Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.Travel);

    private static FileCompletenessStratumModel PerDiem(FileCompletenessReportModel report) => report.Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.PerDiem);

    [Fact]
    public async Task DenominatorCountsPlacementsNotPeople_AndTheNumeratorOnlyCompleteFiles()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        var placed = Enumerable.Range(0, 6).Select(i => Place(world, bls, first: $"Nurse{i}")).ToList();
        // The same person on a second assignment counts again; one placement with no background check is the only incomplete file.
        var second = SeedJob(world, title: "Second job");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == second).EmploymentType = "Travel";
            context.SaveChanges();
        }

        Require(second, bls);
        StampRequirement(second, bls, LongAgo);
        SeedAssignment(SeedTicket(world, jobId: second, candidateId: placed[0].CandidateId), new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 20));
        var missing = Place(world, bls, complete: false, first: "Gap");
        Hold(missing.Email, bls);
        Hold(missing.Email, RoleType(CredentialTypeRoleConstants.Competency));

        var report = await Report();

        var travel = Travel(report);
        Assert.Equal((8, 7, false), (travel.Denominator, travel.Numerator, travel.IsSuppressed));
        Assert.Equal(0.875m, travel.Rate);
        Assert.Equal(0, PerDiem(report).Denominator);
        Assert.Equal(new DateOnly(2026, 9, 1), report.Month);
        Assert.True(report.IsMonthComplete);
    }

    [Fact]
    public async Task ACancelledAssignment_AndOneWithNoDayInTheMonth_AreNotCounted()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, first: $"Nurse{i}");
        Place(world, bls, status: AssignmentStatusConstants.Cancelled);
        Place(world, bls, start: new DateOnly(2026, 10, 1));
        Place(world, bls, end: new DateOnly(2026, 8, 31));

        var travel = Travel(await Report());

        Assert.Equal((5, 5), (travel.Denominator, travel.Numerator));
    }

    [Fact]
    public async Task AnAssignmentEndedEarly_IsCounted_OnItsLastDayWorked()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 4))
            Place(world, bls, first: $"Nurse{i}");
        Place(world, bls, end: new DateOnly(2026, 9, 1), status: AssignmentStatusConstants.EndedEarly);

        Assert.Equal(5, Travel(await Report()).Denominator);
    }

    [Fact]
    public async Task UnclassifiedEmploymentTypes_AreInNeitherMeasure_AndAreListedWithTheirTexts()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, "Per diem", first: $"Nurse{i}");
        Place(world, bls, "Permanent");
        Place(world, bls, "Permanent");
        Place(world, bls, "Full-time");

        var report = await Report();

        Assert.Equal(5, PerDiem(report).Denominator);
        Assert.Equal(0, Travel(report).Denominator);
        Assert.Equal(3, report.Unclassified.Count);
        Assert.Equal(["Permanent (2)", "Full-time (1)"], report.Unclassified.EmploymentTypes);
        Assert.DoesNotContain(report.IncompleteFiles, x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.Unclassified);
    }

    [Fact]
    public async Task AStratumUnderFivePlacements_ShowsOnlyItsCount()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 4))
            Place(world, bls, first: $"Nurse{i}");

        var travel = Travel(await Report());

        Assert.Equal((4, null, null, true), (travel.Denominator, travel.Numerator, travel.Rate, travel.IsSuppressed));
    }

    [Fact]
    public async Task AConfidentialJobIsLeftOut_ForACallerWhoCannotSeeIt_AndSaysSo()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, first: $"Nurse{i}");
        Place(world, bls, confidential: true, first: "Secret");

        var all = await Report();
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var narrowed = await Report();

        Assert.Equal((6, false), (Travel(all).Denominator, all.ExcludesConfidential));
        Assert.Equal((5, true), (Travel(narrowed).Denominator, narrowed.ExcludesConfidential));
    }

    [Fact]
    public async Task TheIncompleteFiles_AreOnlyReturnedWithViewCandidates_AndEachGapIsInWords()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, first: $"Nurse{i}");
        var incomplete = Place(world, bls, complete: false, first: "Ada", last: "Gap");
        Hold(incomplete.Email, bls, expires: new DateOnly(2026, 9, 20));
        Hold(incomplete.Email, RoleType(CredentialTypeRoleConstants.Competency));

        var withFiles = await Report();
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var withoutFiles = await Report();

        Assert.True(withFiles.CanViewFiles);
        var file = Assert.Single(withFiles.IncompleteFiles);
        Assert.Equal(("Ada Gap", incomplete.TicketId, incomplete.AssignmentId, FileCompletenessAssignmentTypeConstants.Travel), (file.CandidateName, file.TicketId, file.AssignmentId, file.AssignmentType));
        Assert.Equal(["BLS (lapsed during the month)", "Background check (missing)"], file.Gaps.Select(x => $"{x.Name} ({FileCompletenessRules.GapText(x.Gap)})").ToList());
        Assert.Equal(new DateOnly(2026, 9, 20), file.Gaps[0].ExpiresOn);
        Assert.False(withoutFiles.CanViewFiles);
        Assert.Empty(withoutFiles.IncompleteFiles);
        Assert.Equal(Travel(withFiles).Denominator, Travel(withoutFiles).Denominator);
    }

    [Fact]
    public async Task MeasureIds_AppearOnlyWhenTheCompanyTurnsThemOn()
    {
        SignInAsAdmin();
        using (var context = OpenTenantContext())
        {
            if (!context.Company.Any())
            {
                context.Company.Add(new TenantEntity.Company { Name = "Acme" });
                context.SaveChanges();
            }
        }

        var off = await Report();
        using (var context = OpenTenantContext())
        {
            context.Company.First().ShowHcssMeasureIds = true;
            context.SaveChanges();
        }

        var on = await Report();

        Assert.False(off.ShowMeasureIds);
        Assert.All(off.Strata.Concat(off.Trend.SelectMany(x => x.Strata)), x => Assert.Null(x.MeasureId));
        Assert.True(on.ShowMeasureIds);
        Assert.Equal(["HCSS-6", "HCSS-7"], on.Strata.Select(x => x.MeasureId));
    }

    [Fact]
    public async Task TheTrendIsTwelveMonthsOldestFirst_EndingWithTheSelectedMonth_AndTheDefaultIsTheLastCompleteMonth()
    {
        SignInAsAdmin();

        var report = await Report("");

        Assert.Equal(new DateOnly(2026, 9, 1), report.Month);
        Assert.Equal(12, report.Trend.Count);
        Assert.Equal(new DateOnly(2025, 10, 1), report.Trend[0].Month);
        Assert.Equal(new DateOnly(2026, 9, 1), report.Trend[^1].Month);
        Assert.True(report.IsMonthComplete);
        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
        Assert.Equal(5, report.MinimumSampleSize);
    }

    [Fact]
    public async Task TheCurrentMonth_MayBeChosen_AndIsMarkedNotOver_AndCountsDaysUpToToday()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, first: $"Nurse{i}");
        Place(world, bls, start: new DateOnly(2026, 10, 16));

        var report = await Report("2026-10");

        Assert.False(report.IsMonthComplete);
        Assert.False(report.Trend[^1].IsMonthComplete);
        Assert.Equal(5, Travel(report).Denominator);
    }

    [Fact]
    public async Task TheTrendCountsEachMonthOnItsOwn()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, first: $"Nurse{i}", start: new DateOnly(2026, 8, 1), end: new DateOnly(2026, 8, 31));
        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, first: $"Sep{i}", start: new DateOnly(2026, 8, 20), end: Dec31);

        var report = await Report();

        var august = report.Trend.Single(x => x.Month == new DateOnly(2026, 8, 1)).Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.Travel);
        var july = report.Trend.Single(x => x.Month == new DateOnly(2026, 7, 1)).Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.Travel);
        Assert.Equal(10, august.Denominator);
        Assert.Equal(0, july.Denominator);
        Assert.Equal(5, Travel(report).Denominator);
    }

    [Fact]
    public async Task ABadOrFutureMonth_Is422()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<RequestValidationException>(() => Report("2026-13"));
        await Assert.ThrowsAsync<RequestValidationException>(() => Report("2026-11"));
        await Assert.ThrowsAsync<RequestValidationException>(() => Report("last month"));
    }

    [Fact]
    public async Task TheJobFacilityAndClientRequirementsAreMerged_SoAClientRequirementAddsAGap()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        var fitTest = SeedType("Fit test");
        var placed = Enumerable.Range(0, 5).Select(i => Place(world, bls, first: $"Nurse{i}")).ToList();
        var (clientId, _) = SeedClientWithFacility("Mercy Health", "Mercy North", placed.Select(x => x.JobId).ToArray());
        using (var context = OpenTenantContext())
        {
            var row = new TenantEntity.ClientCredentialRequirement { ClientId = clientId, CredentialTypeId = fitTest, IsRequired = true };
            context.ClientCredentialRequirement.Add(row);
            context.SaveChanges();
            Stamp(row, At(LongAgo));
            context.SaveChanges();
        }

        foreach (var one in placed.Take(3))
            Hold(one.Email, fitTest);

        var report = await Report();

        Assert.Equal((5, 3), (Travel(report).Denominator, Travel(report).Numerator));
        Assert.Equal(2, report.IncompleteFiles.Count);
        Assert.All(report.IncompleteFiles, x => Assert.Equal("Fit test", Assert.Single(x.Gaps).Name));
        Assert.All(report.IncompleteFiles, x => Assert.Equal("Mercy North", x.FacilityName));
    }

    [Fact]
    public async Task AClientRequirementAddedMidMonth_AppliesFromItsDay_AndOneAddedAfterTheMonthDoesNot()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        var fitTest = SeedType("Fit test");
        var later = SeedType("Hep B titer");
        var placed = Enumerable.Range(0, 5).Select(i => Place(world, bls, first: $"Nurse{i}")).ToList();
        var (clientId, _) = SeedClientWithFacility("Mercy Health", "Mercy North", placed.Select(x => x.JobId).ToArray());
        using (var context = OpenTenantContext())
        {
            var midMonth = new TenantEntity.ClientCredentialRequirement { ClientId = clientId, CredentialTypeId = fitTest, IsRequired = true };
            var afterMonth = new TenantEntity.ClientCredentialRequirement { ClientId = clientId, CredentialTypeId = later, IsRequired = true };
            context.ClientCredentialRequirement.AddRange(midMonth, afterMonth);
            context.SaveChanges();
            Stamp(midMonth, At(new DateOnly(2026, 9, 15)));
            Stamp(afterMonth, At(new DateOnly(2026, 10, 2)));
            context.SaveChanges();
        }

        // Nurse0 held the fit test before it was required; Nurse1 only uploaded it on the 20th (missing on the 15th); the rest never did. Nobody holds the Hep B titer asked for in October.
        Hold(placed[0].Email, fitTest, uploaded: new DateOnly(2026, 9, 10));
        Hold(placed[1].Email, fitTest, uploaded: new DateOnly(2026, 9, 20));

        var report = await Report();

        Assert.Equal((5, 1), (Travel(report).Denominator, Travel(report).Numerator));
        Assert.All(report.IncompleteFiles, x => Assert.Equal(["Fit test"], x.Gaps.Select(g => g.Name)));
        var september = report.Trend[^1];
        Assert.Equal(1, september.Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.Travel).Numerator);
        // In August (before the 15th of September) the fit test was not asked for: all five were complete.
        var august = report.Trend[^2].Strata.Single(x => x.AssignmentType == FileCompletenessAssignmentTypeConstants.Travel);
        Assert.Equal((5, 5), (august.Denominator, august.Numerator));
    }

    [Fact]
    public async Task ACompetencyRecordThatExpiresMidMonth_IsLapsedDuringTheMonth_AndOneVerifiedLateIsNotVerifiedInTime()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        var competency = RoleType(CredentialTypeRoleConstants.Competency);
        foreach (var i in Enumerable.Range(0, 3))
            Place(world, bls, first: $"Nurse{i}");
        var lapsed = Place(world, bls, complete: false, first: "Lapsed");
        Hold(lapsed.Email, bls);
        Hold(lapsed.Email, RoleType(CredentialTypeRoleConstants.BackgroundCheck));
        Hold(lapsed.Email, competency, expires: new DateOnly(2026, 9, 14));
        var late = Place(world, bls, complete: false, first: "Late");
        Hold(late.Email, RoleType(CredentialTypeRoleConstants.BackgroundCheck));
        Hold(late.Email, competency);
        Hold(late.Email, bls, uploaded: new DateOnly(2026, 8, 20), reviewed: new DateOnly(2026, 9, 8));

        var report = await Report();

        Assert.Equal((5, 3), (Travel(report).Denominator, Travel(report).Numerator));
        var gapOf = report.IncompleteFiles.ToDictionary(x => x.CandidateName, x => Assert.Single(x.Gaps));
        Assert.Equal((FileComponentConstants.Competency, FileGapConstants.LapsedDuringMonth), (gapOf["Lapsed Hopper"].Component, gapOf["Lapsed Hopper"].Gap));
        Assert.Equal((FileComponentConstants.JobCredentials, FileGapConstants.Unverified, "BLS"), (gapOf["Late Hopper"].Component, gapOf["Late Hopper"].Gap, gapOf["Late Hopper"].Name));
    }

    [Fact]
    public async Task ACandidateWithNoEmail_HasNoWallet_SoEveryComponentIsMissing()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 4))
            Place(world, bls, first: $"Nurse{i}");
        Place(world, bls, email: null, first: "Nomail");

        var report = await Report();

        Assert.Equal((5, 4), (Travel(report).Denominator, Travel(report).Numerator));
        var file = Assert.Single(report.IncompleteFiles);
        Assert.Equal(3, file.Gaps.Count);
        Assert.All(file.Gaps, x => Assert.Equal(FileGapConstants.Missing, x.Gap));
    }

    [Fact]
    public async Task WithNoRoleType_EveryFileHasAGapAndTheSetupListsAreEmpty()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        using (var context = OpenTenantContext())
        {
            foreach (var type in context.CredentialType.Where(x => x.Role != null))
                type.Role = null;
            context.SaveChanges();
        }

        foreach (var i in Enumerable.Range(0, 5))
            Place(world, bls, first: $"Nurse{i}", complete: false);

        var report = await Report();

        Assert.Empty(report.CompetencyTypeNames);
        Assert.Empty(report.BackgroundCheckTypeNames);
        Assert.Equal(0, Travel(report).Numerator);
        Assert.All(report.IncompleteFiles, x => Assert.Contains(x.Gaps, g => g.Gap == FileGapConstants.NoTypeConfigured && g.Component == FileComponentConstants.BackgroundCheck));
    }

    [Fact]
    public async Task TheRoleTypeNames_AreListed_RetiredTypesIncluded()
    {
        SignInAsAdmin();
        using (var context = OpenTenantContext())
        {
            context.CredentialType.Single(x => x.Role == CredentialTypeRoleConstants.BackgroundCheck).IsActive = false;
            context.SaveChanges();
        }

        var report = await Report();

        Assert.Equal(["Skills checklist / competency"], report.CompetencyTypeNames);
        Assert.Equal(["Background check"], report.BackgroundCheckTypeNames);
    }

    [Fact]
    public async Task AJobWithNoRequiredCredentials_IsNeverComplete()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = SeedType("BLS");
        foreach (var i in Enumerable.Range(0, 5))
        {
            var placed = Place(world, bls, first: $"Nurse{i}");
            using var context = OpenTenantContext();
            context.JobCredentialRequirement.RemoveRange(context.JobCredentialRequirement.Where(x => x.JobId == placed.JobId));
            context.SaveChanges();
        }

        var report = await Report();

        Assert.Equal((5, 0), (Travel(report).Denominator, Travel(report).Numerator));
        Assert.All(report.IncompleteFiles, x => Assert.Equal(FileGapConstants.NoRequirementsSet, Assert.Single(x.Gaps).Gap));
    }
}
