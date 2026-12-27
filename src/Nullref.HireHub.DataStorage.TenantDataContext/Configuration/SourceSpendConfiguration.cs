using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class SourceSpendConfiguration : IEntityTypeConfiguration<SourceSpend>
{
    public void Configure(EntityTypeBuilder<SourceSpend> builder)
    {
        // One row per source key and month. Declared fluently because [Indexed(isUnique: true)] on a composite generates a non-unique index (found in 50a, again in 62b).
        builder.HasIndex(x => new { x.SourceKey, x.Month }).IsUnique();

        builder.HasOne(x => x.IntegrationClient)
            .WithMany()
            .HasForeignKey(x => x.IntegrationClientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
