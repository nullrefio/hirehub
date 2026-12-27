using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class HotlistConfiguration : IEntityTypeConfiguration<Hotlist>
{
    public void Configure(EntityTypeBuilder<Hotlist> builder)
    {
        // One name per owner. Declared fluently because [Indexed(isUnique: true)] on a composite generates a non-unique index (found in 50a).
        builder.HasIndex(x => new { x.OwnerUserId, x.Name })
            .IsUnique();

        // The "shared with the company" read.
        builder.HasIndex(x => x.ShareScope);
    }
}
