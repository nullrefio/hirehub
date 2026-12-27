using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.DependencyInjection;

namespace Nullref.HireHub.Infrastructure;

[ExcludeFromCodeCoverage]
public abstract class ServiceInstallerBase : IServiceInstaller
{
    public void InstallServices(IServiceCollection services, IConfiguration configuration, params Assembly[] assemblies)
    {
        InstallServices(services, configuration, new Dictionary<string, string>(), assemblies);
    }

    public abstract void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies);
}
