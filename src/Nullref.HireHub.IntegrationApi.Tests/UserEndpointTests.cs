using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nullref.HireHub.DataStorage.Domain.Types;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// M20 against the real IntegrationApi pipeline: /users (401, 403 users_not_enabled, GET and the list, and the batch-only writes:
/// <c>POST /users:batch</c> and <c>POST /users:deactivate</c> / <c>:reactivate</c> / <c>:invite</c>, each answering 200 with a per-item result
/// whose failures carry the code and HTTP status; validation, stale, role mapping, conflicts, client isolation). There is no single-user write route.
/// </summary>
public class UserEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private const string BatchUrl = "api/v1/users:batch";

    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public UserEndpointTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private Guid RoleId(string name)
    {
        using var tenant = Open();
        return tenant.Role.AsNoTracking().First(x => x.Name == name).Id;
    }

    private (string Token, Guid ClientId) NewClient(string slug, bool manageUsers = true, bool invites = true, bool link = false, params (string Key, string Role)[] mapping)
    {
        var map = mapping.Select(x => new TenantEntity.IntegrationClientUserRole { ExternalRole = x.Key, RoleId = RoleId(x.Role) }).ToList();
        var clientId = _factory.SeedClient(slug, slug, canManageUsers: manageUsers, sendUserInvites: invites, linkExistingUsers: link, userRoleMapping: map);
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, "t", clientId);
        return (token, clientId);
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null)
            request.Content = new StringContent(body as string ?? JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return _client.SendAsync(request);
    }

    private static object User(string externalId, string email, string first = "Sam", string last = "Lee", string[]? roles = null, bool? isActive = null, DateTime? sourceUpdatedAt = null)
        => new { externalId, email, firstName = first, lastName = last, externalRoles = roles, isActive, sourceUpdatedAt };

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<string> Code(HttpResponseMessage response)
    {
        var body = await Json(response);
        return body.TryGetProperty("code", out var code) ? code.GetString()! : body.ToString();
    }

    private TenantDataContextType Open() => TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);

    /// <summary>One user through <c>POST /users:batch</c> (a 1-item batch): asserts the call itself answered 200 and returns the item's result.</summary>
    private async Task<JsonElement> Upsert(string? token, object user)
    {
        var response = await Send(HttpMethod.Post, BatchUrl, token, new { items = new[] { user } });
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return Single(await Json(response));
    }

    /// <summary>One user through <c>POST /users:{action}</c> (a 1-item batch): asserts the call answered 200 and returns the item's result.</summary>
    private async Task<JsonElement> Act(string action, string? token, string externalId)
    {
        var response = await Send(HttpMethod.Post, $"api/v1/users:{action}", token, new { items = new[] { new { externalId } } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Single(await Json(response));
    }

    private static JsonElement Single(JsonElement batch) => batch.GetProperty("items").EnumerateArray().Single();

    private static string Status(JsonElement item) => item.GetProperty("status").GetString()!;

    private static JsonElement UserOf(JsonElement item) => item.GetProperty("user");

    private static string ErrorCode(JsonElement item) => item.GetProperty("error").GetProperty("code").GetString()!;

    private static int ErrorStatus(JsonElement item) => item.GetProperty("error").GetProperty("status").GetInt32();

    // ---------- auth and opt-in ----------

    [Fact]
    public async Task NoToken_Returns401_OnEveryWriteRoute()
    {
        foreach (var url in new[] { BatchUrl, "api/v1/users:deactivate", "api/v1/users:reactivate", "api/v1/users:invite" })
        {
            var response = await Send(HttpMethod.Post, url, null, new { items = new[] { new { externalId = "u-1" } } });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task ClientWithoutTheUsersFlag_Gets403UsersNotEnabled_OnEveryRoute()
    {
        var (token, _) = NewClient("u-off", manageUsers: false);
        var ids = new { items = new[] { new { externalId = "u-1" } } };

        var get = await Send(HttpMethod.Get, "api/v1/users/u-1", token);
        var list = await Send(HttpMethod.Get, "api/v1/users", token);
        var batch = await Send(HttpMethod.Post, BatchUrl, token, new { items = new[] { User("u-1", UniqueEmail()) } });
        var deactivate = await Send(HttpMethod.Post, "api/v1/users:deactivate", token, ids);
        var reactivate = await Send(HttpMethod.Post, "api/v1/users:reactivate", token, ids);
        var invite = await Send(HttpMethod.Post, "api/v1/users:invite", token, ids);

        foreach (var response in new[] { get, list, batch, deactivate, reactivate, invite })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("users_not_enabled", await Code(response));
        }
    }

    [Fact]
    public async Task TheSingleUserWriteRoutes_DoNotExist()
    {
        var (token, _) = NewClient("u-no-single");

        var put = await Send(HttpMethod.Put, "api/v1/users/u-1", token, User("u-1", UniqueEmail()));
        var delete = await Send(HttpMethod.Delete, "api/v1/users/u-1", token);
        var reactivate = await Send(HttpMethod.Post, "api/v1/users/u-1/reactivate", token);
        var invite = await Send(HttpMethod.Post, "api/v1/users/u-1/invite", token);

        foreach (var response in new[] { put, delete, reactivate, invite })
            Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, $"unexpected {response.StatusCode}");
    }

    // ---------- validation ----------

    [Fact]
    public async Task Batch_InvalidItems_FailPerItemWith422_AndTheCallStillAnswers200()
    {
        var (token, _) = NewClient("u-validation");

        var noEmail = await Upsert(token, User("u-1", ""));
        var badEmail = await Upsert(token, User("u-1", "not-an-email"));
        var badId = await Upsert(token, User("bad id", UniqueEmail()));

        foreach (var item in new[] { noEmail, badEmail, badId })
        {
            Assert.Equal("Failed", Status(item));
            Assert.Equal("validation_failed", ErrorCode(item));
            Assert.Equal(422, ErrorStatus(item));
        }
    }

    // ---------- upsert (users:batch) ----------

    [Fact]
    public async Task Batch_NewUser_IsCreated_AsAPasswordlessActiveAccount_AndReplayIsUpdated()
    {
        var (token, _) = NewClient("u-create", mapping: ("recruiter", "Recruiter"));
        var email = UniqueEmail();

        var created = await Upsert(token, User("u-100", email, roles: ["recruiter"]));
        var replay = await Upsert(token, User("u-100", email, roles: ["recruiter"]));

        Assert.Equal("Created", Status(created));
        Assert.Equal("u-100", created.GetProperty("externalId").GetString());
        var body = UserOf(created);
        Assert.Equal("u-100", body.GetProperty("externalId").GetString());
        Assert.True(body.GetProperty("created").GetBoolean());
        Assert.True(body.GetProperty("isActive").GetBoolean());
        Assert.False(body.GetProperty("hasPassword").GetBoolean());
        Assert.Contains(body.GetProperty("roles").EnumerateArray(), x => x.GetProperty("name").GetString() == "Recruiter");

        Assert.Equal("Updated", Status(replay));
        var replayBody = UserOf(replay);
        Assert.False(replayBody.GetProperty("created").GetBoolean());
        Assert.Equal(body.GetProperty("userId").GetGuid(), replayBody.GetProperty("userId").GetGuid());

        using var tenant = Open();
        Assert.Single(tenant.UserAccount.AsNoTracking().Where(x => x.Email == email));
    }

    [Fact]
    public async Task Batch_UnmappedRole_FailsTheItemWith422RoleNotMapped_AndCreatesNothing()
    {
        var (token, _) = NewClient("u-unmapped");
        var email = UniqueEmail();

        var item = await Upsert(token, User("u-1", email, roles: ["superhero"]));

        Assert.Equal("Failed", Status(item));
        Assert.Equal("role_not_mapped", ErrorCode(item));
        Assert.Equal(422, ErrorStatus(item));
        using var tenant = Open();
        Assert.False(tenant.UserAccount.AsNoTracking().Any(x => x.Email == email));
    }

    [Fact]
    public async Task Batch_RoleMappedToAnAdminRole_FailsTheItemWith422RoleNotAllowed()
    {
        var (token, _) = NewClient("u-escalate", mapping: ("boss", "Admin"));

        var item = await Upsert(token, User("u-1", UniqueEmail(), roles: ["boss"]));

        Assert.Equal("role_not_allowed_for_integration", ErrorCode(item));
        Assert.Equal(422, ErrorStatus(item));
    }

    [Fact]
    public async Task Batch_EmailOfANativeUser_FailsTheItemWith409_AndLeavesItAlone()
    {
        var (token, _) = NewClient("u-native");
        var email = UniqueEmail();
        using (var tenant = Open())
        {
            tenant.UserAccount.Add(new TenantEntity.UserAccount { Email = email, FirstName = "Native", LastName = "User" });
            tenant.SaveChanges();
        }

        var item = await Upsert(token, User("u-1", email));

        Assert.Equal("Failed", Status(item));
        Assert.Equal("email_belongs_to_non_integration_user", ErrorCode(item));
        Assert.Equal(409, ErrorStatus(item));
        using var check = Open();
        Assert.Equal("Native", check.UserAccount.AsNoTracking().Single(x => x.Email == email).FirstName);
    }

    [Fact]
    public async Task Batch_EmailOfANativeUser_IsLinkedWhenTheClientAllowsIt()
    {
        var (token, _) = NewClient("u-link", link: true);
        var email = UniqueEmail();
        Guid existing;
        using (var tenant = Open())
        {
            var account = new TenantEntity.UserAccount { Email = email, FirstName = "Native", LastName = "User" };
            tenant.UserAccount.Add(account);
            tenant.SaveChanges();
            existing = account.UserId;
        }

        var item = await Upsert(token, User("u-1", email, first: "Other"));

        Assert.Equal("Created", Status(item));
        var body = UserOf(item);
        Assert.True(body.GetProperty("matchedExisting").GetBoolean());
        Assert.Equal(existing, body.GetProperty("userId").GetGuid());
        using var check = Open();
        Assert.Single(check.UserAccount.AsNoTracking().Where(x => x.Email == email));
        Assert.Equal("Native", check.UserAccount.AsNoTracking().Single(x => x.Email == email).FirstName);
    }

    [Fact]
    public async Task Batch_EmailLinkedToAnotherClient_FailsTheItemWith409()
    {
        var (a, _) = NewClient("u-iso-a");
        var (b, _) = NewClient("u-iso-b");
        var email = UniqueEmail();
        await Upsert(a, User("a-1", email));

        var item = await Upsert(b, User("b-1", email));

        Assert.Equal("email_belongs_to_another_integration_user", ErrorCode(item));
        Assert.Equal(409, ErrorStatus(item));
    }

    [Fact]
    public async Task Batch_ChangingTheEmail_FailsTheItemWith409()
    {
        var (token, _) = NewClient("u-email-change");
        await Upsert(token, User("u-1", UniqueEmail()));

        var item = await Upsert(token, User("u-1", UniqueEmail()));

        Assert.Equal("email_cannot_change", ErrorCode(item));
        Assert.Equal(409, ErrorStatus(item));
    }

    [Fact]
    public async Task Batch_StaleSourceUpdatedAt_IsIgnored_WithAppliedFalse()
    {
        var (token, _) = NewClient("u-stale");
        var email = UniqueEmail();
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        await Upsert(token, User("u-1", email, first: "Newer", sourceUpdatedAt: t));

        var stale = await Upsert(token, User("u-1", email, first: "Older", sourceUpdatedAt: t.AddHours(-1)));

        Assert.Equal("Ignored", Status(stale));
        Assert.False(UserOf(stale).GetProperty("applied").GetBoolean());
        Assert.Equal("Newer", UserOf(stale).GetProperty("firstName").GetString());
    }

    [Fact]
    public async Task Batch_OmittedIsActive_NeverReactivates_ExplicitTrueDoes()
    {
        var (token, _) = NewClient("u-replay");
        var email = UniqueEmail();
        await Upsert(token, User("u-1", email));
        await Act("deactivate", token, "u-1");

        var replay = await Upsert(token, User("u-1", email));
        var explicitOn = await Upsert(token, User("u-1", email, isActive: true));

        Assert.False(UserOf(replay).GetProperty("isActive").GetBoolean());
        Assert.True(UserOf(explicitOn).GetProperty("isActive").GetBoolean());
    }

    // ---------- get / list ----------

    [Fact]
    public async Task Get_OwnUser_Returns200_UnknownAndOtherClientsId_Return404()
    {
        var (a, _) = NewClient("u-get-a");
        var (b, _) = NewClient("u-get-b");
        await Upsert(a, User("a-1", UniqueEmail()));

        var own = await Send(HttpMethod.Get, "api/v1/users/a-1", a);
        var unknown = await Send(HttpMethod.Get, "api/v1/users/nope", a);
        var other = await Send(HttpMethod.Get, "api/v1/users/a-1", b);

        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal("user_not_found", await Code(other));
    }

    [Fact]
    public async Task List_ReturnsOnlyThisClientsUsers_AndFiltersByIsActive()
    {
        var (a, _) = NewClient("u-list-a");
        var (b, _) = NewClient("u-list-b");
        await Upsert(a, User("a-1", UniqueEmail()));
        await Upsert(a, User("a-2", UniqueEmail()));
        await Upsert(b, User("b-1", UniqueEmail()));
        await Act("deactivate", a, "a-2");

        var all = await Json(await Send(HttpMethod.Get, "api/v1/users", a));
        var inactive = await Json(await Send(HttpMethod.Get, "api/v1/users?isActive=false", a));

        Assert.Equal(2, all.GetProperty("items").GetArrayLength());
        var only = Assert.Single(inactive.GetProperty("items").EnumerateArray());
        Assert.Equal("a-2", only.GetProperty("externalId").GetString());
    }

    // ---------- batch ----------

    [Fact]
    public async Task Batch_ReportsEachItem_AndOneFailureDoesNotStopTheOthers()
    {
        var (token, _) = NewClient("u-batch", mapping: ("recruiter", "Recruiter"));
        var good = UniqueEmail();
        var body = new
        {
            items = new object[]
            {
                new { externalId = "b-1", email = good, firstName = "A", lastName = "B", externalRoles = new[] { "recruiter" } },
                new { externalId = "b-2", email = UniqueEmail(), firstName = "C", lastName = "D", externalRoles = new[] { "unknown" } },
                new { externalId = "b-1", email = good, firstName = "A", lastName = "B" },
            },
        };

        var response = await Send(HttpMethod.Post, BatchUrl, token, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(1, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(2, json.GetProperty("failed").GetInt32());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal("Created", Status(items[0]));
        Assert.Equal("role_not_mapped", ErrorCode(items[1]));
        Assert.Equal("duplicate_in_batch", ErrorCode(items[2]));
        using var tenant = Open();
        Assert.True(tenant.UserAccount.AsNoTracking().Any(x => x.Email == good));
    }

    [Fact]
    public async Task Batch_EmptyOrTooLarge_Returns422()
    {
        var (token, _) = NewClient("u-batch-limits");

        var empty = await Send(HttpMethod.Post, BatchUrl, token, new { items = Array.Empty<object>() });
        var big = await Send(HttpMethod.Post, BatchUrl, token, new
        {
            items = Enumerable.Range(0, 101).Select(i => new { externalId = $"x-{i}", email = UniqueEmail(), firstName = "A", lastName = "B" }).ToArray(),
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, big.StatusCode);
    }

    // ---------- deactivate / reactivate / invite (action batches) ----------

    [Fact]
    public async Task Deactivate_KeepsTheAccount_RevokesSessions_ReplayIsIgnored_AndReactivateRestoresIt()
    {
        var (token, _) = NewClient("u-deact");
        var email = UniqueEmail();
        var user = UserOf(await Upsert(token, User("u-1", email)));
        var userId = user.GetProperty("userId").GetGuid();
        Guid partyId;
        using (var tenant = Open())
        {
            var party = new TenantEntity.Party { StaffUserId = userId };
            tenant.Party.Add(party);
            tenant.SaveChanges();
            partyId = party.Id;
            tenant.MobileSession.Add(new TenantEntity.MobileSession { PartyId = partyId, Kind = MobileSessionKindConstants.Staff, RefreshTokenHash = Guid.NewGuid().ToString("N")[..32], DeviceId = "d1", AppVersion = "1.0", ExpiresAt = DateTime.UtcNow.AddDays(10) });
            tenant.SaveChanges();
        }

        var deactivated = await Act("deactivate", token, "u-1");
        var replay = await Act("deactivate", token, "u-1");

        Assert.Equal("Updated", Status(deactivated));
        Assert.False(UserOf(deactivated).GetProperty("isActive").GetBoolean());
        Assert.Equal("Ignored", Status(replay));
        Assert.False(UserOf(replay).GetProperty("isActive").GetBoolean());
        using (var tenant = Open())
        {
            Assert.False(tenant.UserAccount.AsNoTracking().Single(x => x.UserId == userId).IsActive);
            Assert.All(tenant.MobileSession.AsNoTracking().Where(x => x.PartyId == partyId), s => Assert.NotNull(s.RevokedAt));
        }

        var reactivated = await Act("reactivate", token, "u-1");
        var again = await Act("reactivate", token, "u-1");
        Assert.Equal("Updated", Status(reactivated));
        Assert.True(UserOf(reactivated).GetProperty("isActive").GetBoolean());
        Assert.Equal("Ignored", Status(again));
    }

    [Fact]
    public async Task Deactivate_UnknownAndOtherClientsUser_FailTheItemWith404UserNotFound()
    {
        var (a, _) = NewClient("u-deact-a");
        var (b, _) = NewClient("u-deact-b");
        await Upsert(a, User("a-1", UniqueEmail()));

        var unknown = await Act("deactivate", a, "nope");
        var other = await Act("deactivate", b, "a-1");

        foreach (var item in new[] { unknown, other })
        {
            Assert.Equal("Failed", Status(item));
            Assert.Equal("user_not_found", ErrorCode(item));
            Assert.Equal(404, ErrorStatus(item));
        }
    }

    [Fact]
    public async Task Deactivate_AnAdministrator_FailsTheItemWith409UserIsPrivileged()
    {
        var (token, _) = NewClient("u-deact-admin");
        var user = UserOf(await Upsert(token, User("u-1", UniqueEmail())));
        using (var tenant = Open())
        {
            var account = tenant.UserAccount.Single(x => x.UserId == user.GetProperty("userId").GetGuid());
            account.RoleList = [.. account.RoleList, RoleId("Admin")];
            tenant.SaveChanges();
        }

        var item = await Act("deactivate", token, "u-1");

        Assert.Equal("user_is_privileged", ErrorCode(item));
        Assert.Equal(409, ErrorStatus(item));
    }

    [Fact]
    public async Task Reactivate_AnAccountAnAdministratorDisabled_FailsTheItemWith409()
    {
        var (token, _) = NewClient("u-admin-off");
        var user = UserOf(await Upsert(token, User("u-1", UniqueEmail())));
        using (var tenant = Open())
        {
            tenant.UserAccount.Single(x => x.UserId == user.GetProperty("userId").GetGuid()).IsActive = false;
            tenant.SaveChanges();
        }

        var item = await Act("reactivate", token, "u-1");

        Assert.Equal("Failed", Status(item));
        Assert.Equal("user_disabled_in_hirehub", ErrorCode(item));
        Assert.Equal(409, ErrorStatus(item));
    }

    [Fact]
    public async Task Invite_ResendsForAPasswordlessUser_AndFailsTheItemWhenInvitesAreOff()
    {
        var (on, _) = NewClient("u-invite-on");
        var (off, _) = NewClient("u-invite-off", invites: false);
        await Upsert(on, User("u-1", UniqueEmail()));
        await Upsert(off, User("u-1", UniqueEmail()));

        var sent = await Act("invite", on, "u-1");
        var refused = await Act("invite", off, "u-1");

        Assert.Equal("Updated", Status(sent));
        Assert.True(UserOf(sent).GetProperty("inviteSent").GetBoolean());
        Assert.Equal("Failed", Status(refused));
        Assert.Equal("invites_disabled", ErrorCode(refused));
        Assert.Equal(409, ErrorStatus(refused));
    }

    [Fact]
    public async Task ActionBatches_ReportEachItem_DuplicatesFail_AndTheCallAlwaysAnswers200()
    {
        var (token, _) = NewClient("u-actions");
        await Upsert(token, User("a-1", UniqueEmail()));
        await Upsert(token, User("a-2", UniqueEmail()));

        var response = await Send(HttpMethod.Post, "api/v1/users:deactivate", token, new { items = new[] { new { externalId = "a-1" }, new { externalId = "ghost" }, new { externalId = "a-1" }, new { externalId = "a-2" } } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(2, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(2, json.GetProperty("failed").GetInt32());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal("Updated", Status(items[0]));
        Assert.Equal("user_not_found", ErrorCode(items[1]));
        Assert.Equal("duplicate_in_batch", ErrorCode(items[2]));
        Assert.Equal(422, ErrorStatus(items[2]));
        Assert.Equal("Updated", Status(items[3]));
    }

    [Fact]
    public async Task ActionBatches_EmptyOrOver250_Return422_And250IsAccepted()
    {
        var (token, _) = NewClient("u-action-limits");

        foreach (var action in new[] { "deactivate", "reactivate", "invite" })
        {
            var url = $"api/v1/users:{action}";
            var empty = await Send(HttpMethod.Post, url, token, new { items = Array.Empty<object>() });
            var big = await Send(HttpMethod.Post, url, token, new { items = Enumerable.Range(0, 251).Select(i => new { externalId = $"x-{i}" }).ToArray() });
            var limit = await Send(HttpMethod.Post, url, token, new { items = Enumerable.Range(0, 250).Select(i => new { externalId = $"x-{i}" }).ToArray() });

            Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, big.StatusCode);
            Assert.Equal(HttpStatusCode.OK, limit.StatusCode);   // all unknown ids: each item fails on its own
        }
    }
}
