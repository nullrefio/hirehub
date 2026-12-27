using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class RetentionPolicyConfiguration : IEntityTypeConfiguration<RetentionPolicy>
{
    public void Configure(EntityTypeBuilder<RetentionPolicy> builder)
    {
        // At most one open-ended (current) row per RecordClass - same filtered-unique-index
        // pattern JobRecruiterHistoryConfiguration/CandidateSourceHistoryConfiguration already
        // use for "at most one open row" (CONVENTIONS.md A14's documented fluent-index
        // exception, TIER0-CHUNK21-SPEC.md §0 Decision 10).
        builder.HasIndex(x => x.RecordClass)
            .IsUnique()
            .HasFilter("valid_to IS NULL");
    }
}
