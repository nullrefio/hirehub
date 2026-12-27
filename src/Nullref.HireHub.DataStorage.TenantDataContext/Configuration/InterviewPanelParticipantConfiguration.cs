using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class InterviewPanelParticipantConfiguration : IEntityTypeConfiguration<InterviewPanelParticipant>
{
    public void Configure(EntityTypeBuilder<InterviewPanelParticipant> builder)
    {
        // The same person can't be double-booked onto their own panel.
        // A pure child of the panel — deleting the panel's row, or simply overwriting its
        // participant list on Update, takes these with it.
        builder.HasOne(x => x.InterviewPanel)
            .WithMany(x => x.Participants)
            .HasForeignKey(x => x.InterviewPanelId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
