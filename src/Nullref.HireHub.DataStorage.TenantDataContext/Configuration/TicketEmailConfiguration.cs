using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class TicketEmailConfiguration : IEntityTypeConfiguration<TicketEmail>
{
    public void Configure(EntityTypeBuilder<TicketEmail> builder)
    {
        // Serves TicketEmailService.List's "every email on this ticket, in order" query.
        // Deleting a ticket takes its email log with it, same precedent every other
        // ticket-scoped child row already uses (TicketStageTransition, etc).
        builder.HasOne(x => x.Ticket)
            .WithMany()
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a template must not erase the historical record that an email referencing it
        // was once sent — contrast with OutcomeReason.DefaultEmailTemplateId's SetNull for the
        // same "don't let a convenience link block or cascade a delete" reason, applied here to
        // preserve history instead of a mere default.
        builder.HasOne(x => x.EmailTemplate)
            .WithMany()
            .HasForeignKey(x => x.EmailTemplateId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
