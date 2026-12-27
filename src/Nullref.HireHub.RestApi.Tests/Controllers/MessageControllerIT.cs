using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Recruiter &lt;-&gt; candidate messaging end to end, against real services and real JWT validation
/// (in-memory databases), the same host <see cref="CandidateHubControllerIT"/> uses: the staff
/// pipeline is the production one (JwtBearer, UserFederationMiddleware, [HasPermission]) and the
/// candidate routes sit behind CandidateContextMiddleware. Proves what only exists end to end: the
/// candidate routes answer 401 to no/staff/expired/forged tokens, a candidate token is rejected by
/// the staff routes, permissions gate the staff routes, and a real conversation between a candidate
/// and a recruiter works through both APIs with the right status codes.
///
/// Every test seeds its own application (unique candidate email) and picks its own recruiter (a
/// distinct permission set gives a distinct provisioned user), so tests cannot see each other's
/// unread counts whatever order xUnit runs them in. Each request that reaches a candidate controller
/// counts against the per-IP "public-application" limiter (30/min, one client address per host); this
/// class stays around half of that. Requests rejected with 401 by the middleware do not count.
/// </summary>
public class MessageControllerIT : IClassFixture<CandidateHubRealAuthFactory>
{
    private const string StaffBase = "api/v1/messages/";
    private const string CandidateBase = "api/v1/candidate/messages/";
    private static readonly string AnyId = Guid.NewGuid().ToString();

    /// <summary>The eight message routes, as (method, path relative to the controller base).</summary>
    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "conversations" },
        { "GET", $"conversations/{AnyId}" },
        { "POST", "conversations" },
        { "POST", $"conversations/{AnyId}/messages" },
        { "PUT", $"conversations/{AnyId}/read" },
        { "PUT", $"conversations/{AnyId}/archive?isArchived=true" },
        { "DELETE", $"messages/{AnyId}" },
        { "GET", "unread-count" },
    };

    private readonly CandidateHubRealAuthFactory _factory;
    private readonly HttpClient _client;
    private readonly JwtSettings _settings;

    public MessageControllerIT(CandidateHubRealAuthFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _settings = factory.Services.GetRequiredService<JwtSettings>();
    }

    // ---------- fixtures ----------

    /// <summary>A recruiter with view+edit candidates; <paramref name="slot"/> picks an extra permission so each
    /// slot is a different provisioned user.</summary>
    private static PermissionConstants[] RecruiterPermissions(int slot)
        => [PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, .. Enum.GetValues<PermissionConstants>()
            .Where(x => x != PermissionConstants.ViewCandidates && x != PermissionConstants.EditCandidates)
            .Skip(slot).Take(1)];

    private Guid UserId(params PermissionConstants[] permissions)
        => _factory.Services.GetRequiredService<TestUserProvisioner>().GetOrCreateUserId(permissions);

    private string RealStaffToken(params PermissionConstants[] permissions)
    {
        var userId = UserId(permissions);
        var staffSettings = new JwtSettings
        {
            Issuer = _settings.Issuer,
            Audience = _settings.Audience,
            SigningKey = string.IsNullOrEmpty(_settings.SigningKey) ? Nullref.HireHub.Hosting.Authentication.JwtValidationParametersFactory.DevelopmentStaffSigningKey : _settings.SigningKey,
        };
        return new TokenService(staffSettings).CreateToken(userId, $"{userId}@test.local").AccessToken;
    }

    private string CandidateToken(string email)
        => new CandidateTokenService(_settings).CreateToken(_factory.TenantId, "acme-hub", email).AccessToken;

    private string ExpiredCandidateToken()
        => CandidateAuthTestHelpers.Mint(_settings.CandidateSigningKey, _settings.Issuer, _settings.CandidateAudience, DateTime.UtcNow.AddMinutes(-30));

    private string ForgedCandidateToken()
        => CandidateAuthTestHelpers.Mint(
            string.IsNullOrEmpty(_settings.SigningKey) ? Nullref.HireHub.Hosting.Authentication.JwtValidationParametersFactory.DevelopmentStaffSigningKey : _settings.SigningKey,
            _settings.Issuer, _settings.CandidateAudience, DateTime.UtcNow.AddMinutes(30));

    /// <summary>A candidate with one application on a fresh job, whose recruiter is <paramref name="recruiterUserId"/>.</summary>
    private Guid SeedApplication(string email, Guid? recruiterUserId, string jobTitle = "Staff Engineer")
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.Where(x => x.Kind == StageKindConstants.Active).OrderBy(x => x.Ordinal).First().Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Jane", LastName = "Test", Email = email };
        var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipelineId, RecruiterUserId = recruiterUserId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stageId,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    private Task<HttpResponseMessage> Send(string method, string url, string? bearer, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (bearer != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body != null)
            request.Content = JsonContent.Create(body);
        return _client.SendAsync(request);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    // ---------- the candidate routes: 401 for everything but a candidate token ----------

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task CandidateRoutes_NoToken_Return401(string method, string path)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(method, CandidateBase + path, null, new { })).StatusCode);

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task CandidateRoutes_AStaffToken_Returns401_EvenForARealStaffUserWithEveryPermission(string method, string path)
    {
        var staff = RealStaffToken(Enum.GetValues<PermissionConstants>());

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(method, CandidateBase + path, staff, new { })).StatusCode);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task CandidateRoutes_ExpiredAndForgedTokens_Return401(string method, string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(method, CandidateBase + path, ExpiredCandidateToken(), new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(method, CandidateBase + path, ForgedCandidateToken(), new { })).StatusCode);
    }

    // ---------- the staff routes: staff only, and gated by permission ----------

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task StaffRoutes_ACandidateToken_Returns401(string method, string path)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(method, StaffBase + path, CandidateToken("jane-staffroutes@example.com"), new { })).StatusCode);

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task StaffRoutes_NoToken_Return401(string method, string path)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(method, StaffBase + path, null, new { })).StatusCode);

    [Fact]
    public async Task StaffRoutes_ARealStaffUserWithoutCandidatePermissions_Returns403()
    {
        var nobody = RealStaffToken();

        Assert.Equal(HttpStatusCode.Forbidden, (await Send("GET", StaffBase + "conversations", nobody)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("GET", StaffBase + "unread-count", nobody)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("POST", StaffBase + "conversations", nobody, new { ticketId = Guid.NewGuid(), body = "hi" })).StatusCode);
    }

    [Fact]
    public async Task StaffRoutes_ViewOnlyCanRead_ButNotWrite()
    {
        var viewOnly = RealStaffToken(PermissionConstants.ViewCandidates);

        Assert.Equal(HttpStatusCode.OK, (await Send("GET", StaffBase + "conversations", viewOnly)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send("GET", StaffBase + "unread-count", viewOnly)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("POST", StaffBase + "conversations", viewOnly, new { ticketId = Guid.NewGuid(), body = "hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("POST", $"{StaffBase}conversations/{Guid.NewGuid()}/messages", viewOnly, new { body = "hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("DELETE", $"{StaffBase}messages/{Guid.NewGuid()}", viewOnly)).StatusCode);
    }

    // ---------- a real conversation, end to end ----------

    [Fact]
    public async Task ACandidateAndARecruiterHaveAConversationThroughBothApis()
    {
        var permissions = RecruiterPermissions(0);
        var recruiterId = UserId(permissions);
        var recruiter = RealStaffToken(permissions);
        const string email = "jane-e2e@example.com";
        var candidate = CandidateToken(email);
        var ticketId = SeedApplication(email, recruiterId);

        // The candidate starts the conversation from their application.
        var created = await Send("POST", CandidateBase + "conversations", candidate, new { ticketId, body = "Hi, is the role still open?" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var conversation = await Json(created);
        var conversationId = conversation.GetProperty("conversationId").GetGuid();
        Assert.Equal(ticketId, conversation.GetProperty("ticketId").GetGuid());
        Assert.Equal("Staff Engineer", conversation.GetProperty("subject").GetString());
        Assert.Equal(
            ["Candidate", "Staff"],
            conversation.GetProperty("participants").EnumerateArray().Select(x => x.GetProperty("partyType").GetString()!).ToArray());
        Assert.True(conversation.GetProperty("participants")[0].GetProperty("isSelf").GetBoolean());

        // The recruiter's badge and inbox show it, with the candidate linked to their profile.
        var unread = await Json(await Send("GET", StaffBase + "unread-count", recruiter));
        Assert.Equal(1, unread.GetProperty("count").GetInt32());
        var inbox = await Json(await Send("GET", $"{StaffBase}conversations?ticketId={ticketId}", recruiter));
        var row = Assert.Single(inbox.GetProperty("items").EnumerateArray());
        Assert.Equal(conversationId, row.GetProperty("conversationId").GetGuid());
        Assert.Equal(1, row.GetProperty("unreadCount").GetInt32());
        Assert.Equal("Staff Engineer", row.GetProperty("jobTitle").GetString());
        Assert.Equal("Hi, is the role still open?", row.GetProperty("lastMessagePreview").GetString());
        var candidateParty = row.GetProperty("participants").EnumerateArray().Single(x => x.GetProperty("partyType").GetString() == "Candidate");
        Assert.Equal("Jane Test", candidateParty.GetProperty("displayName").GetString());
        Assert.NotEqual(Guid.Empty, candidateParty.GetProperty("candidateId").GetGuid());

        // Opening and reading it clears the badge.
        var thread = await Json(await Send("GET", $"{StaffBase}conversations/{conversationId}", recruiter));
        Assert.Single(thread.GetProperty("messages").EnumerateArray());
        var read = await Send("PUT", $"{StaffBase}conversations/{conversationId}/read", recruiter);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(0, (await Json(await Send("GET", StaffBase + "unread-count", recruiter))).GetProperty("count").GetInt32());

        // The recruiter replies (201); the candidate sees it as unread.
        var reply = await Send("POST", $"{StaffBase}conversations/{conversationId}/messages", recruiter, new { body = "Yes, when are you free to talk?" });
        Assert.Equal(HttpStatusCode.Created, reply.StatusCode);
        Assert.True((await Json(reply)).GetProperty("isMine").GetBoolean());
        Assert.Equal(1, (await Json(await Send("GET", CandidateBase + "unread-count", candidate))).GetProperty("count").GetInt32());

        var candidateThread = await Json(await Send("GET", $"{CandidateBase}conversations/{conversationId}", candidate));
        var messages = candidateThread.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(["Hi, is the role still open?", "Yes, when are you free to talk?"], messages.Select(x => x.GetProperty("body").GetString()!).ToArray());
        Assert.Equal([true, false], messages.Select(x => x.GetProperty("isMine").GetBoolean()).ToArray());
        Assert.Equal(HttpStatusCode.OK, (await Send("PUT", $"{CandidateBase}conversations/{conversationId}/read", candidate)).StatusCode);
        Assert.Equal(0, (await Json(await Send("GET", CandidateBase + "unread-count", candidate))).GetProperty("count").GetInt32());

        // The candidate answers; only the author can delete, and it disappears for both sides.
        var answer = await Json(await Send("POST", $"{CandidateBase}conversations/{conversationId}/messages", candidate, new { body = "Tomorrow morning?" }));
        var answerId = answer.GetProperty("messageId").GetGuid();
        Assert.Equal(1, (await Json(await Send("GET", StaffBase + "unread-count", recruiter))).GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("DELETE", $"{StaffBase}messages/{answerId}", recruiter)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send("DELETE", $"{CandidateBase}messages/{answerId}", candidate)).StatusCode);
        var afterDelete = await Json(await Send("GET", $"{StaffBase}conversations/{conversationId}", recruiter));
        Assert.Equal(2, afterDelete.GetProperty("messages").GetArrayLength());

        // Archiving is the candidate's own: it leaves their default list but not the recruiter's.
        var archived = await Send("PUT", $"{CandidateBase}conversations/{conversationId}/archive?isArchived=true", candidate);
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        Assert.True((await Json(archived)).GetProperty("isArchived").GetBoolean());
        Assert.Empty((await Json(await Send("GET", CandidateBase + "conversations", candidate))).GetProperty("items").EnumerateArray());
        Assert.Single((await Json(await Send("GET", CandidateBase + "conversations?includeArchived=true", candidate))).GetProperty("items").EnumerateArray());
        Assert.Single((await Json(await Send("GET", $"{StaffBase}conversations?ticketId={ticketId}", recruiter))).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task ARecruiterCanStartTheConversation_AndTheCandidateSeesItInTheirInbox()
    {
        var permissions = RecruiterPermissions(1);
        var recruiter = RealStaffToken(permissions);
        const string email = "jane-staffstart@example.com";
        var candidate = CandidateToken(email);
        var ticketId = SeedApplication(email, null);

        var created = await Send("POST", StaffBase + "conversations", recruiter, new { ticketId, subject = "About your application", body = "Hello Jane" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var conversationId = (await Json(created)).GetProperty("conversationId").GetGuid();

        // A second start for the same ticket posts into the same thread instead of opening another.
        var again = await Json(await Send("POST", StaffBase + "conversations", recruiter, new { ticketId, body = "Following up" }));
        Assert.Equal(conversationId, again.GetProperty("conversationId").GetGuid());
        Assert.Equal(2, again.GetProperty("messages").GetArrayLength());

        var inbox = await Json(await Send("GET", CandidateBase + "conversations", candidate));
        var row = Assert.Single(inbox.GetProperty("items").EnumerateArray());
        Assert.Equal(conversationId, row.GetProperty("conversationId").GetGuid());
        Assert.Equal("About your application", row.GetProperty("subject").GetString());
        Assert.Equal(2, row.GetProperty("unreadCount").GetInt32());
    }

    // ---------- error statuses ----------

    [Fact]
    public async Task ACandidateCannotStartAConversationOnSomeoneElsesTicket_404()
    {
        var recruiterId = UserId(RecruiterPermissions(2));
        var johnsTicket = SeedApplication("john-else@example.com", recruiterId);

        var response = await Send("POST", CandidateBase + "conversations", CandidateToken("jane-else@example.com"), new { ticketId = johnsTicket, body = "Hi" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AnUnknownTicketOrConversation_404_OnBothSides()
    {
        var recruiter = RealStaffToken(RecruiterPermissions(3));
        var candidate = CandidateToken("jane-unknown@example.com");

        Assert.Equal(HttpStatusCode.NotFound, (await Send("POST", StaffBase + "conversations", recruiter, new { ticketId = Guid.NewGuid(), body = "Hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("POST", CandidateBase + "conversations", candidate, new { ticketId = Guid.NewGuid(), body = "Hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("GET", $"{StaffBase}conversations/{Guid.NewGuid()}", recruiter)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("GET", $"{CandidateBase}conversations/{Guid.NewGuid()}", candidate)).StatusCode);
    }

    [Fact]
    public async Task ANonParticipantIsForbidden_403_OnBothSides()
    {
        var owner = RecruiterPermissions(4);
        var ownerId = UserId(owner);
        var ticketId = SeedApplication("jane-private@example.com", ownerId);
        var conversationId = (await Json(await Send("POST", CandidateBase + "conversations", CandidateToken("jane-private@example.com"), new { ticketId, body = "Private" })))
            .GetProperty("conversationId").GetGuid();

        // Another recruiter with the same permissions, and another candidate.
        var otherRecruiter = RealStaffToken(RecruiterPermissions(5));
        var otherCandidate = CandidateToken("john-private@example.com");

        Assert.Equal(HttpStatusCode.Forbidden, (await Send("GET", $"{StaffBase}conversations/{conversationId}", otherRecruiter)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("POST", $"{StaffBase}conversations/{conversationId}/messages", otherRecruiter, new { body = "let me in" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("GET", $"{CandidateBase}conversations/{conversationId}", otherCandidate)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("POST", $"{CandidateBase}conversations/{conversationId}/messages", otherCandidate, new { body = "let me in" })).StatusCode);
    }

    [Fact]
    public async Task InvalidInputAndAnApplicationWithNoRecruiter_422()
    {
        var candidate = CandidateToken("jane-invalid@example.com");
        var noRecruiterTicket = SeedApplication("jane-invalid@example.com", null);

        // A rule the model cannot express: nobody to write to yet.
        var noRecruiter = await Send("POST", CandidateBase + "conversations", candidate, new { ticketId = noRecruiterTicket, body = "Hi" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noRecruiter.StatusCode);
        Assert.Contains("No recruiter is available for this application yet.", await noRecruiter.Content.ReadAsStringAsync());

        // Model validation: [ApiController] rejects these before the action runs (400).
        var emptyBody = await Send("POST", CandidateBase + "conversations", candidate, new { ticketId = noRecruiterTicket, body = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, emptyBody.StatusCode);
        var tooLong = await Send("POST", $"{StaffBase}conversations/{Guid.NewGuid()}/messages", RealStaffToken(RecruiterPermissions(6)), new { body = new string('x', 10001) });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }
}
