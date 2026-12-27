using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CandidateQrCodeConfiguration : IEntityTypeConfiguration<CandidateQrCode>
{
    public void Configure(EntityTypeBuilder<CandidateQrCode> builder)
    {
        builder.HasOne(x => x.Party)
            .WithMany()
            .HasForeignKey(x => x.PartyId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
