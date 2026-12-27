using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateAvailability;

/// <summary>The daily "Is this still right?" job: one notification after 30 days without a confirmation, never repeated, restarted by a save or a confirmation, generic copy that opens the availability screen.</summary>
public class AvailabilityReminderServiceTests : AvailabilityTestBase
{
    [Fact]
    public async Task ACandidateConfirmedRecently_GetsNothing()
    {
        await BuildAvailability().Save(Valid());
        Age(29);

        Assert.Equal(0, await BuildReminders().SendStaleReminders());
        Assert.Empty(Checks());
    }

    [Fact]
    public async Task AfterThirtyDays_ThePersonGetsOneNotification_ThatOpensTheAvailabilityScreen_WithGenericCopy()
    {
        await BuildAvailability().Save(Valid());
        Age(30);

        Assert.Equal(1, await BuildReminders().SendStaleReminders());

        var row = Assert.Single(Checks());
        Assert.Equal(CandidateParty(CandidateEmail), row.PartyId);
        Assert.Equal(NotificationRoutes.CandidateAvailability, row.DataJson["route"]);
        AssertGeneric(row);
        Assert.DoesNotContain("TX", row.Title + row.Body);
        Assert.DoesNotContain("ICU", row.Title + row.Body);
        Assert.NotNull(Row().StaleReminderSentAt);
    }

    [Fact]
    public async Task TheJob_IsIdempotent_ARepeatRunADayLaterOrALaterWeekSendsNothingNew()
    {
        await BuildAvailability().Save(Valid());
        Age(31);
        var service = BuildReminders();

        Assert.Equal(1, await service.SendStaleReminders());
        Assert.Equal(0, await service.SendStaleReminders());
        Assert.Equal(0, await service.SendStaleRemindersOn(DateTime.UtcNow.AddDays(1)));
        Assert.Equal(0, await service.SendStaleRemindersOn(DateTime.UtcNow.AddDays(14)));

        Assert.Single(Checks());
    }

    [Fact]
    public async Task ASaveOrAConfirmation_RestartsTheCycle_SoTheNextStalenessIsRemindedAgain()
    {
        await BuildAvailability().Save(Valid());
        Age(31);
        await BuildReminders().SendStaleReminders();

        await BuildAvailability().Confirm();
        Assert.Equal(0, await BuildReminders().SendStaleReminders());

        Age(35);
        Assert.Equal(1, await BuildReminders().SendStaleReminders());
        Assert.Equal(2, Checks().Count);
    }

    [Fact]
    public async Task OnlyTheStaleOnesAreReminded_AndEachCandidateOnlyHears_AboutTheirOwn()
    {
        await BuildAvailability().Save(Valid());
        Age(40);
        SignInCandidate(Other);
        await BuildAvailability().Save(Valid());

        Assert.Equal(1, await BuildReminders().SendStaleReminders());

        Assert.Equal(CandidateParty(CandidateEmail), Assert.Single(Checks()).PartyId);
    }

    [Fact]
    public async Task ACandidateWhoSwitchedTheNotificationOff_GetsTheRowButNoPush()
    {
        await BuildAvailability().Save(Valid());
        Age(40);
        var partyId = CandidateParty(CandidateEmail);
        using (var context = OpenTenantContext())
        {
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = partyId, Type = NotificationTypeConstants.AvailabilityCheck, PushEnabled = false, EmailEnabled = true });
            context.SaveChanges();
        }

        await BuildReminders().SendStaleReminders();

        Assert.Equal(NotificationPushStatusConstants.Skipped, Assert.Single(Checks()).PushStatus);
    }

    [Fact]
    public void TheNotificationType_IsOnTheCandidateSide()
    {
        Assert.True(NotificationTypes.IsCandidateType(NotificationTypeConstants.AvailabilityCheck));
        Assert.Contains(NotificationTypeConstants.AvailabilityCheck, NotificationTypes.Candidate);
        Assert.DoesNotContain(NotificationTypeConstants.AvailabilityCheck, NotificationTypes.Recruiter);
    }
}
