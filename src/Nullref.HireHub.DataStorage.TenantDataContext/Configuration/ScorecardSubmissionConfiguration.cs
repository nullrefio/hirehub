using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ScorecardSubmissionConfiguration : IEntityTypeConfiguration<ScorecardSubmission>
{
    public void Configure(EntityTypeBuilder<ScorecardSubmission> builder)
    {
        // One submission per interviewer per kit — schema-enforced (TIER0-CHUNK11-SPEC.md §0
        // Decision 6).
        builder.HasOne(x => x.InterviewKit)
                    .WithMany()
                    .HasForeignKey(x => x.InterviewKitId)
                    .OnDelete(DeleteBehavior.Cascade);
    }
}
