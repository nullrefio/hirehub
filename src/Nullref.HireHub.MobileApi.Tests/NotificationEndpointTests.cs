using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>The shared inbox and preferences routes (MOBILE-APP-PLAN.md section 7.5, "any signed-in party"): either side's token works and each caller only ever
/// sees their own party's rows.</summary>
public class NotificationEndpointTests : MobileAuthEndpointTestBase
{
    private const string CandidateEmail = "candidate@example.com";

    private Guid SeedParty(Func<TenantEntity.Party> party, int notifications, string titlePrefix)
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var wanted = party();
        var row = tenant.Party.FirstOrDefault(x => x.StaffUserId == wanted.StaffUserId && x.CandidateEmail == wanted.CandidateEmail);
        if (row == null)
        {
            row = wanted;
            tenant.Party.Add(row);
        }

        var at = new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < notifications; i++)
        {
            tenant.Notification.Add(new TenantEntity.Notification
            {
                PartyId = row.Id, Type = NotificationType(row), Title = $"{titlePrefix}{i}", Body = "body", CreatedAt = at.AddMinutes(i),
                DataJson = new Dictionary<string, string?> { ["route"] = "/x", ["tenantSlug"] = Slug },
            });
        }

        tenant.SaveChanges();
        return row.Id;
    }

    private static Nullref.HireHub.DataStorage.Domain.Types.NotificationTypeConstants NotificationType(TenantEntity.Party party)
        => party.StaffUserId != null
            ? Nullref.HireHub.DataStorage.Domain.Types.NotificationTypeConstants.NewApplicant
            : Nullref.HireHub.DataStorage.Domain.Types.NotificationTypeConstants.StatusChanged;

    private Guid SeedStaff(int count) => SeedParty(() => new TenantEntity.Party { StaffUserId = UserId }, count, "s");

    private Guid SeedCandidate(int count) => SeedParty(() => new TenantEntity.Party { CandidateEmail = CandidateEmail }, count, "c");

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    // ---------- auth ----------

    [Theory]
    [InlineData("GET", "api/v1/notifications")]
    [InlineData("POST", "api/v1/notifications/read-all")]
    [InlineData("POST", "api/v1/notifications/6a4c0b47-9d86-4d6a-9d3b-0f3f6f0a6f11/read")]
    [InlineData("GET", "api/v1/notification-preferences")]
    [InlineData("PUT", "api/v1/notification-preferences")]
    public async Task Everything_Is401_WithoutAToken(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null, method == "PUT" ? new { preferences = Array.Empty<object>() } : null)).StatusCode);

    // ---------- inbox ----------

    [Fact]
    public async Task Inbox_ForARecruiter_IsPagedBy25_NewestFirst_WithTheUnreadTotal()
    {
        var staff = await SignIn();
        SeedStaff(30);

        var first = await Json(await Send(HttpMethod.Get, "api/v1/notifications", staff.AccessToken));
        var second = await Json(await Send(HttpMethod.Get, "api/v1/notifications?page=2", staff.AccessToken));

        Assert.Equal(25, first.GetProperty("items").GetArrayLength());
        Assert.True(first.GetProperty("hasMore").GetBoolean());
        Assert.Equal(30, first.GetProperty("unreadCount").GetInt32());
        Assert.Equal("s29", first.GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Equal("NewApplicant", first.GetProperty("items")[0].GetProperty("type").GetString());
        Assert.Equal(Slug, first.GetProperty("items")[0].GetProperty("data").GetProperty("tenantSlug").GetString());
        Assert.Equal(5, second.GetProperty("items").GetArrayLength());
        Assert.False(second.GetProperty("hasMore").GetBoolean());
    }

    [Fact]
    public async Task Inbox_ForACandidateToken_ShowsOnlyThatCandidatesRows()
    {
        var staff = await SignIn();
        SeedStaff(2);
        SeedCandidate(3);

        var candidate = await Json(await Send(HttpMethod.Get, "api/v1/notifications", CandidateToken()));
        var recruiter = await Json(await Send(HttpMethod.Get, "api/v1/notifications", staff.AccessToken));

        Assert.Equal(3, candidate.GetProperty("items").GetArrayLength());
        Assert.StartsWith("c", candidate.GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Equal(2, recruiter.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Inbox_ForACallerWithNoParty_IsAnEmptyPage()
    {
        var staff = await SignIn();

        var inbox = await Json(await Send(HttpMethod.Get, "api/v1/notifications", staff.AccessToken));

        Assert.Equal(0, inbox.GetProperty("items").GetArrayLength());
        Assert.Equal(0, inbox.GetProperty("unreadCount").GetInt32());
    }

    // ---------- read ----------

    [Fact]
    public async Task MarkRead_AndReadAll_Work_ForEitherSide()
    {
        var staff = await SignIn();
        SeedStaff(3);
        SeedCandidate(2);
        var first = (await Json(await Send(HttpMethod.Get, "api/v1/notifications", staff.AccessToken))).GetProperty("items")[0].GetProperty("id").GetString();

        var marked = await Send(HttpMethod.Post, $"api/v1/notifications/{first}/read", staff.AccessToken);
        var again = await Send(HttpMethod.Post, $"api/v1/notifications/{first}/read", staff.AccessToken);
        var afterOne = await Json(await Send(HttpMethod.Get, "api/v1/notifications", staff.AccessToken));
        var all = await Send(HttpMethod.Post, "api/v1/notifications/read-all", CandidateToken());
        var candidateAfter = await Json(await Send(HttpMethod.Get, "api/v1/notifications", CandidateToken()));
        var staffAfter = await Json(await Send(HttpMethod.Get, "api/v1/notifications", staff.AccessToken));

        Assert.Equal(HttpStatusCode.NoContent, marked.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(2, afterOne.GetProperty("unreadCount").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, all.StatusCode);
        Assert.Equal(0, candidateAfter.GetProperty("unreadCount").GetInt32());
        Assert.Equal(2, staffAfter.GetProperty("unreadCount").GetInt32());
    }

    [Fact]
    public async Task MarkRead_OfAnotherPartysRow_Or_AnUnknownId_Is404()
    {
        var staff = await SignIn();
        SeedStaff(1);
        SeedCandidate(1);
        var candidateRow = (await Json(await Send(HttpMethod.Get, "api/v1/notifications", CandidateToken()))).GetProperty("items")[0].GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/notifications/{candidateRow}/read", staff.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/notifications/{Guid.NewGuid()}/read", staff.AccessToken)).StatusCode);
        Assert.Equal(1, (await Json(await Send(HttpMethod.Get, "api/v1/notifications", CandidateToken()))).GetProperty("unreadCount").GetInt32());
    }

    // ---------- preferences ----------

    [Fact]
    public async Task Preferences_ListTheTypesOfTheCallersSide_WithDefaults()
    {
        var staff = await SignIn();

        var recruiter = await Json(await Send(HttpMethod.Get, "api/v1/notification-preferences", staff.AccessToken));
        var candidate = await Json(await Send(HttpMethod.Get, "api/v1/notification-preferences", CandidateToken()));

        Assert.Equal(NotificationTypes.Recruiter.Count, recruiter.GetProperty("items").GetArrayLength());
        Assert.Equal(NotificationTypes.Candidate.Count, candidate.GetProperty("items").GetArrayLength());
        Assert.True(recruiter.GetProperty("items")[0].GetProperty("pushEnabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, recruiter.GetProperty("items")[0].GetProperty("quietHoursStart").ValueKind);
    }

    [Fact]
    public async Task Preferences_Put_SavesTheChoice_AndGetReturnsIt()
    {
        var staff = await SignIn();
        var body = new
        {
            preferences = new[] { new { type = "StageStalled", pushEnabled = false, emailEnabled = true, quietHoursStart = "22:00:00", quietHoursEnd = "07:00:00" } },
        };

        var put = await Send(HttpMethod.Put, "api/v1/notification-preferences", staff.AccessToken, body);
        var get = await Json(await Send(HttpMethod.Get, "api/v1/notification-preferences", staff.AccessToken));

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var stalled = get.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("type").GetString() == "StageStalled");
        Assert.False(stalled.GetProperty("pushEnabled").GetBoolean());
        Assert.Equal("22:00:00", stalled.GetProperty("quietHoursStart").GetString());
        Assert.Equal("07:00:00", stalled.GetProperty("quietHoursEnd").GetString());
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        Assert.Single(tenant.NotificationPreference);
    }

    [Fact]
    public async Task Preferences_Put_ForATypeOfTheOtherSide_Is400()
    {
        var staff = await SignIn();

        var response = await Send(HttpMethod.Put, "api/v1/notification-preferences", staff.AccessToken,
            new { preferences = new[] { new { type = "StatusChanged", pushEnabled = false, emailEnabled = true } } });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }
}
