using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class TicketStageTransitionConfiguration : IEntityTypeConfiguration<TicketStageTransition>
{
    public void Configure(EntityTypeBuilder<TicketStageTransition> builder)
    {
        // Serves a single ticket's timeline.
        // Serves the cohort question every funnel report asks: "everyone who reached stage X
        // after date Y". Both indexes are required; neither substitutes for the other.
        builder.HasOne(x => x.Ticket)
                    .WithMany()
                    .HasForeignKey(x => x.TicketId)
                    .OnDelete(DeleteBehavior.Cascade);

        // Restrict, not Cascade: deleting a stage must never silently destroy history. Stage
        // removal requires the draft-and-remap migration flow, which is a later chunk.
        builder.HasOne(x => x.FromStage)
            .WithMany()
            .HasForeignKey(x => x.FromStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ToStage)
            .WithMany()
            .HasForeignKey(x => x.ToStageId)
            .OnDelete(DeleteBehavior.Restrict);

        // Restrict, not SetNull: deleting a reason referenced by real historical
        // rejection/withdrawal records must not silently erase or null out compliance-relevant
        // history (TIER0-CHUNK9-SPEC.md §0/§4) — contrast with OutcomeReason.DefaultEmailTemplateId
        // and TicketEmail.EmailTemplateId, both SetNull, which protect merely-convenience/history
        // links, not a fact about what actually happened. OutcomeReasonService.Delete checks for
        // this explicitly and rejects rather than relying only on the database to enforce it.
        builder.HasOne(x => x.OutcomeReason)
            .WithMany()
            .HasForeignKey(x => x.OutcomeReasonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
