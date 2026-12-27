using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class DeviceRegistrationConfiguration : IEntityTypeConfiguration<DeviceRegistration>
{
    public void Configure(EntityTypeBuilder<DeviceRegistration> builder)
    {
        builder.HasOne(x => x.Party)
            .WithMany()
            .HasForeignKey(x => x.PartyId)
            .OnDelete(DeleteBehavior.Restrict);

        // One registration per device per party; also serves the PartyId foreign key (so no separate [Indexed] seek is needed,
        // but the plain PartyId index stays for the push fan-out which filters on IsActive after it).
        // One registration per device per party; also the index that serves the PartyId foreign key.
        builder.HasIndex(x => new { x.PartyId, x.DeviceId })
            .IsUnique();
    }
}
