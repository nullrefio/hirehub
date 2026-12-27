using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class LegalHoldConfiguration : IEntityTypeConfiguration<LegalHold>
{
    public void Configure(EntityTypeBuilder<LegalHold> builder)
    {
        // Scope/ScopeId is a polymorphic reference (Ticket or Job, LegalHoldScopeConstants) -
        // no real FK, same reasoning a discriminated ScopeId column always uses in this schema.
        // The composite (Scope, ScopeId) index is declared via [Indexed] on the entity
        // (CONVENTIONS.md A14) and serves RecordKeepingService.IsHeld's lookup.
    }
}
