using Microsoft.Extensions.Configuration;

namespace Nullref.HireHub.Infrastructure.ConfigurationProviders;

/// <summary>
/// Mirrors Reference.Infrastructure.Core.ConfigurationProviders.ConfigurationExtensions
/// (the reference project), stripped of the AWS Secrets Manager overlay that project layers on top for local
/// debugging — HireHub has no AWS dependency, so the standard source order below is the whole
/// story here.
/// </summary>
public static class ConfigurationExtensions
{
    /// <summary>
    /// Configures a project to load its settings in the standard, overridable order:
    /// appsettings.json, then appsettings.development.json (Debug builds only, reload-on-change),
    /// then command-line arguments, then environment variables — last source wins.
    /// </summary>
    public static IConfigurationBuilder StandardConfig(this IConfigurationBuilder builder) => builder.StandardConfig([]);

    public static IConfigurationBuilder StandardConfig(this IConfigurationBuilder builder, string[] args)
    {
        builder.Sources.Clear();

        builder
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false);
#if DEBUG
        builder.AddJsonFile("appsettings.development.json", optional: true, reloadOnChange: true);
#endif
        return builder
            .AddCommandLine(args)
            .AddEnvironmentVariables();
    }
}
