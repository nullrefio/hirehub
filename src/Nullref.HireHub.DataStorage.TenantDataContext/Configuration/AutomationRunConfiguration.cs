using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class AutomationRunConfiguration : IEntityTypeConfiguration<AutomationRun>
{
    public void Configure(EntityTypeBuilder<AutomationRun> builder)
    {
        builder.PropertyJsonNeverNull(x => x.ActionResults);

        // A run record has no independent meaning once its rule is gone — unlike
        // TicketStageTransition history, nothing outside this feature reads AutomationRun rows,
        // so cascading is safe, the same reasoning that let StageTransition's own children
        // cascade (TIER0-CHUNK17-SPEC.md §4).
        builder.HasOne(x => x.AutomationRule)
            .WithMany()
            .HasForeignKey(x => x.AutomationRuleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Ticket)
            .WithMany()
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Candidate)
            .WithMany()
            .HasForeignKey(x => x.CandidateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
