using System.Text;
using Microsoft.IdentityModel.Tokens;
using Nullref.HireHub.Infrastructure;

namespace Nullref.HireHub.Hosting.Authentication;

/// <summary>Names of the candidate-session authentication scheme (CANDIDATE-HUB-PLAN.md section 2.1).</summary>
public static class CandidateAuthDefaults
{
    public const string Scheme = "CandidateBearer";
}

/// <summary>Builds the two <see cref="TokenValidationParameters"/> sets, so every host's installer and the audience-isolation tests
/// validate with exactly the same rules. Moved from the RestApi (and de-duplicated with the MobileApi copy) in M2.</summary>
public static class JwtValidationParametersFactory
{
    public const string DevelopmentStaffSigningKey = "development-signing-key-change-me-0123456789";
    public const string DevelopmentCandidateSigningKey = "development-candidate-signing-key-change-me-0123456789";

    public static TokenValidationParameters Staff(JwtSettings jwtSettings) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidateAudience = true,
        ValidAudience = jwtSettings.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
            string.IsNullOrEmpty(jwtSettings.SigningKey) ? DevelopmentStaffSigningKey : jwtSettings.SigningKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(1),
    };

    public static TokenValidationParameters Candidate(JwtSettings jwtSettings) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidateAudience = true,
        ValidAudience = jwtSettings.CandidateAudience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.CandidateSigningKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(1),
    };
}
