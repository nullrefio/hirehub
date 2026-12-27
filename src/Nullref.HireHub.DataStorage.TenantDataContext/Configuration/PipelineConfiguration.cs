using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class PipelineConfiguration : IEntityTypeConfiguration<Pipeline>
{
    public void Configure(EntityTypeBuilder<Pipeline> builder)
    {
        // At most one default pipeline per tenant. Filtered so the non-default rows don't collide.
        builder.HasIndex(x => x.IsDefault)
            .IsUnique()
            .HasFilter("is_default = true");

        builder.HasMany(x => x.Stages)
            .WithOne(x => x.Pipeline)
            .HasForeignKey(x => x.PipelineId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
