using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.AdminDataContext.Entity;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Configuration;

internal class ApiTokenConfiguration : IEntityTypeConfiguration<ApiToken>
{
    public void Configure(EntityTypeBuilder<ApiToken> builder)
    {
        // Validation resolves a presented token by its hash alone, so the hash must be unique (a
        // second row with the same hash could never be told apart from the first). Declared
        // fluently, like CandidateLoginToken.TokenHash and UserMapping.Email, because the
        // [Indexed(isUnique: true)] attribute does not reliably reach the generated migration.
        builder.HasIndex(x => x.TokenHash)
            .IsUnique();
    }
}
