using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class SubmittalConfiguration : IEntityTypeConfiguration<Submittal>
{
    public void Configure(EntityTypeBuilder<Submittal> builder)
    {
        // Every FK is Restrict (the repo-wide rule): RetentionPurgeService removes a ticket's submittals before the ticket.
        builder.HasOne(x => x.Ticket)
            .WithMany()
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ClientContact)
            .WithMany()
            .HasForeignKey(x => x.ClientContactId)
            .OnDelete(DeleteBehavior.Restrict);

        // A ticket may have several (a resubmission); this is the "newest first" lookup and the board's latest-per-ticket read.
        builder.HasIndex(x => new { x.TicketId, x.SubmittedAt });

        builder.HasIndex(x => x.ClientContactId);
    }
}
