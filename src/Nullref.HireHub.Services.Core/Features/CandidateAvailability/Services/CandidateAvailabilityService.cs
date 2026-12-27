using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateAvailability.Services;

public interface ICandidateAvailabilityService
{
    /// <summary>The signed-in candidate's availability and preferences; <c>Exists</c> false (and everything empty) when they never filled it in.</summary>
    [QueryMethod]
    Task<CandidateAvailabilityModel> Get();

    /// <summary>Replaces the candidate's availability with the answers given (creating it the first time). A save counts as a confirmation: "Last confirmed" becomes now and the staleness clock restarts.</summary>
    [CommandMethod]
    Task<CandidateAvailabilityModel> Save(SaveCandidateAvailabilityModel model);

    /// <summary>"Still accurate": restarts the staleness clock without changing any answer. A candidate who never filled it in gets a 404 (there is nothing to confirm). Confirming twice just moves the date.</summary>
    [CommandMethod]
    Task<CandidateAvailabilityModel> Confirm();
}

/// <summary>
/// The candidate side of availability and preferences (MOBILE-APP-PLAN.md section 6.4, phase 2b). The row belongs to the candidate's <c>Party</c> (decision D4), found only from the session
/// (<see cref="CandidateOwnership"/>), never from the request. One row per party: <see cref="Save"/> is an upsert, so two phones saving at once end with the last write, never two rows (the unique
/// index settles a race). Staff only ever read it, through <see cref="IStaffCandidateAvailabilityService"/>.
/// </summary>
[ScopedLifetime]
public class CandidateAvailabilityService(IServiceConfiguration serviceConfiguration, ICandidateContextService candidateContext)
    : ServiceBase(serviceConfiguration), ICandidateAvailabilityService
{
    public async Task<CandidateAvailabilityModel> Get()
    {
        var partyId = await FindParty();
        if (partyId == null)
            return AvailabilityRules.Empty();

        var row = await TenantContext.CandidateAvailability.AsNoTracking().FirstOrDefaultAsync(x => x.PartyId == partyId);
        return row == null ? AvailabilityRules.Empty() : row.ToModel(DateTime.UtcNow);
    }

    public async Task<CandidateAvailabilityModel> Save(SaveCandidateAvailabilityModel model)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        var now = DateTime.UtcNow;

        // Validate before anything is written (a refused save must not create the party or the row).
        var scratch = new TenantEntity.CandidateAvailability();
        AvailabilityRules.Apply(scratch, model);

        var partyId = await MobileSessionEngine.GetOrCreateCandidatePartyId(TenantContext, email);
        var row = await TenantContext.CandidateAvailability.FirstOrDefaultAsync(x => x.PartyId == partyId);
        var isNew = row == null;
        row ??= new TenantEntity.CandidateAvailability { PartyId = partyId };
        AvailabilityRules.Apply(row, model);
        row.ConfirmedAt = now;
        row.StaleReminderSentAt = null;
        if (isNew)
            TenantContext.CandidateAvailability.Add(row);

        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch (DbUpdateException) when (isNew)
        {
            // Two devices created it at the same moment: the other one won, so this save lands on its row.
            TenantContext.Entry(row).State = EntityState.Detached;
            row = await TenantContext.CandidateAvailability.FirstAsync(x => x.PartyId == partyId);
            AvailabilityRules.Apply(row, model);
            row.ConfirmedAt = now;
            row.StaleReminderSentAt = null;
            await TenantContext.SaveChangesAsync();
        }

        return row.ToModel(now);
    }

    public async Task<CandidateAvailabilityModel> Confirm()
    {
        var partyId = await FindParty() ?? throw new EntityNotFoundException(nameof(Confirm));
        var row = await TenantContext.CandidateAvailability.FirstOrDefaultAsync(x => x.PartyId == partyId)
            ?? throw new EntityNotFoundException(nameof(Confirm));

        var now = DateTime.UtcNow;
        row.ConfirmedAt = now;
        row.StaleReminderSentAt = null;
        await TenantContext.SaveChangesAsync();
        return row.ToModel(now);
    }

    private async Task<Guid?> FindParty()
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        return email == null ? null : await MobileSessionEngine.FindCandidatePartyId(TenantContext, email);
    }
}
