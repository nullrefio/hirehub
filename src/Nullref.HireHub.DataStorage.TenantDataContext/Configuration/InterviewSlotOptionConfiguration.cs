using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class InterviewSlotOptionConfiguration : IEntityTypeConfiguration<InterviewSlotOption>
{
    public void Configure(EntityTypeBuilder<InterviewSlotOption> builder)
    {
        builder.HasOne(x => x.InterviewSlotOffer)
                    .WithMany(x => x.Options)
                    .HasForeignKey(x => x.InterviewSlotOfferId)
                    .OnDelete(DeleteBehavior.Cascade);
    }
}
