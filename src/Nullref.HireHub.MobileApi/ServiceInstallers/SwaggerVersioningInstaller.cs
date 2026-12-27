using System.Reflection;
using Nullref.Common.SwaggerConfiguration;

namespace Nullref.HireHub.MobileApi.ServiceInstallers;

/// <summary>
/// Registers API versioning + Swagger. Follows the ServiceInstaller shape from CONVENTIONS.md
/// §8. Swagger itself is configured via Nullref.Common.SwaggerConfiguration.SwaggerSetup.Configure,
/// mirroring the reference project's Reference.MobileApi.ServiceInstallers.SwaggerInstaller — that
/// library's own EnumSchemaFilter and AdditionalAttributesFilter handle enum naming (and other
/// schema concerns), so no custom schema filters are needed here.
/// </summary>
public class SwaggerVersioningInstaller : IServiceInstaller
{
    public void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
        => InstallServices(services, configuration, assemblies);

    public void InstallServices(IServiceCollection services, IConfiguration configuration, params Assembly[] assemblies)
    {
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new Asp.Versioning.ApiVersion(1);
            options.AssumeDefaultVersionWhenUnspecified = true;
        }).AddApiExplorer(options =>
        {
            options.GroupNameFormat = "'v'VVV";
            options.SubstituteApiVersionInUrl = true;
        });

        services.AddEndpointsApiExplorer();

        services.Configure(new SwaggerInfo
        {
            Company = "Nullref",
            Title = "HireHub Mobile API",
            Description = "Backend for the HireHub mobile app (recruiter and candidate sides). Every endpoint requires a signed-in user unless it says otherwise.",
            AllowAuthorization = true,
            ApiVersion = "v1",
            AppVersion = AppVersionInfo.AssemblyInfoVersion,
            EnableAnnotationsForInheritance = true,
            EnableAnnotationsForPolymorphism = true,
            ForceDateTimeOffsetToUtc = true,
        });
    }

    internal static class AppVersionInfo
    {
        public static string AssemblyInfoVersion =>
            typeof(AppVersionInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion?.Split('+').First() ?? "0";
    }
}
