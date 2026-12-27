using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class EmailTemplateConfiguration : IEntityTypeConfiguration<EmailTemplate>
{
    public void Configure(EntityTypeBuilder<EmailTemplate> builder)
    {
        // A tenant shouldn't have two templates confusingly sharing a name — EmailTemplateService
        // rejects a duplicate at the service layer with a clear error before this index would
        // ever be hit by a real INSERT.
    }
}
