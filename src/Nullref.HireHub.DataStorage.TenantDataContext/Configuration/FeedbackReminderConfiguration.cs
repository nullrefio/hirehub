using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class FeedbackReminderConfiguration : IEntityTypeConfiguration<FeedbackReminder>
{
    public void Configure(EntityTypeBuilder<FeedbackReminder> builder)
    {
        // One reminder number per interviewer per panel: this unique index is what makes the worker idempotent. Declared fluently
        // (like StaffActionToken.TokenHash) because [Indexed(isUnique: true)] does not reach the generated migration for this shape.
        builder.HasIndex(x => new { x.InterviewPanelId, x.UserId, x.ReminderNumber })
            .IsUnique();

        // A pure child of the panel, like InterviewPanelParticipant.
        builder.HasOne(x => x.InterviewPanel)
            .WithMany()
            .HasForeignKey(x => x.InterviewPanelId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
