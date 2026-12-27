using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ExternalReferenceConfiguration : IEntityTypeConfiguration<ExternalReference>
{
    public void Configure(EntityTypeBuilder<ExternalReference> builder)
    {
        // One reference per (client, kind, client id). Declared fluently, like the other unique indexes here, because
        // [Indexed(isUnique: true)] does not reliably reach the generated migration. The (EntityType, LocalId) lookup
        // index is the [Indexed] pair on the entity.
        builder.HasIndex(x => new { x.IntegrationClientId, x.EntityType, x.ExternalId })
            .IsUnique()
            .HasDatabaseName("ix_external_reference_client_type_external_id");   // the default name is cut at 63 characters

        // External ids are compared case-sensitively (spec section 6); the tenant-wide hirehub_ci collation is
        // case-insensitive, so this column opts out with the built-in deterministic "C" collation (a collation cannot
        // be given on an index in EF: it goes on the column, like Job.ExternalId).
        builder.Property(x => x.ExternalId).UseCollation("C");

        builder.HasOne(x => x.IntegrationClient)
            .WithMany()
            .HasForeignKey(x => x.IntegrationClientId)
            .OnDelete(DeleteBehavior.Restrict);

        // Nullable jsonb: an Application reference has no profile.
        builder.PropertyJson(x => x.ClientProfile);
    }
}
