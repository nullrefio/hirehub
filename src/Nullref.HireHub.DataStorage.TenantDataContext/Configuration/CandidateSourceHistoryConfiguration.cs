using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CandidateSourceHistoryConfiguration : IEntityTypeConfiguration<CandidateSourceHistory>
{
    public void Configure(EntityTypeBuilder<CandidateSourceHistory> builder)
    {
        // as-of / history-list queries

        // At most one open-ended (current) row per Candidate - same filtered-unique-index
        // pattern PipelineConfiguration uses for "at most one IsDefault pipeline per tenant".
        builder.HasIndex(x => x.CandidateId)
            .IsUnique()
            .HasFilter("valid_to IS NULL");

        builder.HasOne(x => x.Candidate)
            .WithMany()
            .HasForeignKey(x => x.CandidateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
