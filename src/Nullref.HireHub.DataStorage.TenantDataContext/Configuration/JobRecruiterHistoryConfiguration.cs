using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class JobRecruiterHistoryConfiguration : IEntityTypeConfiguration<JobRecruiterHistory>
{
    public void Configure(EntityTypeBuilder<JobRecruiterHistory> builder)
    {
        // as-of / history-list queries

        // At most one open-ended (current) row per Job - same filtered-unique-index pattern
        // PipelineConfiguration uses for "at most one IsDefault pipeline per tenant".
        builder.HasIndex(x => x.JobId)
            .IsUnique()
            .HasFilter("valid_to IS NULL");

        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
