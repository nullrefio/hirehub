using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CredentialTypeConfiguration : IEntityTypeConfiguration<CredentialType>
{
    public void Configure(EntityTypeBuilder<CredentialType> builder)
    {
        // One type per name per tenant (the schema is the tenant); the column collation is case-insensitive, so "bls" and "BLS" collide. Also what makes the lazy default seeding safe to race.
        builder.HasIndex(x => x.Name).IsUnique();
    }
}
