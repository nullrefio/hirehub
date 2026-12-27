using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Notification.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

/// <summary>The inbox queries, mark read / read-all and the preferences of either side (MOBILE-APP-PLAN.md sections 7.2 and 7.5).</summary>
public class NotificationServiceTests : NotificationTestBase
{
    private const string OtherEmail = "other@example.com";

    private Guid PartyOfCandidate(string email)
    {
        using var context = OpenTenantContext();
        var party = new TenantEntity.Party { CandidateEmail = email };
        context.Party.Add(party);
        context.SaveChanges();
        return party.Id;
    }

    private Guid PartyOfJane()
    {
        using var context = OpenTenantContext();
        var party = new TenantEntity.Party { StaffUserId = UserId };
        context.Party.Add(party);
        context.SaveChanges();
        return party.Id;
    }

    private void AddRows(Guid partyId, int count, DateTime? start = null, NotificationTypeConstants type = NotificationTypeConstants.NewApplicant)
    {
        using var context = OpenTenantContext();
        var at = start ?? new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < count; i++)
            context.Notification.Add(new TenantEntity.Notification { PartyId = partyId, Type = type, Title = $"n{i}", Body = "b", CreatedAt = at.AddMinutes(i) });
        context.SaveChanges();
    }

    // ---------- inbox ----------

    [Fact]
    public async Task GetInbox_ForACallerWithoutAParty_IsEmpty_AndCreatesNoParty()
    {
        SignInAs(UserId);

        var inbox = await BuildService().GetInbox(1);

        Assert.Empty(inbox.Items);
        Assert.False(inbox.HasMore);
        Assert.Equal(0, inbox.UnreadCount);
        using var context = OpenTenantContext();
        Assert.Empty(context.Party);
    }

    [Fact]
    public async Task GetInbox_PagesNewestFirst_25ToAPage_AndCountsAllUnread()
    {
        SignInAs(UserId);
        AddRows(PartyOfJane(), 30);

        var first = await BuildService().GetInbox(1);
        var second = await BuildService().GetInbox(2);

        Assert.Equal(25, first.Items.Count);
        Assert.True(first.HasMore);
        Assert.Equal(30, first.UnreadCount);
        Assert.Equal("n29", first.Items[0].Title);
        Assert.Equal("n5", first.Items[^1].Title);
        Assert.Equal(5, second.Items.Count);
        Assert.False(second.HasMore);
        Assert.Equal("n4", second.Items[0].Title);
        Assert.Equal(2, second.Page);
        Assert.Equal(25, second.PageSize);
    }

    [Fact]
    public async Task GetInbox_NeverReturnsAnotherPartysRows_AndAPageBelowOneIsPageOne()
    {
        SignInAs(UserId);
        AddRows(PartyOfJane(), 2);
        AddRows(PartyOfCandidate(OtherEmail), 3);

        var mine = await BuildService().GetInbox(0);
        var theirs = await BuildService(OtherEmail).GetInbox(1);

        Assert.Equal(1, mine.Page);
        Assert.Equal(2, mine.Items.Count);
        Assert.Equal(3, theirs.Items.Count);
    }

    [Fact]
    public async Task GetInbox_ReturnsTheDataBlockAndReadState()
    {
        SignInAs(UserId);
        var party = PartyOfJane();
        using (var context = OpenTenantContext())
        {
            context.Notification.Add(new TenantEntity.Notification
            {
                PartyId = party, Type = NotificationTypeConstants.ApprovalNeeded, Title = "Approval needed", Body = "b", CreatedAt = DateTime.UtcNow,
                DataJson = new Dictionary<string, string?> { ["route"] = "/recruiter/approvals", ["tenantSlug"] = Slug },
                ReadAt = DateTime.UtcNow,
            });
            context.SaveChanges();
        }

        var inbox = await BuildService().GetInbox(1);

        var item = Assert.Single(inbox.Items);
        Assert.Equal(NotificationTypeConstants.ApprovalNeeded, item.Type);
        Assert.Equal("/recruiter/approvals", item.Data["route"]);
        Assert.NotNull(item.ReadAt);
        Assert.Equal(0, inbox.UnreadCount);
    }

    // ---------- mark read ----------

    [Fact]
    public async Task MarkRead_SetsReadAt_AndIsIdempotent()
    {
        SignInAs(UserId);
        var party = PartyOfJane();
        AddRows(party, 2);
        var id = Rows().First().Id;

        await BuildService().MarkRead(id);
        var stamped = Rows().Single(x => x.Id == id).ReadAt;
        await BuildService().MarkRead(id);

        Assert.NotNull(stamped);
        Assert.Equal(stamped, Rows().Single(x => x.Id == id).ReadAt);
        Assert.Equal(1, (await BuildService().GetInbox(1)).UnreadCount);
    }

    [Fact]
    public async Task MarkRead_OfSomeoneElsesNotification_Or_AnUnknownId_IsNotFound_AndChangesNothing()
    {
        SignInAs(UserId);
        PartyOfJane();
        AddRows(PartyOfCandidate(OtherEmail), 1);
        var theirs = Rows().Single().Id;

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().MarkRead(theirs));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().MarkRead(Guid.NewGuid()));

        Assert.Null(Rows().Single().ReadAt);
    }

    [Fact]
    public async Task MarkAllRead_MarksOnlyTheCallersUnreadRows()
    {
        SignInAs(UserId);
        AddRows(PartyOfJane(), 3);
        var other = PartyOfCandidate(OtherEmail);
        AddRows(other, 2);

        await BuildService().MarkAllRead();

        Assert.Equal(0, (await BuildService().GetInbox(1)).UnreadCount);
        Assert.Equal(2, (await BuildService(OtherEmail).GetInbox(1)).UnreadCount);
    }

    [Fact]
    public async Task MarkAllRead_ForACallerWithoutAParty_DoesNothing()
    {
        SignInAs(UserId);

        await BuildService().MarkAllRead();

        Assert.Empty(Rows());
    }

    // ---------- preferences ----------

    [Fact]
    public async Task GetPreferences_ReturnsEveryTypeOfTheCallersSide_WithDefaults()
    {
        SignInAs(UserId);

        var recruiter = await BuildService().GetPreferences();
        var candidate = await BuildService(CandidateEmail).GetPreferences();

        Assert.Equal(NotificationTypes.Recruiter, recruiter.Items.Select(x => x.Type));
        Assert.Equal(NotificationTypes.Candidate, candidate.Items.Select(x => x.Type));
        Assert.Equal(NotificationTypes.Recruiter.Count, recruiter.Items.Count);
        Assert.Equal(NotificationTypes.Candidate.Count, candidate.Items.Count);
        Assert.All(recruiter.Items.Concat(candidate.Items), x =>
        {
            Assert.True(x.PushEnabled);
            Assert.True(x.EmailEnabled);
            Assert.Null(x.QuietHoursStart);
            Assert.Null(x.QuietHoursEnd);
        });
    }

    [Fact]
    public async Task UpdatePreferences_UpsertsTheGivenTypes_AndKeepsTheOthers()
    {
        SignInAs(UserId);
        var service = BuildService();

        await service.UpdatePreferences(new UpdateNotificationPreferencesModel
        {
            Preferences =
            [
                new() { Type = NotificationTypeConstants.NewApplicant, PushEnabled = false, EmailEnabled = true },
                new() { Type = NotificationTypeConstants.StageStalled, PushEnabled = true, EmailEnabled = false, QuietHoursStart = new TimeOnly(22, 0), QuietHoursEnd = new TimeOnly(7, 0) },
            ],
        });
        var result = await service.UpdatePreferences(new UpdateNotificationPreferencesModel
        {
            Preferences = [new() { Type = NotificationTypeConstants.NewApplicant, PushEnabled = true, EmailEnabled = false }],
        });

        var applicant = result.Items.Single(x => x.Type == NotificationTypeConstants.NewApplicant);
        Assert.True(applicant.PushEnabled);
        Assert.False(applicant.EmailEnabled);
        var stalled = result.Items.Single(x => x.Type == NotificationTypeConstants.StageStalled);
        Assert.False(stalled.EmailEnabled);
        Assert.Equal(new TimeOnly(22, 0), stalled.QuietHoursStart);
        Assert.Equal(new TimeOnly(7, 0), stalled.QuietHoursEnd);
        Assert.True(result.Items.Single(x => x.Type == NotificationTypeConstants.ApprovalNeeded).PushEnabled);

        using var context = OpenTenantContext();
        Assert.Equal(2, context.NotificationPreference.Count());
        Assert.Equal(8, (await BuildService().GetPreferences()).Items.Count);
    }

    [Fact]
    public async Task UpdatePreferences_ForACandidate_WritesTheirOwnParty()
    {
        await BuildService(CandidateEmail).UpdatePreferences(new UpdateNotificationPreferencesModel
        {
            Preferences = [new() { Type = NotificationTypeConstants.NewMessage, PushEnabled = false, EmailEnabled = true }],
        });

        using var context = OpenTenantContext();
        var row = Assert.Single(context.NotificationPreference);
        Assert.Equal(CandidateEmail, context.Party.Single(x => x.Id == row.PartyId).CandidateEmail);
        Assert.False((await BuildService(CandidateEmail).GetPreferences()).Items.Single(x => x.Type == NotificationTypeConstants.NewMessage).PushEnabled);
    }

    [Fact]
    public async Task UpdatePreferences_RejectsATypeOfTheOtherSide_AndHalfAQuietHoursWindow()
    {
        SignInAs(UserId);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().UpdatePreferences(new UpdateNotificationPreferencesModel
        {
            Preferences = [new() { Type = NotificationTypeConstants.StatusChanged }],
        }));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService(CandidateEmail).UpdatePreferences(new UpdateNotificationPreferencesModel
        {
            Preferences = [new() { Type = NotificationTypeConstants.NewApplicant }],
        }));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().UpdatePreferences(new UpdateNotificationPreferencesModel
        {
            Preferences = [new() { Type = NotificationTypeConstants.NewApplicant, QuietHoursStart = new TimeOnly(22, 0) }],
        }));

        using var context = OpenTenantContext();
        Assert.Empty(context.NotificationPreference);
    }
}
