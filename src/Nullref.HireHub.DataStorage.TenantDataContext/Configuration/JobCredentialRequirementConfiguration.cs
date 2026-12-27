using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class JobCredentialRequirementConfiguration : IEntityTypeConfiguration<JobCredentialRequirement>
{
    public void Configure(EntityTypeBuilder<JobCredentialRequirement> builder)
    {
        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CredentialType)
            .WithMany()
            .HasForeignKey(x => x.CredentialTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
