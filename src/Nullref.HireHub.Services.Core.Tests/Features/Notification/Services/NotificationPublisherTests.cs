using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

/// <summary>INotificationPublisher only writes rows (MOBILE-APP-PLAN.md sections 7.2 and 7.3).</summary>
public class NotificationPublisherTests : NotificationTestBase
{
    private static NotificationPayload Payload(string title = "New applicant", string body = "ICU RN, Dallas: 2 new today")
        => new(title, body, "/recruiter/jobs/1", new Dictionary<string, string?> { ["jobId"] = "abc" });

    private Guid NewParty()
    {
        using var context = OpenTenantContext();
        var party = new TenantEntity.Party { StaffUserId = Guid.NewGuid() };
        context.Party.Add(party);
        context.SaveChanges();
        return party.Id;
    }

    [Fact]
    public async Task Publish_WritesOneRowPerRecipient_WithTypeRouteTenantSlugAndTheCallersIds()
    {
        var first = NewParty();
        var second = NewParty();

        await BuildPublisher().Publish([first, second, first], NotificationTypeConstants.NewApplicant, Payload());

        var rows = Rows();
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { first, second }.Order(), rows.Select(x => x.PartyId).Order());
        var row = rows[0];
        Assert.Equal(NotificationTypeConstants.NewApplicant, row.Type);
        Assert.Equal("New applicant", row.Title);
        Assert.Equal("ICU RN, Dallas: 2 new today", row.Body);
        Assert.Equal("newApplicant", row.DataJson["type"]);
        Assert.Equal("/recruiter/jobs/1", row.DataJson["route"]);
        Assert.Equal(Slug, row.DataJson["tenantSlug"]);
        Assert.Equal("abc", row.DataJson["jobId"]);
        Assert.Null(row.ReadAt);
        Assert.Equal(NotificationPushStatusConstants.Pending, row.PushStatus);
        Assert.Equal(0, row.PushAttempts);
        Assert.Null(row.PushedAt);
    }

    [Fact]
    public async Task Publish_ToAPartyThatSwitchedPushOffForTheType_WritesTheRowAsSkipped()
    {
        var off = NewParty();
        var on = NewParty();
        var otherType = NewParty();
        using (var context = OpenTenantContext())
        {
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = off, Type = NotificationTypeConstants.NewApplicant, PushEnabled = false });
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = otherType, Type = NotificationTypeConstants.StageStalled, PushEnabled = false });
            context.SaveChanges();
        }

        await BuildPublisher().Publish([off, on, otherType], NotificationTypeConstants.NewApplicant, Payload());

        var rows = Rows();
        Assert.Equal(3, rows.Count);
        Assert.Equal(NotificationPushStatusConstants.Skipped, rows.Single(x => x.PartyId == off).PushStatus);
        Assert.Equal(NotificationPushStatusConstants.Pending, rows.Single(x => x.PartyId == on).PushStatus);
        Assert.Equal(NotificationPushStatusConstants.Pending, rows.Single(x => x.PartyId == otherType).PushStatus);
    }

    [Fact]
    public async Task Publish_CutsTitleAndBodyToTheColumnSizes()
    {
        await BuildPublisher().Publish([NewParty()], NotificationTypeConstants.StageStalled, Payload(new string('t', 500), new string('b', 900)));

        var row = Assert.Single(Rows());
        Assert.Equal(TenantEntity.Notification.MaxLengthValues.Title, row.Title.Length);
        Assert.Equal(TenantEntity.Notification.MaxLengthValues.Body, row.Body.Length);
    }

    [Fact]
    public async Task Publish_WithoutRecipients_WritesNothing_AndNeverThrows()
    {
        await BuildPublisher().Publish([], NotificationTypeConstants.NewApplicant, Payload());
        await BuildPublisher().Publish([Guid.Empty], NotificationTypeConstants.NewApplicant, Payload());

        Assert.Empty(Rows());
    }

    [Fact]
    public async Task Publish_WhenTheTenantHasNoSlug_StillWritesTheRow_WithoutTheSlug()
    {
        using (var admin = OpenAdminContext())
        {
            admin.Tenant.RemoveRange(admin.Tenant);
            admin.SaveChanges();
        }

        await BuildPublisher().Publish([NewParty()], NotificationTypeConstants.NewApplicant, Payload());

        var row = Assert.Single(Rows());
        Assert.False(row.DataJson.ContainsKey("tenantSlug"));
        Assert.Equal("newApplicant", row.DataJson["type"]);
    }
}
