using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Offer.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;

/// <summary>Session-authorised offer reading, acceptance (typed-name e-sign) and decline: the same core as the token page, authorised by candidate identity. Internal approval
/// state never leaks, someone else's offer is a 404, a closed one a 409.</summary>
public class CandidateOfferServiceTests : CandidateMobileTestBase
{
    // ---------- read ----------

    [Fact]
    public async Task Get_AnExtendedOffer_ReturnsTheLetterTheTermsAndTheDeclineChoices_NotInternalFields()
    {
        var seeded = SeedTicket(jobTitle: "ICU RN");
        var offerId = SeedOffer(seeded.TicketId);
        var reasonId = SeedDeclineReason("Accepted another offer");

        var offer = await BuildOffers().Get(offerId);

        Assert.Equal(offerId, offer.Id);
        Assert.Equal("ICU RN", offer.JobTitle);
        Assert.Equal("Acme Staffing", offer.CompanyName);
        Assert.Equal(OfferStatusConstants.Extended, offer.Status);
        Assert.Equal("Your offer", offer.RenderedSubject);
        Assert.Equal("Welcome aboard", offer.RenderedBody);
        Assert.Equal(120000m, offer.CompensationAmount);
        Assert.Equal("USD", offer.CompensationCurrency);
        Assert.Equal(reasonId, Assert.Single(offer.DeclineReasons).Id);
        var json = System.Text.Json.JsonSerializer.Serialize(offer);
        Assert.DoesNotContain("INTERNAL-REJECTION-REASON", json);
        Assert.DoesNotContain("offer-token", json);
    }

    [Theory]
    [InlineData(OfferStatusConstants.Draft)]
    [InlineData(OfferStatusConstants.PendingApproval)]
    [InlineData(OfferStatusConstants.Approved)]
    [InlineData(OfferStatusConstants.Rejected)]
    [InlineData(OfferStatusConstants.Rescinded)]
    public async Task Get_AnOfferThatWasNeverExtendedOrWasRescinded_IsNotFound(OfferStatusConstants status)
    {
        var offerId = SeedOffer(SeedTicket().TicketId, status);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildOffers().Get(offerId));
    }

    [Fact]
    public async Task Get_AnotherCandidatesOffer_AndAForeignTenantSession_AreNotFound()
    {
        var theirs = SeedOffer(SeedTicket(Other).TicketId);
        var mine = SeedOffer(SeedTicket().TicketId);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildOffers().Get(theirs));
        SignInCandidate(CandidateEmail, Guid.NewGuid());
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildOffers().Get(mine));
    }

    // ---------- accept ----------

    [Fact]
    public async Task Accept_StampsTheTypedNameAndTime_ReturnsTheAcceptedOffer_AndNotifiesTheOwners()
    {
        var seeded = SeedTicket(jobRecruiter: UserId);
        var offerId = SeedOffer(seeded.TicketId);
        var before = DateTime.UtcNow;

        var result = await BuildOffers().Accept(offerId, new AcceptOfferModel { SignedByName = "Nia Nurse" });

        Assert.Equal(OfferStatusConstants.Accepted, result.Status);
        Assert.Equal("Nia Nurse", result.SignedByName);
        Assert.True(result.SignedAt >= before);
        Assert.Empty(result.DeclineReasons);
        using var context = OpenTenantContext();
        var row = context.Offer.Single(x => x.Id == offerId);
        Assert.Equal("Nia Nurse", row.SignedByName);
        var notification = Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.CandidateActionDone);
        Assert.Equal("OfferAccepted", notification.DataJson["action"]);
        Assert.Equal(StaffParty(UserId), notification.PartyId);
        Assert.NotEmpty(context.AuditEntry);
    }

    [Fact]
    public async Task Accept_NeedsAName()
    {
        var offerId = SeedOffer(SeedTicket().TicketId);

        await Assert.ThrowsAnyAsync<Exception>(() => BuildOffers().Accept(offerId, new AcceptOfferModel { SignedByName = "  " }));

        using var context = OpenTenantContext();
        Assert.Equal(OfferStatusConstants.Extended, context.Offer.Single().Status);
    }

    [Fact]
    public async Task Accept_AnotherCandidatesOffer_IsNotFound_AndAnAnsweredOneIsA409()
    {
        var theirs = SeedOffer(SeedTicket(Other).TicketId);
        var mine = SeedOffer(SeedTicket().TicketId);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildOffers().Accept(theirs, new AcceptOfferModel { SignedByName = "Nia Nurse" }));
        await BuildOffers().Accept(mine, new AcceptOfferModel { SignedByName = "Nia Nurse" });
        var again = await Assert.ThrowsAsync<ConflictException>(() => BuildOffers().Accept(mine, new AcceptOfferModel { SignedByName = "Nia Nurse" }));
        var declineAfter = await Assert.ThrowsAsync<ConflictException>(() => BuildOffers().Decline(mine, new DeclineOfferModel()));

        Assert.Equal("offer_not_open", again.Code);
        Assert.Equal("offer_not_open", declineAfter.Code);
        using var context = OpenTenantContext();
        Assert.Equal(OfferStatusConstants.Extended, context.Offer.Single(x => x.Id == theirs).Status);
    }

    [Fact]
    public async Task Accept_AForeignTenantSession_IsRefused()
    {
        var offerId = SeedOffer(SeedTicket().TicketId);
        SignInCandidate(CandidateEmail, Guid.NewGuid());

        await Assert.ThrowsAsync<ForbiddenException>(() => BuildOffers().Accept(offerId, new AcceptOfferModel { SignedByName = "Nia Nurse" }));
    }

    // ---------- decline ----------

    [Fact]
    public async Task Decline_WithAReason_RecordsItAndNotifiesTheOwners()
    {
        var seeded = SeedTicket(jobRecruiter: UserId);
        var offerId = SeedOffer(seeded.TicketId);
        var reasonId = SeedDeclineReason("Salary");

        var result = await BuildOffers().Decline(offerId, new DeclineOfferModel { OfferDeclineReasonId = reasonId });

        Assert.Equal(OfferStatusConstants.Declined, result.Status);
        Assert.NotNull(result.DeclinedAt);
        using var context = OpenTenantContext();
        Assert.Equal(reasonId, context.Offer.Single(x => x.Id == offerId).OfferDeclineReasonId);
        Assert.Equal("OfferDeclined", Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.CandidateActionDone).DataJson["action"]);
    }

    [Fact]
    public async Task Decline_WithoutAReason_Works_AndAnUnknownReasonIsRejectedBeforeAnythingChanges()
    {
        var offerId = SeedOffer(SeedTicket().TicketId);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildOffers().Decline(offerId, new DeclineOfferModel { OfferDeclineReasonId = Guid.NewGuid() }));
        using (var context = OpenTenantContext())
            Assert.Equal(OfferStatusConstants.Extended, context.Offer.Single().Status);

        var result = await BuildOffers().Decline(offerId, new DeclineOfferModel());

        Assert.Equal(OfferStatusConstants.Declined, result.Status);
    }

    [Fact]
    public async Task Decline_AnotherCandidatesOffer_IsNotFound()
    {
        var theirs = SeedOffer(SeedTicket(Other).TicketId);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildOffers().Decline(theirs, new DeclineOfferModel()));

        using var context = OpenTenantContext();
        Assert.Equal(OfferStatusConstants.Extended, context.Offer.Single().Status);
    }

    // ---------- token flow unchanged ----------

    [Fact]
    public async Task TheTokenFlowStillWorks_ThroughTheSameCore()
    {
        var seeded = SeedTicket(jobRecruiter: UserId);
        var offerId = SeedOffer(seeded.TicketId, token: "token-a");
        var declinedId = SeedOffer(SeedTicket().TicketId, token: "token-b");
        var service = BuildOfferService();

        var accepted = await service.Accept("token-a", new AcceptOfferModel { SignedByName = "Nia Nurse" });
        var declined = await service.Decline("token-b", new DeclineOfferModel());

        Assert.Equal(OfferStatusConstants.Accepted, accepted.Status);
        Assert.Equal(OfferStatusConstants.Declined, declined.Status);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.GetByToken("token-a"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Accept("nope", new AcceptOfferModel { SignedByName = "x" }));
        Assert.NotEqual(offerId, declinedId);
        Assert.Equal("OfferAccepted", Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.CandidateActionDone).DataJson["action"]);
    }
}
