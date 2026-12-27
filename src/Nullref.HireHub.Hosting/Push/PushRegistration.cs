using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Nullref.HireHub.Hosting.Push;

/// <summary>Registers <see cref="IPushSender"/> for the host that sends pushes (RestApi only; the MobileApi never sends).</summary>
public static class PushRegistration
{
    /// <summary>The FCM sender when <c>Firebase:ServiceAccountJson</c> is set, otherwise <see cref="LoggingPushSender"/> (development, tests). A test replaces
    /// the registration with its own sender. Singleton: the Firebase app is created once.</summary>
    public static IServiceCollection AddHireHubPush(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PushOptions>(configuration.GetSection(PushOptions.SectionName));
        var configured = !string.IsNullOrWhiteSpace(configuration[$"{PushOptions.SectionName}:{nameof(PushOptions.ServiceAccountJson)}"]);
        if (configured)
            services.AddSingleton<IPushSender, FcmPushSender>();
        else
            services.AddSingleton<IPushSender, LoggingPushSender>();
        return services;
    }
}
