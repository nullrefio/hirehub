using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Client.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Client.Services;

public interface IClientService
{
    /// <summary>Clients by name, paged (<c>Search</c> matches the name). Retired ones only with <c>IncludeInactive</c>. Open-job and placement counts are limited to jobs the caller may see.</summary>
    [QueryMethod]
    Task<PaginatedResponseModel<ClientModel>> List(ClientListQueryModel query);

    /// <summary>One client with its counts. 404 for an unknown id.</summary>
    [QueryMethod]
    Task<ClientModel> Get(Guid id);

    /// <summary>Creates a client. 409 <c>client_name_taken</c> when another client already has the name (case-insensitive). Audited.</summary>
    [CommandMethod]
    Task<ClientModel> Create(SaveClientModel model);

    /// <summary>Edits a client (switch <c>IsActive</c> off to retire it; clients are never deleted). Audited.</summary>
    [CommandMethod]
    Task<ClientModel> Update(Guid id, SaveClientModel model);

    /// <summary>The facilities of one client, or of every client when <paramref name="clientId"/> is null (the picker). Retired facilities, and facilities of retired clients, only with <paramref name="includeInactive"/>. By client, then facility name.</summary>
    [QueryMethod]
    Task<ListItemsModel<FacilityModel>> ListFacilities(Guid? clientId, bool includeInactive);

    /// <summary>Adds a facility to a client. 404 for an unknown client, 409 <c>facility_name_taken</c> for a second facility of that name in the client. Audited.</summary>
    [CommandMethod]
    Task<FacilityModel> CreateFacility(Guid clientId, SaveFacilityModel model);

    /// <summary>Edits a facility (switch <c>IsActive</c> off to retire it). Renaming it does not rewrite the text copy on jobs and assignments that already point at it. Audited.</summary>
    [CommandMethod]
    Task<FacilityModel> UpdateFacility(Guid clientId, Guid facilityId, SaveFacilityModel model);

    /// <summary>The business contacts of one client, primary first, then by name. Retired ones only with <paramref name="includeInactive"/>.</summary>
    [QueryMethod]
    Task<ListItemsModel<ClientContactModel>> ListContacts(Guid clientId, bool includeInactive);

    /// <summary>Adds a contact. 404 for an unknown client, 422 <c>facility_not_in_client</c> for a facility of another client. Audited.</summary>
    [CommandMethod]
    Task<ClientContactModel> CreateContact(Guid clientId, SaveClientContactModel model);

    /// <summary>Edits a contact (switch <c>IsActive</c> off when they leave). Audited.</summary>
    [CommandMethod]
    Task<ClientContactModel> UpdateContact(Guid clientId, Guid contactId, SaveClientContactModel model);
}

/// <summary>
/// Clients, their facilities and their business contacts (Chunk 57a, AGENCY-WORKFLOW-PLAN.md). Write only here (and through <see cref="IFacilityResolver"/>, which auto-creates a client and facility for a
/// bare facility name from the Integration API). Reading needs only a signed-in staff user; writing is ManageClients at the controller. Nothing is ever deleted: a client, facility or contact is retired with
/// <c>IsActive</c>. Names are compared case-insensitively in the query so the rule holds on any database. Contacts are business contacts and never touch candidate data.
/// </summary>
[ScopedLifetime]
public class ClientService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IClientService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    public async Task<PaginatedResponseModel<ClientModel>> List(ClientListQueryModel query)
    {
        query.Validate();

        var pageSize = query.PageSize < 1 ? 10 : Math.Min(query.PageSize, 200);
        var pageNumber = Math.Max(query.PageNumber, 1);
        var search = query.Search?.Trim().ToLower();

        var source = TenantContext.Client.AsNoTracking()
            .Where(x => query.IncludeInactive || x.IsActive);
        if (!string.IsNullOrEmpty(search))
            source = source.Where(x => x.Name.ToLower().Contains(search));

        var total = await source.CountAsync();
        var rows = await source.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync();

        return new PaginatedResponseModel<ClientModel>
        {
            Items = await ToModels(rows),
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = total,
            Search = query.Search,
        };
    }

    public async Task<ClientModel> Get(Guid id)
    {
        var entity = await TenantContext.Client.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        entity.ThrowIfNotFound(nameof(Get));
        return (await ToModels([entity!])).Single();
    }

    public async Task<ClientModel> Create(SaveClientModel model)
    {
        model.Validate();
        var name = model.Name.Trim();
        await ThrowIfClientNameTaken(name, null);

        var entity = new TenantEntity.Client();
        Apply(entity, model, name);
        TenantContext.Client.Add(entity);
        await TenantContext.SaveChangesAsync();

        await Audit(AuditSubjectTypeConstants.Client, entity.Id, AuditActionConstants.Create);
        return (await ToModels([entity])).Single();
    }

    public async Task<ClientModel> Update(Guid id, SaveClientModel model)
    {
        model.Validate();
        var entity = await TenantContext.Client.FirstOrDefaultAsync(x => x.Id == id);
        entity.ThrowIfNotFound(nameof(Update));

        var name = model.Name.Trim();
        await ThrowIfClientNameTaken(name, id);
        Apply(entity!, model, name);
        await TenantContext.SaveChangesAsync();

        await Audit(AuditSubjectTypeConstants.Client, id, AuditActionConstants.Update);
        return (await ToModels([entity!])).Single();
    }

    public async Task<ListItemsModel<FacilityModel>> ListFacilities(Guid? clientId, bool includeInactive)
    {
        if (clientId.HasValue)
            await RequireClient(clientId.Value, nameof(ListFacilities));

        var rows = await TenantContext.Facility.AsNoTracking()
            .Include(x => x.Client)
            .Where(x => (clientId == null || x.ClientId == clientId) && (includeInactive || (x.IsActive && x.Client!.IsActive)))
            .OrderBy(x => x.Client!.Name).ThenBy(x => x.Name)
            .ToListAsync();
        return new ListItemsModel<FacilityModel> { Items = rows.Select(ToModel).ToList() };
    }

    public async Task<FacilityModel> CreateFacility(Guid clientId, SaveFacilityModel model)
    {
        model.Validate();
        var client = await RequireClient(clientId, nameof(CreateFacility));
        var name = model.Name.Trim();
        await ThrowIfFacilityNameTaken(clientId, name, null);

        var entity = new TenantEntity.Facility { ClientId = clientId, Client = client };
        Apply(entity, model, name);
        TenantContext.Facility.Add(entity);
        await TenantContext.SaveChangesAsync();

        await Audit(AuditSubjectTypeConstants.Facility, entity.Id, AuditActionConstants.Create);
        return ToModel(entity);
    }

    public async Task<FacilityModel> UpdateFacility(Guid clientId, Guid facilityId, SaveFacilityModel model)
    {
        model.Validate();
        var entity = await TenantContext.Facility.Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == facilityId && x.ClientId == clientId);
        entity.ThrowIfNotFound(nameof(UpdateFacility));

        var name = model.Name.Trim();
        await ThrowIfFacilityNameTaken(clientId, name, facilityId);
        Apply(entity!, model, name);
        await TenantContext.SaveChangesAsync();

        await Audit(AuditSubjectTypeConstants.Facility, facilityId, AuditActionConstants.Update);
        return ToModel(entity!);
    }

    public async Task<ListItemsModel<ClientContactModel>> ListContacts(Guid clientId, bool includeInactive)
    {
        await RequireClient(clientId, nameof(ListContacts));
        var rows = await TenantContext.ClientContact.AsNoTracking()
            .Include(x => x.Facility)
            .Where(x => x.ClientId == clientId && (includeInactive || x.IsActive))
            .OrderByDescending(x => x.IsPrimary).ThenBy(x => x.LastName).ThenBy(x => x.FirstName)
            .ToListAsync();
        return new ListItemsModel<ClientContactModel> { Items = rows.Select(ToModel).ToList() };
    }

    public async Task<ClientContactModel> CreateContact(Guid clientId, SaveClientContactModel model)
    {
        model.Validate();
        await RequireClient(clientId, nameof(CreateContact));
        var facility = await RequireFacilityInClient(clientId, model.FacilityId);

        var entity = new TenantEntity.ClientContact { ClientId = clientId };
        Apply(entity, model, facility);
        TenantContext.ClientContact.Add(entity);
        await DemoteOtherPrimaries(entity);
        await TenantContext.SaveChangesAsync();

        await Audit(AuditSubjectTypeConstants.ClientContact, entity.Id, AuditActionConstants.Create);
        return ToModel(entity);
    }

    public async Task<ClientContactModel> UpdateContact(Guid clientId, Guid contactId, SaveClientContactModel model)
    {
        model.Validate();
        var entity = await TenantContext.ClientContact.FirstOrDefaultAsync(x => x.Id == contactId && x.ClientId == clientId);
        entity.ThrowIfNotFound(nameof(UpdateContact));
        var facility = await RequireFacilityInClient(clientId, model.FacilityId);

        Apply(entity!, model, facility);
        await DemoteOtherPrimaries(entity!);
        await TenantContext.SaveChangesAsync();

        await Audit(AuditSubjectTypeConstants.ClientContact, contactId, AuditActionConstants.Update);
        return ToModel(entity!);
    }

    private Task Audit(AuditSubjectTypeConstants subject, Guid id, AuditActionConstants action)
        => auditService.Log(subject, id, action, DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);

    private async Task<TenantEntity.Client> RequireClient(Guid clientId, string operation)
    {
        var client = await TenantContext.Client.FirstOrDefaultAsync(x => x.Id == clientId);
        client.ThrowIfNotFound(operation);
        return client!;
    }

    private async Task<TenantEntity.Facility?> RequireFacilityInClient(Guid clientId, Guid? facilityId)
    {
        if (facilityId == null)
            return null;

        return await TenantContext.Facility.FirstOrDefaultAsync(x => x.Id == facilityId && x.ClientId == clientId)
            ?? throw new CodedUnprocessableException("facility_not_in_client", "That facility does not belong to this client.");
    }

    private async Task ThrowIfClientNameTaken(string name, Guid? exceptId)
    {
        var lower = name.ToLower();
        if (await TenantContext.Client.AsNoTracking().AnyAsync(x => x.Id != exceptId && x.Name.ToLower() == lower))
            throw new ConflictException("client_name_taken", $"There is already a client called {name}.");
    }

    private async Task ThrowIfFacilityNameTaken(Guid clientId, string name, Guid? exceptId)
    {
        var lower = name.ToLower();
        if (await TenantContext.Facility.AsNoTracking().AnyAsync(x => x.ClientId == clientId && x.Id != exceptId && x.Name.ToLower() == lower))
            throw new ConflictException("facility_name_taken", $"This client already has a facility called {name}.");
    }

    /// <summary>One primary contact per scope: the client as a whole (no facility) or one facility. Saving a primary demotes the others of the same scope, in the same save.</summary>
    private async Task DemoteOtherPrimaries(TenantEntity.ClientContact saved)
    {
        if (!saved.IsPrimary)
            return;

        var others = await TenantContext.ClientContact
            .Where(x => x.ClientId == saved.ClientId && x.FacilityId == saved.FacilityId && x.IsPrimary && x.Id != saved.Id)
            .ToListAsync();
        foreach (var other in others)
            other.IsPrimary = false;
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static void Apply(TenantEntity.Client entity, SaveClientModel model, string name)
    {
        entity.Name = name;
        entity.Kind = model.Kind;
        entity.Website = Clean(model.Website);
        entity.Phone = Clean(model.Phone);
        entity.Notes = Clean(model.Notes);
        entity.IsActive = model.IsActive;
        entity.ExternalId = Clean(model.ExternalId);
    }

    private static void Apply(TenantEntity.Facility entity, SaveFacilityModel model, string name)
    {
        entity.Name = name;
        entity.AddressLine1 = Clean(model.AddressLine1);
        entity.City = Clean(model.City);
        entity.State = Clean(model.State)?.ToUpperInvariant();
        entity.PostalCode = Clean(model.PostalCode);
        // Chunk 68a: the point is derived on every write of the ZIP (also when unchanged, so a newer resource corrects old rows); an unknown or missing ZIP clears it.
        var point = ZipCentroids.Shared.Find(entity.PostalCode);
        entity.Latitude = point?.Latitude;
        entity.Longitude = point?.Longitude;
        entity.Phone = Clean(model.Phone);
        entity.IsActive = model.IsActive;
        entity.ExternalId = Clean(model.ExternalId);
    }

    private static void Apply(TenantEntity.ClientContact entity, SaveClientContactModel model, TenantEntity.Facility? facility)
    {
        entity.FacilityId = facility?.Id;
        entity.Facility = facility;
        entity.FirstName = model.FirstName.Trim();
        entity.LastName = model.LastName.Trim();
        entity.Title = Clean(model.Title);
        entity.Email = Clean(model.Email);
        entity.Phone = Clean(model.Phone);
        entity.Role = model.Role;
        entity.IsPrimary = model.IsPrimary;
        // The retirement time anchors the retention sweep: stamp it on the switch to inactive, clear it on reactivation, leave it alone while the state does not change.
        if (entity.IsActive && !model.IsActive) entity.RetiredAt = DateTime.UtcNow;
        else if (model.IsActive) entity.RetiredAt = null;
        entity.IsActive = model.IsActive;
        entity.Notes = Clean(model.Notes);
    }

    private static FacilityModel ToModel(TenantEntity.Facility x) => new()
    {
        Id = x.Id,
        ClientId = x.ClientId,
        ClientName = x.Client?.Name ?? string.Empty,
        ClientIsActive = x.Client?.IsActive ?? true,
        Name = x.Name,
        AddressLine1 = x.AddressLine1,
        City = x.City,
        State = x.State,
        PostalCode = x.PostalCode,
        HasPoint = GeoPoints.ForFacility(x.Latitude, x.Longitude, x.PostalCode, ZipCentroids.Shared) != null,
        Phone = x.Phone,
        IsActive = x.IsActive,
        ExternalId = x.ExternalId,
        CreatedAt = x.CreatedTimestamp,
        UpdatedAt = x.ModifiedTimestamp,
    };

    private static ClientContactModel ToModel(TenantEntity.ClientContact x) => new()
    {
        Id = x.Id,
        ClientId = x.ClientId,
        FacilityId = x.FacilityId,
        FacilityName = x.Facility?.Name,
        FirstName = x.FirstName,
        LastName = x.LastName,
        Title = x.Title,
        Email = x.Email,
        Phone = x.Phone,
        Role = x.Role,
        IsPrimary = x.IsPrimary,
        IsActive = x.IsActive,
        Notes = x.Notes,
    };

    /// <summary>Entities to wire models with their three counts. A fixed number of queries however many clients: active facilities per client, open jobs the caller may see, and running placements on tickets the caller may see.</summary>
    private async Task<List<ClientModel>> ToModels(List<TenantEntity.Client> entities)
    {
        if (entities.Count == 0)
            return [];

        var clientIds = entities.Select(x => x.Id).ToList();
        var today = Today();
        var userId = UserContextService.UserId;

        var facilityCounts = (await TenantContext.Facility.AsNoTracking()
                .Where(x => clientIds.Contains(x.ClientId) && x.IsActive)
                .GroupBy(x => x.ClientId)
                .Select(g => new { ClientId = g.Key, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => x.ClientId, x => x.Count);

        var canViewConfidential = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs);
        var grantedJobIds = canViewConfidential ? null : await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
        var openJobCounts = (await TenantContext.Job.AsNoTracking()
                .Where(x => x.IsOpen && x.FacilityId != null && clientIds.Contains(x.ClientFacility!.ClientId))
                .Select(x => new { x.Id, ClientId = x.ClientFacility!.ClientId, x.IsConfidential })
                .ToListAsync())
            .Where(x => !x.IsConfidential || canViewConfidential || grantedJobIds!.Contains(x.Id))
            .GroupBy(x => x.ClientId)
            .ToDictionary(g => g.Key, g => g.Count());

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var visibleTicketIds = visibility.Apply(TenantContext.Ticket.AsNoTracking()).Select(x => x.Id);
        var placementCounts = (await TenantContext.Assignment.AsNoTracking()
                .Where(x => x.FacilityId != null && clientIds.Contains(x.ClientFacility!.ClientId)
                    && x.Status == null && x.StartDate <= today && x.EndDate >= today
                    && visibleTicketIds.Contains(x.TicketId))
                .GroupBy(x => x.ClientFacility!.ClientId)
                .Select(g => new { ClientId = g.Key, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => x.ClientId, x => x.Count);

        return entities.Select(x => new ClientModel
        {
            Id = x.Id,
            Name = x.Name,
            Kind = x.Kind,
            Website = x.Website,
            Phone = x.Phone,
            Notes = x.Notes,
            IsActive = x.IsActive,
            ExternalId = x.ExternalId,
            FacilityCount = facilityCounts.GetValueOrDefault(x.Id),
            OpenJobCount = openJobCounts.GetValueOrDefault(x.Id),
            ActivePlacementCount = placementCounts.GetValueOrDefault(x.Id),
            CreatedAt = x.CreatedTimestamp,
            UpdatedAt = x.ModifiedTimestamp,
        }).ToList();
    }
}
