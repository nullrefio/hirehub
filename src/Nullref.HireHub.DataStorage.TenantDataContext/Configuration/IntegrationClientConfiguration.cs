using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class IntegrationClientConfiguration : IEntityTypeConfiguration<IntegrationClient>
{
    public void Configure(EntityTypeBuilder<IntegrationClient> builder)
    {
        // The slug is the client's stable public handle: one per tenant. Declared fluently, like the
        // other unique indexes here, because [Indexed(isUnique: true)] does not reliably reach the
        // generated migration.
        builder.HasIndex(x => x.Slug)
            .IsUnique();

        // Pipelines are never deleted (PipelineService has no delete), so Restrict only documents intent.
        builder.HasOne(x => x.DefaultPipeline)
            .WithMany()
            .HasForeignKey(x => x.DefaultPipelineId)
            .OnDelete(DeleteBehavior.Restrict);

        // The client's role keys -> HireHub roles (M20). Never null; empty means "no mapping" (every external role is refused).
        builder.PropertyJsonNeverNull(x => x.UserRoleMapping);
    }
}
