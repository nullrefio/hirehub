using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Nullref.HireHub.Services.Core.Features.Auth.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Auth;

public class CandidateTokenServiceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();

    private static JwtSettings Settings() => new()
    {
        Issuer = "hirehub",
        Audience = "hirehub-clients",
        SigningKey = "staff-signing-key-for-tests-0123456789-abcdef",
        CandidateAudience = "hirehub-candidate",
        CandidateSigningKey = "candidate-signing-key-for-tests-0123456789-abcdef",
        CandidateExpirationMinutes = 60,
    };

    private static JwtSecurityToken Read(string token) => new JwtSecurityTokenHandler().ReadJwtToken(token);

    [Fact]
    public void CreateToken_CarriesTheCandidateClaims()
    {
        var (token, _) = new CandidateTokenService(Settings()).CreateToken(TenantId, "acme", "jane@example.com");
        var jwt = Read(token);

        Assert.Equal("jane@example.com", jwt.Subject);
        Assert.Equal("jane@example.com", jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Email).Value);
        Assert.Equal(TenantId.ToString(), jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Tenant).Value);
        Assert.Equal("acme", jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Slug).Value);
        Assert.Equal("candidate", jwt.Claims.Single(x => x.Type == CandidateClaimTypes.TokenUse).Value);
        Assert.True(Guid.TryParse(jwt.Id, out _));
    }

    [Fact]
    public void CreateToken_DoesNotCarryAnyStaffIdentityClaim()
    {
        var (token, _) = new CandidateTokenService(Settings()).CreateToken(TenantId, "acme", "jane@example.com");
        var types = Read(token).Claims.Select(x => x.Type).ToList();

        Assert.DoesNotContain(ClaimTypes.NameIdentifier, types);
        Assert.DoesNotContain(ClaimTypes.Email, types);
        Assert.DoesNotContain(JwtRegisteredClaimNames.Email, types);
        Assert.DoesNotContain("hirehub_tenant_id", types);
        Assert.DoesNotContain("nameid", types);
    }

    [Fact]
    public void CreateToken_UsesTheCandidateAudienceAndIssuer()
    {
        var (token, _) = new CandidateTokenService(Settings()).CreateToken(TenantId, "acme", "jane@example.com");
        var jwt = Read(token);

        Assert.Equal("hirehub-candidate", Assert.Single(jwt.Audiences));
        Assert.Equal("hirehub", jwt.Issuer);
    }

    [Fact]
    public void CreateToken_ExpiresAboutSixtyMinutesOut()
    {
        var (token, expiresAtUtc) = new CandidateTokenService(Settings()).CreateToken(TenantId, "acme", "jane@example.com");

        Assert.InRange(expiresAtUtc, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));
        Assert.InRange(Read(token).ValidTo, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));
    }

    [Fact]
    public void CreateToken_FallsBackToSixtyMinutesWhenConfiguredNonPositive()
    {
        var settings = Settings();
        settings.CandidateExpirationMinutes = 0;

        var (_, expiresAtUtc) = new CandidateTokenService(settings).CreateToken(TenantId, "acme", "jane@example.com");

        Assert.InRange(expiresAtUtc, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));
    }

    [Fact]
    public void CreateToken_IsSignedWithTheCandidateKeyNotTheStaffKey()
    {
        var settings = Settings();
        var (token, _) = new CandidateTokenService(settings).CreateToken(TenantId, "acme", "jane@example.com");

        TokenValidationParameters ParametersWithKey(string key) => new()
        {
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.CandidateAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        };

        var handler = new JwtSecurityTokenHandler();
        handler.ValidateToken(token, ParametersWithKey(settings.CandidateSigningKey), out _);
        Assert.ThrowsAny<SecurityTokenException>(() => handler.ValidateToken(token, ParametersWithKey(settings.SigningKey), out _));
    }

    [Fact]
    public void CreateToken_GivesEachTokenAUniqueJti()
    {
        var service = new CandidateTokenService(Settings());

        Assert.NotEqual(
            Read(service.CreateToken(TenantId, "acme", "jane@example.com").AccessToken).Id,
            Read(service.CreateToken(TenantId, "acme", "jane@example.com").AccessToken).Id);
    }
}
