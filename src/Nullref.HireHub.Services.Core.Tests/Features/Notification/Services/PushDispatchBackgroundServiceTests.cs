using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Nullref.HireHub.Hosting.Push;
using Nullref.Common.ModelBases;
using Nullref.HireHub.RestApi.BackgroundServices;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

/// <summary>M5, MOBILE-APP-PLAN.md section 7.3: the push outbox worker, driven one tick at a time with a fake sender over the in-memory databases.</summary>
public class PushDispatchBackgroundServiceTests : NotificationTestBase
{
    private readonly LoggingPushSender _sender = new(NullLogger<LoggingPushSender>.Instance);

    private PushDispatchBackgroundService BuildWorker()
    {
        var services = new ServiceCollection();
        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());
        services.AddScoped(_ => AdminDataContextType.Create(AdminOptions));
        services.AddTransient(sp => TenantDataContextType.Create(TenantOptions, sp.GetRequiredService<IUserContextService>().TenantId));
        return new PushDispatchBackgroundService(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _sender, NullLogger<PushDispatchBackgroundService>.Instance);
    }

    private Guid NewParty(params (string DeviceId, string? Token, bool Active, string? TimeZone)[] devices)
    {
        using var context = OpenTenantContext();
        var party = new TenantEntity.Party { StaffUserId = Guid.NewGuid() };
        context.Party.Add(party);
        foreach (var (deviceId, token, active, timeZone) in devices)
        {
            context.DeviceRegistration.Add(new TenantEntity.DeviceRegistration
            {
                PartyId = party.Id,
                DeviceId = deviceId,
                Platform = MobilePlatformConstants.Ios,
                PushToken = token,
                AppVersion = "1.0.0",
                TimeZone = timeZone,
                LastSeenAt = DateTime.UtcNow,
                IsActive = active,
            });
        }

        context.SaveChanges();
        return party.Id;
    }

    private static (string, string?, bool, string?) Phone(string id = "phone-1", string? token = "token-1", bool active = true, string? timeZone = null) => (id, token, active, timeZone);

    private async Task Publish(Guid partyId, NotificationTypeConstants type = NotificationTypeConstants.NewApplicant, string title = "New applicant")
        => await BuildPublisher().Publish([partyId], type, new NotificationPayload(title, "ICU RN, Dallas: 2 new today", "/recruiter/jobs/abc", new Dictionary<string, string?> { ["ticketId"] = Guid.NewGuid().ToString() }));

    private async Task Tick() => await BuildWorker().DispatchTenant(TenantId, CancellationToken.None);

    private TenantEntity.Notification Row(Guid? partyId = null) => Rows().Single(x => partyId == null || x.PartyId == partyId);

    [Fact]
    public async Task APendingNotification_IsSentToTheActiveDevice_WithGenericCopy_ABadgeAndOnlyThreeDataKeys()
    {
        var party = NewParty(Phone());
        await Publish(party);

        await Tick();

        var row = Row();
        Assert.Equal(NotificationPushStatusConstants.Sent, row.PushStatus);
        Assert.Equal(1, row.PushAttempts);
        Assert.NotNull(row.PushedAt);
        var message = Assert.Single(_sender.Sent);
        Assert.Equal("token-1", message.Token);
        Assert.Equal("New applicant", message.Title);
        Assert.Equal(1, message.Badge);
        Assert.Equal(["route", "tenantSlug", "type"], message.Data.Keys.Order().ToArray());
        Assert.Equal("newApplicant", message.Data["type"]);
        Assert.Equal("/recruiter/jobs/abc", message.Data["route"]);
        Assert.Equal("acme", message.Data["tenantSlug"]);
    }

    [Fact]
    public async Task TheBadgeIsTheUnreadCountOfTheParty()
    {
        var party = NewParty(Phone());
        await Publish(party);
        await Publish(party);
        await Publish(party);
        using (var context = OpenTenantContext())
        {
            context.Notification.OrderBy(x => x.CreatedAt).First().ReadAt = DateTime.UtcNow;
            context.SaveChanges();
        }

        await Tick();

        // The one already read in the inbox is not pushed (and not counted).
        Assert.All(_sender.Sent, x => Assert.Equal(2, x.Badge));
        Assert.Equal(2, _sender.Sent.Count);
        Assert.Equal(1, Rows().Count(x => x.PushStatus == NotificationPushStatusConstants.Skipped));
    }

    [Fact]
    public async Task ASentNotification_IsNotSentAgainOnTheNextTick()
    {
        var party = NewParty(Phone());
        await Publish(party);

        await Tick();
        await Tick();

        Assert.Single(_sender.Sent);
    }

    [Fact]
    public async Task APartyWithNoDevices_IsSkipped()
    {
        var party = NewParty();
        await Publish(party);

        await Tick();

        Assert.Equal(NotificationPushStatusConstants.Skipped, Row().PushStatus);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task InactiveDevicesAndDevicesWithoutATokenAreNotPushedTo()
    {
        var party = NewParty(Phone("a", "token-a", active: false), Phone("b", null), Phone("c", ""));
        await Publish(party);

        await Tick();

        Assert.Equal(NotificationPushStatusConstants.Skipped, Row().PushStatus);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task AllActiveDevicesAreTargeted()
    {
        var party = NewParty(Phone("a", "token-a"), Phone("b", "token-b"));
        await Publish(party);

        await Tick();

        Assert.Equal(["token-a", "token-b"], _sender.Sent.Select(x => x.Token).Order().ToArray());
        Assert.Equal(NotificationPushStatusConstants.Sent, Row().PushStatus);
    }

    [Fact]
    public async Task WhenPushIsOffForTheType_NothingIsSent()
    {
        var party = NewParty(Phone());
        using (var context = OpenTenantContext())
        {
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = party, Type = NotificationTypeConstants.NewApplicant, PushEnabled = false });
            context.SaveChanges();
        }

        await Publish(party);
        await Tick();

        Assert.Equal(NotificationPushStatusConstants.Skipped, Row().PushStatus);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task APreferenceSwitchedOffAfterPublishing_IsStillHonoured()
    {
        var party = NewParty(Phone());
        await Publish(party);
        using (var context = OpenTenantContext())
        {
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = party, Type = NotificationTypeConstants.NewApplicant, PushEnabled = false });
            context.SaveChanges();
        }

        await Tick();

        Assert.Equal(NotificationPushStatusConstants.Skipped, Row().PushStatus);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task QuietHours_AreAppliedInTheDevicesTimeZone()
    {
        // "Etc/GMT-14" is UTC+14 and "Etc/GMT+12" is UTC-12, so their wall clocks are 26 hours (2 hours on the dial) apart.
        var utcNow = DateTime.UtcNow;
        var ahead = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcNow, TimeZoneInfo.FindSystemTimeZoneById("Etc/GMT-14")));
        var behind = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcNow, TimeZoneInfo.FindSystemTimeZoneById("Etc/GMT+12")));

        // A one-hour window centred on the "ahead" phone's local time: that phone is in quiet hours, the other is not (they are 2 hours apart on the clock).
        var preference = new TenantEntity.NotificationPreference { QuietHoursStart = ahead.AddHours(-1), QuietHoursEnd = ahead.AddHours(1) };
        Assert.True(PushDispatchBackgroundService.InQuietHours(preference, "Etc/GMT-14", utcNow));
        Assert.False(PushDispatchBackgroundService.InQuietHours(preference, "Etc/GMT+12", utcNow));
        Assert.NotEqual(ahead.Hour, behind.Hour);

        var party = NewParty(Phone("ahead", "token-ahead", timeZone: "Etc/GMT-14"), Phone("behind", "token-behind", timeZone: "Etc/GMT+12"));
        using (var context = OpenTenantContext())
        {
            preference.PartyId = party;
            preference.Type = NotificationTypeConstants.NewApplicant;
            context.NotificationPreference.Add(preference);
            context.SaveChanges();
        }

        await Publish(party);
        await Tick();

        Assert.Equal("token-behind", Assert.Single(_sender.Sent).Token);
        Assert.Equal(NotificationPushStatusConstants.Sent, Row().PushStatus);
    }

    [Fact]
    public async Task WhenEveryDeviceIsInQuietHours_TheNotificationIsSkipped()
    {
        var utcNow = DateTime.UtcNow;
        var party = NewParty(Phone(timeZone: "UTC"));
        using (var context = OpenTenantContext())
        {
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference
            {
                PartyId = party,
                Type = NotificationTypeConstants.NewApplicant,
                QuietHoursStart = TimeOnly.FromDateTime(utcNow.AddHours(-2)),
                QuietHoursEnd = TimeOnly.FromDateTime(utcNow.AddHours(2)),
            });
            context.SaveChanges();
        }

        await Publish(party);
        await Tick();

        Assert.Equal(NotificationPushStatusConstants.Skipped, Row().PushStatus);
        Assert.Empty(_sender.Sent);
    }

    [Theory]
    [InlineData("22:00", "07:00", "23:30", true)]
    [InlineData("22:00", "07:00", "03:00", true)]
    [InlineData("22:00", "07:00", "07:00", false)]
    [InlineData("22:00", "07:00", "12:00", false)]
    [InlineData("13:00", "14:00", "13:30", true)]
    [InlineData("13:00", "13:00", "13:00", false)]
    public void InQuietHours_HandlesWindowsThatWrapPastMidnight(string start, string end, string utcClock, bool expected)
    {
        var preference = new TenantEntity.NotificationPreference { QuietHoursStart = TimeOnly.Parse(start), QuietHoursEnd = TimeOnly.Parse(end) };
        var utcNow = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc) + TimeOnly.Parse(utcClock).ToTimeSpan();

        Assert.Equal(expected, PushDispatchBackgroundService.InQuietHours(preference, "UTC", utcNow));
        Assert.Equal(expected, PushDispatchBackgroundService.InQuietHours(preference, null, utcNow));
        Assert.Equal(expected, PushDispatchBackgroundService.InQuietHours(preference, "Not/AZone", utcNow));
    }

    [Fact]
    public void InQuietHours_IsFalseWithoutAWindow()
    {
        Assert.False(PushDispatchBackgroundService.InQuietHours(null, "UTC", DateTime.UtcNow));
        Assert.False(PushDispatchBackgroundService.InQuietHours(new TenantEntity.NotificationPreference { QuietHoursStart = TimeOnly.Parse("01:00") }, "UTC", DateTime.UtcNow));
    }

    [Fact]
    public async Task AnInvalidToken_DeactivatesTheDevice_AndWithNoOtherDeviceTheRowIsSkipped()
    {
        var party = NewParty(Phone());
        _sender.Outcome = PushSendOutcome.InvalidToken;
        await Publish(party);

        await Tick();

        using var context = OpenTenantContext();
        Assert.False(context.DeviceRegistration.Single().IsActive);
        Assert.Equal(NotificationPushStatusConstants.Skipped, Row().PushStatus);
    }

    [Fact]
    public async Task AnInvalidTokenOnOneDevice_DeactivatesOnlyThatOne_AndTheOtherStillGetsThePush()
    {
        var party = NewParty(Phone("a", "token-bad"), Phone("b", "token-good"));
        _sender.OutcomeFor = m => m.Token == "token-bad" ? PushSendOutcome.InvalidToken : PushSendOutcome.Sent;
        await Publish(party);

        await Tick();

        using var context = OpenTenantContext();
        Assert.False(context.DeviceRegistration.Single(x => x.DeviceId == "a").IsActive);
        Assert.True(context.DeviceRegistration.Single(x => x.DeviceId == "b").IsActive);
        Assert.Equal(NotificationPushStatusConstants.Sent, Row().PushStatus);
    }

    [Fact]
    public async Task ATransientFailure_IsRetriedWithBackoff_AndFailsAfterThreeAttempts()
    {
        var party = NewParty(Phone());
        _sender.Outcome = PushSendOutcome.TransientFailure;
        await Publish(party);
        var worker = BuildWorker();

        await worker.DispatchTenant(TenantId, CancellationToken.None);
        Assert.Equal(NotificationPushStatusConstants.Pending, Row().PushStatus);
        Assert.Equal(1, Row().PushAttempts);

        // Inside the backoff nothing is tried.
        await worker.DispatchTenant(TenantId, CancellationToken.None);
        Assert.Single(_sender.Sent);

        worker.ResetBackoff();
        await worker.DispatchTenant(TenantId, CancellationToken.None);
        Assert.Equal(NotificationPushStatusConstants.Pending, Row().PushStatus);
        Assert.Equal(2, Row().PushAttempts);

        worker.ResetBackoff();
        await worker.DispatchTenant(TenantId, CancellationToken.None);
        Assert.Equal(NotificationPushStatusConstants.Failed, Row().PushStatus);
        Assert.Equal(3, Row().PushAttempts);
        Assert.Equal(3, _sender.Sent.Count);

        worker.ResetBackoff();
        await worker.DispatchTenant(TenantId, CancellationToken.None);
        Assert.Equal(3, _sender.Sent.Count);
    }

    [Fact]
    public async Task ARetryThatSucceeds_IsMarkedSent()
    {
        var party = NewParty(Phone());
        _sender.Outcome = PushSendOutcome.TransientFailure;
        await Publish(party);
        var worker = BuildWorker();
        await worker.DispatchTenant(TenantId, CancellationToken.None);

        _sender.Outcome = PushSendOutcome.Sent;
        worker.ResetBackoff();
        await worker.DispatchTenant(TenantId, CancellationToken.None);

        Assert.Equal(NotificationPushStatusConstants.Sent, Row().PushStatus);
        Assert.Equal(2, Row().PushAttempts);
    }

    [Fact]
    public async Task APermanentRefusal_FailsAtOnce()
    {
        var party = NewParty(Phone());
        _sender.Outcome = PushSendOutcome.PermanentFailure;
        await Publish(party);

        await Tick();

        Assert.Equal(NotificationPushStatusConstants.Failed, Row().PushStatus);
        Assert.Equal(1, Row().PushAttempts);
    }

    [Fact]
    public async Task ANotificationThatWaitedTooLong_IsSkippedNotPushed()
    {
        var party = NewParty(Phone());
        await Publish(party);
        using (var context = OpenTenantContext())
        {
            context.Notification.Single().CreatedAt = DateTime.UtcNow - PushDispatchBackgroundService.StaleAfter - TimeSpan.FromMinutes(1);
            context.SaveChanges();
        }

        await Tick();

        Assert.Equal(NotificationPushStatusConstants.Skipped, Row().PushStatus);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task DispatchOnce_WalksTheProvisionedTenants_AndOnlyThose()
    {
        using (var admin = OpenAdminContext())
        {
            admin.Tenant.Add(new AdminEntity.Tenant(Guid.NewGuid()) { Name = "Not created", Slug = "nc", IsCreated = false });
            admin.SaveChanges();
        }

        var party = NewParty(Phone());
        await Publish(party);

        await BuildWorker().DispatchOnce(CancellationToken.None);

        Assert.Equal(NotificationPushStatusConstants.Sent, Row().PushStatus);
    }

    [Fact]
    public void ThePayloadDataBlockNeverCarriesAnythingButTypeRouteAndTenantSlug()
    {
        var row = new TenantEntity.Notification
        {
            DataJson = new Dictionary<string, string?>
            {
                ["type"] = "newMessage",
                ["route"] = "/candidate/messages/1",
                ["tenantSlug"] = "acme",
                ["ticketId"] = "t",
                ["candidateId"] = "c",
                ["conversationId"] = "x",
            },
        };

        Assert.Equal(["route", "tenantSlug", "type"], PushDispatchBackgroundService.BuildData(row).Keys.Order().ToArray());
    }
}
