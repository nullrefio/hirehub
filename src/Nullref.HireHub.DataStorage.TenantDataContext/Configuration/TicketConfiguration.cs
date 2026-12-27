using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.HasOne(x => x.Candidate)
            .WithMany(x => x.Tickets)
            .HasForeignKey(x => x.CandidateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CurrentStage)
            .WithMany()
            .HasForeignKey(x => x.CurrentStageId)
            .OnDelete(DeleteBehavior.Restrict);

        // The board groups by stage; the ageing colour and stalled-candidate queries read
        // CurrentStageEnteredAt alongside it.
        // The public status portal (TIER0-CHUNK13-SPEC.md §0 Decision 2/4) looks a Ticket up by
        // PortalToken alone - must resolve in one query, same reasoning
        // InterviewSlotOfferConfiguration's own unique index on Token already documents.
        // The solution's first deliberate jsonb column (CONVENTIONS.md A2). Required, never
        // null — an empty map is a valid "nothing set yet" and serialises to "{}" — so
        // PropertyJsonNeverNull (CONVENTIONS.md A12), which handles the converter/comparer/
        // required-after-conversion plumbing this used to do by hand.
        builder.PropertyJsonNeverNull(x => x.CustomFieldValues);

        // This codebase's first HasQueryFilter (TIER0-CHUNK21-SPEC.md §0 Decision 5) — every
        // ordinary query against Ticket (the board, TicketService.List/Get, every
        // AnalyticsService report) automatically excludes a tombstoned row with no per-call-site
        // .Where(...) to remember. The two call sites that need to see tombstoned rows anyway
        // (RetentionPurgeService, RecordKeepingService.GetComparablePositions) call
        // .IgnoreQueryFilters() explicitly.
        builder.HasQueryFilter(x => !x.IsDeleted);

        // Chunk 46e: the application change feed pages by "modified since"; MoveStage moves ModifiedTimestamp on every stage
        // transition. Not an [Indexed] attribute: the column is inherited from AuditableEntityBase.
        builder.HasIndex(x => x.ModifiedTimestamp);

        // Chunk 46e: the owning integration client. Restrict: clients are never deleted.
        builder.HasOne(x => x.IntegrationClient)
            .WithMany()
            .HasForeignKey(x => x.IntegrationClientId)
            .OnDelete(DeleteBehavior.Restrict);

        // Nullable jsonb: only integration applications carry what the client's own form collected.
        builder.PropertyJson(x => x.ExternalSubmission);
    }
}
