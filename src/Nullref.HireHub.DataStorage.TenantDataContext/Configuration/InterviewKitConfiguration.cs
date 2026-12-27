using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class InterviewKitConfiguration : IEntityTypeConfiguration<InterviewKit>
{
    public void Configure(EntityTypeBuilder<InterviewKit> builder)
    {
        // TIER0-CHUNK11-SPEC.md §0 Decision 3: 1:1 with an InterviewPanel, schema-enforced.
        // Deleting a panel (this codebase never hard-deletes one, only cancels — Chunk 10
        // Decision 2) takes its kit with it if it ever did.
        builder.HasOne(x => x.InterviewPanel)
            .WithMany()
            .HasForeignKey(x => x.InterviewPanelId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
