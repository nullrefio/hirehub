global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.Logging.Abstractions;
global using Nullref.HireHub.DataStorage.Domain.Types;
global using Nullref.HireHub.Services.Core.Features.Tenant.Services;
global using Nullref.HireHub.Infrastructure;
global using Xunit;
global using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
global using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
global using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
global using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

[assembly: System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
