using Nullref.HireHub.Services.Core.Features.CustomField.Models;
using Nullref.HireHub.Services.Core.Features.CustomField.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CustomField.Services;

public interface ICustomFieldService
{
    [QueryMethod]
    Task<ListItemsModel<CustomFieldModel>> List();
    [CommandMethod]
    Task<CustomFieldModel> Create(CreateCustomFieldModel model);
    [CommandMethod]
    Task<CustomFieldModel> Update(Guid id, UpdateCustomFieldModel model);
    [CommandMethod]
    Task Delete(Guid id);
}

/// <summary>ManageCustomFields-gated CRUD for tenant-defined field DEFINITIONS. The per-Ticket
/// VALUES (CustomFieldValue rows) are read/written from TicketService/TicketController as part
/// of the Ticket create/update payload, not here — a value has no meaning without the ticket
/// it's attached to, so it travels with the ticket.</summary>
[ScopedLifetime]
public class CustomFieldService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), ICustomFieldService
{
    public async Task<ListItemsModel<CustomFieldModel>> List()
        => new ListItemsModel<CustomFieldModel> { Items = await TenantContext.CustomField.AsNoTracking().OrderBy(x => x.DisplayOrder).Select(x => x.ToModel()).ToListAsync() };

    public async Task<CustomFieldModel> Create(CreateCustomFieldModel model)
    {
        var entity = new TenantDataContext.Entity.CustomField
        {
            Name = model.Name,
            Type = model.Type,
            IsRequired = model.IsRequired,
            DisplayOrder = model.DisplayOrder,
            IsConfidential = model.IsConfidential,
            GhostText = NormalizeGhostText(model.GhostText),
        };

        TenantContext.CustomField.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    /// <summary>Type is deliberately not editable after creation — existing CustomFieldValue
    /// rows are stored as plain strings parsed per Type (CustomFieldValue doc comment), so
    /// changing Type out from under existing values would silently corrupt them. Delete and
    /// recreate the field if the type is genuinely wrong.</summary>
    public async Task<CustomFieldModel> Update(Guid id, UpdateCustomFieldModel model)
    {
        var entity = await TenantContext.CustomField
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.Name = model.Name;
        entity.IsRequired = model.IsRequired;
        entity.DisplayOrder = model.DisplayOrder;
        entity.IsConfidential = model.IsConfidential;
        entity.GhostText = NormalizeGhostText(model.GhostText);

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.CustomField
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        TenantContext.CustomField.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    /// <summary>Trims the placeholder; blank/whitespace-only means "no ghost text" and is stored as null.</summary>
    internal static string? NormalizeGhostText(string? ghostText)
    {
        var trimmed = ghostText?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
