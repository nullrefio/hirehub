using System.Reflection;

namespace Nullref.HireHub.RestApi.ServiceInstallers;

/// <summary>Registers services required by HireHub's request middleware; the middleware
/// classes themselves are activated by <c>app.UseMiddleware&lt;T&gt;()</c> (Program.cs), not
/// resolved from DI (CONVENTIONS.md §8).</summary>
public class MiddlewareInstaller : IServiceInstaller
{
    public void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
        => InstallServices(services, configuration, assemblies);

    public void InstallServices(IServiceCollection services, IConfiguration configuration, params Assembly[] assemblies)
    {
        services.AddMemoryCache();
    }
}
