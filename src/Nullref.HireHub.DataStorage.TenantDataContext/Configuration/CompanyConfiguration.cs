using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        // Chunk 52d: the board card layout, a nullable jsonb array of pill ids (null = default priority), like AutomationAction.Config and
        // ExternalReference.ClientProfile use PropertyJson (CONVENTIONS.md A11). It is a plain list of enum values, so no Ignore<T>() is needed.
        builder.PropertyJson(x => x.BoardCardPills);
    }
}
