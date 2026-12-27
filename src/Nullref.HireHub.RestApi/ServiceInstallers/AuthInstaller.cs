using System.Reflection;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Auth.Services;

namespace Nullref.HireHub.RestApi.ServiceInstallers;

/// <summary>Wires HireHub's local self-issued JWT validation (CONVENTIONS.md §5) — same shape
/// as northwindtherapy's Startup, just moved into a ServiceInstaller. Two schemes: the staff default
/// (audience Jwt:Audience) and "CandidateBearer" (audience Jwt:CandidateAudience, own signing key).</summary>
public class AuthInstaller : IServiceInstaller
{
    public void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
        => InstallServices(services, configuration, assemblies);

    public void InstallServices(IServiceCollection services, IConfiguration configuration, params Assembly[] assemblies)
    {
        var jwtSettings = configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();

        // IServiceInstaller has no IHostEnvironment, so read the environment name the host itself
        // put into configuration (ASPNETCORE_ENVIRONMENT / DOTNET_ENVIRONMENT / --environment).
        // Unknown means Production, which is the safe direction for the fail-fast below.
        var environmentName = configuration["environment"] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"];
        if (string.IsNullOrWhiteSpace(jwtSettings.CandidateSigningKey))
        {
            if (!string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Jwt:CandidateSigningKey must be configured outside the Development environment.");

            // Written back so the issuing side (CandidateTokenService) signs with the same key.
            jwtSettings.CandidateSigningKey = JwtValidationParametersFactory.DevelopmentCandidateSigningKey;
        }

        services.AddSingleton(jwtSettings);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options => options.TokenValidationParameters = JwtValidationParametersFactory.Staff(jwtSettings))
            // The "ApiToken" scheme (Chunk 45) is deliberately NOT registered here any more (Chunk 46a):
            // machine callers use the separate IntegrationApi host, so an API token can never
            // authenticate anything in this process.
            .AddJwtBearer(CandidateAuthDefaults.Scheme, options => options.TokenValidationParameters = JwtValidationParametersFactory.Candidate(jwtSettings));

        services.AddAuthorization();

        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());

        services.AddScoped<ICandidateContextService, CandidateContextService>();
    }
}
