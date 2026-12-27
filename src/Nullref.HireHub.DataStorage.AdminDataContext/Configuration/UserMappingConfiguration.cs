using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.AdminDataContext.Entity;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Configuration;

internal class UserMappingConfiguration : IEntityTypeConfiguration<UserMapping>
{
    public void Configure(EntityTypeBuilder<UserMapping> builder)
    {
        builder.HasKey(x => x.UserId);

        // Nullref.EFCore.Extensions 2026.922.700 stopped honoring [Indexed(isUnique: true)] on
        // this property (see src/Nullref.HireHub.DataStorage.AdminDataContext.Migrations/AGENTS.md
        // "KNOWN BUG" section) -- declared explicitly here so uniqueness holds regardless of that
        // package convention bug. This is the JWT-email -> tenant lookup key UserFederationMiddleware
        // depends on; it must stay unique.
        builder.HasIndex(x => x.Email)
            .IsUnique();
    }
}
