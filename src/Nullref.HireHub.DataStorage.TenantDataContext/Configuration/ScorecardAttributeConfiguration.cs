using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ScorecardAttributeConfiguration : IEntityTypeConfiguration<ScorecardAttribute>
{
    public void Configure(EntityTypeBuilder<ScorecardAttribute> builder)
    {
        builder.HasOne(x => x.ScorecardCategory)
                    .WithMany(x => x.Attributes)
                    .HasForeignKey(x => x.ScorecardCategoryId)
                    .OnDelete(DeleteBehavior.Cascade);
    }
}
