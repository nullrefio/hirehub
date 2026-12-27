using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class AssignmentEvaluationConfiguration : IEntityTypeConfiguration<AssignmentEvaluation>
{
    public void Configure(EntityTypeBuilder<AssignmentEvaluation> builder)
    {
        // One evaluation per assignment and source. Declared fluently as well as by the [Indexed] attributes because [Indexed(isUnique: true)] does not reach the generated migration for this shape (see AssignmentConfiguration).
        builder.HasIndex(x => new { x.AssignmentId, x.Source })
            .IsUnique();

        // Restrict, like every        // Restrict, like every foreign key in the schema: RetentionPurgeService removes the evaluations before the assignment. The unique (assignment, source) index is [Indexed] on the properties and also serves this key.
        builder.HasOne(x => x.Assignment)
            .WithMany()
            .HasForeignKey(x => x.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
