using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class StageTransitionConfiguration : IEntityTypeConfiguration<StageTransition>
{
    public void Configure(EntityTypeBuilder<StageTransition> builder)
    {
        // Postgres treats NULL as distinct in a plain unique index, so a single index on
        // (PipelineId, FromStageId, ToStageId) would silently allow duplicate global transitions
        // (FromStageId null). Two filtered indexes are required, not one.

        // At most one specific transition between any two stages.
        builder.HasIndex(x => new { x.PipelineId, x.FromStageId, x.ToStageId })
            .IsUnique()
            .HasFilter("from_stage_id IS NOT NULL");

        // At most one global transition into any given stage.
        builder.HasIndex(x => new { x.PipelineId, x.ToStageId })
            .IsUnique()
            .HasFilter("from_stage_id IS NULL");

        // Transition lookups by target are common — MoveStage and GetAvailableTransitions both
        // filter on it.
        builder.HasOne(x => x.Pipeline)
                    .WithMany()
                    .HasForeignKey(x => x.PipelineId)
                    .OnDelete(DeleteBehavior.Cascade);

        // Restrict, not Cascade: matches TicketStageTransition's and PipelineStage's own
        // precedent. A PipelineStage a StageTransition references can never be deleted anyway
        // (stage deletion is itself out of scope, TIER0-CHUNK1-SPEC.md §7), so this is
        // belt-and-suspenders, not a load-bearing guard.
        builder.HasOne(x => x.FromStage)
            .WithMany()
            .HasForeignKey(x => x.FromStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ToStage)
            .WithMany()
            .HasForeignKey(x => x.ToStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Rules)
            .WithOne(x => x.StageTransition)
            .HasForeignKey(x => x.StageTransitionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Effects)
            .WithOne(x => x.StageTransition)
            .HasForeignKey(x => x.StageTransitionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
