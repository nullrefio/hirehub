using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.AdminDataContext.Entity;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Configuration;

internal class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        // Nullref.EFCore.Extensions 2026.922.700 stopped honoring [Indexed(isUnique: true)] on
        // this property (see src/Nullref.HireHub.DataStorage.AdminDataContext.Migrations/AGENTS.md
        // "KNOWN BUG" section) -- declared explicitly here so uniqueness holds regardless of that
        // package convention bug. Slug is the public tenant identifier PublicTenantResolutionMiddleware
        // resolves requests by; it must stay unique.
        builder.HasIndex(x => x.Name)
            .IsUnique();

        builder.HasIndex(x => x.Slug)
            .IsUnique();
    }
}
