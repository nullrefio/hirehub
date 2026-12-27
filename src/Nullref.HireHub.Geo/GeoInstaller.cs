using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Nullref.HireHub.Geo;

/// <summary>
/// Registers <see cref="IZipCentroids"/> as <see cref="ZipCentroids.Shared"/>, the same instance the static callers use.
/// Implements <see cref="IServiceInstaller"/> directly: <c>ServiceInstallerBase</c> lives in Infrastructure and this project references no HireHub project.
/// </summary>
public class GeoInstaller : IServiceInstaller
{
    public void InstallServices(IServiceCollection services, IConfiguration configuration, params Assembly[] assemblies) =>
        InstallServices(services, configuration, new Dictionary<string, string>(), assemblies);

    public void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
    {
        services.AddSingleton<IZipCentroids>(ZipCentroids.Shared);
    }
}
