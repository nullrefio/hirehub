using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Nullref.Common.ModelBases;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.RestApi.ServiceInstallers;
using Nullref.HireHub.Services.Core.Features.Auth.Services;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>Test-only endpoint under the candidate route prefix (CandidateContextMiddleware), used to
/// prove the middleware end to end before any real candidate controller exists. Lives in this test
/// assembly and is only added to the host by <see cref="CandidateProbeFactory"/>.</summary>
[ApiController]
[Route("api/v1/candidate/probe")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
public class CandidateProbeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromServices] ICandidateContextService candidate, [FromServices] IUserContextService user)
        => Ok(new CandidateProbeResult(candidate.Email, candidate.TenantId, candidate.Slug, candidate.HasCandidate, user.HasUserValue, user.UserId, user.TenantId));
}

public record CandidateProbeResult(string? Email, Guid? CandidateTenantId, string? Slug, bool HasCandidate, bool HasUserValue, Guid UserId, Guid? UserTenantId);

public class CandidateProbeFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(CandidateProbeController).Assembly));
    }
}

public class CandidateAuthMiddlewareTests : IClassFixture<CandidateProbeFactory>
{
    private const string ProbeUrl = "api/v1/candidate/probe";

    private readonly CandidateProbeFactory _factory;
    private readonly HttpClient _client;

    public CandidateAuthMiddlewareTests(CandidateProbeFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private HttpRequestMessage Probe(string? bearer)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeUrl);
        if (bearer != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return request;
    }

    [Fact]
    public async Task NoToken_Returns401()
    {
        var response = await _client.SendAsync(Probe(null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task StaffToken_Returns401()
    {
        var staff = CandidateAuthTestHelpers.StaffToken(_factory.Services.GetRequiredService<JwtSettings>());

        var response = await _client.SendAsync(Probe(staff));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GarbageToken_Returns401()
    {
        var response = await _client.SendAsync(Probe("not-a-jwt"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ValidCandidateToken_ReachesEndpointWithCandidateContextAndNoUser()
    {
        var tenantId = Guid.NewGuid();
        var (token, _) = new CandidateTokenService(_factory.Services.GetRequiredService<JwtSettings>())
            .CreateToken(tenantId, "acme", "jane@example.com");

        var response = await _client.SendAsync(Probe(token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<CandidateProbeResult>();
        Assert.NotNull(body);
        Assert.Equal("jane@example.com", body.Email);
        Assert.Equal(tenantId, body.CandidateTenantId);
        Assert.Equal("acme", body.Slug);
        Assert.True(body.HasCandidate);
        Assert.Equal(tenantId, body.UserTenantId);
        Assert.False(body.HasUserValue);
        Assert.Equal(Guid.Empty, body.UserId);
    }

    [Fact]
    public async Task ExpiredCandidateToken_Returns401()
    {
        var settings = _factory.Services.GetRequiredService<JwtSettings>();
        var expired = CandidateAuthTestHelpers.Mint(settings.CandidateSigningKey, settings.Issuer, settings.CandidateAudience, DateTime.UtcNow.AddMinutes(-30));

        var response = await _client.SendAsync(Probe(expired));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

public class AuthSchemeIsolationTests
{
    private static JwtSettings Settings() => new()
    {
        Issuer = "hirehub",
        Audience = "hirehub-clients",
        SigningKey = "staff-signing-key-for-tests-0123456789-abcdef",
        CandidateAudience = "hirehub-candidate",
        CandidateSigningKey = "candidate-signing-key-for-tests-0123456789-abcdef",
    };

    [Fact]
    public void StaffToken_IsAcceptedByStaffAndRejectedByCandidateValidation()
    {
        var settings = Settings();
        var staff = CandidateAuthTestHelpers.StaffToken(settings);
        var handler = new JwtSecurityTokenHandler();

        handler.ValidateToken(staff, JwtValidationParametersFactory.Staff(settings), out _);
        Assert.ThrowsAny<SecurityTokenException>(() => handler.ValidateToken(staff, JwtValidationParametersFactory.Candidate(settings), out _));
    }

    [Fact]
    public void CandidateToken_IsAcceptedByCandidateAndRejectedByStaffValidation()
    {
        var settings = Settings();
        var (candidate, _) = new CandidateTokenService(settings).CreateToken(Guid.NewGuid(), "acme", "jane@example.com");
        var handler = new JwtSecurityTokenHandler();

        handler.ValidateToken(candidate, JwtValidationParametersFactory.Candidate(settings), out _);
        Assert.ThrowsAny<SecurityTokenException>(() => handler.ValidateToken(candidate, JwtValidationParametersFactory.Staff(settings), out _));
    }

    [Fact]
    public void CandidateToken_SignedWithTheStaffKeyButCandidateAudience_IsRejected()
    {
        var settings = Settings();
        var forged = CandidateAuthTestHelpers.Mint(settings.SigningKey, settings.Issuer, settings.CandidateAudience, DateTime.UtcNow.AddMinutes(10));

        Assert.ThrowsAny<SecurityTokenException>(() =>
            new JwtSecurityTokenHandler().ValidateToken(forged, JwtValidationParametersFactory.Candidate(settings), out _));
    }

    [Fact]
    public void Installer_ThrowsOutsideDevelopmentWhenCandidateKeyIsEmpty()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "hirehub",
            ["Jwt:Audience"] = "hirehub-clients",
            ["environment"] = "Production",
        }).Build();

        Assert.Throws<InvalidOperationException>(() =>
            new AuthInstaller().InstallServices(new ServiceCollection(), configuration));
    }

    [Fact]
    public void Installer_FillsADevelopmentCandidateKeyInDevelopment()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "hirehub",
            ["environment"] = "Development",
        }).Build();
        var services = new ServiceCollection();

        new AuthInstaller().InstallServices(services, configuration);

        using var provider = services.BuildServiceProvider();
        Assert.False(string.IsNullOrEmpty(provider.GetRequiredService<JwtSettings>().CandidateSigningKey));
    }
}

internal static class CandidateAuthTestHelpers
{
    /// <summary>A real staff token as TokenService issues it (staff audience, staff key).</summary>
    public static string StaffToken(JwtSettings settings)
    {
        var staff = new JwtSettings
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            SigningKey = string.IsNullOrEmpty(settings.SigningKey) ? JwtValidationParametersFactory.DevelopmentStaffSigningKey : settings.SigningKey,
        };
        return new TokenService(staff).CreateToken(Guid.NewGuid(), "staff@example.com").AccessToken;
    }

    /// <summary>A candidate-shaped token with caller-chosen key, audience and expiry (for forged/expired cases).</summary>
    public static string Mint(string signingKey, string issuer, string audience, DateTime expiresUtc)
    {
        var claims = new[]
        {
            new Claim(CandidateClaimTypes.Email, "jane@example.com"),
            new Claim(CandidateClaimTypes.Tenant, Guid.NewGuid().ToString()),
            new Claim(CandidateClaimTypes.Slug, "acme"),
            new Claim(CandidateClaimTypes.TokenUse, CandidateClaimTypes.TokenUseCandidate),
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256);
        var notBefore = expiresUtc.AddHours(-1);
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(issuer, audience, claims, notBefore, expiresUtc, credentials));
    }
}
