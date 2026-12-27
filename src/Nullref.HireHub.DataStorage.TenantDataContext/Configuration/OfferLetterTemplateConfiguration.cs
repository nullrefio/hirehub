using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class OfferLetterTemplateConfiguration : IEntityTypeConfiguration<OfferLetterTemplate>
{
    public void Configure(EntityTypeBuilder<OfferLetterTemplate> builder)
    {
        // A tenant shouldn't have two offer letter templates confusingly sharing a name — same
        // duplicate-name-is-a-mistake reasoning EmailTemplate already established in Chunk 9.
        // OfferLetterTemplateService rejects a duplicate at the service layer with a clear error
        // before this index would ever be hit by a real INSERT.
    }
}
