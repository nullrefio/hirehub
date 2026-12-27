using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class InterviewSlotOfferConfiguration : IEntityTypeConfiguration<InterviewSlotOffer>
{
    public void Configure(EntityTypeBuilder<InterviewSlotOffer> builder)
    {
        // The only way the public controller looks an offer up — must resolve in one query.
        builder.HasOne(x => x.Ticket)
                    .WithMany()
                    .HasForeignKey(x => x.TicketId)
                    .OnDelete(DeleteBehavior.Cascade);

        // Postgres array column (CONVENTIONS.md A2) — a scalar list of ids, not an object
        // payload, so an array rather than jsonb, same shape Candidate.Tags already uses.
        builder.Property(x => x.ParticipantUserIds).HasColumnType("uuid[]");
    }
}
