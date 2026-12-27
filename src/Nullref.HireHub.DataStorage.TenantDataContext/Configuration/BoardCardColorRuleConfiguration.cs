using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class BoardCardColorRuleConfiguration : IEntityTypeConfiguration<BoardCardColorRule>
{
    public void Configure(EntityTypeBuilder<BoardCardColorRule> builder)
    {
        // One rule per position. Declared fluently: a unique [Indexed(..., isUnique: true)] attribute generates a NON-unique index
        // (BOARD-SIGNALS-PLAN.md section 0.4). Reordering therefore moves rules through a spare range (see BoardColorRuleService.Reorder).
        builder.HasIndex(x => x.Ordinal)
            .IsUnique();

        // Restrict, not Cascade: deleting a saved view that a rule uses is refused with a clear 409 (SavedViewService.Delete checks first;
        // this is the backstop), so a colour rule never vanishes because someone tidied their views.
        builder.HasOne(x => x.SavedView)
            .WithMany()
            .HasForeignKey(x => x.SavedViewId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
