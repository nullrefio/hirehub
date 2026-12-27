using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class AssignmentExtensionConfiguration : IEntityTypeConfiguration<AssignmentExtension>
{
    public void Configure(EntityTypeBuilder<AssignmentExtension> builder)
    {
        // Restrict, like every foreign key in the schema: RetentionPurgeService removes the extensions before the assignment.
        builder.HasOne(x => x.Assignment)
            .WithMany(x => x.Extensions)
            .HasForeignKey(x => x.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
