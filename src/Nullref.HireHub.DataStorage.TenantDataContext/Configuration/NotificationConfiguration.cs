using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.PropertyJsonNeverNull(x => x.DataJson);

        builder.HasOne(x => x.Party)
            .WithMany()
            .HasForeignKey(x => x.PartyId)
            .OnDelete(DeleteBehavior.Restrict);

        // The push dispatcher's "next batch" seek.
        builder.HasIndex(x => new { x.PushStatus, x.CreatedAt });
    }
}
