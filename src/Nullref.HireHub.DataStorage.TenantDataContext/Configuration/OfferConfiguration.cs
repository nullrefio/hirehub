using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        // Unique, PARTIAL index on Token — most Offer rows never reach Extended and have a null
        // Token. A plain unique index across a mostly-null column is fine in Postgres (NULLs are
        // not considered equal to each other by a unique index) but the filter is stated
        // explicitly anyway (TIER0-CHUNK11B-SPEC.md §4) so a future reader doesn't second-guess
        // it or "fix" it into something else. Mirrors InterviewSlotOffer.Token's uniqueness.
        builder.HasIndex(x => x.Token)
            .IsUnique()
            .HasFilter("token IS NOT NULL");

        // A real event — deleting the ticket takes its offers with it, same precedent every
        // other ticket-scoped child row already uses (TicketEmail, InterviewPanel, etc).
        builder.HasOne(x => x.Ticket)
            .WithMany()
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        // The frozen RenderedSubject/RenderedBody already preserve history — deleting the
        // template must not block or cascade. Same "protect the confirmed fact, not the
        // convenience link" reasoning Chunks 9/10 both already used for their own optional
        // template/reason FKs.
        builder.HasOne(x => x.OfferLetterTemplate)
            .WithMany()
            .HasForeignKey(x => x.OfferLetterTemplateId)
            .OnDelete(DeleteBehavior.SetNull);

        // The decline already happened — Offer.DeclinedAt is the confirmed fact, the reason link
        // is convenience. Same reasoning as above.
        builder.HasOne(x => x.OfferDeclineReason)
            .WithMany()
            .HasForeignKey(x => x.OfferDeclineReasonId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
