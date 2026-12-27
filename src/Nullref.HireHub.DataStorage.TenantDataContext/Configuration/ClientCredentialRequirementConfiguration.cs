using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ClientCredentialRequirementConfiguration : IEntityTypeConfiguration<ClientCredentialRequirement>
{
    public void Configure(EntityTypeBuilder<ClientCredentialRequirement> builder)
    {
        // One row per (client, facility or none, type). Declared fluently because [Indexed(isUnique: true)] on a composite generates a non-unique index (found in 50a), and
        // NULLS NOT DISTINCT (Postgres 15+) makes two client-wide rows (FacilityId null) of the same type collide, as the facility-scoped ones do.
        builder.HasIndex(x => new { x.ClientId, x.FacilityId, x.CredentialTypeId })
            .IsUnique()
            .AreNullsDistinct(false);

        builder.HasOne(x => x.Client)
            .WithMany()
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Facility)
            .WithMany()
            .HasForeignKey(x => x.FacilityId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CredentialType)
            .WithMany()
            .HasForeignKey(x => x.CredentialTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.FacilityId);
        builder.HasIndex(x => x.CredentialTypeId);
    }
}
