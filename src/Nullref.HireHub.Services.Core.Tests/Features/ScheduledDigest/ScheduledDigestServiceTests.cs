using Nullref.Common.ModelBases.Models;
using Microsoft.Extensions.Configuration;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Chat;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;
using Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.ScheduledDigest;

/// <summary>
/// Chunk 63d: the weekly digest service. Own digests only (404 for anyone else's), the per-user limit, the permission rules (spread, queues, chat), the slot rule (once per week slot, catch-up window, a new digest never sends the slot before it
/// existed), the e-mail and chat deliveries, the build-as-the-owner rule, a failed e-mail retrying and a permanent failure not, "send now", and the audit rows. The desk and the queue counts are stubs: their own tests prove the numbers.
/// </summary>
public class ScheduledDigestServiceTests : RecruiterMobileTestBase
{
    // Wednesday 2026-09-30 12:00 UTC: the latest Monday 08:00 UTC slot is 2026-09-28 08:00.
    private static DateTime At(int month, int day, int hour = 0, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static readonly PermissionConstants[] RecruiterPermissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard];

    private sealed class StubDesk(IServiceConfiguration configuration) : IDeskService
    {
        public List<Guid> CalledAs { get; } = [];
        public List<string?> TimeZones { get; } = [];
        public bool WithSpread { get; set; }
        public bool WithBookedGp { get; set; }

        public Task<DeskModel> GetMine(string? timeZone = null) => GetMineAt(DateTime.UtcNow, timeZone);

        public Task<DeskModel> GetMineAt(DateTime nowUtc, string? timeZone = null)
        {
            CalledAs.Add(configuration.UserContextService.UserId);
            TimeZones.Add(timeZone);
            var model = new DeskModel
            {
                WeekStartsOn = new DateOnly(2026, 9, 28),
                Metrics =
                [
                    new DeskMetricModel { Metric = DeskMetricConstants.Submittals, ThisWeek = 7, LastWeekToDate = 5, Target = 10, TargetIsPersonal = true },
                    new DeskMetricModel { Metric = DeskMetricConstants.Interviews, ThisWeek = 2 },
                    new DeskMetricModel { Metric = DeskMetricConstants.Offers, ThisWeek = 1 },
                    new DeskMetricModel { Metric = DeskMetricConstants.Starts, ThisWeek = 0 },
                ],
            };
            if (WithSpread)
                model.Spread = new DeskSpreadModel { MySpread = 4200, MyAssignmentCount = 3, TeamSpread = 15000 };
            if (WithBookedGp)
                model.BookedGp = new DeskBookedGpModel { Weeks = 13, MyContracted = 9000, MyAssignmentCount = 3, TeamContracted = 60000 };
            return Task.FromResult(model);
        }
    }

    private sealed class StubQueues(IServiceConfiguration configuration) : IQueueService
    {
        public List<(Guid User, bool Mine)> Calls { get; } = [];

        public Task<QueueCountsModel> GetCounts(bool mine = false, Guid? clientId = null)
        {
            Calls.Add((configuration.UserContextService.UserId, mine));
            return Task.FromResult(new QueueCountsModel
            {
                Mine = mine,
                Items = [new QueueCountModel { Kind = QueueKindConstants.AwaitingClient, Count = 3 }, new QueueCountModel { Kind = QueueKindConstants.PastTarget, Count = 1 }],
            });
        }

        public Task<List<QueueCountModel>> GetKioskCounts() => throw new NotSupportedException();
        public Task<PaginatedResponseModel<QueueItemModel>> List(QueueKindConstants kind, QueueListQueryModel query) => throw new NotSupportedException();
        public Task<PaginatedResponseModel<QueueItemModel>> ListSavedView(Guid savedViewId, QueueListQueryModel query) => throw new NotSupportedException();
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public int Attempts { get; private set; }

        public Task Send(string toEmail, string subject, string body)
        {
            Attempts++;
            throw new InvalidOperationException("smtp is down");
        }
    }

    private sealed class ClockedService(
        IServiceConfiguration configuration, IDeskService desk, IQueueService queues, IUserAccountService users, IJobAuthorizationService jobs, IEmailSender email,
        IChatNotifier chat, IAuditService audit, IConfiguration appConfiguration, DateTime now)
        : ScheduledDigestService(configuration, desk, queues, users, jobs, email, chat, audit, appConfiguration)
    {
        public DateTime Now { get; set; } = now;
        protected override DateTime NowUtc() => Now;
    }

    private readonly FakeEmailSender _email = new();
    private readonly RecordingChatNotifier _chat = new();
    private StubDesk? _desk;
    private StubQueues? _queues;

    private ClockedService Build(DateTime? now = null, IEmailSender? email = null)
    {
        _desk ??= new StubDesk(serviceConfiguration);
        _queues ??= new StubQueues(serviceConfiguration);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AppBaseUrl"] = "https://app.test/" }).Build();
        return GetService<ClockedService>(_desk, _queues, BuildUserAccounts(), GetJobAuthorizationService(), email ?? _email, _chat, GetService<AuditService>(), configuration, now ?? At(9, 30, 12));
    }

    private static SaveScheduledDigestModel Save(int day = 1, int hour = 8, string zone = "UTC", DigestChannelConstants channel = DigestChannelConstants.Email, Guid? chat = null,
        DigestSectionConstants[]? sections = null, bool active = true)
        => new() { DayOfWeek = day, Hour = hour, TimeZone = zone, Channel = channel, ChatChannelId = chat, Sections = (sections ?? [DigestSectionConstants.Desk, DigestSectionConstants.Queues]).ToList(), IsActive = active };

    private Guid SeedChannel(bool active = true, string name = "#recruiting")
    {
        using var context = OpenTenantContext();
        var channel = new TenantEntity.ChatChannel { Name = name, Provider = ChatProviderConstants.Slack, WebhookUrlProtected = "x", WebhookUrlHint = "abcdef", IsActive = active };
        context.ChatChannel.Add(channel);
        context.SaveChanges();
        return channel.Id;
    }

    private int AuditCount(Guid id, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.ScheduledDigest && x.SubjectId == id && x.Action == action);
    }

    private TenantEntity.ScheduledDigest Row(Guid id)
    {
        using var context = OpenTenantContext();
        return context.ScheduledDigest.AsNoTracking().Single(x => x.Id == id);
    }

    /// <summary>Forgets that the slot passed, as a digest that existed before it came would have it.</summary>
    private void ResetSlot(Guid id, DateTime? lastSlot = null)
    {
        using var context = OpenTenantContext();
        context.ScheduledDigest.Single(x => x.Id == id).LastSlotStartUtc = lastSlot;
        context.SaveChanges();
    }

    // ---------- the settings ----------

    [Fact]
    public async Task Create_StoresTheDigestForTheCaller_MarksTheCurrentSlotPassed_AndAudits()
    {
        var me = SignInAsUserWithPermissions(RecruiterPermissions);

        var created = await Build().Create(Save(day: 1, hour: 8, zone: "America/Chicago", sections: [DigestSectionConstants.Queues, DigestSectionConstants.Desk]));

        var row = Row(created.Id);
        Assert.Equal(me, row.UserId);
        Assert.Equal(DayOfWeek.Monday, row.DayOfWeek);
        Assert.Equal("America/Chicago", row.TimeZone);
        Assert.Equal([DigestSectionConstants.Desk, DigestSectionConstants.Queues], row.Sections);
        Assert.Equal(At(9, 28, 13), row.LastSlotStartUtc);
        Assert.Equal(At(10, 5, 13), created.NextSendAt);
        Assert.Equal(1, AuditCount(created.Id, AuditActionConstants.Create));
    }

    [Fact]
    public async Task ListMine_ListsOnlyTheCallersOwn_ByDayThenHour()
    {
        SignInAsUserWithPermissions(RecruiterPermissions);
        await Build().Create(Save(day: 3, hour: 9));
        await Build().Create(Save(day: 0, hour: 7));
        await Build().Create(Save(day: 1, hour: 10));
        await Build().Create(Save(day: 1, hour: 6));
        SignInAsUserWithPermissions(RecruiterPermissions);
        await Build().Create(Save(day: 5, hour: 5));

        var mine = await Build().ListMine();

        Assert.Equal([5], mine.Items.Select(x => x.DayOfWeek));

        // Monday first, Sunday last.
        SignInAsUserWithPermissions(RecruiterPermissions);
        await Build().Create(Save(day: 0, hour: 7));
        await Build().Create(Save(day: 2, hour: 7));
        await Build().Create(Save(day: 1, hour: 7));
        Assert.Equal([1, 2, 0], (await Build().ListMine()).Items.Select(x => x.DayOfWeek));
    }

    [Fact]
    public async Task Create_StopsAtTheLimit()
    {
        SignInAsUserWithPermissions(RecruiterPermissions);
        for (var i = 0; i < 10; i++)
            await Build().Create(Save(hour: i));

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Create(Save(hour: 11)));

        Assert.Equal("too_many_digests", ex.Code);
    }

    [Fact]
    public async Task Create_RefusesAnInvalidSchedule()
    {
        SignInAsUserWithPermissions(RecruiterPermissions);

        await Assert.ThrowsAnyAsync<Exception>(() => Build().Create(Save(hour: 25)));
        await Assert.ThrowsAnyAsync<Exception>(() => Build().Create(Save(zone: "Nowhere/Land")));
        await Assert.ThrowsAnyAsync<Exception>(() => Build().Create(Save(sections: [])));
    }

    [Fact]
    public async Task Update_ChangesTheSchedule_AndReSetsTheSlot_ButNotSomeoneElsesDigest()
    {
        SignInAsUserWithPermissions(RecruiterPermissions);
        var created = await Build().Create(Save(day: 1, hour: 8));

        var updated = await Build().Update(created.Id, Save(day: 3, hour: 10, sections: [DigestSectionConstants.Desk]));

        Assert.Equal(3, updated.DayOfWeek);
        Assert.Equal(10, updated.Hour);
        Assert.Equal(At(9, 30, 10), Row(created.Id).LastSlotStartUtc);
        Assert.Equal(1, AuditCount(created.Id, AuditActionConstants.Update));

        SignInAsUserWithPermissions(RecruiterPermissions);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Update(created.Id, Save()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Delete(created.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().SendNow(created.Id));
    }

    [Fact]
    public async Task Delete_RemovesTheDigest_AndAudits()
    {
        SignInAsUserWithPermissions(RecruiterPermissions);
        var created = await Build().Create(Save());

        await Build().Delete(created.Id);

        Assert.Empty((await Build().ListMine()).Items);
        Assert.Equal(1, AuditCount(created.Id, AuditActionConstants.Delete));
    }

    // ---------- permissions ----------

    [Fact]
    public async Task Create_Spread_NeedsViewRatesAndViewAnalytics()
    {
        SignInAsUserWithPermissions([.. RecruiterPermissions, PermissionConstants.ViewRates]);
        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Build().Create(Save(sections: [DigestSectionConstants.Spread])));
        Assert.Equal("spread_not_allowed", ex.Code);

        SignInAsUserWithPermissions([.. RecruiterPermissions, PermissionConstants.ViewRates, PermissionConstants.ViewAnalytics]);
        var created = await Build().Create(Save(sections: [DigestSectionConstants.Spread]));
        Assert.Equal([DigestSectionConstants.Spread], created.Sections);
    }

    [Fact]
    public async Task Create_BookedGp_NeedsViewRatesAndViewAnalytics()
    {
        SignInAsUserWithPermissions([.. RecruiterPermissions, PermissionConstants.ViewRates]);
        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Build().Create(Save(sections: [DigestSectionConstants.BookedGp])));
        Assert.Equal("booked_gp_not_allowed", ex.Code);

        SignInAsUserWithPermissions([.. RecruiterPermissions, PermissionConstants.ViewRates, PermissionConstants.ViewAnalytics]);
        var created = await Build().Create(Save(sections: [DigestSectionConstants.BookedGp]));
        Assert.Equal([DigestSectionConstants.BookedGp], created.Sections);
    }

    [Fact]
    public async Task Create_Queues_NeedsViewKanbanBoard()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Build().Create(Save(sections: [DigestSectionConstants.Queues])));

        Assert.Equal("queues_not_allowed", ex.Code);
    }

    [Fact]
    public async Task Create_Chat_NeedsThePermissionToSeeChannels_AndAnActiveChannel()
    {
        var channel = SeedChannel();
        var off = SeedChannel(active: false, name: "#off");

        SignInAsUserWithPermissions(RecruiterPermissions);
        var denied = await Assert.ThrowsAsync<CodedForbiddenException>(() => Build().Create(Save(channel: DigestChannelConstants.Chat, chat: channel)));
        Assert.Equal("chat_digest_not_allowed", denied.Code);

        SignInAsUserWithPermissions([.. RecruiterPermissions, PermissionConstants.ManageAutomations]);
        var missing = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Create(Save(channel: DigestChannelConstants.Chat, chat: Guid.NewGuid())));
        Assert.Equal("chat_channel_not_found", missing.Code);
        var inactive = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Create(Save(channel: DigestChannelConstants.Chat, chat: off)));
        Assert.Equal("chat_channel_not_found", inactive.Code);

        var created = await Build().Create(Save(channel: DigestChannelConstants.Chat, chat: channel));
        Assert.Equal("#recruiting", created.ChatChannelName);
    }

    [Fact]
    public async Task Create_Email_ClearsAChatChannelIdThatCameAlong()
    {
        SignInAsUserWithPermissions(RecruiterPermissions);

        var created = await Build().Create(Save(chat: Guid.NewGuid()));

        Assert.Null(created.ChatChannelId);
    }

    [Fact]
    public async Task GetOptions_OffersChannelsOnlyToWhoSeesThem_AndSaysWhatSectionsAreTheirs()
    {
        SeedChannel(name: "#b");
        SeedChannel(name: "#a");
        SeedChannel(active: false, name: "#off");

        SignInAsUserWithPermissions(RecruiterPermissions);
        var plain = await Build().GetOptions();
        Assert.Empty(plain.Channels);
        Assert.False(plain.CanIncludeSpread);
        Assert.True(plain.CanIncludeQueues);
        Assert.Equal(10, plain.MaxDigests);

        SignInAsAdmin();
        var admin = await Build().GetOptions();
        Assert.Equal(["#a", "#b"], admin.Channels.Select(x => x.Name));
        Assert.True(admin.CanIncludeSpread);
    }

    /// <summary>Changes what the owner's (single-purpose) role grants, as an administrator editing the role would.</summary>
    private void SetPermissions(Guid owner, PermissionConstants[] permissions)
    {
        using var context = OpenTenantContext();
        var roleId = context.UserAccount.Single(x => x.UserId == owner).RoleList.First();
        context.Role.Single(x => x.Id == roleId).Permissions = permissions.ToList();
        context.SaveChanges();
    }

    // ---------- sending on schedule ----------

    private Guid SeedOwner(string first, string email, bool active = true, params PermissionConstants[] permissions)
    {
        var id = SignInAsUserWithPermissions(permissions.Length == 0 ? RecruiterPermissions : permissions);
        using var context = OpenTenantContext();
        var user = context.UserAccount.Single(x => x.UserId == id);
        user.FirstName = first;
        user.LastName = "Recruiter";
        user.Email = email;
        user.IsActive = active;
        context.SaveChanges();
        return id;
    }

    [Fact]
    public async Task SendDue_SendsAnEmailAtTheSlot_BuiltAsTheOwner_AndOnlyOncePerWeekSlot()
    {
        var owner = SeedOwner("Ann", "ann@acme.test");
        var created = await Build(At(9, 21, 9)).Create(Save(day: 1, hour: 8));
        SignInAs(Guid.NewGuid());

        var sentAtSlot = await Build(At(9, 28, 8, 5)).SendDue();
        var again = await Build(At(9, 28, 8, 20)).SendDue();
        var nextTick = await Build(At(9, 28, 9)).SendDue();

        Assert.Equal(1, sentAtSlot);
        Assert.Equal(0, again);
        Assert.Equal(0, nextTick);
        var mail = Assert.Single(_email.Sent);
        Assert.Equal("ann@acme.test", mail.ToEmail);
        Assert.Equal("Your HireHub digest for the week of September 28", mail.Subject);
        Assert.StartsWith("Hello Ann,", mail.Body);
        Assert.Contains("Submittals: 7 this week (your target 10, 70% of it); 5 at this point last week", mail.Body);
        Assert.Contains("Team queue counts", mail.Body);
        Assert.Contains("Awaiting client: 3", mail.Body);
        Assert.Contains("https://app.test/desk", mail.Body);
        Assert.Equal([owner], _desk!.CalledAs);
        // Team-wide: the owner holds View Kanban Board, so the counts are everyone's, built as the owner (their visibility), not Mine.
        Assert.Equal([(owner, false)], _queues!.Calls);
        Assert.Equal("UTC", _desk.TimeZones.Single());
        var row = Row(created.Id);
        Assert.Equal(At(9, 28, 8), row.LastSlotStartUtc);
        Assert.Equal(At(9, 28, 8, 5), row.LastSentAt);
        Assert.Null(row.LastError);
        Assert.Equal(1, AuditCount(created.Id, AuditActionConstants.Export));
    }

    [Fact]
    public async Task SendDue_PutsTheCallerBackAfterBuildingAsTheOwner()
    {
        SeedOwner("Ann", "ann@acme.test");
        await Build(At(9, 21, 9)).Create(Save());
        var caller = Guid.NewGuid();
        SignInAs(caller);

        await Build(At(9, 28, 8, 5)).SendDue();

        Assert.Equal(caller, userContext.UserId);
    }

    [Fact]
    public async Task SendDue_NewDigest_DoesNotSendTheSlotBeforeItExisted_ButSendsTheNextOne()
    {
        SeedOwner("Ann", "ann@acme.test");
        await Build(At(9, 30, 12)).Create(Save(day: 1, hour: 8));

        Assert.Equal(0, await Build(At(9, 30, 12, 5)).SendDue());
        Assert.Empty(_email.Sent);
        Assert.Equal(1, await Build(At(10, 5, 8, 5)).SendDue());
    }

    [Fact]
    public async Task SendDue_SlotOlderThanTheCatchUpWindow_IsNotSent()
    {
        SeedOwner("Ann", "ann@acme.test");
        var created = await Build(At(9, 21, 9)).Create(Save(day: 1, hour: 8));

        Assert.Equal(0, await Build(At(9, 28, 20, 30)).SendDue());
        Assert.Empty(_email.Sent);
        Assert.Equal(At(9, 21, 8), Row(created.Id).LastSlotStartUtc);
    }

    [Fact]
    public async Task SendDue_ReadsTheSlotInTheDigestsOwnTimeZone()
    {
        SeedOwner("Ann", "ann@acme.test");
        await Build(At(9, 21, 9)).Create(Save(day: 1, hour: 8, zone: "America/Chicago"));

        Assert.Equal(0, await Build(At(9, 28, 8, 5)).SendDue());
        Assert.Equal(1, await Build(At(9, 28, 13, 5)).SendDue());
        Assert.Equal("America/Chicago", _desk!.TimeZones.Single());
    }

    [Fact]
    public async Task SendDue_SkipsASwitchedOffDigest()
    {
        SeedOwner("Ann", "ann@acme.test");
        var created = await Build(At(9, 21, 9)).Create(Save(active: false));
        ResetSlot(created.Id, At(9, 21, 8));

        Assert.Equal(0, await Build(At(9, 28, 8, 5)).SendDue());
        Assert.Empty(_email.Sent);
    }

    [Fact]
    public async Task SendDue_AFailedEmailReleasesTheSlot_SoTheNextTickRetries()
    {
        SeedOwner("Ann", "ann@acme.test");
        var created = await Build(At(9, 21, 9)).Create(Save());
        var broken = new ThrowingEmailSender();

        Assert.Equal(0, await Build(At(9, 28, 8, 5), broken).SendDue());
        var afterFailure = Row(created.Id);
        Assert.Equal("The e-mail could not be sent.", afterFailure.LastError);
        Assert.Equal(At(9, 21, 8), afterFailure.LastSlotStartUtc);

        Assert.Equal(1, await Build(At(9, 28, 8, 20)).SendDue());
        var afterRetry = Row(created.Id);
        Assert.Null(afterRetry.LastError);
        Assert.Equal(At(9, 28, 8), afterRetry.LastSlotStartUtc);
        Assert.Equal(1, broken.Attempts);
    }

    [Fact]
    public async Task SendDue_AnInactiveOwner_IsRecordedAndNotRetried()
    {
        var owner = SeedOwner("Ann", "ann@acme.test");
        var created = await Build(At(9, 21, 9)).Create(Save());
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == owner).IsActive = false;
            context.SaveChanges();
        }

        Assert.Equal(0, await Build(At(9, 28, 8, 5)).SendDue());
        Assert.Equal(0, await Build(At(9, 28, 8, 20)).SendDue());

        var row = Row(created.Id);
        Assert.Equal("The owner of this digest is no longer an active user.", row.LastError);
        Assert.Equal(At(9, 28, 8), row.LastSlotStartUtc);
        Assert.Empty(_email.Sent);
    }

    [Fact]
    public async Task SendDue_ASectionTheOwnerNoLongerMayHave_IsDropped_AndNothingToSendIsRecorded()
    {
        var owner = SeedOwner("Ann", "ann@acme.test", permissions: [.. RecruiterPermissions, PermissionConstants.ViewRates, PermissionConstants.ViewAnalytics]);
        _desk = new StubDesk(serviceConfiguration) { WithSpread = true };
        var both = await Build(At(9, 21, 9)).Create(Save(sections: [DigestSectionConstants.Desk, DigestSectionConstants.Spread]));
        var spreadOnly = await Build(At(9, 21, 9)).Create(Save(hour: 9, sections: [DigestSectionConstants.Spread]));

        // The role loses the rate permission after the digests were made.
        SetPermissions(owner, [.. RecruiterPermissions, PermissionConstants.ViewAnalytics]);

        Assert.Equal(1, await Build(At(9, 28, 9, 5)).SendDue());

        var mail = Assert.Single(_email.Sent);
        Assert.DoesNotContain("pread", mail.Body);
        Assert.Contains("My desk", mail.Body);
        Assert.Equal("Nothing to send: the owner's permissions no longer cover the sections picked.", Row(spreadOnly.Id).LastError);
        Assert.Null(Row(both.Id).LastError);
    }

    [Fact]
    public async Task SendDue_TheSpreadGoesInTheEmail_WithTheAgencyFigure()
    {
        SeedOwner("Ann", "ann@acme.test", permissions: [.. RecruiterPermissions, PermissionConstants.ViewRates, PermissionConstants.ViewAnalytics]);
        _desk = new StubDesk(serviceConfiguration) { WithSpread = true };
        await Build(At(9, 21, 9)).Create(Save(sections: [DigestSectionConstants.Spread]));

        Assert.Equal(1, await Build(At(9, 28, 8, 5)).SendDue());

        var body = _email.Sent.Single().Body;
        Assert.Contains("Spread\n  My spread this week: $4,200 across 3 assignments", body);
        Assert.Contains("The agency's spread this week: $15,000", body);
        Assert.Empty(_queues!.Calls);
    }

    [Fact]
    public async Task SendDue_TheBookedGpGoesInTheEmail_WithTheAgencyFigure()
    {
        SeedOwner("Ann", "ann@acme.test", permissions: [.. RecruiterPermissions, PermissionConstants.ViewRates, PermissionConstants.ViewAnalytics]);
        _desk = new StubDesk(serviceConfiguration) { WithBookedGp = true };
        await Build(At(9, 21, 9)).Create(Save(sections: [DigestSectionConstants.BookedGp]));

        Assert.Equal(1, await Build(At(9, 28, 8, 5)).SendDue());

        var body = _email.Sent.Single().Body;
        Assert.Contains("GP booked, next 13 weeks\n  Booked, my assignments: $9,000 across 3 assignments", body);
        Assert.Contains("Booked, the agency: $60,000", body);
    }

    [Fact]
    public async Task SendDue_QueuesWithoutTheQueuePermission_AreLeftOut()
    {
        // The digest was saved while the owner could work the queues; the role has lost it since.
        var owner = SeedOwner("Ann", "ann@acme.test", permissions: RecruiterPermissions);
        await Build(At(9, 21, 9)).Create(Save(sections: [DigestSectionConstants.Desk, DigestSectionConstants.Queues]));
        SetPermissions(owner, [PermissionConstants.ViewCandidates]);

        Assert.Equal(1, await Build(At(9, 28, 8, 5)).SendDue());

        Assert.DoesNotContain("Queues", _email.Sent.Single().Body);
        Assert.Empty(_queues!.Calls);
    }

    [Fact]
    public async Task SendDue_QueueCounts_AreTeamWide_AndTheHeadingSaysSo()
    {
        var owner = SeedOwner("Ann", "ann@acme.test", permissions: RecruiterPermissions);
        await Build(At(9, 21, 9)).Create(Save(sections: [DigestSectionConstants.Queues]));

        Assert.Equal(1, await Build(At(9, 28, 8, 5)).SendDue());

        Assert.Equal([(owner, false)], _queues!.Calls);
        var body = _email.Sent.Single().Body;
        Assert.Contains("Team queue counts", body);
        Assert.DoesNotContain("Your queue counts", body);
    }

    [Fact]
    public async Task SendDue_ChatPostsAMessageWithNoSpread_ToTheChannel()
    {
        var channel = SeedChannel();
        SeedOwner("Ann", "ann@acme.test", permissions: [.. RecruiterPermissions, PermissionConstants.ManageAutomations, PermissionConstants.ViewRates, PermissionConstants.ViewAnalytics]);
        _desk = new StubDesk(serviceConfiguration) { WithSpread = true };
        await Build(At(9, 21, 9)).Create(Save(channel: DigestChannelConstants.Chat, chat: channel));

        Assert.Equal(1, await Build(At(9, 28, 8, 5)).SendDue());

        Assert.Empty(_email.Sent);
        var (postedTo, message) = Assert.Single(_chat.Messages);
        Assert.Equal(channel, postedTo);
        Assert.Equal("Weekly digest: Ann Recruiter", message.Title);
        Assert.Contains(message.Fields, x => x.Label == "Submittals" && x.Value.StartsWith("7 this week"));
        Assert.Contains(message.Fields, x => x.Label == "Team queue counts" && x.Value == "Awaiting client 3, Past target 1");
        Assert.DoesNotContain(message.Fields, x => x.Value.Contains('$'));
        Assert.Equal("https://app.test/desk", message.LinkUrl);
    }

    [Fact]
    public async Task SendDue_ChatThatCannotBeQueued_IsRecordedAndNotRetried()
    {
        var channel = SeedChannel();
        SeedOwner("Ann", "ann@acme.test", permissions: [.. RecruiterPermissions, PermissionConstants.ManageAutomations]);
        var created = await Build(At(9, 21, 9)).Create(Save(channel: DigestChannelConstants.Chat, chat: channel));
        _chat.PostResult = "The chat channel is switched off.";

        Assert.Equal(0, await Build(At(9, 28, 8, 5)).SendDue());
        Assert.Equal(0, await Build(At(9, 28, 8, 20)).SendDue());

        Assert.Single(_chat.Messages);
        Assert.Equal("The chat channel is switched off.", Row(created.Id).LastError);
    }

    [Fact]
    public async Task SendDue_ChatByAnOwnerWhoLostTheChannelPermission_IsNotPosted()
    {
        var channel = SeedChannel();
        var owner = SeedOwner("Ann", "ann@acme.test", permissions: [.. RecruiterPermissions, PermissionConstants.ManageAutomations]);
        var created = await Build(At(9, 21, 9)).Create(Save(channel: DigestChannelConstants.Chat, chat: channel));
        SetPermissions(owner, [.. RecruiterPermissions]);

        Assert.Equal(0, await Build(At(9, 28, 8, 5)).SendDue());

        Assert.Empty(_chat.Messages);
        Assert.Equal("The owner no longer has permission to post digests to chat.", Row(created.Id).LastError);
    }

    [Fact]
    public async Task SendDue_SendsEveryOwnersDigestAsThatOwner()
    {
        var ann = SeedOwner("Ann", "ann@acme.test");
        await Build(At(9, 21, 9)).Create(Save());
        var bob = SeedOwner("Bob", "bob@acme.test");
        await Build(At(9, 21, 9)).Create(Save());
        SignInAs(Guid.NewGuid());

        Assert.Equal(2, await Build(At(9, 28, 8, 5)).SendDue());

        Assert.Equal(new[] { ann, bob }.Order(), _desk!.CalledAs.Order());
        Assert.Equal(["ann@acme.test", "bob@acme.test"], _email.Sent.Select(x => x.ToEmail).Order());
    }

    // ---------- send now ----------

    [Fact]
    public async Task SendNow_SendsAtOnce_WithoutUsingUpTheWeeksSlot_AndAudits()
    {
        SeedOwner("Ann", "ann@acme.test");
        var created = await Build(At(9, 21, 9)).Create(Save());
        ResetSlot(created.Id, At(9, 21, 8));

        var result = await Build(At(9, 30, 12)).SendNow(created.Id);

        Assert.True(result.Sent);
        Assert.Null(result.Error);
        Assert.Single(_email.Sent);
        var row = Row(created.Id);
        Assert.Equal(At(9, 21, 8), row.LastSlotStartUtc);
        Assert.Equal(At(9, 30, 12), row.LastSentAt);
        Assert.Equal(1, AuditCount(created.Id, AuditActionConstants.Export));
        Assert.Equal(At(9, 30, 12), result.Digest.LastSentAt);
    }

    [Fact]
    public async Task SendNow_ReportsAFailureInTheResult_NotAsAnError()
    {
        SeedOwner("Ann", "ann@acme.test");
        var created = await Build(At(9, 21, 9)).Create(Save());

        var result = await Build(At(9, 30, 12), new ThrowingEmailSender()).SendNow(created.Id);

        Assert.False(result.Sent);
        Assert.Equal("The e-mail could not be sent.", result.Error);
        Assert.Null(Row(created.Id).LastSentAt);
        Assert.Equal(0, AuditCount(created.Id, AuditActionConstants.Export));
    }
}
