using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 53a -- credential readiness on the board card's signals, through <c>BoardSignalsService.ListSignals(Now)</c> (Now is 2026-09-30), and the ticket drawer's
/// checklist. A requirement is ready only for a Verified credential that is valid on the day checked and, when the job has a duration, until the job ends.
/// </summary>
public class CredentialReadinessSignalsTests : CredentialReadinessTestBase
{
    private CredentialReadinessService BuildReadiness() => GetService<CredentialReadinessService>(GetJobAuthorizationService());

    // ---- null when there is nothing to be ready for

    [Fact]
    public async Task JobWithNoRequirements_HasNoReadinessBlock()
    {
        SignInAsAdmin();
        var (ticket, _, _) = SeedReadyTicket(SeedWorld());

        Assert.Null(await ReadinessFor(ticket));
    }

    [Fact]
    public async Task JobWithOnlyNiceToHaveRequirements_HasNoReadinessBlock()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (ticket, job, _) = SeedReadyTicket(world);
        Require(job, SeedType("Nice to have"), isRequired: false);

        Assert.Null(await ReadinessFor(ticket));
    }

    [Fact]
    public async Task ClosedTicket_HasNoReadinessBlock()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var jobId = SeedJob(world);
        var candidate = SeedCandidate();
        SetEmail(candidate, AdaEmail);
        Require(jobId, SeedType("BLS"));
        var hired = SeedTicket(world, world.HiredStageId, jobId: jobId, candidateId: candidate);
        SetHideClosedAfterDays(null);

        Assert.Null(await ReadinessFor(hired));
    }

    // ---- the four reasons, and ready

    [Fact]
    public async Task VerifiedAndValid_IsReady()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var bls = SeedType("BLS");
        Require(job, bls);
        Give(AdaEmail, bls, expiresOn: Today.AddDays(200));

        var readiness = await ReadinessFor(ticket);

        Assert.NotNull(readiness);
        Assert.Equal(1, readiness.Required);
        Assert.Equal(1, readiness.Satisfied);
        Assert.Empty(readiness.Missing);
    }

    [Fact]
    public async Task NoCredentialOfTheType_IsMissing_NamingTheType()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var bls = SeedType("BLS");
        Require(job, bls);

        var readiness = await ReadinessFor(ticket);

        Assert.NotNull(readiness);
        Assert.Equal(1, readiness.Required);
        Assert.Equal(0, readiness.Satisfied);
        var missing = Assert.Single(readiness.Missing);
        Assert.Equal(bls, missing.TypeId);
        Assert.Equal("BLS", missing.Name);
        Assert.Equal(CredentialReadinessReasonConstants.Missing, missing.Reason);
    }

    [Fact]
    public async Task ExpiredCredential_IsExpired()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var tb = SeedType("TB test");
        Require(job, tb);
        Give(AdaEmail, tb, expiresOn: Today.AddDays(-1));

        Assert.Equal(CredentialReadinessReasonConstants.Expired, Assert.Single((await ReadinessFor(ticket))!.Missing).Reason);
    }

    [Fact]
    public async Task CredentialExpiringToday_IsStillValidToday()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var tb = SeedType("TB test");
        Require(job, tb);
        Give(AdaEmail, tb, expiresOn: Today);

        Assert.Empty((await ReadinessFor(ticket))!.Missing);
    }

    [Fact]
    public async Task SubmittedButNotVerified_IsUnverified()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var licence = SeedType("State licence");
        Require(job, licence);
        Give(AdaEmail, licence, CandidateCredentialStatusConstants.Submitted, Today.AddDays(300));

        Assert.Equal(CredentialReadinessReasonConstants.Unverified, Assert.Single((await ReadinessFor(ticket))!.Missing).Reason);
    }

    [Fact]
    public async Task RejectedCredential_CountsAsNoCredential_SoItIsMissing()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var licence = SeedType("State licence");
        Require(job, licence);
        Give(AdaEmail, licence, CandidateCredentialStatusConstants.Rejected, Today.AddDays(300));

        Assert.Equal(CredentialReadinessReasonConstants.Missing, Assert.Single((await ReadinessFor(ticket))!.Missing).Reason);
    }

    [Fact]
    public async Task NoExpiryDate_NeverExpires()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var id = SeedType("Photo ID");
        Require(job, id);
        SetJobDates(job, Now.AddDays(10), 52);
        Give(AdaEmail, id, expiresOn: null);

        Assert.Empty((await ReadinessFor(ticket))!.Missing);
    }

    // ---- the job's dates

    [Fact]
    public async Task ExpiresAfterTheStartDateButBeforeTheJobEnds_IsExpiresBeforeEnd()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var bls = SeedType("BLS");
        Require(job, bls);
        SetJobDates(job, Now.AddDays(10), 13); // starts 2026-10-10, ends 2026-10-10 + 91 days = 2027-01-09
        Give(AdaEmail, bls, expiresOn: Today.AddDays(10 + 30));

        Assert.Equal(CredentialReadinessReasonConstants.ExpiresBeforeEnd, Assert.Single((await ReadinessFor(ticket))!.Missing).Reason);
    }

    [Fact]
    public async Task ExpiryOnTheEndDate_IsReady_AndOneDayEarlierIsNot()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (readyTicket, readyJob, _) = SeedReadyTicket(world, "ready@candidate.test", "Ready job");
        var (shortTicket, shortJob, _) = SeedReadyTicket(world, "short@candidate.test", "Short job");
        var bls = SeedType("BLS");
        foreach (var job in new[] { readyJob, shortJob })
        {
            Require(job, bls);
            SetJobDates(job, Now.AddDays(10), 4); // ends start + 28 days
        }

        var endDate = Today.AddDays(10 + 28);
        Give("ready@candidate.test", bls, expiresOn: endDate);
        Give("short@candidate.test", bls, expiresOn: endDate.AddDays(-1));

        Assert.Empty((await ReadinessFor(readyTicket))!.Missing);
        Assert.Equal(CredentialReadinessReasonConstants.ExpiresBeforeEnd, Assert.Single((await ReadinessFor(shortTicket))!.Missing).Reason);
    }

    [Fact]
    public async Task ExpiresBetweenTodayAndTheStartDate_IsExpired_BecauseTheCheckIsMadeForTheStartDate()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var tb = SeedType("TB test");
        Require(job, tb);
        SetJobDates(job, Now.AddDays(30), null);
        Give(AdaEmail, tb, expiresOn: Today.AddDays(10));

        Assert.Equal(CredentialReadinessReasonConstants.Expired, Assert.Single((await ReadinessFor(ticket))!.Missing).Reason);
    }

    [Fact]
    public async Task AJobThatHasAlreadyStarted_ChecksTodayNotThePastStartDate()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var tb = SeedType("TB test");
        Require(job, tb);
        SetJobDates(job, Now.AddDays(-100), null);
        Give(AdaEmail, tb, expiresOn: Today.AddDays(-5)); // was valid on the start date, is not valid now

        Assert.Equal(CredentialReadinessReasonConstants.Expired, Assert.Single((await ReadinessFor(ticket))!.Missing).Reason);
    }

    [Fact]
    public async Task NoDurationAndNoStartDate_ChecksTodayOnly()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var bls = SeedType("BLS");
        Require(job, bls);
        Give(AdaEmail, bls, expiresOn: Today.AddDays(1));

        Assert.Empty((await ReadinessFor(ticket))!.Missing);
    }

    // ---- which credential counts, and whose wallet

    [Fact]
    public async Task AVerifiedRenewal_BeatsTheExpiredOriginal()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var bls = SeedType("BLS");
        Require(job, bls);
        Give(AdaEmail, bls, expiresOn: Today.AddDays(-30));
        Give(AdaEmail, bls, expiresOn: Today.AddDays(700));

        Assert.Empty((await ReadinessFor(ticket))!.Missing);
    }

    [Fact]
    public async Task ARenewalWaitingForVerification_ShowsUnverified_NotExpired()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var bls = SeedType("BLS");
        Require(job, bls);
        Give(AdaEmail, bls, expiresOn: Today.AddDays(-30));
        Give(AdaEmail, bls, CandidateCredentialStatusConstants.Submitted, Today.AddDays(700));

        Assert.Equal(CredentialReadinessReasonConstants.Unverified, Assert.Single((await ReadinessFor(ticket))!.Missing).Reason);
    }

    [Fact]
    public async Task TheWalletIsFoundByEmail_IgnoringCaseAndSpaces_AndIsNotSharedWithOtherPeople()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (ada, jobA, _) = SeedReadyTicket(world, "  Ada@Candidate.Test ", "Job A");
        var (bob, jobB, _) = SeedReadyTicket(world, "bob@candidate.test", "Job B");
        var (nobody, jobC, _) = SeedReadyTicket(world, null, "Job C");
        var bls = SeedType("BLS");
        foreach (var job in new[] { jobA, jobB, jobC })
            Require(job, bls);
        Give("ada@candidate.test", bls, expiresOn: Today.AddDays(300));

        var items = (await BuildService().ListSignals(Now)).Items;

        Assert.Empty(items.Single(x => x.TicketId == ada).Readiness!.Missing);
        Assert.Single(items.Single(x => x.TicketId == bob).Readiness!.Missing);
        Assert.Single(items.Single(x => x.TicketId == nobody).Readiness!.Missing);
    }

    [Fact]
    public async Task TwoApplicationsOfTheSameEmail_ShareOneWallet()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (first, jobA, _) = SeedReadyTicket(world, AdaEmail, "Job A");
        var (second, jobB, _) = SeedReadyTicket(world, AdaEmail, "Job B");
        var bls = SeedType("BLS");
        Require(jobA, bls);
        Require(jobB, bls);
        Give(AdaEmail, bls, expiresOn: Today.AddDays(300));

        var items = (await BuildService().ListSignals(Now)).Items;

        Assert.Empty(items.Single(x => x.TicketId == first).Readiness!.Missing);
        Assert.Empty(items.Single(x => x.TicketId == second).Readiness!.Missing);
    }

    [Fact]
    public async Task CountsOnlyRequiredRequirements_AndListsTheMissingOnesInTypeOrder()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var licence = SeedType("State licence", 0);
        var bls = SeedType("BLS", 1);
        var tb = SeedType("TB test", 2);
        var flu = SeedType("Flu shot", 3);
        var nice = SeedType("Nice to have", 4);
        foreach (var type in new[] { licence, bls, tb, flu })
            Require(job, type);
        Require(job, nice, isRequired: false);
        Give(AdaEmail, licence, expiresOn: Today.AddDays(300));
        Give(AdaEmail, flu, expiresOn: Today.AddDays(300));

        var readiness = (await ReadinessFor(ticket))!;

        Assert.Equal(4, readiness.Required);
        Assert.Equal(2, readiness.Satisfied);
        Assert.Equal(["BLS", "TB test"], readiness.Missing.Select(x => x.Name));
    }

    // ---- the public service

    [Fact]
    public async Task ForTickets_ReturnsOnlyTicketsWhoseJobHasRequiredCredentials()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (withRequirement, job, _) = SeedReadyTicket(world, AdaEmail, "With");
        var (without, _, _) = SeedReadyTicket(world, AdaEmail, "Without");
        Require(job, SeedType("BLS"));

        var result = await BuildReadiness().ForTickets([withRequirement, without]);

        Assert.Equal([withRequirement], result.Keys);
        Assert.Equal(1, result[withRequirement].Required);
    }

    [Fact]
    public async Task ForTickets_WithNoTickets_ReturnsNothing()
    {
        SignInAsAdmin();

        Assert.Empty(await BuildReadiness().ForTickets(Array.Empty<Guid>()));
    }

    // ---- the drawer's checklist

    [Fact]
    public async Task Checklist_ListsEveryRequirement_RequiredFirst_WithTheDatesItWasJudgedAgainst()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var licence = SeedType("State licence", 0);
        var bls = SeedType("BLS", 1);
        var nice = SeedType("Flu shot", 2);
        Require(job, nice, isRequired: false);
        Require(job, bls);
        Require(job, licence);
        SetJobDates(job, DateTime.UtcNow.Date.AddDays(14), 8);
        Give(AdaEmail, licence, expiresOn: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(400));

        var checklist = await BuildReadiness().GetChecklist(ticket);

        Assert.Equal(ticket, checklist.TicketId);
        Assert.Equal(2, checklist.Required);
        Assert.Equal(1, checklist.Satisfied);
        Assert.Equal(["State licence", "BLS", "Flu shot"], checklist.Items.Select(x => x.Name));
        Assert.Equal([true, true, false], checklist.Items.Select(x => x.IsRequired));
        Assert.Equal([true, false, false], checklist.Items.Select(x => x.IsReady));
        Assert.Null(checklist.Items[0].Reason);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(400), checklist.Items[0].ExpiresOn);
        Assert.Equal(CredentialReadinessReasonConstants.Missing, checklist.Items[1].Reason);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14), checklist.CheckedOn);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14 + 56), checklist.JobEndsOn);
    }

    [Fact]
    public async Task Checklist_OfAJobWithoutRequirements_IsEmpty()
    {
        SignInAsAdmin();
        var (ticket, _, _) = SeedReadyTicket(SeedWorld());

        var checklist = await BuildReadiness().GetChecklist(ticket);

        Assert.Empty(checklist.Items);
        Assert.Equal(0, checklist.Required);
        Assert.Null(checklist.JobEndsOn);
    }

    [Fact]
    public async Task Checklist_ForATicketOfAConfidentialJobTheCallerCannotSee_IsNotFound()
    {
        var world = SeedWorld();
        var jobId = SeedJob(world, confidential: true, title: "Secret");
        var candidate = SeedCandidate();
        var ticket = SeedTicket(world, jobId: jobId, candidateId: candidate);
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => BuildReadiness().GetChecklist(ticket));
    }

    [Fact]
    public async Task Checklist_ForAnUnknownTicket_IsNotFound()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => BuildReadiness().GetChecklist(Guid.NewGuid()));
    }

    // ---- the pure rule

    [Fact]
    public void Describe_NamesEachMissingItemWithItsReason()
    {
        var text = CredentialReadinessRules.Describe(
        [
            new CredentialReadinessMissingModel { Name = "BLS", Reason = CredentialReadinessReasonConstants.Missing },
            new CredentialReadinessMissingModel { Name = "TB test", Reason = CredentialReadinessReasonConstants.ExpiresBeforeEnd },
        ]);

        Assert.Equal("BLS (missing), TB test (expires before the job ends)", text);
    }
}
