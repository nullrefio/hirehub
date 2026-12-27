using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class AssignmentRedeployOutcomeConfiguration : IEntityTypeConfiguration<AssignmentRedeployOutcome>
{
    public void Configure(EntityTypeBuilder<AssignmentRedeployOutcome> builder)
    {
        // The queue reads "the newest outcome of each assignment": the assignment first, then when it was logged. Declared fluently (the inherited timestamp column cannot carry an [Indexed] attribute).
        // It also serves the foreign key, so EF adds no separate index on AssignmentId.
        builder.HasIndex(x => new { x.AssignmentId, x.CreatedTimestamp });

        // Restrict, like every foreign key in the schema: RetentionPurgeService removes the outcomes before the assignment.
        builder.HasOne(x => x.Assignment)
            .WithMany()
            .HasForeignKey(x => x.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
