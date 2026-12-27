using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class AutomationRuleConfiguration : IEntityTypeConfiguration<AutomationRule>
{
    public void Configure(EntityTypeBuilder<AutomationRule> builder)
    {
        // Null = "no condition configured" is a real, valid state here — unlike
        // SavedView.FilterAst — so PropertyJson, not PropertyJsonNeverNull (CONVENTIONS.md A12).
        builder.PropertyJson(x => x.Condition);

        // Job deletion, unlike PipelineStage deletion, is not something TIER0-CHUNK1-SPEC.md
        // forbids — Restrict is load-bearing here, not belt-and-suspenders: it forces whoever
        // deletes a Job to explicitly decide what happens to a rule scoped to it, rather than
        // silently orphaning or silently tenant-widening the rule (TIER0-CHUNK17-SPEC.md §4).
        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Actions)
            .WithOne(x => x.AutomationRule)
            .HasForeignKey(x => x.AutomationRuleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
