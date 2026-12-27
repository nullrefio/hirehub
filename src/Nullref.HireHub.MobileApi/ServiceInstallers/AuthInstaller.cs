using System.Reflection;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Infrastructure;

namespace Nullref.HireHub.MobileApi.ServiceInstallers;

/// <summary>
/// Authentication for the mobile host. Two JWT schemes with the RestApi's keys (staff default, "CandidateBearer"), and the
/// piece the RestApi does not have: a FALLBACK authorization policy that requires an authenticated user, so an endpoint
/// without any authorization attribute is a 401 and anonymous access must be an explicit [AllowAnonymous]
/// (MOBILE-APP-PLAN.md section 2.2). The mobile session issuing and refresh (M2) live in Services.Core's MobileAuth slice.
/// </summary>
public class AuthInstaller : IServiceInstaller
{
    public void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
        => InstallServices(services, configuration, assemblies);

    public void InstallServices(IServiceCollection services, IConfiguration configuration, params Assembly[] assemblies)
    {
        var jwtSettings = configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();

        var environmentName = configuration["environment"] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"];
        // The mobile host SIGNS staff access tokens (MobileAuthService), not only validates them, so an empty staff key must not slip through
        // to production as it can in the RestApi's validation-only fallback.
        if (string.IsNullOrWhiteSpace(jwtSettings.SigningKey))
        {
            if (!string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Jwt:SigningKey must be configured outside the Development environment.");

            jwtSettings.SigningKey = JwtValidationParametersFactory.DevelopmentStaffSigningKey;
        }

        if (string.IsNullOrWhiteSpace(jwtSettings.CandidateSigningKey))
        {
            if (!string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Jwt:CandidateSigningKey must be configured outside the Development environment.");

            jwtSettings.CandidateSigningKey = JwtValidationParametersFactory.DevelopmentCandidateSigningKey;
        }

        services.AddSingleton(jwtSettings);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options => options.TokenValidationParameters = JwtValidationParametersFactory.Staff(jwtSettings))
            .AddJwtBearer(CandidateAuthDefaults.Scheme, options => options.TokenValidationParameters = JwtValidationParametersFactory.Candidate(jwtSettings));

        services.AddAuthorization(options =>
        {
            // Applies to every endpoint with no [Authorize]/[AllowAnonymous] of its own.
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });

        // UserFederationMiddleware caches its per-user tenant lookup for a minute.
        services.AddMemoryCache();

        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());
        services.AddScoped<ICandidateContextService, CandidateContextService>();
    }
}
