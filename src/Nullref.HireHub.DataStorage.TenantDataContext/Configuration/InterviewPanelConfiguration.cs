using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class InterviewPanelConfiguration : IEntityTypeConfiguration<InterviewPanel>
{
    public void Configure(EntityTypeBuilder<InterviewPanel> builder)
    {
        // Deleting a ticket takes its scheduling history with it, same precedent every other
        // ticket-scoped child row uses (TicketEmail, TicketStageTransition, etc).
        builder.HasOne(x => x.Ticket)
            .WithMany()
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        // TIER0-CHUNK10-SPEC.md §0 Decision 10: protect the confirmed fact, not the convenience
        // link. If the historical offer row that produced this panel were ever removed, the
        // confirmed panel must not be blocked or cascade-deleted along with it.
        builder.HasOne(x => x.InterviewSlotOffer)
            .WithMany()
            .HasForeignKey(x => x.InterviewSlotOfferId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
