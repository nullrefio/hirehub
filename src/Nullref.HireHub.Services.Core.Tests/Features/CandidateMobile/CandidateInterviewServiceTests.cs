using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Interview.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;

/// <summary>Session-authorised interview slot picking: the same pick as the token link (one shared core), but authorised by candidate identity. Includes the proof that the
/// token flow still behaves as before and that the two share their state.</summary>
public class CandidateInterviewServiceTests : CandidateMobileTestBase
{
    // ---------- read ----------

    [Fact]
    public async Task Get_ReturnsTheOfferWithOrderedOptions_AndNoInterviewerIdentity()
    {
        var seeded = SeedTicket(jobTitle: "ICU RN");
        var slot = SeedSlotOffer(seeded.TicketId, options: 3);

        var offer = await BuildInterviews().GetSlotOffer(slot.OfferId);

        Assert.Equal(slot.OfferId, offer.Id);
        Assert.Equal(seeded.TicketId, offer.TicketId);
        Assert.Equal("ICU RN", offer.JobTitle);
        Assert.Equal("Acme Staffing", offer.CompanyName);
        Assert.Equal(InterviewSlotOfferStatusConstants.Open, offer.Status);
        Assert.False(offer.IsExpired);
        Assert.Equal(slot.OptionIds, offer.Options.Select(x => x.Id).ToList());
        var json = System.Text.Json.JsonSerializer.Serialize(offer);
        Assert.DoesNotContain(UserId.ToString(), json);
        Assert.DoesNotContain(slot.Token, json);
    }

    [Fact]
    public async Task Get_AClosedOrExpiredOfferIsStillReadable_WithItsState()
    {
        var seeded = SeedTicket();
        var expired = SeedSlotOffer(seeded.TicketId, DateTime.UtcNow.AddDays(-1));
        var cancelled = SeedSlotOffer(seeded.TicketId, status: InterviewSlotOfferStatusConstants.Cancelled);

        Assert.True((await BuildInterviews().GetSlotOffer(expired.OfferId)).IsExpired);
        var read = await BuildInterviews().GetSlotOffer(cancelled.OfferId);
        Assert.Equal(InterviewSlotOfferStatusConstants.Cancelled, read.Status);
        Assert.False(read.IsExpired);
    }

    [Fact]
    public async Task Get_AnotherCandidatesOffer_UnknownOffer_AndAForeignTenantSession_AreNotFound()
    {
        var theirs = SeedSlotOffer(SeedTicket(Other).TicketId);
        var mine = SeedSlotOffer(SeedTicket().TicketId);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildInterviews().GetSlotOffer(theirs.OfferId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildInterviews().GetSlotOffer(Guid.NewGuid()));
        SignInCandidate(CandidateEmail, Guid.NewGuid());
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildInterviews().GetSlotOffer(mine.OfferId));
    }

    // ---------- select ----------

    [Fact]
    public async Task Select_CreatesThePanel_FulfilsTheOffer_AndNotifiesTheJobOwners()
    {
        var seeded = SeedTicket(jobRecruiter: UserId);
        var slot = SeedSlotOffer(seeded.TicketId);

        var confirmation = await BuildInterviews().SelectSlot(slot.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = slot.OptionIds[1] });

        using var context = OpenTenantContext();
        var offer = context.InterviewSlotOffer.Include(x => x.Options).Single(x => x.Id == slot.OfferId);
        Assert.Equal(InterviewSlotOfferStatusConstants.Fulfilled, offer.Status);
        Assert.True(offer.Options.Single(x => x.Id == slot.OptionIds[1]).WasSelected);
        var panel = context.InterviewPanel.Single(x => x.InterviewSlotOfferId == slot.OfferId);
        Assert.Equal(seeded.TicketId, panel.TicketId);
        Assert.Equal(panel.ScheduledStart, confirmation.ScheduledStart);

        var row = Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.CandidateActionDone);
        Assert.Equal(StaffParty(UserId), row.PartyId);
        Assert.Equal("SlotSelected", row.DataJson["action"]);
        AssertGeneric(row);
    }

    [Fact]
    public async Task Select_AnotherCandidatesOffer_IsNotFound_AndChangesNothing()
    {
        var slot = SeedSlotOffer(SeedTicket(Other).TicketId);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildInterviews().SelectSlot(slot.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = slot.OptionIds[0] }));

        using var context = OpenTenantContext();
        Assert.Equal(InterviewSlotOfferStatusConstants.Open, context.InterviewSlotOffer.Single(x => x.Id == slot.OfferId).Status);
        Assert.Empty(context.InterviewPanel);
    }

    [Fact]
    public async Task Select_AForeignTenantSession_IsRefused()
    {
        var slot = SeedSlotOffer(SeedTicket().TicketId);
        SignInCandidate(CandidateEmail, Guid.NewGuid());

        await Assert.ThrowsAsync<ForbiddenException>(() => BuildInterviews().SelectSlot(slot.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = slot.OptionIds[0] }));
    }

    [Fact]
    public async Task Select_AClosedOfferIsA409_AnExpiredOneToo_AndASecondPickCannotDoubleBook()
    {
        var seeded = SeedTicket();
        var cancelled = SeedSlotOffer(seeded.TicketId, status: InterviewSlotOfferStatusConstants.Cancelled);
        var expired = SeedSlotOffer(seeded.TicketId, DateTime.UtcNow.AddMinutes(-1));
        var open = SeedSlotOffer(seeded.TicketId);

        var closed = await Assert.ThrowsAsync<ConflictException>(() => BuildInterviews().SelectSlot(cancelled.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = cancelled.OptionIds[0] }));
        var lapsed = await Assert.ThrowsAsync<ConflictException>(() => BuildInterviews().SelectSlot(expired.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = expired.OptionIds[0] }));
        await BuildInterviews().SelectSlot(open.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = open.OptionIds[0] });
        var again = await Assert.ThrowsAsync<ConflictException>(() => BuildInterviews().SelectSlot(open.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = open.OptionIds[1] }));

        Assert.Equal("slot_offer_closed", closed.Code);
        Assert.Equal("slot_offer_expired", lapsed.Code);
        Assert.Equal("slot_offer_closed", again.Code);
        using var context = OpenTenantContext();
        Assert.Single(context.InterviewPanel);
    }

    [Fact]
    public async Task Select_AnOptionOfAnotherOffer_IsRejected_AndTheOfferStaysOpen()
    {
        var seeded = SeedTicket();
        var mine = SeedSlotOffer(seeded.TicketId);
        var other = SeedSlotOffer(seeded.TicketId);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildInterviews().SelectSlot(mine.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = other.OptionIds[0] }));
        await Assert.ThrowsAnyAsync<Exception>(() => BuildInterviews().SelectSlot(mine.OfferId, new SelectInterviewSlotModel()));

        using var context = OpenTenantContext();
        Assert.Equal(InterviewSlotOfferStatusConstants.Open, context.InterviewSlotOffer.Single(x => x.Id == mine.OfferId).Status);
    }

    // ---------- token flow unchanged, shared core ----------

    [Fact]
    public async Task TheTokenFlowStillWorks_AndAPickMadeByTheSessionClosesTheTokenLinkToo()
    {
        var seeded = SeedTicket(jobRecruiter: UserId);
        var viaSession = SeedSlotOffer(seeded.TicketId);
        var viaToken = SeedSlotOffer(seeded.TicketId);
        var tokens = BuildSlotOffers();

        await BuildInterviews().SelectSlot(viaSession.OfferId, new SelectInterviewSlotModel { InterviewSlotOptionId = viaSession.OptionIds[0] });
        var confirmation = await tokens.SelectSlot(viaToken.Token, new SelectInterviewSlotModel { InterviewSlotOptionId = viaToken.OptionIds[0] });

        Assert.NotEqual(default, confirmation.ScheduledStart);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => tokens.GetByToken(viaSession.Token));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => tokens.SelectSlot(viaSession.Token, new SelectInterviewSlotModel { InterviewSlotOptionId = viaSession.OptionIds[1] }));
        using var context = OpenTenantContext();
        Assert.Equal(2, context.InterviewPanel.Count());
        Assert.Equal(2, context.Notification.Count(x => x.Type == NotificationTypeConstants.CandidateActionDone));
    }
}
