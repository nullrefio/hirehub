using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ScorecardCategoryConfiguration : IEntityTypeConfiguration<ScorecardCategory>
{
    public void Configure(EntityTypeBuilder<ScorecardCategory> builder)
    {
        builder.HasOne(x => x.Scorecard)
                    .WithMany(x => x.Categories)
                    .HasForeignKey(x => x.ScorecardId)
                    .OnDelete(DeleteBehavior.Cascade);
    }
}
