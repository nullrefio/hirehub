using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class JobCustomFieldConfiguration : IEntityTypeConfiguration<JobCustomField>
{
    public void Configure(EntityTypeBuilder<JobCustomField> builder)
    {
        // Idempotent "add the same question twice" (JobQuestionService.Add), mirroring
        // JobRoleActor's (JobId, JobRole, UserId) precedent (TIER0-CHUNK7-SPEC.md §0 Decision 1).
        // Mirrors PipelineStage's (PipelineId, Ordinal) precedent — JobQuestionService.Reorder
        // needs the same two-pass-with-negative-offset technique PipelineService.ReorderStages
        // already established, for the same reason (transient collision under direct
        // final-value writes).
        builder.HasOne(x => x.Job)
                    .WithMany()
                    .HasForeignKey(x => x.JobId)
                    .OnDelete(DeleteBehavior.Cascade); // deleting a job takes its question config with it

        // A tenant-wide field still referenced as a job's screener question must not vanish
        // silently — deleting it while referenced is a rejected operation (a check
        // CustomFieldService.Delete needs, not something this FK alone should paper over with a
        // cascade).
        builder.HasOne(x => x.CustomField)
            .WithMany()
            .HasForeignKey(x => x.CustomFieldId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
