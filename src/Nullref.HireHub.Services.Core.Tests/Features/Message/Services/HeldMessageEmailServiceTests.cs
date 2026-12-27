using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Message.Services;

/// <summary>M5, MOBILE-APP-PLAN.md section 7.4: a candidate with the app is pushed first and the "new message" email is held back 15 minutes and sent only if
/// the message is still unread; a candidate without a device is emailed at once, exactly as before.</summary>
public class HeldMessageEmailServiceTests : NotificationTestBase
{
    private const string BaseUrl = "https://careers.example.com";

    private readonly FakeEmailSender _emailSender = new();

    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = BaseUrl }).Build();

    private MessageService Staff()
        => GetService<MessageService>(GetJobAuthorizationService(), OpenAdminContext(), _emailSender, Config(), BuildEvents());

    private HeldMessageEmailService Held() => GetService<HeldMessageEmailService>(OpenAdminContext(), _emailSender, Config());

    private Guid NewCandidateParty(bool device, bool active = true, string? token = "fcm-token")
    {
        using var context = OpenTenantContext();
        var party = new TenantEntity.Party { CandidateEmail = CandidateEmail };
        context.Party.Add(party);
        if (device)
        {
            context.DeviceRegistration.Add(new TenantEntity.DeviceRegistration
            {
                PartyId = party.Id,
                DeviceId = "phone-1",
                Platform = MobilePlatformConstants.Android,
                PushToken = token,
                AppVersion = "1.0.0",
                LastSeenAt = DateTime.UtcNow,
                IsActive = active,
            });
        }

        context.SaveChanges();
        return party.Id;
    }

    private async Task<Guid> StaffStarts()
    {
        var seeded = SeedTicket();
        var conversation = await Staff().CreateConversation(new CreateConversationModel { TicketId = seeded.TicketId, Body = "Hello Nia" });
        return conversation.ConversationId;
    }

    /// <summary>Pretends the message was posted <paramref name="age"/> ago (the notification row is what the hold-back keys on).</summary>
    private void AgeNotifications(TimeSpan age)
    {
        var context = serviceConfiguration.TenantContext;
        foreach (var row in context.Notification.Where(x => x.Type == NotificationTypeConstants.NewMessage))
            row.CreatedAt = DateTime.UtcNow - age;
        context.SaveChanges();
    }

    private TenantEntity.ConversationParticipant CandidateParticipant(Guid conversationId)
    {
        using var context = OpenTenantContext();
        return context.ConversationParticipant.AsNoTracking().Single(x => x.ConversationId == conversationId && x.Party!.CandidateEmail != null);
    }

    [Fact]
    public async Task WithoutADevice_TheEmailGoesAtOnce_AndTheHeldSenderAddsNothing()
    {
        SignInAs(UserId);
        NewCandidateParty(device: false);
        var conversationId = await StaffStarts();
        Assert.Single(_emailSender.Sent);

        AgeNotifications(TimeSpan.FromMinutes(20));
        Assert.Equal(0, await Held().SendDue());

        Assert.Single(_emailSender.Sent);
        Assert.NotNull(CandidateParticipant(conversationId).LastNotifiedTimestamp);
    }

    [Fact]
    public async Task WithADevice_TheEmailIsHeldBack_NotSentBeforeTheHoldBackHasPassed()
    {
        SignInAs(UserId);
        NewCandidateParty(device: true);

        var conversationId = await StaffStarts();

        Assert.Empty(_emailSender.Sent);
        Assert.Null(CandidateParticipant(conversationId).LastNotifiedTimestamp);
        Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.NewMessage);

        AgeNotifications(TimeSpan.FromMinutes(14));
        Assert.Equal(0, await Held().SendDue());
        Assert.Empty(_emailSender.Sent);
    }

    [Fact]
    public async Task WithADevice_AMessageStillUnreadAfterTheHoldBack_IsEmailedOnce()
    {
        SignInAs(UserId);
        NewCandidateParty(device: true);
        var conversationId = await StaffStarts();

        AgeNotifications(TimeSpan.FromMinutes(16));
        Assert.Equal(1, await Held().SendDue());

        var (to, subject, body) = Assert.Single(_emailSender.Sent);
        Assert.Equal(CandidateEmail, to);
        Assert.Contains("Hello Nia", body);
        Assert.Contains($"{BaseUrl}/careers/acme/my/messages/{conversationId}", body);
        Assert.NotNull(CandidateParticipant(conversationId).LastNotifiedTimestamp);

        Assert.Equal(0, await Held().SendDue());
        Assert.Single(_emailSender.Sent);
    }

    [Fact]
    public async Task WithADevice_AReadMessageIsNeverEmailed()
    {
        SignInAs(UserId);
        NewCandidateParty(device: true);
        var conversationId = await StaffStarts();

        {
            var context = serviceConfiguration.TenantContext;
            context.ConversationParticipant.Single(x => x.ConversationId == conversationId && x.Party!.CandidateEmail != null).LastReadTimestamp = DateTime.UtcNow.AddSeconds(1);
            context.SaveChanges();
        }

        AgeNotifications(TimeSpan.FromMinutes(20));
        Assert.Equal(0, await Held().SendDue());
        Assert.Empty(_emailSender.Sent);
    }

    [Fact]
    public async Task WithADevice_ARowReadInTheInboxOrAnArchivedConversationIsNeverEmailed()
    {
        SignInAs(UserId);
        NewCandidateParty(device: true);
        var conversationId = await StaffStarts();

        {
            var context = serviceConfiguration.TenantContext;
            context.ConversationParticipant.Single(x => x.ConversationId == conversationId && x.Party!.CandidateEmail != null).IsArchived = true;
            context.SaveChanges();
        }

        AgeNotifications(TimeSpan.FromMinutes(20));
        Assert.Equal(0, await Held().SendDue());

        {
            var context = serviceConfiguration.TenantContext;
            context.ConversationParticipant.Single(x => x.ConversationId == conversationId && x.Party!.CandidateEmail != null).IsArchived = false;
            context.Notification.Single(x => x.Type == NotificationTypeConstants.NewMessage).ReadAt = DateTime.UtcNow;
            context.SaveChanges();
        }

        Assert.Equal(0, await Held().SendDue());
        Assert.Empty(_emailSender.Sent);
    }

    [Fact]
    public async Task WithPushSwitchedOffForNewMessage_TheEmailGoesAtOnce()
    {
        SignInAs(UserId);
        var partyId = NewCandidateParty(device: true);
        {
            var context = serviceConfiguration.TenantContext;
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = partyId, Type = NotificationTypeConstants.NewMessage, PushEnabled = false });
            context.SaveChanges();
        }

        await StaffStarts();

        Assert.Single(_emailSender.Sent);
    }

    [Theory]
    [InlineData(false, "fcm-token")]
    [InlineData(true, null)]
    [InlineData(true, "")]
    public async Task AnInactiveDeviceOrOneWithoutAToken_DoesNotHoldTheEmailBack(bool active, string? token)
    {
        SignInAs(UserId);
        NewCandidateParty(device: true, active: active, token: token);

        await StaffStarts();

        Assert.Single(_emailSender.Sent);
    }
}
