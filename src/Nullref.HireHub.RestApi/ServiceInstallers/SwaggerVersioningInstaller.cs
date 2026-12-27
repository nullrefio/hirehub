using System.Reflection;
using Nullref.Common.SwaggerConfiguration;

namespace Nullref.HireHub.RestApi.ServiceInstallers;

/// <summary>
/// Registers API versioning + Swagger. Follows the ServiceInstaller shape from CONVENTIONS.md
/// §8. Swagger itself is configured via Nullref.Common.SwaggerConfiguration.SwaggerSetup.Configure,
/// mirroring the reference project's Reference.RestApi.ServiceInstallers.SwaggerInstaller — that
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
            Title = "HireHub API",
            Description = "REST API for HireHub, a multi-tenant applicant tracking system.",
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
