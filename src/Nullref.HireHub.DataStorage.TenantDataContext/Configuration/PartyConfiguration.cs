using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> builder)
    {
        // One party per recruiter and one per candidate email. Partial unique indexes, because each
        // column is null on the other kind of party (a plain unique index would also be fine in
        // Postgres, where NULLs never collide, but the filter states the intent, same reasoning as
        // Offer.Token). Declared fluently, like Offer.Token/CandidateLoginToken.TokenHash, because
        // the [Indexed(isUnique: true)] attribute does not reach the generated migration for this
        // table shape. MessagePartyResolver relies on these to make its lazy create race-safe.
        builder.HasIndex(x => x.StaffUserId)
            .IsUnique()
            .HasFilter("staff_user_id IS NOT NULL");

        builder.HasIndex(x => x.CandidateEmail)
            .IsUnique()
            .HasFilter("candidate_email IS NOT NULL");
    }
}
