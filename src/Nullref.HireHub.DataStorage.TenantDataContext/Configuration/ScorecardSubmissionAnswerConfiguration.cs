using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ScorecardSubmissionAnswerConfiguration : IEntityTypeConfiguration<ScorecardSubmissionAnswer>
{
    public void Configure(EntityTypeBuilder<ScorecardSubmissionAnswer> builder)
    {
        builder.HasOne(x => x.ScorecardSubmission)
                    .WithMany(x => x.Answers)
                    .HasForeignKey(x => x.ScorecardSubmissionId)
                    .OnDelete(DeleteBehavior.Cascade);

        // Same historical-fact reasoning as ScorecardSubmissionRating's FK above — a question
        // with real answers against it cannot be deleted.
        builder.HasOne(x => x.CustomQuestion)
            .WithMany()
            .HasForeignKey(x => x.CustomQuestionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
