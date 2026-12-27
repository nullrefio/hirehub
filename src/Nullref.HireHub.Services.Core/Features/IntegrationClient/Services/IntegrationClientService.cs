using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Models;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

public interface IIntegrationClientService
{
    [QueryMethod]
    Task<ListItemsModel<IntegrationClientModel>> List();
    [CommandMethod]
    Task<IntegrationClientModel> Create(CreateIntegrationClientModel model);
    [CommandMethod]
    Task<IntegrationClientModel> Update(Guid id, UpdateIntegrationClientModel model);
    /// <summary>Idempotent: deactivating an inactive client is a no-op that still returns the model.</summary>
    [CommandMethod]
    Task<IntegrationClientModel> Deactivate(Guid id);
    /// <summary>Idempotent: activating an active client is a no-op that still returns the model.</summary>
    [CommandMethod]
    Task<IntegrationClientModel> Activate(Guid id);
}

/// <summary>
/// Staff admin CRUD for the caller's tenant's integration clients (ManageCompanySettings-gated at the
/// controller, like the API tokens they own). The clients live in the TENANT schema and the tokens bound to
/// them in the ADMIN database, so the Admin DB context is an explicit constructor dependency exactly like
/// ApiTokenService's: it supplies each client's tokens and "last seen".
///
/// Rules: the slug is unique per tenant and IMMUTABLE after creation (there is no slug on the update
/// model), so a board can key off it; a duplicate slug is a 409 <c>slug_taken</c>. The default pipeline must
/// exist and the default recruiter must be an existing, active user account, so that a job a client pushes
/// can never fail on either later (JobService.SetRecruiter itself checks nothing). Every query is scoped to
/// the caller's tenant through TenantContext (a client id of another tenant is simply not found) and every
/// Admin-DB read is additionally filtered by <c>UserContextService.TenantId</c>. Update, Deactivate and
/// Activate evict the client from <see cref="IIntegrationClientCache"/>, so the kill switch is instant in this
/// process (other IntegrationApi instances lag by up to the cache's one-minute TTL).
/// </summary>
[ScopedLifetime]
public class IntegrationClientService(IServiceConfiguration serviceConfiguration, AdminDataContextType adminContext, IIntegrationClientCache cache)
    : ServiceBase(serviceConfiguration), IIntegrationClientService
{
    public async Task<ListItemsModel<IntegrationClientModel>> List()
    {
        var entities = await TenantContext.IntegrationClient.AsNoTracking()
            .OrderBy(x => x.Name)
            .ToListAsync();

        return new ListItemsModel<IntegrationClientModel> { Items = await ToModels(entities) };
    }

    public async Task<IntegrationClientModel> Create(CreateIntegrationClientModel model)
    {
        model.Validate();

        var slug = model.Slug.Trim();
        if (await SlugExists(slug))
            throw SlugTaken(slug);

        await ValidateDefaults(model.DefaultPipelineId, model.DefaultRecruiterUserId, currentPipelineId: null, currentRecruiterUserId: null);
        await ValidateUserRoles(model.UserRoleMapping, model.DefaultUserRoleId);

        var entity = new TenantDataContext.Entity.IntegrationClient
        {
            Name = model.Name.Trim(),
            Slug = slug,
            SourceLabel = model.SourceLabel.Trim(),
            IsActive = true,
            DefaultPipelineId = model.DefaultPipelineId,
            DefaultRecruiterUserId = model.DefaultRecruiterUserId,
            Description = model.Description.TrimToNull(),
            CanReadPostings = model.CanReadPostings,
            CanManageUsers = model.CanManageUsers ?? false,
            SendUserInvites = model.SendUserInvites ?? true,
            LinkExistingUsers = model.LinkExistingUsers ?? false,
            DefaultUserRoleId = model.DefaultUserRoleId,
            UserRoleMapping = ToMapping(model.UserRoleMapping),
        };

        TenantContext.IntegrationClient.Add(entity);
        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Lost a race with a concurrent create of the same slug: the unique index rejected it.
            TenantContext.ChangeTracker.Clear();
            if (await SlugExists(slug))
                throw SlugTaken(slug);
            throw;
        }

        return await ToModel(entity);
    }

    public async Task<IntegrationClientModel> Update(Guid id, UpdateIntegrationClientModel model)
    {
        model.Validate();

        var entity = await TenantContext.IntegrationClient
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        await ValidateDefaults(model.DefaultPipelineId, model.DefaultRecruiterUserId, entity.DefaultPipelineId, entity.DefaultRecruiterUserId);

        // The user settings (M20) are only changed when sent, so a caller that predates them cannot reset them by saving the rest.
        var newDefaultRole = model.ClearDefaultUserRole ? null : model.DefaultUserRoleId ?? entity.DefaultUserRoleId;
        var newMapping = model.UserRoleMapping != null ? ToMapping(model.UserRoleMapping) : entity.UserRoleMapping;
        await ValidateUserRoles(model.UserRoleMapping, model.ClearDefaultUserRole ? null : model.DefaultUserRoleId);

        entity.Name = model.Name.Trim();
        entity.SourceLabel = model.SourceLabel.Trim();
        entity.DefaultPipelineId = model.DefaultPipelineId;
        entity.DefaultRecruiterUserId = model.DefaultRecruiterUserId;
        entity.Description = model.Description.TrimToNull();
        entity.CanReadPostings = model.CanReadPostings;
        if (model.CanManageUsers.HasValue)
            entity.CanManageUsers = model.CanManageUsers.Value;
        if (model.SendUserInvites.HasValue)
            entity.SendUserInvites = model.SendUserInvites.Value;
        if (model.LinkExistingUsers.HasValue)
            entity.LinkExistingUsers = model.LinkExistingUsers.Value;
        entity.DefaultUserRoleId = newDefaultRole;
        entity.UserRoleMapping = newMapping;

        await TenantContext.SaveChangesAsync();
        Evict(entity.Id);

        return await ToModel(entity);
    }

    public Task<IntegrationClientModel> Deactivate(Guid id) => SetActive(id, false, nameof(Deactivate));

    public Task<IntegrationClientModel> Activate(Guid id) => SetActive(id, true, nameof(Activate));

    private async Task<IntegrationClientModel> SetActive(Guid id, bool isActive, string operation)
    {
        var entity = await TenantContext.IntegrationClient
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(operation);

        if (entity.IsActive != isActive)
        {
            entity.IsActive = isActive;
            await TenantContext.SaveChangesAsync();
        }

        // Evict even on a no-op: harmless, and it repairs a stale entry another instance's write left.
        Evict(entity.Id);

        return await ToModel(entity);
    }

    private void Evict(Guid clientId) => cache.Remove(UserContextService.TenantId, clientId);

    private Task<bool> SlugExists(string slug)
        => TenantContext.IntegrationClient.AsNoTracking().AnyAsync(x => x.Slug == slug);

    private static ConflictException SlugTaken(string slug)
        => new("slug_taken", $"An integration client with the slug '{slug}' already exists.");

    /// <summary>The default pipeline must exist; the default recruiter must be an existing, active
    /// account. A value that is unchanged from what is already stored is not re-checked, so renaming a client
    /// is never blocked by a recruiter who was deactivated since it was set.</summary>
    private async Task ValidateDefaults(Guid? pipelineId, Guid? recruiterUserId, Guid? currentPipelineId, Guid? currentRecruiterUserId)
    {
        if (pipelineId.HasValue && pipelineId != currentPipelineId
            && !await TenantContext.Pipeline.AsNoTracking().AnyAsync(x => x.Id == pipelineId.Value))
            throw new RequestValidationException(nameof(CreateIntegrationClientModel.DefaultPipelineId), "The default pipeline does not exist.");

        if (recruiterUserId.HasValue && recruiterUserId != currentRecruiterUserId
            && !await TenantContext.UserAccount.AsNoTracking().AnyAsync(x => x.UserId == recruiterUserId.Value && x.IsActive))
            throw new RequestValidationException(nameof(CreateIntegrationClientModel.DefaultRecruiterUserId), "The default recruiter must be an existing, active user account.");
    }

    private static List<TenantDataContext.Entity.IntegrationClientUserRole> ToMapping(List<IntegrationClientUserRoleModel>? entries)
        => (entries ?? []).Select(x => new TenantDataContext.Entity.IntegrationClientUserRole { ExternalRole = x.ExternalRole.Trim(), RoleId = x.RoleId }).ToList();

    /// <summary>The roles a client may be given (M20): they must exist and must not carry an administrative permission
    /// (<see cref="Nullref.HireHub.Services.Core.Features.Integration.Utilities.IntegrationUserRoleRules.PrivilegedPermissions"/>). Checked again whenever a user is pushed, because a role's permissions can change later.</summary>
    private async Task ValidateUserRoles(List<IntegrationClientUserRoleModel>? mapping, Guid? defaultRoleId)
    {
        var ids = (mapping ?? []).Select(x => x.RoleId).Concat(defaultRoleId.HasValue ? [defaultRoleId.Value] : []).Distinct().ToList();
        if (ids.Count == 0)
            return;

        var roles = await TenantContext.Role.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync();
        if (roles.Count != ids.Count)
            throw new RequestValidationException(nameof(UpdateIntegrationClientModel.UserRoleMapping), "A mapped role does not exist.");

        var privileged = roles.Where(Nullref.HireHub.Services.Core.Features.Integration.Utilities.IntegrationUserRoleRules.IsPrivileged).Select(x => x.Name).ToList();
        if (privileged.Count > 0)
        {
            throw new CodedUnprocessableException("role_not_allowed_for_integration",
                $"The role(s) {string.Join(", ", privileged.Select(x => $"'{x}'"))} carry administrative permissions and cannot be given to users created by an integration. Choose or create a role without them.");
        }
    }

    private async Task<IntegrationClientModel> ToModel(TenantDataContext.Entity.IntegrationClient entity)
        => (await ToModels([entity])).Single();

    /// <summary>Resolves pipeline and recruiter names from the tenant DB and the tokens from the Admin DB
    /// in one query each, however many clients there are.</summary>
    private async Task<List<IntegrationClientModel>> ToModels(IReadOnlyCollection<TenantDataContext.Entity.IntegrationClient> entities)
    {
        if (entities.Count == 0)
            return [];

        var pipelineIds = entities.Where(x => x.DefaultPipelineId.HasValue).Select(x => x.DefaultPipelineId!.Value).Distinct().ToList();
        var pipelineNames = pipelineIds.Count == 0
            ? []
            : await TenantContext.Pipeline.AsNoTracking()
                .Where(x => pipelineIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.Name);

        var recruiterIds = entities.Where(x => x.DefaultRecruiterUserId.HasValue).Select(x => x.DefaultRecruiterUserId!.Value).Distinct().ToList();
        var recruiterNames = recruiterIds.Count == 0
            ? []
            : (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => recruiterIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        var roleIds = entities.SelectMany(x => x.UserRoleMapping.Select(m => m.RoleId)).Concat(entities.Where(x => x.DefaultUserRoleId.HasValue).Select(x => x.DefaultUserRoleId!.Value)).Distinct().ToList();
        var roleNames = roleIds.Count == 0
            ? []
            : await TenantContext.Role.AsNoTracking().Where(x => roleIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);

        // Tokens live in the Admin DB, which has no relation to the tenant schema: filter by tenant AND client id.
        var tenantId = UserContextService.TenantId;
        var clientIds = entities.Select(x => x.Id).ToList();
        var tokens = (await adminContext.ApiToken.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.IntegrationClientId != null && clientIds.Contains(x.IntegrationClientId.Value))
                .ToListAsync())
            .ToLookup(x => x.IntegrationClientId!.Value);

        var now = DateTime.UtcNow;
        return entities.Select(x => x.ToModel(
                x.DefaultPipelineId.HasValue ? pipelineNames.GetValueOrDefault(x.DefaultPipelineId.Value) : null,
                x.DefaultRecruiterUserId.HasValue ? recruiterNames.GetValueOrDefault(x.DefaultRecruiterUserId.Value) : null,
                tokens[x.Id].ToList(),
                roleNames,
                now))
            .ToList();
    }
}
