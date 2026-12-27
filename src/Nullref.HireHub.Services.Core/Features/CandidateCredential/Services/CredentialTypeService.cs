using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface ICredentialTypeService
{
    /// <summary>The wallet's types in picker order. Only active ones unless <paramref name="includeInactive"/>. A tenant that has none yet gets the medical defaults first
    /// (<see cref="EnsureDefaults"/>): older tenants were provisioned before the wallet existed.</summary>
    [QueryMethod]
    Task<ListItemsModel<CredentialTypeModel>> List(bool includeInactive);

    [CommandMethod]
    Task<CredentialTypeModel> Create(SaveCredentialTypeModel model);

    /// <summary>Changes a type. Types are never deleted (credentials point at them): switch <c>IsActive</c> off to retire one.</summary>
    [CommandMethod]
    Task<CredentialTypeModel> Update(Guid id, SaveCredentialTypeModel model);

    /// <summary>Chunk 70: sets (or, with null, clears) what the type proves for the personnel-file completeness report. Several types may share a role. 404 for an unknown id.</summary>
    [CommandMethod]
    Task<CredentialTypeModel> UpdateRole(Guid id, SetCredentialTypeRoleModel model);

    /// <summary>Installs the default types a tenant lacks, matched by name, and returns how many were added. Does nothing for a tenant that already has any type
    /// (it may have deliberately retired or renamed the defaults), so it is safe to call at every step that needs types to exist. Not exposed as a command.</summary>
    Task<int> EnsureDefaults();
}

/// <summary>The credential-type lookup (MOBILE-APP-PLAN.md section 6.3). Write only here. ManageCompanySettings-gated at the controller for create and update.</summary>
[ScopedLifetime]
public class CredentialTypeService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), ICredentialTypeService
{
    public const int MaxReminderDays = 10;

    public async Task<ListItemsModel<CredentialTypeModel>> List(bool includeInactive)
    {
        await EnsureDefaults();
        var rows = await TenantContext.CredentialType.AsNoTracking()
            .Where(x => includeInactive || x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .ToListAsync();
        return new ListItemsModel<CredentialTypeModel> { Items = rows.Select(x => x.ToModel()).ToList() };
    }

    public async Task<CredentialTypeModel> Create(SaveCredentialTypeModel model)
    {
        model.Validate();
        var name = model.Name.Trim();
        await ThrowIfNameTaken(name, null);
        var next = (await TenantContext.CredentialType.AsNoTracking().MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1;

        var entity = new TenantEntity.CredentialType { SortOrder = next };
        Apply(entity, model, name);
        TenantContext.CredentialType.Add(entity);
        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<CredentialTypeModel> Update(Guid id, SaveCredentialTypeModel model)
    {
        model.Validate();
        var entity = await TenantContext.CredentialType.FirstOrDefaultAsync(x => x.Id == id);
        entity.ThrowIfNotFound(nameof(Update));

        var name = model.Name.Trim();
        await ThrowIfNameTaken(name, id);
        Apply(entity!, model, name);
        await TenantContext.SaveChangesAsync();
        return entity!.ToModel();
    }

    public async Task<CredentialTypeModel> UpdateRole(Guid id, SetCredentialTypeRoleModel model)
    {
        model.Validate();
        var entity = await TenantContext.CredentialType.FirstOrDefaultAsync(x => x.Id == id);
        entity.ThrowIfNotFound(nameof(UpdateRole));

        entity!.Role = model.Role;
        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<int> EnsureDefaults()
    {
        if (await TenantContext.CredentialType.AsNoTracking().AnyAsync())
            return 0;

        var rows = CredentialTypeCatalog.Missing(new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0);
        TenantContext.CredentialType.AddRange(rows);
        try
        {
            await TenantContext.SaveChangesAsync();
            return rows.Count;
        }
        catch (DbUpdateException)
        {
            // Two first requests raced: the unique name index let one in. The other found the rows already there.
            TenantContext.ChangeTracker.Clear();
            return 0;
        }
    }

    private async Task ThrowIfNameTaken(string name, Guid? exceptId)
    {
        if (await TenantContext.CredentialType.AsNoTracking().AnyAsync(x => x.Name == name && x.Id != exceptId))
            throw new ConflictException("credential_type_exists", $"There is already a credential type called {name}.");
    }

    private static void Apply(TenantEntity.CredentialType entity, SaveCredentialTypeModel model, string name)
    {
        var days = model.ReminderDays.Where(x => x is >= 0 and <= 730).Distinct().OrderByDescending(x => x).Take(MaxReminderDays).ToList();
        entity.Name = name;
        entity.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        entity.Category = model.Category;
        entity.RequiresExpiry = model.RequiresExpiry;
        entity.RequiresNumber = model.RequiresNumber;
        entity.RequiresIssuingState = model.RequiresIssuingState;
        entity.ReminderDays = days;
        entity.IsActive = model.IsActive;
    }
}
