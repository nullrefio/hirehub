using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CandidateAvailabilityConfiguration : IEntityTypeConfiguration<CandidateAvailability>
{
    public void Configure(EntityTypeBuilder<CandidateAvailability> builder)
    {
        builder.PropertyJsonNeverNull(x => x.Windows);

        builder.HasOne(x => x.Party)
            .WithMany()
            .HasForeignKey(x => x.PartyId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
