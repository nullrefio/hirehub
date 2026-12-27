using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class InterviewKitFocusAttributeConfiguration : IEntityTypeConfiguration<InterviewKitFocusAttribute>
{
    public void Configure(EntityTypeBuilder<InterviewKitFocusAttribute> builder)
    {
        builder.HasOne(x => x.InterviewKit)
                    .WithMany(x => x.FocusAttributes)
                    .HasForeignKey(x => x.InterviewKitId)
                    .OnDelete(DeleteBehavior.Cascade);

        // An attribute deleted from the catalog stops being focusable anywhere it was picked —
        // no dangling reference is meaningful here, unlike the historical-fact FKs below
        // (ScorecardSubmissionRating/Answer) that use Restrict.
        builder.HasOne(x => x.ScorecardAttribute)
            .WithMany()
            .HasForeignKey(x => x.ScorecardAttributeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
