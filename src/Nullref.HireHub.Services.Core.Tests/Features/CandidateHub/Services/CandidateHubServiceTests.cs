using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateHub.Services;

/// <summary>CANDIDATE-HUB-PLAN.md §2.3/§2.5/§4 — CandidateHubService. The caller is only ever the
/// ICandidateContextService (tenant + email of the session); "another tenant" is a second, separate
/// in-memory tenant database, exactly as CandidateAuthServiceTests does it.</summary>
public class CandidateHubServiceTests : TestBase
{
    private const string Jane = "jane@example.com";

    private CandidateContextService _candidate = new();

    public CandidateHubServiceTests()
    {
        SignInAsCandidate(Jane);
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme Test Co", LogoUrl = "https://cdn.example.com/logo.png", PrimaryColorHex = "#112233" });
        context.SaveChanges();
    }

    private void SignInAsCandidate(string email, string slug = "acme")
        => _candidate = new CandidateContextService { Email = email, TenantId = TenantId, Slug = slug };

    private CandidateHubService BuildService() => GetService<CandidateHubService>(_candidate);

    private void SetShowOutcomeReason(bool value)
    {
        using var context = OpenTenantContext();
        context.Company.Single().ShowOutcomeReasonToCandidates = value;
        context.SaveChanges();
    }

    // ---------- fixtures ----------

    private static void SetCreated(TenantDataContextType context, object entity, DateTime createdAt)
    {
        entity.GetType().GetProperty("CreatedTimestamp")!.SetValue(entity, createdAt);
        context.SaveChanges();
    }

    private static Guid AddCandidate(TenantDataContextType context, string firstName, string? email, DateTime? createdAt = null)
    {
        var candidate = new TenantEntity.Candidate { FirstName = firstName, LastName = "Test", Email = email };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        if (createdAt != null)
            SetCreated(context, candidate, createdAt.Value);
        return candidate.Id;
    }

    private static Guid AddJob(TenantDataContextType context, string title)
    {
        var job = new TenantEntity.Job { Title = title, PipelineId = context.Pipeline.Single(x => x.IsDefault).Id };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private static Guid FirstStageId(TenantDataContextType context, StageKindConstants kind = StageKindConstants.Active)
        => context.PipelineStage.Where(x => x.Kind == kind).OrderBy(x => x.Ordinal).First().Id;

    private static Guid AddStage(TenantDataContextType context, Guid jobId, StageKindConstants kind, string? candidateFacingName = null)
    {
        var pipelineId = context.Job.Single(x => x.Id == jobId).PipelineId;
        var stage = new TenantEntity.PipelineStage
        {
            PipelineId = pipelineId,
            Name = $"Custom {kind}",
            CandidateFacingName = candidateFacingName,
            Ordinal = 50 + context.PipelineStage.Count(x => x.PipelineId == pipelineId),
            Kind = kind,
        };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    private static Guid AddTicket(TenantDataContextType context, Guid candidateId, Guid jobId, Guid? stageId = null, DateTime? createdAt = null, Guid? assignedTo = null)
    {
        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidateId,
            JobId = jobId,
            CurrentStageId = stageId ?? FirstStageId(context),
            AssignedToUserId = assignedTo,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        if (createdAt != null)
            SetCreated(context, ticket, createdAt.Value);
        return ticket.Id;
    }

    /// <summary>A ticket for <paramref name="email"/> on a fresh job, in the default first stage.</summary>
    private Guid SeedApplication(string? email, string jobTitle, DateTime? createdAt = null, string firstName = "Jane")
    {
        using var context = OpenTenantContext();
        var candidateId = AddCandidate(context, firstName, email);
        return AddTicket(context, candidateId, AddJob(context, jobTitle), createdAt: createdAt);
    }

    // ---------- scoping ----------

    [Fact]
    public async Task GetApplications_TwoPeopleInOneTenant_NeverSeeEachOthersTickets()
    {
        SeedApplication(Jane, "Jane's Job");
        SeedApplication("john@example.com", "John's Job", firstName: "John");

        var janes = await BuildService().GetApplications();
        SignInAsCandidate("john@example.com");
        var johns = await BuildService().GetApplications();

        Assert.Equal("Jane's Job", Assert.Single(janes.Items).JobTitle);
        Assert.Equal("John's Job", Assert.Single(johns.Items).JobTitle);
    }

    [Fact]
    public async Task GetApplications_SameEmailOnTwoCandidateRows_MergesNewestFirst()
    {
        var now = DateTime.UtcNow;
        SeedApplication(Jane, "Older Job", now.AddDays(-10));
        SeedApplication(Jane, "Newest Job", now.AddDays(-1));
        SeedApplication(Jane, "Middle Job", now.AddDays(-5));

        var result = await BuildService().GetApplications();

        Assert.Equal(["Newest Job", "Middle Job", "Older Job"], result.Items.Select(x => x.JobTitle).ToArray());
    }

    [Fact]
    public async Task GetApplications_TwoTicketsOnOneCandidateRow_BothReturned()
    {
        using (var context = OpenTenantContext())
        {
            var candidateId = AddCandidate(context, "Jane", Jane);
            AddTicket(context, candidateId, AddJob(context, "First Job"));
            AddTicket(context, candidateId, AddJob(context, "Second Job"));
        }

        var result = await BuildService().GetApplications();

        Assert.Equal(2, result.Items.Count);
    }

    [Theory]
    [InlineData("JANE@EXAMPLE.COM")]
    [InlineData("Jane@Example.com")]
    public async Task GetApplications_EmailMatchIsCaseInsensitive(string storedEmail)
    {
        SeedApplication(storedEmail, "Some Job");

        var result = await BuildService().GetApplications();

        Assert.Single(result.Items);
    }

    [Fact]
    public async Task GetApplications_MatchesOnlyTheExactEmail_NotSubstringsOrOtherAddresses()
    {
        SeedApplication("jane@example.com.au", "Lookalike Job");
        SeedApplication("xjane@example.com", "Prefix Job");
        SeedApplication(null, "No Email Job");

        var result = await BuildService().GetApplications();

        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task GetApplications_OtherTenantsDataWithTheSameEmail_IsNeverReturned()
    {
        SeedApplication(Jane, "Acme Job");

        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-other-{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var otherTenantId = Guid.NewGuid();
        using (var other = TenantDataContextType.Create(otherOptions, otherTenantId))
        {
            other.Database.EnsureCreated();
            await new TenantSeedDataService().Seed(other);
            other.Company.Add(new TenantEntity.Company { Name = "Other Co" });
            other.SaveChanges();
            AddTicket(other, AddCandidate(other, "Jane", Jane), AddJob(other, "Other Tenant Job"));
        }

        // Acme's session sees only Acme.
        Assert.Equal("Acme Job", Assert.Single((await BuildService().GetApplications()).Items).JobTitle);

        // The other tenant's session (its own ambient tenant + its own token) sees only its own.
        var otherService = new CandidateHubService(
            new ServiceConfiguration(TenantDataContextType.Create(otherOptions, otherTenantId), NullLoggerFactory.Instance, new UserContextModel { TenantId = otherTenantId }),
            new CandidateContextService { Email = Jane, TenantId = otherTenantId, Slug = "other" });
        Assert.Equal("Other Tenant Job", Assert.Single((await otherService.GetApplications()).Items).JobTitle);
        Assert.Equal("Other Co", (await otherService.GetMe()).CompanyName);
    }

    [Fact]
    public async Task GetApplications_SessionForADifferentTenantThanTheAmbientOne_FailsClosed()
    {
        SeedApplication(Jane, "Acme Job");
        _candidate = new CandidateContextService { Email = Jane, TenantId = Guid.NewGuid(), Slug = "acme" };

        Assert.Empty((await BuildService().GetApplications()).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetMe());
    }

    [Fact]
    public async Task NoCandidateContext_SeesNothing()
    {
        SeedApplication(Jane, "Acme Job");
        _candidate = new CandidateContextService();

        Assert.Empty((await BuildService().GetApplications()).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetMe());
    }

    [Fact]
    public async Task CandidateWithNoMatchingRows_GetsAnEmptyListAndNotFoundForMe()
    {
        SeedApplication("someone.else@example.com", "Other Job");

        Assert.Empty((await BuildService().GetApplications()).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetMe());
    }

    [Fact]
    public async Task CandidateWithARowButNoTickets_GetsAnEmptyListButStillAProfile()
    {
        using (var context = OpenTenantContext())
            AddCandidate(context, "Jane", Jane);

        Assert.Empty((await BuildService().GetApplications()).Items);
        Assert.Equal("Jane", (await BuildService().GetMe()).FirstName);
    }

    // ---------- GetMe ----------

    [Fact]
    public async Task GetMe_UsesTheMostRecentlyCreatedRowsFirstNameAndTheCompanyBranding()
    {
        using (var context = OpenTenantContext())
        {
            AddCandidate(context, "OldName", Jane, DateTime.UtcNow.AddDays(-30));
            AddCandidate(context, "NewName", "JANE@example.com", DateTime.UtcNow.AddDays(-1));
            AddCandidate(context, "Somebody", "somebody@example.com", DateTime.UtcNow);
        }

        var me = await BuildService().GetMe();

        Assert.Equal("NewName", me.FirstName);
        Assert.Equal(Jane, me.Email);
        Assert.Equal("Acme Test Co", me.CompanyName);
        Assert.Equal("https://cdn.example.com/logo.png", me.CompanyLogoUrl);
        Assert.Equal("#112233", me.CompanyPrimaryColorHex);
        Assert.Equal("acme", me.TenantSlug);
    }

    // ---------- status mapping (shared with the portal) ----------

    [Fact]
    public async Task GetApplications_MapsStageLabelContactAndDates()
    {
        Guid ticketId;
        var userId = Guid.NewGuid();
        var appliedAt = DateTime.UtcNow.AddDays(-4);
        var enteredAt = DateTime.UtcNow.AddDays(-2);
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Add(new TenantEntity.UserAccount(userId) { FirstName = "Rita", LastName = "Recruiter", Email = "rita@example.com" });
            context.SaveChanges();
            var jobId = AddJob(context, "Staff Engineer");
            var stageId = AddStage(context, jobId, StageKindConstants.Active, "Application Received");
            ticketId = AddTicket(context, AddCandidate(context, "Jane", Jane), jobId, stageId, appliedAt, userId);
            var ticket = context.Ticket.Single(x => x.Id == ticketId);
            ticket.CurrentStageEnteredAt = enteredAt;
            context.SaveChanges();
        }

        var item = Assert.Single((await BuildService().GetApplications()).Items);

        Assert.Equal("Staff Engineer", item.JobTitle);
        Assert.Equal("Application Received", item.StageLabel);
        Assert.Equal(StageKindConstants.Active, item.StageKind);
        Assert.Equal("Rita Recruiter", item.ContactName);
        Assert.Equal("rita@example.com", item.ContactEmail);
        Assert.Equal(appliedAt, item.AppliedAt);
        Assert.Equal(enteredAt, item.EnteredStageAt);
        Assert.Null(item.OutcomeReasonName);
        Assert.Empty(item.PendingActions);
    }

    [Fact]
    public async Task GetApplications_NoAssignedRecruiterAndNoCandidateFacingName_UsesKindFallbackAndNoContact()
    {
        using (var context = OpenTenantContext())
        {
            var jobId = AddJob(context, "Some Job");
            AddTicket(context, AddCandidate(context, "Jane", Jane), jobId, AddStage(context, jobId, StageKindConstants.OnHold));
        }

        var item = Assert.Single((await BuildService().GetApplications()).Items);

        Assert.Equal("On Hold", item.StageLabel);
        Assert.Null(item.ContactName);
        Assert.Null(item.ContactEmail);
    }

    public static IEnumerable<object[]> OutcomeReasonVisibilityCases()
    {
        // (targetKind, showOutcomeReasonToCandidates, expectReasonVisible)
        yield return [StageKindConstants.Rejected, true, true];
        yield return [StageKindConstants.Rejected, false, false];
        yield return [StageKindConstants.Withdrawn, true, true];
        yield return [StageKindConstants.Withdrawn, false, false];
        yield return [StageKindConstants.Active, true, false];
        yield return [StageKindConstants.Hired, true, false];
        yield return [StageKindConstants.OnHold, true, false];
    }

    [Theory]
    [MemberData(nameof(OutcomeReasonVisibilityCases))]
    public async Task GetApplications_OutcomeReason_OnlyVisibleForRejectedOrWithdrawnWhenTheCompanySettingIsOn(
        StageKindConstants kind, bool showOutcomeReason, bool expectVisible)
    {
        SetShowOutcomeReason(showOutcomeReason);
        using (var context = OpenTenantContext())
        {
            var jobId = AddJob(context, "Some Job");
            var stageId = AddStage(context, jobId, kind);
            var ticketId = AddTicket(context, AddCandidate(context, "Jane", Jane), jobId, stageId);
            var reason = new TenantEntity.OutcomeReason { Name = "Position filled", StageKind = kind };
            context.OutcomeReason.Add(reason);
            context.SaveChanges();
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticketId,
                ToStageId = stageId,
                OccurredAt = DateTime.UtcNow,
                OutcomeReasonId = reason.Id,
            });
            context.SaveChanges();
        }

        var item = Assert.Single((await BuildService().GetApplications()).Items);

        Assert.Equal(expectVisible ? "Position filled" : null, item.OutcomeReasonName);
    }

    [Fact]
    public async Task GetApplications_OutcomeReason_IsTheOneOnTheTransitionIntoTheCurrentStage()
    {
        SetShowOutcomeReason(true);
        using (var context = OpenTenantContext())
        {
            var jobId = AddJob(context, "Some Job");
            var rejectedId = AddStage(context, jobId, StageKindConstants.Rejected);
            var ticketId = AddTicket(context, AddCandidate(context, "Jane", Jane), jobId, rejectedId);
            var stale = new TenantEntity.OutcomeReason { Name = "Stale reason", StageKind = StageKindConstants.Rejected };
            var current = new TenantEntity.OutcomeReason { Name = "Current reason", StageKind = StageKindConstants.Rejected };
            context.OutcomeReason.AddRange(stale, current);
            context.SaveChanges();
            var earlier = DateTime.UtcNow.AddDays(-3);
            context.TicketStageTransition.AddRange(
                // An earlier rejection that was later reversed, then the real, most recent one.
                new TenantEntity.TicketStageTransition { TicketId = ticketId, ToStageId = rejectedId, OccurredAt = earlier, OutcomeReasonId = stale.Id },
                new TenantEntity.TicketStageTransition { TicketId = ticketId, ToStageId = rejectedId, OccurredAt = earlier.AddDays(2), OutcomeReasonId = current.Id },
                // A reason recorded on a transition into some other stage must never be picked.
                new TenantEntity.TicketStageTransition { TicketId = ticketId, ToStageId = FirstStageId(context), OccurredAt = DateTime.UtcNow, OutcomeReasonId = stale.Id });
            context.SaveChanges();
        }

        var item = Assert.Single((await BuildService().GetApplications()).Items);

        Assert.Equal("Current reason", item.OutcomeReasonName);
    }

    [Fact]
    public async Task GetApplications_AgreesWithThePortalForTheSameTicket()
    {
        SetShowOutcomeReason(true);
        Guid ticketId;
        using (var context = OpenTenantContext())
        {
            var jobId = AddJob(context, "Portal Parity Job");
            var withdrawnId = AddStage(context, jobId, StageKindConstants.Withdrawn);
            ticketId = AddTicket(context, AddCandidate(context, "Jane", Jane), jobId, withdrawnId);
            var reason = new TenantEntity.OutcomeReason { Name = "Changed my mind", StageKind = StageKindConstants.Withdrawn };
            context.OutcomeReason.Add(reason);
            context.SaveChanges();
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticketId,
                ToStageId = withdrawnId,
                OccurredAt = DateTime.UtcNow,
                OutcomeReasonId = reason.Id,
            });
            context.SaveChanges();
        }
        string portalToken;
        using (var context = OpenTenantContext())
            portalToken = context.Ticket.Single(x => x.Id == ticketId).PortalToken;

        var portal = await GetTicketService().GetPublicStatus(portalToken);
        var hub = Assert.Single((await BuildService().GetApplications()).Items);

        Assert.Equal(portal.JobTitle, hub.JobTitle);
        Assert.Equal(portal.StageLabel, hub.StageLabel);
        Assert.Equal(portal.StageKind, hub.StageKind);
        Assert.Equal(portal.ContactName, hub.ContactName);
        Assert.Equal(portal.ContactEmail, hub.ContactEmail);
        Assert.Equal(portal.OutcomeReasonName, hub.OutcomeReasonName);
        Assert.Equal("Changed my mind", hub.OutcomeReasonName);
    }

    // ---------- pending actions ----------

    private void SeedSlotOffer(Guid ticketId, string token, InterviewSlotOfferStatusConstants status, DateTime expiresAt)
    {
        using var context = OpenTenantContext();
        context.InterviewSlotOffer.Add(new TenantEntity.InterviewSlotOffer
        {
            TicketId = ticketId,
            Token = token,
            Status = status,
            ExpiresAt = expiresAt,
            CreatedByUserId = Guid.NewGuid(),
        });
        context.SaveChanges();
    }

    private void SeedOffer(Guid ticketId, OfferStatusConstants status, string? token)
    {
        using var context = OpenTenantContext();
        context.Offer.Add(new TenantEntity.Offer
        {
            TicketId = ticketId,
            Status = status,
            Token = token,
            CompensationAmount = 1000,
            StartDate = DateTime.UtcNow.AddDays(30),
        });
        context.SaveChanges();
    }

    [Fact]
    public async Task PendingActions_OpenUnexpiredSlotOffer_IsAScheduleInterviewAction()
    {
        var ticketId = SeedApplication(Jane, "Some Job");
        var expiresAt = DateTime.UtcNow.AddDays(3);
        SeedSlotOffer(ticketId, "slot-token-1", InterviewSlotOfferStatusConstants.Open, expiresAt);

        var action = Assert.Single(Assert.Single((await BuildService().GetApplications()).Items).PendingActions);

        Assert.Equal(CandidatePendingActionKindConstants.ScheduleInterview, action.Kind);
        Assert.Equal("slot-token-1", action.Token);
        Assert.Equal(expiresAt, action.ExpiresAt);
    }

    [Theory]
    [InlineData(InterviewSlotOfferStatusConstants.Open, -1)]
    [InlineData(InterviewSlotOfferStatusConstants.Fulfilled, 3)]
    [InlineData(InterviewSlotOfferStatusConstants.Cancelled, 3)]
    public async Task PendingActions_ExpiredFulfilledOrCancelledSlotOffer_IsNotListed(InterviewSlotOfferStatusConstants status, int expiresInDays)
    {
        var ticketId = SeedApplication(Jane, "Some Job");
        SeedSlotOffer(ticketId, "slot-token-x", status, DateTime.UtcNow.AddDays(expiresInDays));

        Assert.Empty(Assert.Single((await BuildService().GetApplications()).Items).PendingActions);
    }

    [Fact]
    public async Task PendingActions_ExtendedOfferWithToken_IsARespondToOfferAction()
    {
        var ticketId = SeedApplication(Jane, "Some Job");
        SeedOffer(ticketId, OfferStatusConstants.Extended, "offer-token-1");

        var action = Assert.Single(Assert.Single((await BuildService().GetApplications()).Items).PendingActions);

        Assert.Equal(CandidatePendingActionKindConstants.RespondToOffer, action.Kind);
        Assert.Equal("offer-token-1", action.Token);
        Assert.Null(action.ExpiresAt);
    }

    [Theory]
    [InlineData(OfferStatusConstants.Draft)]
    [InlineData(OfferStatusConstants.PendingApproval)]
    [InlineData(OfferStatusConstants.Approved)]
    [InlineData(OfferStatusConstants.Accepted)]
    [InlineData(OfferStatusConstants.Declined)]
    [InlineData(OfferStatusConstants.Rescinded)]
    public async Task PendingActions_OfferThatIsNotAwaitingTheCandidate_IsNotListed(OfferStatusConstants status)
    {
        var ticketId = SeedApplication(Jane, "Some Job");
        SeedOffer(ticketId, status, "offer-token-x");

        Assert.Empty(Assert.Single((await BuildService().GetApplications()).Items).PendingActions);
    }

    [Fact]
    public async Task PendingActions_ExtendedOfferWithoutAToken_IsNotListed()
    {
        var ticketId = SeedApplication(Jane, "Some Job");
        SeedOffer(ticketId, OfferStatusConstants.Extended, null);

        Assert.Empty(Assert.Single((await BuildService().GetApplications()).Items).PendingActions);
    }

    [Fact]
    public async Task PendingActions_BelongOnlyToTheirOwnTicketAndNeverToAnotherCandidate()
    {
        var janesTicket = SeedApplication(Jane, "Jane's Job");
        var johnsTicket = SeedApplication("john@example.com", "John's Job", firstName: "John");
        SeedSlotOffer(johnsTicket, "johns-slot-token", InterviewSlotOfferStatusConstants.Open, DateTime.UtcNow.AddDays(2));
        SeedOffer(johnsTicket, OfferStatusConstants.Extended, "johns-offer-token");
        SeedOffer(janesTicket, OfferStatusConstants.Extended, "janes-offer-token");

        var item = Assert.Single((await BuildService().GetApplications()).Items);

        Assert.Equal("Jane's Job", item.JobTitle);
        Assert.Equal(["janes-offer-token"], item.PendingActions.Select(x => x.Token).ToArray());
    }
}
