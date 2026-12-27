using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Offer.Services;

public interface IOfferDeclineReasonService
{
    [QueryMethod]
    Task<ListItemsModel<OfferDeclineReasonModel>> List();
    [QueryMethod]
    Task<OfferDeclineReasonModel> Get(Guid id);
    [CommandMethod]
    Task<OfferDeclineReasonModel> Create(SaveOfferDeclineReasonModel model);
    [CommandMethod]
    Task<OfferDeclineReasonModel> Update(Guid id, SaveOfferDeclineReasonModel model);

    /// <summary>Deleting a reason that's referenced by a historical Offer succeeds and nulls out
    /// the link — Offer.OfferDeclineReasonId is a SetNull FK and Offer.DeclinedAt already
    /// preserves the fact that a decline happened, so no manual reference check is needed or
    /// added here.</summary>
    [CommandMethod]
    Task Delete(Guid id);
}

/// <summary>
/// Simple CRUD over the OfferDeclineReason catalog (TIER0-CHUNK11B-SPEC.md §0 Decision 11),
/// ExtendOffer-gated at the controller — same permission that gates OfferLetterTemplateService,
/// per Decision 11's reasoning (the person trusted to extend real offers is trusted to manage the
/// templates/reasons used when doing so).
/// </summary>
[ScopedLifetime]
public class OfferDeclineReasonService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IOfferDeclineReasonService
{
    public async Task<ListItemsModel<OfferDeclineReasonModel>> List()
        => new ListItemsModel<OfferDeclineReasonModel>
        {
            Items = await TenantContext.OfferDeclineReason.AsNoTracking()
            .OrderBy(x => x.Name)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    public async Task<OfferDeclineReasonModel> Get(Guid id)
    {
        var entity = await TenantContext.OfferDeclineReason.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<OfferDeclineReasonModel> Create(SaveOfferDeclineReasonModel model)
    {
        model.Validate();

        if (await TenantContext.OfferDeclineReason.AsNoTracking().AnyAsync(x => x.Name == model.Name))
            throw new InvalidOperationException($"{nameof(Create)}: an OfferDeclineReason named '{model.Name}' already exists.");

        var entity = new TenantDataContext.Entity.OfferDeclineReason
        {
            Name = model.Name,
        };

        TenantContext.OfferDeclineReason.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<OfferDeclineReasonModel> Update(Guid id, SaveOfferDeclineReasonModel model)
    {
        model.Validate();

        var entity = await TenantContext.OfferDeclineReason
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        if (await TenantContext.OfferDeclineReason.AsNoTracking().AnyAsync(x => x.Name == model.Name && x.Id != id))
            throw new InvalidOperationException($"{nameof(Update)}: an OfferDeclineReason named '{model.Name}' already exists.");

        entity.Name = model.Name;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.OfferDeclineReason
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        TenantContext.OfferDeclineReason.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }
}
