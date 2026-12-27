using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;

/// <summary>MOBILE-APP-PLAN.md sections 6.2 / 7.2 / 8: the candidate app's Home, Applications and Application-detail reads, including ownership by identity (tenant +
/// email), tenant isolation and that nothing internal reaches the response.</summary>
public class CandidateApplicationServiceTests : CandidateMobileTestBase
{
    // ---------- home ----------

    // ---------- home: availability prompt ----------

    private void SeedAvailability(int confirmedDaysAgo)
    {
        using var context = OpenTenantContext();
        var party = context.Party.SingleOrDefault(x => x.CandidateEmail == CandidateEmail);
        if (party == null)
        {
            party = new TenantEntity.Party { CandidateEmail = CandidateEmail };
            context.Party.Add(party);
            context.SaveChanges();
        }

        context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability { PartyId = party.Id, ConfirmedAt = DateTime.UtcNow.AddDays(-confirmedDaysAgo).AddMinutes(-5) });
        context.SaveChanges();
    }

    [Fact]
    public async Task Home_WithoutAnAvailability_HasNoPrompt()
    {
        SeedTicket();

        var prompt = (await BuildApplications().GetHome()).Availability;

        Assert.False(prompt.HasAvailability);
        Assert.False(prompt.IsStale);
        Assert.Null(prompt.ConfirmedAt);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(90, true)]
    public async Task Home_AvailabilityIsStale_FromThirtyDaysAfterTheLastConfirmation(int daysAgo, bool stale)
    {
        SeedTicket();
        SeedAvailability(daysAgo);

        var prompt = (await BuildApplications().GetHome()).Availability;

        Assert.True(prompt.HasAvailability);
        Assert.Equal(stale, prompt.IsStale);
        Assert.NotNull(prompt.ConfirmedAt);
    }

    [Fact]
    public async Task Home_AvailabilityOfSomeoneElse_IsNotTheCandidatesPrompt()
    {
        SeedTicket();
        using (var context = OpenTenantContext())
        {
            var party = new TenantEntity.Party { CandidateEmail = Other };
            context.Party.Add(party);
            context.SaveChanges();
            context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability { PartyId = party.Id, ConfirmedAt = DateTime.UtcNow.AddDays(-90) });
            context.SaveChanges();
        }

        Assert.False((await BuildApplications().GetHome()).Availability.HasAvailability);
    }


    [Fact]
    public async Task Home_ReturnsTheAgencyTheCandidateAndTheNeedsAttentionCardsWithIdsNotTokens()
    {
        var seeded = SeedTicket();
        var slot = SeedSlotOffer(seeded.TicketId, DateTime.UtcNow.AddDays(2));
        var offerId = SeedOffer(seeded.TicketId);

        var home = await BuildApplications().GetHome();

        Assert.Equal("Nia", home.FirstName);
        Assert.Equal("Acme Staffing", home.CompanyName);
        Assert.Equal("https://cdn.example.com/logo.png", home.CompanyLogoUrl);
        Assert.Equal("#112233", home.CompanyPrimaryColorHex);
        Assert.Equal(Slug, home.TenantSlug);
        Assert.Equal([CandidatePendingActionKindConstants.ScheduleInterview, CandidatePendingActionKindConstants.RespondToOffer], home.NeedsAttention.Select(x => x.Kind).ToArray());
        Assert.Equal([slot.OfferId, offerId], home.NeedsAttention.Select(x => x.ReferenceId).ToArray());
        Assert.All(home.NeedsAttention, x => Assert.Equal("ICU RN, Dallas", x.JobTitle));
        var application = Assert.Single(home.ActiveApplications);
        Assert.Equal(seeded.TicketId, application.Id);
        Assert.Equal(2, application.PendingActions.Count);
        Assert.DoesNotContain(slot.Token, System.Text.Json.JsonSerializer.Serialize(home));
        Assert.DoesNotContain("offer-token", System.Text.Json.JsonSerializer.Serialize(home));
    }

    [Fact]
    public async Task Home_NeedsAttentionIsSoonestExpiringFirstWithinAKind_AndSkipsClosedOrExpiredOffers()
    {
        var first = SeedTicket();
        var second = SeedTicket(jobTitle: "ER RN");
        var later = SeedSlotOffer(first.TicketId, DateTime.UtcNow.AddDays(5));
        var sooner = SeedSlotOffer(second.TicketId, DateTime.UtcNow.AddDays(1));
        SeedSlotOffer(first.TicketId, DateTime.UtcNow.AddDays(-1));
        SeedSlotOffer(first.TicketId, DateTime.UtcNow.AddDays(4), InterviewSlotOfferStatusConstants.Cancelled);
        SeedOffer(second.TicketId, OfferStatusConstants.Accepted);

        var home = await BuildApplications().GetHome();

        Assert.Equal([sooner.OfferId, later.OfferId], home.NeedsAttention.Select(x => x.ReferenceId).ToArray());
    }

    [Fact]
    public async Task Home_ActiveApplicationsExcludeOutcomeStages_AndTheListKeepsThem()
    {
        var live = SeedTicket(jobTitle: "Live Job");
        var rejected = SeedTicket(jobTitle: "Rejected Job");
        var hold = SeedTicket(jobTitle: "Hold Job");
        MoveTicket(rejected.TicketId, AddStage(rejected.JobId, StageKindConstants.Rejected, "Not Moving Forward", 90), DateTime.UtcNow);
        MoveTicket(hold.TicketId, AddStage(hold.JobId, StageKindConstants.OnHold, "On Hold", 91), DateTime.UtcNow);

        var home = await BuildApplications().GetHome();
        var all = await BuildApplications().List();

        Assert.Equal(["Hold Job", "Live Job"], home.ActiveApplications.Select(x => x.JobTitle).Order().ToArray());
        Assert.Equal(3, all.Items.Count);
        Assert.Contains(all.Items, x => x.Id == rejected.TicketId && x.StageKind == StageKindConstants.Rejected);
        Assert.NotNull(live);
    }

    [Fact]
    public async Task Home_WithNoCandidateRowForTheEmail_IsNotFound()
    {
        SignInCandidate("nobody@example.com");

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApplications().GetHome());
    }

    [Fact]
    public async Task Home_ForASessionOfAnotherTenant_ReturnsNothingEvenWithAMatchingEmail()
    {
        SeedTicket();
        SignInCandidate(CandidateEmail, Guid.NewGuid());

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApplications().GetHome());
        Assert.Empty((await BuildApplications().List()).Items);
    }

    // ---------- list ----------

    [Fact]
    public async Task List_TwoPeopleInOneTenant_NeverSeeEachOthersApplications_AndEmailIsCaseInsensitive()
    {
        SeedTicket(CandidateEmail, jobTitle: "Nia Job");
        SeedTicket(Other.ToUpperInvariant(), jobTitle: "Other Job");

        var nia = await BuildApplications().List();
        SignInCandidate(Other);
        var other = await BuildApplications().List();

        Assert.Equal("Nia Job", Assert.Single(nia.Items).JobTitle);
        Assert.Equal("Other Job", Assert.Single(other.Items).JobTitle);
    }

    [Fact]
    public async Task List_ShowsJobPlaceAndTheCandidateFacingStage_NewestFirst()
    {
        var older = SeedTicket(jobTitle: "Older");
        var newer = SeedTicket(jobTitle: "Newer");
        using (var context = OpenTenantContext())
        {
            var job = context.Job.Single(x => x.Id == newer.JobId);
            job.Facility = "St Mary";
            job.Location = "Dallas, TX";
            context.Ticket.Single(x => x.Id == older.TicketId).GetType().GetProperty("CreatedTimestamp")!.SetValue(context.Ticket.Single(x => x.Id == older.TicketId), DateTime.UtcNow.AddDays(-5));
            context.SaveChanges();
        }
        MoveTicket(newer.TicketId, AddStage(newer.JobId, StageKindConstants.Active, "Interviewing", 80), DateTime.UtcNow);

        var items = (await BuildApplications().List()).Items;

        Assert.Equal(["Newer", "Older"], items.Select(x => x.JobTitle).ToArray());
        Assert.Equal("Interviewing", items[0].StageLabel);
        Assert.Equal("St Mary", items[0].Facility);
        Assert.Equal("Dallas, TX", items[0].Location);
    }

    // ---------- detail ----------

    [Fact]
    public async Task Detail_AnotherCandidatesApplication_IsNotFound()
    {
        var theirs = SeedTicket(Other);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApplications().Get(theirs.TicketId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApplications().Get(Guid.NewGuid()));
    }

    [Fact]
    public async Task Detail_TheTimelineShowsOnlyCandidateFacingStages_AsLabelsAndTimes_NeverNotesOrActors()
    {
        var seeded = SeedTicket();
        var t0 = DateTime.UtcNow.AddDays(-10);
        var internalOnly = AddStage(seeded.JobId, StageKindConstants.Active, null, 70);
        var screening = AddStage(seeded.JobId, StageKindConstants.Active, "Under Review", 71);
        var screening2 = AddStage(seeded.JobId, StageKindConstants.Active, "Under Review", 72);
        var interview = AddStage(seeded.JobId, StageKindConstants.Active, "Interviewing", 73);
        var hired = AddStage(seeded.JobId, StageKindConstants.Hired, null, 74);
        MoveTicket(seeded.TicketId, internalOnly, t0.AddDays(1));
        MoveTicket(seeded.TicketId, screening, t0.AddDays(2));
        MoveTicket(seeded.TicketId, screening2, t0.AddDays(3));
        MoveTicket(seeded.TicketId, interview, t0.AddDays(4));
        MoveTicket(seeded.TicketId, hired, t0.AddDays(5));
        using (var context = OpenTenantContext())
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = seeded.TicketId, ToStageId = interview, OccurredAt = t0.AddDays(3.5), WasSkipped = true });
            context.SaveChanges();
        }

        var detail = await BuildApplications().Get(seeded.TicketId);

        Assert.Equal(["Under Review", "Interviewing", "Hired"], detail.Timeline.Select(x => x.Label).ToArray());
        Assert.Equal(t0.AddDays(2), detail.Timeline[0].OccurredAt);
        Assert.Equal(StageKindConstants.Hired, detail.Timeline[^1].Kind);
        Assert.Equal("Hired", detail.Application.StageLabel);
        var json = System.Text.Json.JsonSerializer.Serialize(detail);
        Assert.DoesNotContain("INTERNAL-NOTE-SECRET", json);
        Assert.DoesNotContain("Internal Active", json);
    }

    [Fact]
    public async Task Detail_ATicketWithNoTransitionLog_ShowsItsCurrentStageAsTheOneStep()
    {
        var seeded = SeedTicket();

        var detail = await BuildApplications().Get(seeded.TicketId);

        var step = Assert.Single(detail.Timeline);
        Assert.Equal(detail.Application.StageLabel, step.Label);
    }

    [Fact]
    public async Task Detail_CarriesJobDetails_PendingActions_AndUpcomingInterviewsOnly()
    {
        var seeded = SeedTicket(jobRecruiter: UserId);
        using (var context = OpenTenantContext())
        {
            var job = context.Job.Single(x => x.Id == seeded.JobId);
            job.Facility = "St Mary";
            job.Location = "Dallas, TX";
            job.Specialty = "ICU";
            job.Shift = "Nights";
            job.Summary = "Night shift ICU";
            job.Description = "<p>Care for patients</p>";
            context.InterviewPanel.AddRange(
                new TenantEntity.InterviewPanel { TicketId = seeded.TicketId, ScheduledStart = DateTime.UtcNow.AddDays(1), ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1), Location = "https://meet.example.com/x", Notes = "INTERVIEWER-ONLY-NOTE" },
                new TenantEntity.InterviewPanel { TicketId = seeded.TicketId, ScheduledStart = DateTime.UtcNow.AddDays(-2), ScheduledEnd = DateTime.UtcNow.AddDays(-2).AddHours(1) },
                new TenantEntity.InterviewPanel { TicketId = seeded.TicketId, ScheduledStart = DateTime.UtcNow.AddDays(2), ScheduledEnd = DateTime.UtcNow.AddDays(2).AddHours(1), Status = InterviewPanelStatusConstants.Cancelled });
            context.SaveChanges();
        }
        var slot = SeedSlotOffer(seeded.TicketId);

        var detail = await BuildApplications().Get(seeded.TicketId);

        Assert.Equal(seeded.JobId, detail.Job.JobId);
        Assert.Equal("ICU RN, Dallas", detail.Job.Title);
        Assert.Equal("ICU", detail.Job.Specialty);
        Assert.Equal("Nights", detail.Job.Shift);
        Assert.Equal("<p>Care for patients</p>", detail.Job.Description);
        var action = Assert.Single(detail.Application.PendingActions);
        Assert.Equal(slot.OfferId, action.ReferenceId);
        var interview = Assert.Single(detail.UpcomingInterviews);
        Assert.Equal("https://meet.example.com/x", interview.Location);
        var json = System.Text.Json.JsonSerializer.Serialize(detail);
        Assert.DoesNotContain("INTERVIEWER-ONLY-NOTE", json);
        Assert.DoesNotContain(UserId.ToString(), json);
    }

    [Fact]
    public async Task Detail_OutcomeReasonIsShownOnlyWhenTheCompanyAllowsIt()
    {
        var seeded = SeedTicket();
        var rejected = AddStage(seeded.JobId, StageKindConstants.Rejected, "Not Moving Forward", 95);
        var reason = Guid.NewGuid();
        using (var context = OpenTenantContext())
        {
            var outcome = new TenantEntity.OutcomeReason { Name = "Position filled", StageKind = StageKindConstants.Rejected };
            context.OutcomeReason.Add(outcome);
            context.SaveChanges();
            reason = outcome.Id;
        }
        MoveTicket(seeded.TicketId, rejected, DateTime.UtcNow);
        using (var context = OpenTenantContext())
        {
            context.TicketStageTransition.Single(x => x.ToStageId == rejected).OutcomeReasonId = reason;
            context.SaveChanges();
        }

        Assert.Null((await BuildApplications().Get(seeded.TicketId)).Application.OutcomeReasonName);

        using (var context = OpenTenantContext())
        {
            context.Company.Single().ShowOutcomeReasonToCandidates = true;
            context.SaveChanges();
        }
        Assert.Equal("Position filled", (await BuildApplications().Get(seeded.TicketId)).Application.OutcomeReasonName);
    }

    // ---------- Chunk 57b: facility and client ids alongside the text ----------

    [Fact]
    public async Task ListAndDetail_CarryTheFacilityAndClientIds_BesideTheUnchangedFacilityText()
    {
        SeedTicket(jobTitle: "Text only");
        var linked = SeedTicket(jobTitle: "At Mercy");
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", "Mercy North", linked.JobId);

        var items = (await BuildApplications().List()).Items;
        var mercy = items.Single(x => x.JobTitle == "At Mercy");
        var textOnly = items.Single(x => x.JobTitle == "Text only");
        var detail = await BuildApplications().Get(linked.TicketId);

        Assert.Equal("Mercy North", mercy.Facility);
        Assert.Equal(facilityId, mercy.FacilityId);
        Assert.Equal(clientId, mercy.ClientId);
        Assert.Equal("Mercy North", detail.Job.Facility);
        Assert.Equal(facilityId, detail.Job.FacilityId);
        Assert.Equal(clientId, detail.Job.ClientId);
        Assert.Null(textOnly.FacilityId);
        Assert.Null(textOnly.ClientId);
    }
}
