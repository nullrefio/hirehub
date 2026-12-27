using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class MobileSessionConfiguration : IEntityTypeConfiguration<MobileSession>
{
    public void Configure(EntityTypeBuilder<MobileSession> builder)
    {
        // Restrict: a Party outlives its sessions (messaging history points at it), and sessions are removed explicitly.
        builder.HasOne(x => x.Party)
            .WithMany()
            .HasForeignKey(x => x.PartyId)
            .OnDelete(DeleteBehavior.Restrict);

        // Refresh resolves a presented token by its hash alone, so the hash is unique. Declared fluently, like
        // CandidateLoginToken.TokenHash, because [Indexed(isUnique: true)] does not reach the generated migration for this shape.
        builder.HasIndex(x => x.RefreshTokenHash)
            .IsUnique();
    }
}
