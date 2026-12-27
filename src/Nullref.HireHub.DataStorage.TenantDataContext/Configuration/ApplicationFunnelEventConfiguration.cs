using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ApplicationFunnelEventConfiguration : IEntityTypeConfiguration<ApplicationFunnelEvent>
{
    public void Configure(EntityTypeBuilder<ApplicationFunnelEvent> builder)
    {
        // "Every event for this job, grouped by visitor session" — the query shape a future
        // funnel report (FEATURES.md §5.2a, Chunk 12) needs.
        builder.HasOne(x => x.Job)
                    .WithMany()
                    .HasForeignKey(x => x.JobId)
                    .OnDelete(DeleteBehavior.Cascade);

        // Deliberately NO FK to CustomField — TIER0-CHUNK7-SPEC.md §4. CustomFieldId is a bare
        // Guid, unconstrained, same reasoning already applied to
        // TicketStageTransition.ActorUserId/JobRoleActor.UserId/Opening.FilledByTicketId; if it
        // ever needs a real FK, add it deliberately later, not speculatively here.
    }
}
