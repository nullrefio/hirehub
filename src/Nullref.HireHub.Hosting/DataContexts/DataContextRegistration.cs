using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nullref.HireHub.DataStorage.AdminDataContext;
using Nullref.HireHub.DataStorage.DemographicDataContext;
using Nullref.HireHub.DataStorage.TenantDataContext;
using Nullref.HireHub.Infrastructure;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using DemographicDataContextType = Nullref.HireHub.DataStorage.DemographicDataContext.DemographicDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Hosting.DataContexts;

/// <summary>
/// Registers the Admin, Tenant and (optionally) Demographic database contexts. This is the body of
/// the former RestApi <c>DataContextInstaller</c>, moved here in Chunk 46a so both API hosts share it.
/// A plain extension method, not an IServiceInstaller (both hosts scan the shared assemblies, so an
/// installer here would be picked up by a host that does not want it).
///
/// AdminDataContextType has no per-caller state, so its DbContextOptions is a plain singleton
/// (connection-string/provider config, shared across requests) and the INSTANCE built from it
/// is registered as an ordinary scoped service just below, injected directly wherever it's
/// needed (AdminServiceBase and its subclasses, UserAccountService, UserFederationMiddleware,
/// ApiTokenValidationService) rather than being built ad hoc by each of them.
///
/// TenantDataContextType and DemographicDataContextType are schema-per-tenant (the reference project's
/// TenantDataContext pattern, copied wholesale - see TenantDataContext.cs's doc comment for why):
/// their models never call HasDefaultSchema, so schema resolution happens entirely at the
/// Postgres connection. InstallerWorker names each tenant's role identically to its schema
/// (TenantDataContext/DemographicDataContext.SchemaNameFor), and Postgres's own default
/// `search_path` ("$user", public) routes an unqualified query into the schema matching the
/// connected role - so a tenant's DbContextOptions only need Username swapped to that tenant's
/// role name, everything else (host, database, password) is shared. Because that makes the
/// options tenant-specific, they can no longer be one process-wide singleton: each is built
/// on demand from the resolved caller's TenantId and cached per tenant id (mirroring the reference project's
/// TenantIdDatabaseInstaller), and the fully-constructed context - not just its Options - is
/// what's registered, as a transient, since ServiceConfiguration/DemographicDataService need a
/// ready-to-use instance for the current request's tenant, not options they'd still have to
/// resolve TenantId for themselves.
/// </summary>
public static class DataContextRegistration
{
    /// <param name="includeDemographic">false for hosts that must never touch the isolated EEO store
    /// (the IntegrationApi): the DemographicDataContext is then not registered at all, so anything
    /// that needs it cannot even be resolved.</param>
    public static IServiceCollection AddHireHubDataContexts(this IServiceCollection services, IConfiguration configuration, bool includeDemographic = true)
    {
        var connectionString = configuration["ConnectionString"]
            ?? throw new InvalidOperationException("Missing ConnectionString.");

        services.AddSingleton(new DbContextOptionsBuilder<AdminDataContextType>().UseHireHubAdminNpgsql(connectionString).Options);

        DbContextOptions<TenantDataContextType> BuildTenantOptions(Guid id)
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString) { Username = TenantDataContextType.SchemaNameFor(id) };
            return new DbContextOptionsBuilder<TenantDataContextType>().UseHireHubTenantNpgsql(builder.ToString()).Options;
        }

        var tenantOptionsCache = new ConcurrentDictionary<Guid, DbContextOptions<TenantDataContextType>>();
        services.AddTransient(provider =>
        {
            var tenantId = provider.GetRequiredService<IUserContextService>().TenantId;
            var options = tenantOptionsCache.GetOrAdd(tenantId, BuildTenantOptions);
            return TenantDataContextType.Create(options, tenantId);
        });

        // BUG FIX (2026-09-21): TenantProvisioningService generates a brand-new tenant id
        // partway through CreateTenant, and needs a TenantDataContextType scoped to THAT id -
        // not to the caller's ambient IUserContextService.TenantId (Guid.Empty on the anonymous
        // signup route), which is what the transient registration just above resolves. A single
        // pre-resolved DbContextOptions<TenantDataContextType> (the previous shape of this
        // registration) can never be correct for a tenant id that doesn't exist yet when the
        // options are built, so TenantProvisioningService now takes this factory instead and
        // calls it with the new tenant's own id once that id is known. Cached the same way, by
        // tenant id, since BuildTenantOptions is pure given an id.
        services.AddSingleton<Func<Guid, DbContextOptions<TenantDataContextType>>>(
            _ => id => tenantOptionsCache.GetOrAdd(id, BuildTenantOptions));

        if (includeDemographic)
        {
            var demographicOptionsCache = new ConcurrentDictionary<Guid, DbContextOptions<DemographicDataContextType>>();
            services.AddTransient(provider =>
            {
                var tenantId = provider.GetRequiredService<IUserContextService>().TenantId;
                var options = demographicOptionsCache.GetOrAdd(tenantId, id =>
                {
                    var builder = new NpgsqlConnectionStringBuilder(connectionString) { Username = DemographicDataContextType.SchemaNameFor(id) };
                    return new DbContextOptionsBuilder<DemographicDataContextType>().UseHireHubDemographicNpgsql(builder.ToString()).Options;
                });
                return DemographicDataContextType.Create(options, tenantId);
            });
        }

        // The one scoped AdminDataContextType instance for the request - injected directly into
        // AdminServiceBase/UserAccountService and into middleware (UserFederationMiddleware) that
        // needs to read UserMapping/Tenant before a full IServiceConfiguration is relevant.
        services.AddScoped(sp => AdminDataContextType.Create(sp.GetRequiredService<DbContextOptions<AdminDataContextType>>()));

        return services;
    }
}
