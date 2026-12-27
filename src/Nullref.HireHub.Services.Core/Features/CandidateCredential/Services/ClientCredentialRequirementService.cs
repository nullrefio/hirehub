using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface IClientCredentialRequirementService
{
    /// <summary>Every requirement of the client: the client-wide ones (no facility) first, then each facility's by facility name; within a scope required ones first, then nice-to-have, in the wallet's picker order. An unknown client is a 404.</summary>
    [QueryMethod]
    Task<ListItemsModel<ClientCredentialRequirementModel>> List(Guid clientId);

    /// <summary>Replaces ONE scope of the client's requirements (the client-wide set, or one facility's when <c>FacilityId</c> is given) with the set given: types left out are removed, new ones added, a changed <c>IsRequired</c>
    /// updated, so calling it twice with the same set changes nothing. At most <see cref="ClientCredentialRequirementService.MaxPerScope"/> types, each once; a type must exist, and a retired type can only be kept, not newly added;
    /// a facility must belong to the client. Audited. Returns every requirement of the client, as <see cref="List"/> does.</summary>
    [CommandMethod]
    Task<ListItemsModel<ClientCredentialRequirementModel>> Replace(Guid clientId, SetClientCredentialRequirementsModel model);
}

/// <summary>
/// Which credential types a client (or one of its facilities) asks for before a clinician may start (Chunk 57c, AGENCY-WORKFLOW-PLAN.md). Staff configure it (ManageClients, at the controller); the readiness engine
/// (<c>CredentialReadinessEngine</c>) adds these rows to the requirements of every job at the client's facilities. Write only here.
/// </summary>
[ScopedLifetime]
public class ClientCredentialRequirementService(IServiceConfiguration serviceConfiguration, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IClientCredentialRequirementService
{
    public const int MaxPerScope = 30;

    public async Task<ListItemsModel<ClientCredentialRequirementModel>> List(Guid clientId)
    {
        await EnsureClient(clientId, nameof(List));
        return await Load(clientId);
    }

    public async Task<ListItemsModel<ClientCredentialRequirementModel>> Replace(Guid clientId, SetClientCredentialRequirementsModel model)
    {
        model.Validate();
        await EnsureClient(clientId, nameof(Replace));

        if (model.FacilityId != null && !await TenantContext.Facility.AsNoTracking().AnyAsync(x => x.Id == model.FacilityId && x.ClientId == clientId))
            throw new CodedUnprocessableException("facility_not_in_client", "That facility does not belong to this client.");
        if (model.Items.Count > MaxPerScope)
            throw new CodedUnprocessableException("too_many_requirements", $"A client or facility can ask for at most {MaxPerScope} document types.");
        if (model.Items.Select(x => x.CredentialTypeId).Distinct().Count() != model.Items.Count)
            throw new CodedUnprocessableException("duplicate_requirement", "Each document type can be listed once.");

        var wanted = model.Items.ToDictionary(x => x.CredentialTypeId, x => x.IsRequired);
        var facilityId = model.FacilityId;
        var existing = await TenantContext.ClientCredentialRequirement.Where(x => x.ClientId == clientId && x.FacilityId == facilityId).ToListAsync();
        var kept = existing.ToDictionary(x => x.CredentialTypeId);

        var typeIds = wanted.Keys.ToList();
        var types = await TenantContext.CredentialType.AsNoTracking().Where(x => typeIds.Contains(x.Id)).Select(x => new { x.Id, x.IsActive }).ToListAsync();
        if (types.Count != typeIds.Count)
            throw new CodedUnprocessableException("credential_type_invalid", "One of the document types does not exist.");
        if (types.Any(x => !x.IsActive && !kept.ContainsKey(x.Id)))
            throw new CodedUnprocessableException("credential_type_inactive", "A retired document type cannot be added.");

        TenantContext.ClientCredentialRequirement.RemoveRange(existing.Where(x => !wanted.ContainsKey(x.CredentialTypeId)));
        foreach (var row in existing.Where(x => wanted.ContainsKey(x.CredentialTypeId)))
            row.IsRequired = wanted[row.CredentialTypeId];
        foreach (var (typeId, isRequired) in wanted.Where(x => !kept.ContainsKey(x.Key)))
            TenantContext.ClientCredentialRequirement.Add(new TenantEntity.ClientCredentialRequirement { ClientId = clientId, FacilityId = facilityId, CredentialTypeId = typeId, IsRequired = isRequired });

        await TenantContext.SaveChangesAsync();
        TenantContext.ChangeTracker.Clear();

        await auditService.Log(AuditSubjectTypeConstants.Client, clientId, AuditActionConstants.Update, DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);
        return await Load(clientId);
    }

    private async Task EnsureClient(Guid clientId, string methodName)
    {
        if (!await TenantContext.Client.AsNoTracking().AnyAsync(x => x.Id == clientId))
            throw new EntityNotFoundException(methodName);
    }

    private async Task<ListItemsModel<ClientCredentialRequirementModel>> Load(Guid clientId)
    {
        var rows = await TenantContext.ClientCredentialRequirement.AsNoTracking()
            .Include(x => x.CredentialType)
            .Include(x => x.Facility)
            .Where(x => x.ClientId == clientId)
            .ToListAsync();
        return new ListItemsModel<ClientCredentialRequirementModel>
        {
            Items = rows
                .OrderBy(x => x.FacilityId != null)
                .ThenBy(x => x.Facility?.Name, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(x => x.IsRequired)
                .ThenBy(x => x.CredentialType?.SortOrder ?? int.MaxValue)
                .ThenBy(x => x.CredentialType?.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => new ClientCredentialRequirementModel
                {
                    CredentialTypeId = x.CredentialTypeId,
                    TypeName = x.CredentialType?.Name ?? string.Empty,
                    Category = x.CredentialType?.Category ?? CredentialCategoryConstants.Other,
                    IsRequired = x.IsRequired,
                    FacilityId = x.FacilityId,
                    FacilityName = x.Facility?.Name,
                })
                .ToList(),
        };
    }
}
