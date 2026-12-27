using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Nullref.HireHub.Services.Core.Features.Auth.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Auth;

public class TokenServiceTests
{
    private static JwtSettings Settings() => new()
    {
        Issuer = "hirehub",
        Audience = "hirehub-clients",
        SigningKey = "staff-signing-key-for-tests-0123456789-abcdef",
        ExpirationDays = 30,
    };

    [Fact]
    public void CreateToken_KeepsTheThirtyDayDefault()
    {
        var (_, expiresAtUtc) = new TokenService(Settings()).CreateToken(Guid.NewGuid(), "jane@example.com");

        Assert.InRange((expiresAtUtc - DateTime.UtcNow).TotalDays, 29.9, 30.1);
    }

    [Fact]
    public void CreateToken_WithALifetime_UsesItAndAddsTheExtraClaims_KeepingTheStaffFormat()
    {
        var userId = Guid.NewGuid();

        var (token, expiresAtUtc) = new TokenService(Settings()).CreateToken(userId, "jane@example.com", TimeSpan.FromMinutes(60), [new Claim("extra", "value")]);

        Assert.InRange((expiresAtUtc - DateTime.UtcNow).TotalMinutes, 59, 60.1);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal("value", jwt.Claims.Single(x => x.Type == "extra").Value);
        Assert.Equal(userId.ToString(), jwt.Subject);
        Assert.Equal("jane@example.com", jwt.Claims.Single(x => x.Type == ClaimTypes.Email).Value);
        Assert.Equal("hirehub-clients", Assert.Single(jwt.Audiences));
        Assert.Equal("hirehub", jwt.Issuer);
    }
}
