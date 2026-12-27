using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ScorecardSubmissionRatingConfiguration : IEntityTypeConfiguration<ScorecardSubmissionRating>
{
    public void Configure(EntityTypeBuilder<ScorecardSubmissionRating> builder)
    {
        builder.HasOne(x => x.ScorecardSubmission)
                    .WithMany(x => x.Ratings)
                    .HasForeignKey(x => x.ScorecardSubmissionId)
                    .OnDelete(DeleteBehavior.Cascade);

        // A rating IS a historical fact (someone's actual judgment about a candidate against
        // this attribute) — deleting the attribute out from under a real rating must not
        // silently erase it. ScorecardService.DeleteAttribute checks for this explicitly.
        builder.HasOne(x => x.ScorecardAttribute)
            .WithMany()
            .HasForeignKey(x => x.ScorecardAttributeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
