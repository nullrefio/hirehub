using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class JobPostingSnapshotConfiguration : IEntityTypeConfiguration<JobPostingSnapshot>
{
    public void Configure(EntityTypeBuilder<JobPostingSnapshot> builder)
    {
        // Append-only - JobService.GetPostingHistory's "every snapshot for this Job, newest
        // first" query. Restrict (the EF default, left explicit for clarity, same as
        // TicketConfiguration.Job/AutomationRuleConfiguration.Job): no JobService.Delete exists
        // anywhere in this codebase, so there is no real cascade-vs-restrict blast radius to
        // reason about yet - this is a defensive default, not a load-bearing choice
        // (TIER0-CHUNK21-SPEC.md §5).
        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
