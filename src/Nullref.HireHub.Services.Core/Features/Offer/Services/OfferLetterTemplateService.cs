using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Offer.Services;

public interface IOfferLetterTemplateService
{
    [QueryMethod]
    Task<ListItemsModel<OfferLetterTemplateModel>> List();
    [QueryMethod]
    Task<OfferLetterTemplateModel> Get(Guid id);
    [CommandMethod]
    Task<OfferLetterTemplateModel> Create(SaveOfferLetterTemplateModel model);
    [CommandMethod]
    Task<OfferLetterTemplateModel> Update(Guid id, SaveOfferLetterTemplateModel model);

    /// <summary>Deleting a template that's referenced by an already-extended Offer succeeds and
    /// nulls out the link — Offer.OfferLetterTemplateId is a SetNull FK and the frozen
    /// RenderedSubject/RenderedBody already preserve history, so no manual reference check is
    /// needed or added here (TIER0-CHUNK11B-SPEC.md §4, mirroring Chunk 9's EmailTemplateService.
    /// Delete doc comment).</summary>
    [CommandMethod]
    Task Delete(Guid id);
}

/// <summary>
/// CRUD over the OfferLetterTemplate catalog (TIER0-CHUNK11B-SPEC.md §0 Decision 11),
/// ExtendOffer-gated at the controller. model.Validate() (CONVENTIONS.md A5) enforces the fixed
/// OfferLetterTokens allow-list (Decision 6) as the first line of Create/Update. Version
/// increments on every Update, never decremented (Decision 7) — enough to answer "which version
/// was this offer extended from" without building real content-diffing/version-history browsing.
/// </summary>
[ScopedLifetime]
public class OfferLetterTemplateService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IOfferLetterTemplateService
{
    public async Task<ListItemsModel<OfferLetterTemplateModel>> List()
        => new ListItemsModel<OfferLetterTemplateModel>
        {
            Items = await TenantContext.OfferLetterTemplate.AsNoTracking()
            .OrderBy(x => x.Name)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    public async Task<OfferLetterTemplateModel> Get(Guid id)
    {
        var entity = await TenantContext.OfferLetterTemplate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<OfferLetterTemplateModel> Create(SaveOfferLetterTemplateModel model)
    {
        model.Validate();

        // A tenant shouldn't have two offer letter templates confusingly sharing a name —
        // rejected here with a clear error rather than surfacing as a raw unique-index violation.
        if (await TenantContext.OfferLetterTemplate.AsNoTracking().AnyAsync(x => x.Name == model.Name))
            throw new InvalidOperationException($"{nameof(Create)}: an OfferLetterTemplate named '{model.Name}' already exists.");

        var entity = new TenantDataContext.Entity.OfferLetterTemplate
        {
            Name = model.Name,
            Subject = model.Subject,
            Body = model.Body,
            Version = 1,
        };

        TenantContext.OfferLetterTemplate.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<OfferLetterTemplateModel> Update(Guid id, SaveOfferLetterTemplateModel model)
    {
        model.Validate();

        var entity = await TenantContext.OfferLetterTemplate
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        if (await TenantContext.OfferLetterTemplate.AsNoTracking().AnyAsync(x => x.Name == model.Name && x.Id != id))
            throw new InvalidOperationException($"{nameof(Update)}: an OfferLetterTemplate named '{model.Name}' already exists.");

        entity.Name = model.Name;
        entity.Subject = model.Subject;
        entity.Body = model.Body;
        entity.Version += 1;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.OfferLetterTemplate
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        TenantContext.OfferLetterTemplate.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }
}
