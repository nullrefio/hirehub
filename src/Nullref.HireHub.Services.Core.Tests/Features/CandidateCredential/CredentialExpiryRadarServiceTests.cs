using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>
/// Chunk 53b: the credential expiry radar, through <c>GetExpiring(today, days, recruiter)</c> with today = 2026-09-30 (the board-signals clock). A credential is on the radar when it has an expiry
/// date inside the horizon (or expired in the last 90 days), is not rejected, is of an active type, is not replaced by a newer upload of its type and belongs to a person with a candidate row.
/// Job visibility is applied to the active application, so a confidential job is never named to someone who cannot see it.
/// </summary>
public class CredentialExpiryRadarServiceTests : CredentialReadinessTestBase
{
    private CredentialExpiryRadarService BuildRadar() => GetService<CredentialExpiryRadarService>(GetJobAuthorizationService());

    private Task<CredentialExpiryRadarModel> Radar(int days = 90, Guid? recruiter = null) => BuildRadar().GetExpiring(Today, days, recruiter);

    private Guid TypeIn(string name, CredentialCategoryConstants category, bool active = true)
    {
        using var context = OpenTenantContext();
        var type = new TenantEntity.CredentialType { Name = name, Category = category, IsActive = active };
        context.CredentialType.Add(type);
        context.SaveChanges();
        return type.Id;
    }

    /// <summary>A candidate with this email and a wallet credential of the type; returns the credential id.</summary>
    private (Guid CandidateId, Guid CredentialId) PersonWith(string email, Guid typeId, DateOnly? expires, string first = "Grace", string last = "Hopper",
        CandidateCredentialStatusConstants status = CandidateCredentialStatusConstants.Verified)
    {
        var candidate = SeedCandidate(first, last);
        SetEmail(candidate, email);
        return (candidate, Give(email, typeId, status, expires));
    }

    // ---- week edges and the horizon

    [Fact]
    public async Task WeekEdges_TodayAndDaySixAreWeekZero_DaySevenIsWeekOne_DayNinetyIsTheLastBar_DayNinetyOneIsOut()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var offsets = new[] { -1, 0, 6, 7, 90, 91 };
        for (var i = 0; i < offsets.Length; i++)
            PersonWith($"p{i}@candidate.test", bls, Today.AddDays(offsets[i]));

        var radar = await Radar();

        Assert.Equal(13, radar.Weeks.Count);
        Assert.Equal(Today, radar.Today);
        Assert.Equal(90, radar.Days);
        Assert.Equal(1, radar.AlreadyExpired.Total);
        Assert.Equal(2, radar.Weeks[0].Counts.Total);
        Assert.Equal(1, radar.Weeks[1].Counts.Total);
        Assert.Equal(1, radar.Weeks[12].Counts.Total);
        Assert.Equal(5, radar.Weeks.Sum(w => w.Counts.Total) + radar.AlreadyExpired.Total);
        Assert.Equal(5, radar.Items.Count);
        Assert.DoesNotContain(radar.Items, x => x.ExpiresOn == Today.AddDays(91));
    }

    [Fact]
    public async Task ACredentialExpiringToday_IsNotYetExpired_AndOneExpiredYesterdayIs()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        PersonWith("today@candidate.test", bls, Today);
        PersonWith("yesterday@candidate.test", bls, Today.AddDays(-1));

        var radar = await Radar();

        var rows = radar.Items.ToDictionary(x => x.ExpiresOn);
        Assert.False(rows[Today].IsExpired);
        Assert.Equal(0, rows[Today].DaysUntilExpiry);
        Assert.True(rows[Today.AddDays(-1)].IsExpired);
        Assert.Equal(-1, rows[Today.AddDays(-1)].DaysUntilExpiry);
        Assert.Equal(new[] { Today.AddDays(-1), Today }, radar.Items.Select(x => x.ExpiresOn).ToArray());
    }

    [Fact]
    public async Task TheExpiredBand_StopsAtTheLookback()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        PersonWith("edge@candidate.test", bls, Today.AddDays(-CredentialExpiryRadar.ExpiredLookbackDays));
        PersonWith("old@candidate.test", bls, Today.AddDays(-CredentialExpiryRadar.ExpiredLookbackDays - 1));

        var radar = await Radar();

        Assert.Equal(1, radar.AlreadyExpired.Total);
        Assert.Equal(CredentialExpiryRadar.ExpiredLookbackDays, radar.LookbackDays);
        Assert.Single(radar.Items);
    }

    [Theory]
    [InlineData(30, 5, 34)]
    [InlineData(91, 13, 90)]
    [InlineData(1, 1, 6)]
    [InlineData(10000, 26, 181)]
    public async Task TheHorizon_IsRoundedUpToWholeWeeks_AndClamped(int days, int weeks, int lastDay)
    {
        SignInAsAdmin();

        var radar = await Radar(days);

        Assert.Equal(weeks, radar.Weeks.Count);
        Assert.Equal(lastDay, radar.Days);
    }

    // ---- stacking by category

    [Fact]
    public async Task TheBars_AreStackedByCategory_AndEachCredentialIsCountedOnce()
    {
        SignInAsAdmin();
        var licence = TypeIn("State licence", CredentialCategoryConstants.License);
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var acls = TypeIn("ACLS", CredentialCategoryConstants.Certification);
        var tb = TypeIn("TB test", CredentialCategoryConstants.Health);
        var id = TypeIn("Driver's licence", CredentialCategoryConstants.Identity);
        var other = TypeIn("Insurance", CredentialCategoryConstants.Other);
        var day = Today.AddDays(10);
        PersonWith("a@candidate.test", licence, day);
        PersonWith("b@candidate.test", bls, day);
        PersonWith("c@candidate.test", acls, day);
        PersonWith("d@candidate.test", tb, day);
        PersonWith("e@candidate.test", id, day);
        PersonWith("f@candidate.test", other, day);

        var counts = (await Radar()).Weeks[1].Counts;

        Assert.Equal(1, counts.Licence);
        Assert.Equal(2, counts.LifeSupport);
        Assert.Equal(1, counts.Health);
        Assert.Equal(2, counts.Other);
        Assert.Equal(6, counts.Total);
    }

    [Fact]
    public async Task Rows_CarryTheTypeCategoryStatusAndGroup_ButNeverTheNumberOrTheFile()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (candidate, credential) = PersonWith("ada@candidate.test", bls, Today.AddDays(20), "Ada", "Lovelace", CandidateCredentialStatusConstants.Submitted);

        var row = Assert.Single((await Radar()).Items);

        Assert.Equal(credential, row.CredentialId);
        Assert.Equal(candidate, row.CandidateId);
        Assert.Equal("Ada Lovelace", row.Name);
        Assert.Equal("BLS", row.CredentialType);
        Assert.Equal(CredentialCategoryConstants.Certification, row.Category);
        Assert.Equal(CredentialRadarGroupConstants.LifeSupport, row.Group);
        Assert.Equal(CandidateCredentialStatusConstants.Submitted, row.Status);
        Assert.Equal(20, row.DaysUntilExpiry);
        Assert.Null(row.LastReminderAt);
        Assert.Null(row.ActiveTicketJob);
        Assert.False(row.OnAssignment);
        Assert.DoesNotContain(typeof(ExpiringCredentialModel).GetProperties(), p => p.Name is "Number" or "IssuingState" or "DocumentId" or "FileName");
    }

    [Fact]
    public async Task LastReminderAt_IsShown()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (_, credential) = PersonWith("ada@candidate.test", bls, Today.AddDays(20));
        var when = new DateTime(2026, 9, 28, 9, 30, 0, DateTimeKind.Utc);
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == credential).LastReminderAt = when;
            context.SaveChanges();
        }

        Assert.Equal(when, Assert.Single((await Radar()).Items).LastReminderAt);
    }

    // ---- what is left off

    [Fact]
    public async Task Rejected_NoExpiry_InactiveType_Renewed_AndPeopleWithoutACandidateRow_AreLeftOff()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var retired = TypeIn("Retired", CredentialCategoryConstants.Other, active: false);
        var day = Today.AddDays(10);
        PersonWith("rejected@candidate.test", bls, day, status: CandidateCredentialStatusConstants.Rejected);
        PersonWith("noexpiry@candidate.test", bls, null);
        PersonWith("retired@candidate.test", retired, day);
        var (_, old) = PersonWith("renewed@candidate.test", bls, day);
        Give("renewed@candidate.test", bls, expiresOn: Today.AddDays(500));
        Give("walletonly@candidate.test", bls, expiresOn: day);
        var (keptCandidate, kept) = PersonWith("kept@candidate.test", bls, day);

        var radar = await Radar();

        var row = Assert.Single(radar.Items);
        Assert.Equal(kept, row.CredentialId);
        Assert.Equal(keptCandidate, row.CandidateId);
        Assert.DoesNotContain(radar.Items, x => x.CredentialId == old);
    }

    [Fact]
    public async Task ARenewalThatIsRejected_DoesNotHideTheOldCredential()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (_, old) = PersonWith("ada@candidate.test", bls, Today.AddDays(10));
        Give("ada@candidate.test", bls, CandidateCredentialStatusConstants.Rejected, Today.AddDays(500));

        Assert.Equal(old, Assert.Single((await Radar()).Items).CredentialId);
    }

    [Fact]
    public async Task OnePersonWithTwoCandidateRows_IsOneRow_WhateverTheCaseOfTheEmail()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (first, _) = PersonWith("ada@candidate.test", bls, Today.AddDays(10), "Ada", "First");
        var again = SeedCandidate("Ada", "Second");
        SetEmail(again, "Ada@Candidate.test");

        var row = Assert.Single((await Radar()).Items);

        Assert.Contains(row.CandidateId, new[] { first, again });
        Assert.StartsWith("Ada ", row.Name);
    }

    // ---- the active application, the recruiter filter and visibility

    [Fact]
    public async Task TheActiveTicketJob_IsShown_AndAClosedTicketIsNot()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (live, _) = PersonWith("live@candidate.test", bls, Today.AddDays(10), "Live", "Person");
        var (closed, _) = PersonWith("closed@candidate.test", bls, Today.AddDays(11), "Closed", "Person");
        var job = SeedJob(world, title: "Travel RN - Med/Surg");
        var ticket = SeedTicket(world, jobId: job, candidateId: live);
        SeedTicket(world, world.HiredStageId, jobId: job, candidateId: closed);

        var rows = (await Radar()).Items.ToDictionary(x => x.CandidateId);

        Assert.Equal("Travel RN - Med/Surg", rows[live].ActiveTicketJob);
        Assert.Equal(ticket, rows[live].ActiveTicketId);
        Assert.Null(rows[closed].ActiveTicketJob);
        Assert.Null(rows[closed].ActiveTicketId);
    }

    [Fact]
    public async Task WithSeveralLiveApplications_TheMostRecentlyMovedOneIsShown()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (person, _) = PersonWith("ada@candidate.test", bls, Today.AddDays(10));
        SeedTicket(world, daysInStage: 9, jobId: SeedJob(world, title: "Older"), candidateId: person);
        SeedTicket(world, daysInStage: 1, jobId: SeedJob(world, title: "Newer"), candidateId: person);

        Assert.Equal("Newer", Assert.Single((await Radar()).Items).ActiveTicketJob);
    }

    [Fact]
    public async Task TheRecruiterFilter_KeepsOnlyPeopleTheRecruiterIsAssignedToOrRecruitsFor()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var recruiter = SeedUser("Rita");
        var other = SeedUser("Otto");
        var (assigned, _) = PersonWith("assigned@candidate.test", bls, Today.AddDays(10), "Assigned", "Person");
        var (recruits, _) = PersonWith("recruits@candidate.test", bls, Today.AddDays(11), "Recruits", "Person");
        var (neither, _) = PersonWith("neither@candidate.test", bls, Today.AddDays(12), "Neither", "Person");
        PersonWith("noticket@candidate.test", bls, Today.AddDays(13), "No", "Ticket");
        var assignedTicket = SeedTicket(world, candidateId: assigned, jobId: SeedJob(world, title: "Assigned job"));
        var recruitJob = SeedJob(world, title: "Recruiter job");
        SeedTicket(world, candidateId: recruits, jobId: recruitJob);
        SeedTicket(world, candidateId: neither, jobId: SeedJob(world, title: "Other job"));
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == assignedTicket).AssignedToUserId = recruiter;
            context.Job.Single(x => x.Id == recruitJob).RecruiterUserId = recruiter;
            context.SaveChanges();
        }

        var mine = await Radar(recruiter: recruiter);
        var others = await Radar(recruiter: other);
        var everyone = await Radar();

        Assert.Equal(new[] { assigned, recruits }.OrderBy(x => x), mine.Items.Select(x => x.CandidateId).OrderBy(x => x));
        Assert.Empty(others.Items);
        Assert.Equal(4, everyone.Items.Count);
        Assert.Equal(2, mine.Weeks.Sum(w => w.Counts.Total));
    }

    [Fact]
    public async Task AConfidentialJob_IsNotNamedToAViewerWithoutAccess_NorUsableThroughTheRecruiterFilter()
    {
        var world = SeedWorld();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var recruiter = SeedUser("Rita");
        var (person, _) = PersonWith("ada@candidate.test", bls, Today.AddDays(10));
        var secret = SeedJob(world, confidential: true, title: "Secret search");
        SeedTicket(world, candidateId: person, jobId: secret);
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == secret).RecruiterUserId = recruiter;
            context.SaveChanges();
        }

        SignInAsAdmin();
        Assert.Equal("Secret search", Assert.Single((await Radar()).Items).ActiveTicketJob);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var plain = await Radar();
        Assert.Null(Assert.Single(plain.Items).ActiveTicketJob);
        Assert.Empty((await Radar(recruiter: recruiter)).Items);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal("Secret search", Assert.Single((await Radar()).Items).ActiveTicketJob);
        Assert.Single((await Radar(recruiter: recruiter)).Items);
    }

    [Fact]
    public async Task AViewerWithOnlyAJobScopedGrant_SeesTheJobOnlyWhereTheyHaveAccess()
    {
        var world = SeedWorld();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (person, _) = PersonWith("ada@candidate.test", bls, Today.AddDays(10));
        var granted = SeedJob(world, title: "Granted job");
        var hidden = SeedJob(world, title: "Hidden job");
        SeedTicket(world, daysInStage: 5, candidateId: person, jobId: hidden);
        SeedTicket(world, daysInStage: 9, candidateId: person, jobId: granted);
        var viewer = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        GrantJobRole(granted, viewer);

        Assert.Equal("Granted job", Assert.Single((await Radar()).Items).ActiveTicketJob);
    }

    // ---- the 54a seam

    /// <summary>A person with a credential expiring <paramref name="expiresInDays"/> from today and a Hired ticket carrying an assignment with the given window.</summary>
    private async Task<ExpiringCredentialModel> RowOnAssignment(int expiresInDays, int startOffset, int endOffset, AssignmentStatusConstants? stored = null,
        bool confidential = false, bool signInAsAdmin = true)
    {
        var world = SeedWorld(confidentialJob: confidential);
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (person, _) = PersonWith("ada@candidate.test", bls, Today.AddDays(expiresInDays));
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: person);
        SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored);
        if (signInAsAdmin)
            SignInAsAdmin();
        return Assert.Single((await Radar()).Items);
    }

    [Fact]
    public async Task OnAssignment_IsTrue_WhenTheExpiryFallsInsideALiveAssignment_AndTheRadarSaysItIsAvailable()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        PersonWith("ada@candidate.test", bls, Today.AddDays(10));
        var radar = await Radar();
        Assert.True(radar.OnAssignmentAvailable);
        Assert.All(radar.Items, x => Assert.False(x.OnAssignment));
    }

    [Fact]
    public async Task OnAssignment_IsTrue_ForALiveAssignmentThatCoversTheExpiry()
    {
        Assert.True((await RowOnAssignment(10, -30, 40)).OnAssignment);
    }

    [Theory]
    [InlineData(10, 10, 40, true)]   // the first day of the assignment counts
    [InlineData(10, -30, 10, true)]  // the last day counts
    [InlineData(10, 11, 40, false)]  // the credential lapses the day before it starts
    [InlineData(10, -30, 9, false)]  // the assignment is over the day before it lapses
    [InlineData(40, 30, 100, true)]  // a Scheduled assignment (not started yet) counts
    public async Task OnAssignment_UsesInclusiveDateEdges(int expiresInDays, int startOffset, int endOffset, bool expected)
    {
        Assert.Equal(expected, (await RowOnAssignment(expiresInDays, startOffset, endOffset)).OnAssignment);
    }

    [Theory]
    [InlineData(AssignmentStatusConstants.EndedEarly)]
    [InlineData(AssignmentStatusConstants.Cancelled)]
    public async Task OnAssignment_IsFalse_ForAnAssignmentThatWasEndedEarlyOrCancelled(AssignmentStatusConstants stored)
    {
        Assert.False((await RowOnAssignment(10, -30, 40, stored)).OnAssignment);
    }

    [Fact]
    public async Task OnAssignment_IsFalse_ForAnAssignmentThatIsAlreadyOver()
    {
        // The credential expired yesterday, the assignment finished a week ago: nothing live to protect.
        Assert.False((await RowOnAssignment(-1, -90, -7)).OnAssignment);
    }

    [Fact]
    public async Task OnAssignment_IsFalse_ForACallerWhoCannotSeeTheAssignmentsJob()
    {
        var world = SeedWorld(confidentialJob: true);
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var (person, _) = PersonWith("ada@candidate.test", bls, Today.AddDays(10));
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: person);
        SeedAssignment(ticket, Today.AddDays(-30), Today.AddDays(40));
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);

        var row = Assert.Single((await Radar()).Items);

        Assert.False(row.OnAssignment);
        SignInAsAdmin();
        Assert.True(Assert.Single((await Radar()).Items).OnAssignment);
    }

    [Fact]
    public async Task AnEmptyTenant_ReturnsAllWeeksWithZeroes()
    {
        SignInAsAdmin();

        var radar = await Radar();

        Assert.Equal(13, radar.Weeks.Count);
        Assert.All(radar.Weeks, w => Assert.Equal(0, w.Counts.Total));
        Assert.Equal(0, radar.AlreadyExpired.Total);
        Assert.Empty(radar.Items);
        Assert.False(radar.Truncated);
    }

    // ---- Chunk 64b: GP at risk

    private Task<CredentialExpiryRadarModel> RadarWithGp(int days = 90) => BuildRadar().GetExpiring(Today, days, null, includeGpAtRisk: true);

    private void Rate(Guid assignmentId, decimal pay = 50m, decimal bill = 70m, decimal hours = 36m)
    {
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == assignmentId);
        row.PayRate = pay;
        row.BillRate = bill;
        row.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        row.GuaranteedHoursPerWeek = hours;
        context.SaveChanges();
    }

    private void SetLocation(Guid jobId, string? location)
    {
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).Location = location;
        context.SaveChanges();
    }

    private void SetIssuingState(Guid credentialId, string issuingState)
    {
        using var context = OpenTenantContext();
        context.CandidateCredential.Single(x => x.Id == credentialId).IssuingState = issuingState;
        context.SaveChanges();
    }

    /// <summary>A person on a live assignment (Today-10 to Today+60, 720 a week) at a job in Austin, TX that requires the given types; returns the job, candidate and assignment ids.</summary>
    private (Guid JobId, Guid CandidateId, Guid AssignmentId) Placed(string email, string? location, int startOffset = -10, int endOffset = 60, params Guid[] required)
    {
        var world = SeedWorld();
        var jobId = SeedJob(world, title: "Placed job");
        SetLocation(jobId, location);
        foreach (var type in required)
            Require(jobId, type);
        var candidate = SeedCandidate("Pat", "Nurse");
        SetEmail(candidate, email);
        var ticket = SeedTicket(world, stageId: world.HiredStageId, jobId: jobId, candidateId: candidate);
        var assignment = SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset));
        Rate(assignment);
        return (jobId, candidate, assignment);
    }

    [Theory]
    [InlineData(59, true)]   // the day before the last day: the credential lapses with a day still to work
    [InlineData(60, false)]  // valid through the expiry day: an expiry on the last day is fine
    [InlineData(61, false)]  // after the end
    public async Task GpAtRisk_CountsOnlyAnExpiryBeforeTheLastDay(int expiresInDays, bool atRisk)
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        Placed("pat@candidate.test", "Austin, TX", required: bls);
        Give("pat@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(expiresInDays));

        var radar = await RadarWithGp();

        Assert.True(radar.GpAtRiskAvailable);
        var row = Assert.Single(radar.Items);
        if (atRisk)
        {
            Assert.Equal(Math.Round(720m / 7, 2), row.GpAtRisk);   // one day: the 60th
            Assert.Equal(row.GpAtRisk, radar.TotalGpAtRisk);
        }
        else
        {
            Assert.Null(row.GpAtRisk);
            Assert.Null(radar.TotalGpAtRisk);
        }
    }

    [Fact]
    public async Task GpAtRisk_IsTheSpreadFromTheDayAfterTheExpiryToTheLastDay()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        Placed("pat@candidate.test", "Austin, TX", required: bls);
        Give("pat@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(20));

        var radar = await RadarWithGp();

        Assert.Equal(Math.Round(40 * 720m / 7, 2), Assert.Single(radar.Items).GpAtRisk);   // days +21 to +60
        Assert.Equal(Math.Round(40 * 720m / 7, 2), radar.TotalGpAtRisk);
    }

    [Fact]
    public async Task GpAtRisk_AnAlreadyExpiredCredentialCountsFromToday()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        Placed("pat@candidate.test", "Austin, TX", required: bls);
        Give("pat@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(-5));

        var row = Assert.Single((await RadarWithGp()).Items);

        Assert.True(row.IsExpired);
        Assert.Equal(Math.Round(61 * 720m / 7, 2), row.GpAtRisk);   // today through +60
    }

    [Fact]
    public async Task GpAtRisk_ATypeTheJobDoesNotRequire_IsNotCounted_AndANiceToHaveOneNeither()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var acls = TypeIn("ACLS", CredentialCategoryConstants.Certification);
        var (jobId, _, _) = Placed("pat@candidate.test", "Austin, TX", required: bls);
        Require(jobId, acls, isRequired: false);
        Give("pat@candidate.test", acls, CandidateCredentialStatusConstants.Verified, Today.AddDays(20));
        Give("pat@candidate.test", TypeIn("TB test", CredentialCategoryConstants.Health), CandidateCredentialStatusConstants.Verified, Today.AddDays(25));

        var radar = await RadarWithGp();

        Assert.Equal(2, radar.Items.Count);
        Assert.All(radar.Items, x => Assert.Null(x.GpAtRisk));
        Assert.Null(radar.TotalGpAtRisk);
    }

    [Fact]
    public async Task GpAtRisk_ALicenceCoveredByACompactLicenceThroughTheEnd_IsNotCounted_AndOneWithoutCoverIs()
    {
        SignInAsAdmin();
        var state = TypeIn("State licence", CredentialCategoryConstants.License);
        var compact = TypeIn("Compact (NLC) licence", CredentialCategoryConstants.License);
        var (_, covered, _) = Placed("covered@candidate.test", "Austin, TX", required: state);
        SetIssuingState(Give("covered@candidate.test", state, CandidateCredentialStatusConstants.Verified, Today.AddDays(20)), "TX");
        SetIssuingState(Give("covered@candidate.test", compact, CandidateCredentialStatusConstants.Verified, Today.AddDays(400)), "Compact (NLC)");
        var (_, bare, _) = Placed("bare@candidate.test", "Austin, TX", required: state);
        SetIssuingState(Give("bare@candidate.test", state, CandidateCredentialStatusConstants.Verified, Today.AddDays(20)), "TX");

        var radar = await RadarWithGp();

        Assert.Null(radar.Items.Single(x => x.CandidateId == covered).GpAtRisk);
        Assert.Equal(Math.Round(40 * 720m / 7, 2), radar.Items.Single(x => x.CandidateId == bare).GpAtRisk);
        Assert.Equal(Math.Round(40 * 720m / 7, 2), radar.TotalGpAtRisk);
    }

    [Fact]
    public async Task GpAtRisk_ALicenceInAStateTheAssignmentCannotBeLocatedIn_IsCounted()
    {
        SignInAsAdmin();
        var state = TypeIn("State licence", CredentialCategoryConstants.License);
        var compact = TypeIn("Compact (NLC) licence", CredentialCategoryConstants.License);
        Placed("pat@candidate.test", null, required: state);
        SetIssuingState(Give("pat@candidate.test", state, CandidateCredentialStatusConstants.Verified, Today.AddDays(20)), "TX");
        SetIssuingState(Give("pat@candidate.test", compact, CandidateCredentialStatusConstants.Verified, Today.AddDays(400)), "Compact (NLC)");

        var radar = await RadarWithGp();

        // We cannot show cover without a state, so the expiring licence counts although a compact licence is on file.
        Assert.Equal(Math.Round(40 * 720m / 7, 2), radar.Items.Single(x => x.ExpiresOn == Today.AddDays(20)).GpAtRisk);
    }

    [Fact]
    public async Task GpAtRisk_TwoCredentialsOnOneAssignment_AreCountedOnceInTheTotal_FromTheEarliestExpiry()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var acls = TypeIn("ACLS", CredentialCategoryConstants.Certification);
        Placed("pat@candidate.test", "Austin, TX", required: [bls, acls]);
        Give("pat@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(20));
        Give("pat@candidate.test", acls, CandidateCredentialStatusConstants.Verified, Today.AddDays(40));

        var radar = await RadarWithGp();

        Assert.Equal(Math.Round(40 * 720m / 7, 2), radar.Items.Single(x => x.CredentialType == "BLS").GpAtRisk);
        Assert.Equal(Math.Round(20 * 720m / 7, 2), radar.Items.Single(x => x.CredentialType == "ACLS").GpAtRisk);
        Assert.Equal(Math.Round(40 * 720m / 7, 2), radar.TotalGpAtRisk);
    }

    [Fact]
    public async Task GpAtRisk_AScheduledAssignmentAndANotLiveOne()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        Placed("scheduled@candidate.test", "Austin, TX", 10, 100, bls);
        Give("scheduled@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(30));
        var (_, _, ended) = Placed("ended@candidate.test", "Austin, TX", -10, 60, bls);
        Give("ended@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(30));
        using (var context = OpenTenantContext())
        {
            context.Assignment.Single(x => x.Id == ended).Status = AssignmentStatusConstants.EndedEarly;
            context.SaveChanges();
        }

        var radar = await RadarWithGp();

        Assert.Equal(Math.Round(70 * 720m / 7, 2), radar.TotalGpAtRisk);   // days +31 to +100
        Assert.Equal(1, radar.Items.Count(x => x.GpAtRisk != null));
    }

    [Fact]
    public async Task GpAtRisk_IsNullWithoutViewRates_AndNotAvailable()
    {
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        Placed("pat@candidate.test", "Austin, TX", required: bls);
        Give("pat@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(20));
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);

        var radar = await RadarWithGp();

        Assert.False(radar.GpAtRiskAvailable);
        Assert.Null(radar.TotalGpAtRisk);
        Assert.Null(Assert.Single(radar.Items).GpAtRisk);
    }

    [Fact]
    public async Task GpAtRisk_IsNotComputedUnlessAsked_SoTheDeskQueueAndCalendarDoNoExtraWork()
    {
        SignInAsAdmin();
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        Placed("pat@candidate.test", "Austin, TX", required: bls);
        Give("pat@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(20));

        var radar = await Radar();

        Assert.False(radar.GpAtRiskAvailable);
        Assert.Null(radar.TotalGpAtRisk);
        Assert.Null(Assert.Single(radar.Items).GpAtRisk);
        Assert.True(Assert.Single(radar.Items).OnAssignment);
    }

    [Fact]
    public async Task GpAtRisk_ANoRatesAssignmentHasNothingToCount_AndAConfidentialJobIsNotCountedForSomeoneWhoCannotSeeIt()
    {
        var bls = TypeIn("BLS", CredentialCategoryConstants.Certification);
        var world = SeedWorld(confidentialJob: true);
        Require(world.JobId, bls);
        var candidate = SeedCandidate("Pat", "Nurse");
        SetEmail(candidate, "pat@candidate.test");
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: candidate);
        Rate(SeedAssignment(ticket, Today.AddDays(-10), Today.AddDays(60)));
        Give("pat@candidate.test", bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(20));

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewRates);
        var hidden = await RadarWithGp();
        SignInAsAdmin();
        var shown = await RadarWithGp();

        Assert.True(hidden.GpAtRiskAvailable);
        Assert.Null(hidden.TotalGpAtRisk);
        Assert.NotNull(shown.TotalGpAtRisk);
    }
}
