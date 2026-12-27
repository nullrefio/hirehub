using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class StaffActionTokenConfiguration : IEntityTypeConfiguration<StaffActionToken>
{
    public void Configure(EntityTypeBuilder<StaffActionToken> builder)
    {
        // A presented token is resolved by its hash alone, so the hash must be unique. Declared fluently, like
        // CandidateLoginToken.TokenHash, because [Indexed(isUnique: true)] does not reach the generated migration for this shape.
        builder.HasIndex(x => x.TokenHash)
            .IsUnique();
    }
}
