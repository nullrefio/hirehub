using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;

namespace Nullref.HireHub.Hosting.Authentication;

public static class ApiTokenAuthenticationRegistration
{
    /// <summary>
    /// Registers "ApiToken" as the ONLY authentication scheme and as the default one, plus the
    /// per-request contexts <see cref="Middleware.ApiTokenContextMiddleware"/> fills
    /// (<see cref="IApiTokenContextService"/> and the tenant on <see cref="IUserContextService"/>).
    /// For hosts that serve machine callers only: RestApi must NOT call this (it has its own JWT
    /// schemes and its own context registrations in AuthInstaller).
    /// Deliberately not an IServiceInstaller: both hosts scan the shared assemblies, so an installer
    /// in Hosting would be picked up by whichever host scanned it (see INTEGRATION-API-SPEC.md section 3).
    /// </summary>
    public static IServiceCollection AddApiTokenAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(ApiTokenAuthDefaults.Scheme)
            .AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(ApiTokenAuthDefaults.Scheme, _ => { });

        services.AddAuthorization();

        services.TryAddScoped<UserContextModel>();
        services.TryAddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());
        services.TryAddScoped<IApiTokenContextService, ApiTokenContextService>();

        return services;
    }
}
