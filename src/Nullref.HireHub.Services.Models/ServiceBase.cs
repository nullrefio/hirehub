using Microsoft.Extensions.Logging;
using Nullref.Common.Logging;
using static Nullref.Common.ModelBases.CommonExtensions;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Models;

/// <summary>
/// Per-request dependencies for a TENANT-scoped feature service (see <see cref="ServiceBase"/>).
/// Kept minimal per CONVENTIONS.md §4/root-brief guidance — HireHub has no domain lookup
/// resolvers like northwindtherapy's State/Specialty/etc. Deliberately does not carry the Admin
/// DB: that's not a tenant-scoped concern. A service that needs it — <see cref="AdminServiceBase"/>
/// and its subclasses, which operate on the Admin DB instead of a tenant schema, or
/// UserAccountService, which is tenant-scoped but also mirrors a row into the Admin DB — takes
/// AdminDataContextType directly as its own constructor dependency (DataContextInstaller
/// registers it as scoped), so that need is visible at the call site.
/// </summary>
public interface IServiceConfiguration
{
    /// <summary>The caller's own tenant schema (CandidateContext, Ticket, Role, etc.). Opened
    /// against IUserContextService.TenantId — do not use for cross-tenant operations.</summary>
    TenantDataContextType TenantContext { get; }

    ILoggerFactory LoggerFactory { get; }

    IUserContextService UserContextService { get; }
}

[ScopedLifetime]
public class ServiceConfiguration : IServiceConfiguration
{
    public ServiceConfiguration(
        TenantDataContextType tenantContext,
        ILoggerFactory loggerFactory,
        IUserContextService userContextService)
    {
        UserContextService = userContextService.ThrowIfArgumentNull();
        LoggerFactory = loggerFactory.ThrowIfArgumentNull();
        // DataContextInstaller already resolves and opens this against the caller's own tenant
        // schema (Username = that tenant's role, per TenantDataContext's schema-per-tenant
        // connection strategy) - nothing left to do here but take it.
        TenantContext = tenantContext.ThrowIfArgumentNull();
    }

    public TenantDataContextType TenantContext { get; }

    public ILoggerFactory LoggerFactory { get; }

    public IUserContextService UserContextService { get; }
}

/// <summary>
/// The base every tenant-scoped feature service derives from. The calling account is
/// `_serviceConfiguration.UserContextService.UserId` — read it here, never accept a caller id as
/// a method argument (same hard rule as northwindtherapy's ServiceBase, CONVENTIONS.md §4): a
/// caller id that travels as a parameter is a caller id a future call site can get wrong.
/// Has no AdminContext of any kind — a service that also needs the Admin DB (e.g.
/// UserAccountService, to mirror UserMapping) takes AdminDataContextType directly as an
/// explicit constructor dependency instead.
/// </summary>
public abstract class ServiceBase : LoggerContainer
{
    protected readonly IServiceConfiguration _serviceConfiguration;

    protected ServiceBase(IServiceConfiguration serviceConfiguration)
        : base(serviceConfiguration.LoggerFactory)
    {
        _serviceConfiguration = serviceConfiguration.ThrowIfArgumentNull();
    }

    protected TenantDataContextType TenantContext => _serviceConfiguration.TenantContext;

    protected IUserContextService UserContextService => _serviceConfiguration.UserContextService;
}

/// <summary>
/// Base for the (rare) service that operates on the Admin DB directly instead of a tenant's own
/// schema — e.g. TenantProvisioningService, the login-time tenant lookup in Auth (AuthService).
/// This is explicitly NOT tenant-scoped functionality: there is no caller tenant to resolve yet
/// (TenantProvisioningService is creating one; AuthService is logging a caller in before any
/// tenant is known), so unlike <see cref="ServiceBase"/> this takes no IServiceConfiguration —
/// it only needs a logger and the Admin DB context, both taken as their own explicit constructor
/// dependencies (ILoggerFactory is a standard DI service; AdminDataContextType is registered as
/// scoped by DataContextInstaller).
/// </summary>
public abstract class AdminServiceBase : LoggerContainer
{
    protected readonly AdminDataContextType AdminContext;

    protected AdminServiceBase(ILoggerFactory loggerFactory, AdminDataContextType adminContext)
            : base(loggerFactory)
    {

        AdminContext = adminContext.ThrowIfArgumentNull();
    }
}
