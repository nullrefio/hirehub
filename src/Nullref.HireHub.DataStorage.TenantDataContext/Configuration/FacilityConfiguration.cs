using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class FacilityConfiguration : IEntityTypeConfiguration<Facility>
{
    public void Configure(EntityTypeBuilder<Facility> builder)
    {
        // A facility name is unique inside its client. Declared fluently because [Indexed(isUnique: true)] on a composite generates a non-unique index (found in 50a).
        builder.HasIndex(x => new { x.ClientId, x.Name })
            .IsUnique();

        builder.HasOne(x => x.Client)
            .WithMany(x => x.Facilities)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
