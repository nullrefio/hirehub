using System.Reflection;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Nullref.HireHub.Infrastructure.ServiceInstallers;

public class MediatRServiceInstaller : ServiceInstallerBase
{
    public override void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
    {
        assemblies.ToList().ForEach(x => services.AddMediatR(x));

        //Add a global fall back logger
        services.AddSingleton(p => new LoggerFactory().CreateLogger("Global"));
    }
}
