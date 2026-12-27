using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class RecruiterTargetConfiguration : IEntityTypeConfiguration<RecruiterTarget>
{
    public void Configure(EntityTypeBuilder<RecruiterTarget> builder)
    {
        // One row per (person or team default, metric, first day). Declared fluently because [Indexed(isUnique: true)] on a composite generates a non-unique index (found in 50a), and NULLS NOT DISTINCT
        // (Postgres 15+) makes two team-default rows (UserId null) with the same metric and date collide, as the personal ones do.
        builder.HasIndex(x => new { x.UserId, x.Metric, x.EffectiveFrom })
            .IsUnique()
            .AreNullsDistinct(false);
    }
}
