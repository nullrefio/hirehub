using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CandidateNoteConfiguration : IEntityTypeConfiguration<CandidateNote>
{
    public void Configure(EntityTypeBuilder<CandidateNote> builder)
    {
        // Serves CandidateService.GetNotes' "every note for this candidate, in order" query.
        // CreatedTimestamp is inherited from AuditableEntityBase (Nullref.EFCore.Extensions) —
        // [Indexed] can only be placed on a property declared in this project's own source, so
        // this composite index stays fluent rather than attribute-based (same category of
        // exception as a filtered/partial HasIndex).
        builder.HasIndex(x => new { x.CandidateId, x.CreatedTimestamp });

        builder.HasOne(x => x.Candidate)
            .WithMany()
            .HasForeignKey(x => x.CandidateId)
            .OnDelete(DeleteBehavior.Cascade); // deleting a candidate takes their notes with them
    }
}
