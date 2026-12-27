using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
    }
}
