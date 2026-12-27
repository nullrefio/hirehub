using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.DocumentStorage.Tests;

/// <summary>The caller context DocumentStorageService needs from ServiceBase: a tenant and a logger. It never touches the
/// tenant database, so TenantContext is deliberately unsupported.</summary>
internal class TestServiceConfiguration(Guid tenantId) : IServiceConfiguration
{
    public TenantDataContextType TenantContext => throw new NotSupportedException("DocumentStorageService does not use the tenant database.");

    public ILoggerFactory LoggerFactory => NullLoggerFactory.Instance;

    public IUserContextService UserContextService { get; } = new UserContextModel { TenantId = tenantId };
}
