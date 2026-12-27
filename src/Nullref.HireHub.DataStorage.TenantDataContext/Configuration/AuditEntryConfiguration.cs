using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        // ALWAYS (not BY DEFAULT) - nothing, not even a bulk import, can supply its own value.
        // That matters specifically for a chain-order column (TIER0-CHUNK3-SPEC.md §4).
        builder.Property(x => x.SequenceNumber)
            .UseIdentityAlwaysColumn();

        // "Everything that happened to this candidate" - IAuditService.Search's primary filter.
        // Date-range queries for the audit-log list endpoint.
        // Deliberately no foreign key from SubjectId - it's polymorphic across SubjectType
        // (Candidate, CandidateDemographic, Ticket, ...), so there is no single table it could
        // reference. Resolving a subject's real row, if needed, is the caller's job.
    }
}
