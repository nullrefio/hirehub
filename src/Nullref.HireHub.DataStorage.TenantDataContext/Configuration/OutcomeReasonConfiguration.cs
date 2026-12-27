using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class OutcomeReasonConfiguration : IEntityTypeConfiguration<OutcomeReason>
{
    public void Configure(EntityTypeBuilder<OutcomeReason> builder)
    {
        // Serves "every valid reason for entering a Rejected/Withdrawn-kind stage" —
        // OutcomeReasonService.List(stageKind) and the MoveStage gate's lookup both need this.
        // A reason merely *defaults to* a template — deleting the template should not block the
        // delete or cascade-delete the reason, it should just clear the convenience link.
        // Contrast with TicketStageTransitionConfiguration's FK to this entity, which is
        // Restrict because that link protects an actual historical fact, not a default.
        builder.HasOne(x => x.DefaultEmailTemplate)
            .WithMany()
            .HasForeignKey(x => x.DefaultEmailTemplateId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
