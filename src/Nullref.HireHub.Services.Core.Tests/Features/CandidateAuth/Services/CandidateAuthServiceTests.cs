using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateAuth.Services;

/// <summary>CANDIDATE-HUB-PLAN.md §2.2 / §4 — the magic-link flow. CandidateLinkSender is the
/// background half (lookup, throttle, token write, email), CandidateAuthService the request half
/// (validate + enqueue, and Verify). Tenant isolation is by schema, so "another tenant" is a
/// second, separate in-memory tenant database.</summary>
public class CandidateAuthServiceTests : TestBase
{
    private const string BaseUrl = "https://careers.example.com";
    private const string Slug = "acme";

    private readonly FakeEmailSender _emailSender = new();
    private readonly CandidateLinkDispatcher _dispatcher = new();

    public CandidateAuthServiceTests()
    {
        using var admin = OpenAdminContext();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme Test Co", Slug = Slug, IsCreated = true });
        admin.SaveChanges();

        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme Test Co" });
        context.SaveChanges();
    }

    private static IConfiguration Config(string? baseUrl = BaseUrl)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = baseUrl }).Build();

    private static JwtSettings Settings() => new()
    {
        Issuer = "hirehub",
        Audience = "hirehub-clients",
        SigningKey = "staff-signing-key-for-tests-0123456789-abcdef",
        CandidateAudience = "hirehub-candidate",
        CandidateSigningKey = "candidate-signing-key-for-tests-0123456789-abcdef",
        CandidateExpirationMinutes = 60,
    };

    private CandidateLinkSender BuildSender(string? baseUrl = BaseUrl)
        => GetService<CandidateLinkSender>(OpenAdminContext(), _emailSender, Config(baseUrl));

    private CandidateAuthService BuildAuth()
        => GetService<CandidateAuthService>(OpenAdminContext(), _dispatcher, new CandidateTokenService(Settings()), Config());

    private void AddCandidate(string? email)
    {
        using var context = OpenTenantContext();
        context.Candidate.Add(new TenantEntity.Candidate { FirstName = "Jane", LastName = "Doe", Email = email });
        context.SaveChanges();
    }

    private static string TokenFromLink(string body)
    {
        var start = body.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length;
        var end = body.IndexOfAny(['\r', '\n', ' '], start);
        return body[start..(end < 0 ? body.Length : end)];
    }

    /// <summary>Runs the whole happy path for one email and returns the token from the sent email.</summary>
    private async Task<string> IssueToken(string email = "jane@example.com")
    {
        AddCandidate(email);
        await BuildSender().Send(email, "203.0.113.9");
        return TokenFromLink(_emailSender.Sent.Last().Body);
    }

    private void SeedToken(string token, string email, DateTime createdAt, DateTime expiresAt, DateTime? consumedAt = null)
    {
        using var context = OpenTenantContext();
        context.CandidateLoginToken.Add(new TenantEntity.CandidateLoginToken
        {
            EmailNormalized = email,
            TokenHash = CandidateLoginTokenHasher.Hash(token),
            CreatedAt = createdAt,
            ExpiresAt = expiresAt,
            ConsumedAt = consumedAt,
        });
        context.SaveChanges();
    }

    // ---- CandidateLinkSender ----

    [Fact]
    public async Task Send_UnknownEmail_CreatesNothingAndSendsNothing()
    {
        AddCandidate("someone-else@example.com");

        await BuildSender().Send("nobody@example.com", null);

        Assert.Empty(_emailSender.Sent);
        using var context = OpenTenantContext();
        Assert.Empty(context.CandidateLoginToken);
    }

    [Fact]
    public async Task Send_KnownEmail_StoresOnlyTheHashAndEmailsTheLink()
    {
        AddCandidate("jane@example.com");

        await BuildSender().Send("jane@example.com", "203.0.113.9");

        var (to, subject, body) = Assert.Single(_emailSender.Sent);
        Assert.Equal("jane@example.com", to);
        Assert.Contains("Acme Test Co", subject);
        Assert.Contains($"{BaseUrl}/careers/{Slug}/my/verify#token=", body);
        Assert.Contains("Acme Test Co", body);
        Assert.Contains("15 minutes", body);
        Assert.Contains("ignore", body);

        var token = TokenFromLink(body);
        using var context = OpenTenantContext();
        var row = Assert.Single(context.CandidateLoginToken);
        Assert.Equal("jane@example.com", row.EmailNormalized);
        Assert.Equal(CandidateLoginTokenHasher.Hash(token), row.TokenHash);
        Assert.Equal(64, row.TokenHash.Length);
        Assert.NotEqual(token, row.TokenHash);
        Assert.Null(row.ConsumedAt);
        Assert.Equal("203.0.113.9", row.RequestIp);
        Assert.InRange(row.ExpiresAt, DateTime.UtcNow.AddMinutes(14), DateTime.UtcNow.AddMinutes(16));
    }

    [Fact]
    public async Task Send_MatchesTheCandidateEmailCaseInsensitively_AndIgnoresNonMatchingOnes()
    {
        AddCandidate("Jane.Doe@Example.COM");
        AddCandidate("jane.other@example.com");

        await BuildSender().Send("jane.doe@example.com", null);

        var (to, _, _) = Assert.Single(_emailSender.Sent);
        Assert.Equal("jane.doe@example.com", to);
        using var context = OpenTenantContext();
        Assert.Single(context.CandidateLoginToken);
    }

    [Fact]
    public async Task Send_TwoCandidateRowsWithTheSameEmail_StillSendsOneLink()
    {
        AddCandidate("jane@example.com");
        AddCandidate("JANE@example.com");

        await BuildSender().Send("jane@example.com", null);

        Assert.Single(_emailSender.Sent);
        using var context = OpenTenantContext();
        Assert.Single(context.CandidateLoginToken);
    }

    [Fact]
    public async Task Send_CandidateWithNoEmail_IsIgnored()
    {
        AddCandidate(null);

        await BuildSender().Send(string.Empty, null);

        Assert.Empty(_emailSender.Sent);
        using var context = OpenTenantContext();
        Assert.Empty(context.CandidateLoginToken);
    }

    [Fact]
    public async Task Send_FourthRequestWithinFifteenMinutes_SendsNothing()
    {
        AddCandidate("jane@example.com");

        for (var i = 0; i < 4; i++)
            await BuildSender().Send("jane@example.com", null);

        Assert.Equal(CandidateLinkSender.MaxLinksPerWindow, _emailSender.Sent.Count);
        using var context = OpenTenantContext();
        Assert.Equal(CandidateLinkSender.MaxLinksPerWindow, context.CandidateLoginToken.Count());
    }

    [Fact]
    public async Task Send_ThrottleIsPerEmail()
    {
        AddCandidate("jane@example.com");
        AddCandidate("john@example.com");

        for (var i = 0; i < 4; i++)
            await BuildSender().Send("jane@example.com", null);
        await BuildSender().Send("john@example.com", null);

        Assert.Equal(4, _emailSender.Sent.Count);
        Assert.Equal("john@example.com", _emailSender.Sent.Last().ToEmail);
    }

    [Fact]
    public async Task Send_DeletesExpiredRowsForThatEmailOnly_AndTheyNoLongerCountTowardTheThrottle()
    {
        AddCandidate("jane@example.com");
        var old = DateTime.UtcNow.AddMinutes(-30);
        for (var i = 0; i < 3; i++)
            SeedToken($"old-{i}", "jane@example.com", old, old.AddMinutes(15));
        SeedToken("old-other", "john@example.com", old, old.AddMinutes(15));

        await BuildSender().Send("jane@example.com", null);

        Assert.Single(_emailSender.Sent);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.CandidateLoginToken.Count(x => x.EmailNormalized == "jane@example.com"));
        Assert.Equal(1, context.CandidateLoginToken.Count(x => x.EmailNormalized == "john@example.com"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Send_WithoutPublicSiteBaseUrl_SendsNothingAndStoresNothing(string? baseUrl)
    {
        AddCandidate("jane@example.com");

        await BuildSender(baseUrl).Send("jane@example.com", null);

        Assert.Empty(_emailSender.Sent);
        using var context = OpenTenantContext();
        Assert.Empty(context.CandidateLoginToken);
    }

    [Fact]
    public async Task Send_TrimsATrailingSlashOnTheBaseUrl()
    {
        AddCandidate("jane@example.com");

        await BuildSender($"{BaseUrl}/").Send("jane@example.com", null);

        Assert.Contains($"{BaseUrl}/careers/{Slug}/my/verify#token=", Assert.Single(_emailSender.Sent).Body);
    }

    // ---- CandidateAuthService.RequestLink ----

    [Fact]
    public async Task RequestLink_ValidatesAndEnqueuesTheNormalizedEmail_WithoutTouchingTheDatabase()
    {
        AddCandidate("jane@example.com");
        userContext.IpAddress = "198.51.100.7";

        await BuildAuth().RequestLink(new RequestCandidateLinkModel { Email = "  Jane@Example.COM " });

        Assert.True(_dispatcher.Reader.TryRead(out var request));
        Assert.Equal(new CandidateLinkRequest(TenantId, "jane@example.com", "198.51.100.7"), request);
        Assert.Empty(_emailSender.Sent);
        using var context = OpenTenantContext();
        Assert.Empty(context.CandidateLoginToken);
    }

    [Fact]
    public async Task RequestLink_EnqueuesIdenticallyForKnownAndUnknownEmails()
    {
        AddCandidate("jane@example.com");
        var auth = BuildAuth();

        await auth.RequestLink(new RequestCandidateLinkModel { Email = "jane@example.com" });
        await auth.RequestLink(new RequestCandidateLinkModel { Email = "nobody@example.com" });

        Assert.True(_dispatcher.Reader.TryRead(out var known));
        Assert.True(_dispatcher.Reader.TryRead(out var unknown));
        Assert.Equal(known!.TenantId, unknown!.TenantId);
        Assert.Equal(known.RequestIp, unknown.RequestIp);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    public async Task RequestLink_RejectsAMalformedEmail(string email)
    {
        await Assert.ThrowsAnyAsync<Exception>(() => BuildAuth().RequestLink(new RequestCandidateLinkModel { Email = email }));

        Assert.False(_dispatcher.Reader.TryRead(out _));
    }

    [Fact]
    public void Dispatcher_DropsRequestsOnceTheQueueIsFull()
    {
        var request = new CandidateLinkRequest(TenantId, "jane@example.com", null);

        for (var i = 0; i < CandidateLinkDispatcher.Capacity; i++)
            Assert.True(_dispatcher.TryEnqueue(request));

        Assert.False(_dispatcher.TryEnqueue(request));
    }

    // ---- CandidateAuthService.Verify ----

    [Fact]
    public async Task Verify_ValidToken_ReturnsACandidateSessionAndConsumesTheToken()
    {
        var token = await IssueToken();

        var session = await BuildAuth().Verify(new VerifyCandidateLinkModel { Token = token });

        Assert.Equal(Slug, session.TenantSlug);
        Assert.True(session.ExpiresAtUtc > DateTime.UtcNow);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        Assert.Equal("jane@example.com", jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Email).Value);
        Assert.Equal(TenantId.ToString(), jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Tenant).Value);
        Assert.Equal(Slug, jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Slug).Value);
        using var context = OpenTenantContext();
        Assert.NotNull(Assert.Single(context.CandidateLoginToken).ConsumedAt);
    }

    [Fact]
    public async Task Verify_SecondUseOfTheSameToken_Fails()
    {
        var token = await IssueToken();
        await BuildAuth().Verify(new VerifyCandidateLinkModel { Token = token });

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildAuth().Verify(new VerifyCandidateLinkModel { Token = token }));
    }

    [Fact]
    public async Task Verify_ExpiredToken_Fails()
    {
        SeedToken("expired-token", "jane@example.com", DateTime.UtcNow.AddMinutes(-20), DateTime.UtcNow.AddMinutes(-5));

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildAuth().Verify(new VerifyCandidateLinkModel { Token = "expired-token" }));
    }

    [Fact]
    public async Task Verify_TokenIssuedByAnotherTenant_Fails()
    {
        var token = await IssueToken();

        var otherTenantId = Guid.NewGuid();
        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-other-{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        using (var seed = TenantDataContextType.Create(otherOptions, otherTenantId))
            seed.Database.EnsureCreated();
        using (var admin = OpenAdminContext())
        {
            admin.Tenant.Add(new AdminEntity.Tenant(otherTenantId) { Name = "Other Co", Slug = "other", IsCreated = true });
            admin.SaveChanges();
        }
        var otherUserContext = new UserContextModel { TenantId = otherTenantId };
        var otherConfiguration = new ServiceConfiguration(TenantDataContextType.Create(otherOptions, otherTenantId), NullLoggerFactory.Instance, otherUserContext);
        var otherAuth = new CandidateAuthService(otherConfiguration, OpenAdminContext(), _dispatcher, new CandidateTokenService(Settings()), Config());

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => otherAuth.Verify(new VerifyCandidateLinkModel { Token = token }));

        // ...and the token is still good for its own tenant.
        Assert.NotNull(await BuildAuth().Verify(new VerifyCandidateLinkModel { Token = token }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Verify_GarbageFailsWithTheSameGenericException(string token)
    {
        await IssueToken();
        SeedToken("consumed-token", "jane@example.com", DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(10), DateTime.UtcNow.AddMinutes(-1));

        var garbage = await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildAuth().Verify(new VerifyCandidateLinkModel { Token = token }));
        var consumed = await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildAuth().Verify(new VerifyCandidateLinkModel { Token = "consumed-token" }));

        Assert.Equal(consumed.Message, garbage.Message);
    }
}
