using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class JobRoleActorConfiguration : IEntityTypeConfiguration<JobRoleActor>
{
    public void Configure(EntityTypeBuilder<JobRoleActor> builder)
    {
        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Cascade);

        // The same person can't hold the same role on the same job twice — a second grant call
        // (e.g. a retried request) is a no-op, not a duplicate row. No unique constraint across
        // (JobId, UserId) alone: one person can hold more than one role on the same job (the
        // Hiring Manager who is also acting as an Interviewer).
        // "Who's on this job" — every authorization check and the actor-list endpoint.
        // "What jobs am I on" — the job-scoped list filter (IJobAuthorizationService).
    }
}
