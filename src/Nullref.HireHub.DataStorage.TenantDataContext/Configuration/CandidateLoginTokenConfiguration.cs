using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CandidateLoginTokenConfiguration : IEntityTypeConfiguration<CandidateLoginToken>
{
    public void Configure(EntityTypeBuilder<CandidateLoginToken> builder)
    {
        // Verify resolves a presented token by its hash alone, so the hash must be unique (and a
        // second row with the same hash can never exist to be confused with the first). Declared
        // fluently, like Offer.Token, because the [Indexed(isUnique: true)] attribute does not
        // reach the generated migration for this table shape.
        builder.HasIndex(x => x.TokenHash)
            .IsUnique();
    }
}
