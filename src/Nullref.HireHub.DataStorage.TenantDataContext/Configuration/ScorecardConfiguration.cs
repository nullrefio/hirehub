using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ScorecardConfiguration : IEntityTypeConfiguration<Scorecard>
{
    public void Configure(EntityTypeBuilder<Scorecard> builder)
    {
        // TIER0-CHUNK11-SPEC.md §0 Decision 1: at most one Scorecard per Job, schema-enforced.
        builder.HasOne(x => x.Job)
                    .WithMany()
                    .HasForeignKey(x => x.JobId)
                    .OnDelete(DeleteBehavior.Cascade);
    }
}
