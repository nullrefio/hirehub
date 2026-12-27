using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class JobKickoffConfiguration : IEntityTypeConfiguration<JobKickoff>
{
    public void Configure(EntityTypeBuilder<JobKickoff> builder)
    {
        // TIER0-CHUNK19-SPEC.md §0 Decision 1: at most one JobKickoff per Job, schema-enforced.
        builder.HasOne(x => x.Job)
                    .WithMany()
                    .HasForeignKey(x => x.JobId)
                    .OnDelete(DeleteBehavior.Cascade);
    }
}
