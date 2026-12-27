using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.RecordKeeping.Utilities;

/// <summary>Shared by <c>RecordKeepingService</c> (Session 3) and <c>RetentionPurgeService</c>
/// (TIER0-CHUNK21-SPEC.md §6/§9, Decision 6/9's Job-covers-its-tickets rule) — a plain static
/// helper, not a service method, since both callers already hold an open <see
/// cref="TenantDataContextType"/> and this needs no DI lifetime of its own. Session 3
/// deliberately left this unbuilt (no consumer of its own needed it yet); this is its first real
/// consumer, <c>RetentionPurgeService.PurgeEligibleTickets</c>.</summary>
public static class LegalHoldChecks
{
    /// <summary>True if an open (<c>ClosedAt == null</c>) <c>LegalHold</c> exists with either
    /// <c>Scope = Ticket, ScopeId = ticketId</c> or <c>Scope = Job, ScopeId = jobId</c> — a hold
    /// on the whole job blocks purge of every ticket under it, not just a ticket held
    /// individually.</summary>
    public static async Task<bool> IsHeld(TenantDataContextType tenantContext, Guid ticketId, Guid jobId)
    {
        return await tenantContext.LegalHold.AsNoTracking().AnyAsync(x =>
            x.ClosedAt == null &&
            ((x.Scope == LegalHoldScopeConstants.Ticket && x.ScopeId == ticketId) ||
             (x.Scope == LegalHoldScopeConstants.Job && x.ScopeId == jobId)));
    }

    /// <summary>Chunk 57a guardrail 8: true if any submittal pointing at this client contact belongs to a ticket that is held (<see cref="IsHeld"/>, so a job hold counts). Purging the contact rewrites those submittals (their contact link is set to null), which a hold forbids. Tombstoned tickets are included: they are exactly the ones a hold protects.</summary>
    public static async Task<bool> IsClientContactHeld(TenantDataContextType tenantContext, Guid clientContactId)
    {
        var tickets = await tenantContext.Submittal.AsNoTracking()
            .Where(x => x.ClientContactId == clientContactId)
            .Join(tenantContext.Ticket.IgnoreQueryFilters().AsNoTracking(), s => s.TicketId, t => t.Id, (s, t) => new { t.Id, t.JobId })
            .Distinct()
            .ToListAsync();

        foreach (var ticket in tickets)
        {
            if (await IsHeld(tenantContext, ticket.Id, ticket.JobId)) return true;
        }

        return false;
    }
}
