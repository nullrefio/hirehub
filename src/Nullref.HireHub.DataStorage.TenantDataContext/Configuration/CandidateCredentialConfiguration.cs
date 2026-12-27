using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CandidateCredentialConfiguration : IEntityTypeConfiguration<CandidateCredential>
{
    public void Configure(EntityTypeBuilder<CandidateCredential> builder)
    {
        builder.HasOne(x => x.Party)
            .WithMany()
            .HasForeignKey(x => x.PartyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CredentialType)
            .WithMany()
            .HasForeignKey(x => x.CredentialTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
