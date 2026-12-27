using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CustomQuestionConfiguration : IEntityTypeConfiguration<CustomQuestion>
{
    public void Configure(EntityTypeBuilder<CustomQuestion> builder)
    {
        builder.HasOne(x => x.InterviewKit)
                    .WithMany(x => x.CustomQuestions)
                    .HasForeignKey(x => x.InterviewKitId)
                    .OnDelete(DeleteBehavior.Cascade);

        // Deleting the attribute a question happened to be tied to shouldn't delete the
        // question itself — it just becomes a free-form question (protect the convenience link,
        // not a historical fact, TIER0-CHUNK11-SPEC.md §4).
        builder.HasOne(x => x.ScorecardAttribute)
            .WithMany()
            .HasForeignKey(x => x.ScorecardAttributeId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
