using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class SavedViewConfiguration : IEntityTypeConfiguration<SavedView>
{
    public void Configure(EntityTypeBuilder<SavedView> builder)
    {
        // Second deliberate jsonb column in this schema, after Ticket.CustomFieldValues. Never
        // null — a SavedView with no filter is meaningless — so PropertyJsonNeverNull
        // (CONVENTIONS.md A12), not PropertyJson.
        builder.PropertyJsonNeverNull(x => x.FilterAst);
    }
}
