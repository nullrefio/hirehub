using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

/// <summary>
/// Which client contact a submittal goes to (Chunk 58a). Pure lookups over the tenant context so <c>SubmittalService</c> and <c>TicketService.MoveStage</c> (which checks the contact BEFORE it moves the
/// ticket, so a bad pick refuses the move instead of silently recording nothing) share one rule. Contacts are business contacts, never candidates.
/// </summary>
public static class SubmittalContacts
{
    /// <summary>The contact the dialog pre-selects: the primary active contact of the facility, else the primary active contact of its client as a whole, else null (also null when the job has no facility).</summary>
    public static async Task<Guid?> Suggest(TenantDataContextType context, Guid? facilityId)
    {
        if (facilityId == null)
            return null;

        var clientId = await context.Facility.AsNoTracking()
            .Where(x => x.Id == facilityId)
            .Select(x => (Guid?)x.ClientId)
            .FirstOrDefaultAsync();
        if (clientId == null)
            return null;

        var primaries = await context.ClientContact.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.IsActive && x.IsPrimary && (x.FacilityId == facilityId || x.FacilityId == null))
            .OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
            .Select(x => new { x.Id, x.FacilityId })
            .ToListAsync();

        // A facility's own primary beats the client-wide one.
        return (primaries.FirstOrDefault(x => x.FacilityId == facilityId) ?? primaries.FirstOrDefault())?.Id;
    }

    /// <summary>Checks a picked contact: it must exist (422 <c>contact_not_found</c>), be active (422 <c>contact_inactive</c>) and, when the job has a facility, belong to that facility's client (422 <c>contact_not_at_client</c>).
    /// A job with no facility accepts any active contact.</summary>
    public static async Task Validate(TenantDataContextType context, Guid? facilityId, Guid contactId)
    {
        var contact = await context.ClientContact.AsNoTracking()
            .Where(x => x.Id == contactId)
            .Select(x => new { x.ClientId, x.IsActive })
            .FirstOrDefaultAsync()
            ?? throw new CodedUnprocessableException("contact_not_found", "That client contact does not exist.");

        if (!contact.IsActive)
            throw new CodedUnprocessableException("contact_inactive", "That contact has been retired. Pick another contact.");

        if (facilityId != null)
        {
            var clientId = await context.Facility.AsNoTracking()
                .Where(x => x.Id == facilityId)
                .Select(x => (Guid?)x.ClientId)
                .FirstOrDefaultAsync();
            if (clientId != null && clientId != contact.ClientId)
                throw new CodedUnprocessableException("contact_not_at_client", "That contact works at a different client than this job's facility.");
        }
    }
}
