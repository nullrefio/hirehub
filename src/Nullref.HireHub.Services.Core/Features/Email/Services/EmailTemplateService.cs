using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Email.Services;

public interface IEmailTemplateService
{
    [QueryMethod]
    Task<ListItemsModel<EmailTemplateModel>> List();
    [QueryMethod]
    Task<EmailTemplateModel> Get(Guid id);
    [CommandMethod]
    Task<EmailTemplateModel> Create(SaveEmailTemplateModel model);
    [CommandMethod]
    Task<EmailTemplateModel> Update(Guid id, SaveEmailTemplateModel model);

    /// <summary>Deleting a template that's a reason's default, or that's referenced by
    /// historical sent emails, succeeds and nulls out the link — both OutcomeReason.
    /// DefaultEmailTemplateId and TicketEmail.EmailTemplateId are SetNull FKs, so the database
    /// relationship already does the right thing on its own; no manual reference check is needed
    /// or added here (TIER0-CHUNK9-SPEC.md §6 states this plainly so a future reader doesn't add
    /// an unnecessary guard).</summary>
    [CommandMethod]
    Task Delete(Guid id);
}

/// <summary>
/// CRUD over the general-purpose EmailTemplate catalog (TIER0-CHUNK9-SPEC.md §0 Decision 4),
/// ManageOutcomeReasons-gated at the controller. model.Validate() (CONVENTIONS.md A5) enforces
/// the fixed token allow-list (Decision 5) via EmailTemplateTokens — see that class.
/// </summary>
[ScopedLifetime]
public class EmailTemplateService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IEmailTemplateService
{
    public async Task<ListItemsModel<EmailTemplateModel>> List()
        => new ListItemsModel<EmailTemplateModel>
        {
            Items = await TenantContext.EmailTemplate.AsNoTracking()
            .OrderBy(x => x.Name)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    public async Task<EmailTemplateModel> Get(Guid id)
    {
        var entity = await TenantContext.EmailTemplate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<EmailTemplateModel> Create(SaveEmailTemplateModel model)
    {
        model.Validate();

        // A tenant shouldn't have two templates confusingly sharing a name — rejected here with
        // a clear error rather than surfacing as a raw unique-index violation.
        if (await TenantContext.EmailTemplate.AsNoTracking().AnyAsync(x => x.Name == model.Name))
            throw new InvalidOperationException($"{nameof(Create)}: an EmailTemplate named '{model.Name}' already exists.");

        var entity = new TenantDataContext.Entity.EmailTemplate
        {
            Name = model.Name,
            Subject = model.Subject,
            Body = model.Body,
        };

        TenantContext.EmailTemplate.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<EmailTemplateModel> Update(Guid id, SaveEmailTemplateModel model)
    {
        model.Validate();

        var entity = await TenantContext.EmailTemplate
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        if (await TenantContext.EmailTemplate.AsNoTracking().AnyAsync(x => x.Name == model.Name && x.Id != id))
            throw new InvalidOperationException($"{nameof(Update)}: an EmailTemplate named '{model.Name}' already exists.");

        entity.Name = model.Name;
        entity.Subject = model.Subject;
        entity.Body = model.Body;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.EmailTemplate
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        TenantContext.EmailTemplate.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }
}
