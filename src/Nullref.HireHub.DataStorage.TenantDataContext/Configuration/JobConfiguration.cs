using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.HasOne(x => x.Pipeline)
            .WithMany()
            .HasForeignKey(x => x.PipelineId)
            .OnDelete(DeleteBehavior.Restrict);

        // Chunk 46c: a job belongs to at most one client, and an external id is only unique inside its owner
        // (INTEGRATION-API-SPEC.md section 5.3). NULLS NOT DISTINCT (Postgres 15+) makes two HireHub-native jobs
        // (IntegrationClientId null) with the same ExternalId collide, exactly as the earlier tenant-wide unique
        // index did, while two different clients may reuse an id. Filtered so the many jobs without an ExternalId
        // do not collide. Fluent because [Indexed] cannot express a filter or NULLS NOT DISTINCT (CONVENTIONS.md A14).
        // This replaces the single-column filtered unique index on ExternalId.
        builder.HasIndex(x => new { x.IntegrationClientId, x.ExternalId })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("external_id IS NOT NULL");

        // External ids are compared case-sensitively (spec section 6); the tenant-wide hirehub_ci collation is
        // case-insensitive, so this column opts out with the built-in deterministic "C" collation.
        builder.Property(x => x.ExternalId).UseCollation("C");

        builder.HasOne(x => x.IntegrationClient)
            .WithMany()
            .HasForeignKey(x => x.IntegrationClientId)
            .OnDelete(DeleteBehavior.Restrict);

        // The change feeds (/jobs, /postings) page by "modified since".
        builder.HasIndex(x => x.ModifiedTimestamp);

        builder.HasOne(x => x.ClientFacility)
            .WithMany()
            .HasForeignKey(x => x.FacilityId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.FacilityId);
    }
}
