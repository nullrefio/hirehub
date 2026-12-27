using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.DemographicDataContext.Entity;

namespace Nullref.HireHub.DataStorage.DemographicDataContext.Configuration;

internal class CandidateDemographicConfiguration : IEntityTypeConfiguration<CandidateDemographic>
{
    public void Configure(EntityTypeBuilder<CandidateDemographic> builder)
    {
        // CONVENTIONS.md A4: don't rely on [PrimaryKeyExtended]'s inert convention for a
        // non-Id-named key - same as UserMappingConfiguration/UserAccountConfiguration.
        builder.HasKey(x => x.CandidateId);

        // UseCollation(null): ConfigureConventions puts the hirehub_ci collation on EVERY string
        // property, and Postgres rejects a collation on jsonb outright ("collations are not
        // supported by type jsonb", 42804). Before this was cleared (2026-09-26) the
        // InitialCreate migration could never apply, so every real tenant signup failed at the
        // demographic-schema step. Found by running MockData against a real Postgres.
        builder.Property(x => x.ResponsesJson)
            .HasColumnType("jsonb")
            .UseCollation(null);

        // Deliberately NO HasOne/HasForeignKey to Candidate - see the entity's own doc comment.
        // Candidate isn't even part of this DbContext's model, so there is nothing to point at.
    }
}
