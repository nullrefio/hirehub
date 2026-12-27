using Nullref.HireHub.Services.Core.Features.UserAccount.Models;
using Nullref.HireHub.Services.Core.Features.UserAccount.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.Services.Core.Features.UserAccount.Services;

public interface IUserAccountService
{
    [QueryMethod]
    Task<ListItemsModel<UserAccountModel>> List();
    [QueryMethod]
    Task<UserAccountModel> Get(Guid id);
    [CommandMethod]
    Task<UserAccountModel> Create(CreateUserAccountModel model);
    [CommandMethod]
    Task<UserAccountModel> Update(Guid id, UpdateUserAccountModel model);

    /// <summary>The calling user's own profile + effective permissions (GET /users/me) —
    /// no [HasPermission] required, since a user must always be able to see their own
    /// roles/permissions to know what UI to show, even with zero permissions granted.</summary>
    [QueryMethod]
    Task<CurrentUserModel> GetCurrent();

    /// <summary>Lets the caller change their own first/last name and (Chunk 55a) their start page (PUT /users/me) — no
    /// [HasPermission] required, same reasoning as GetCurrent. Only those are editable here; an absent LandingPage leaves it as it was.
    /// Returns the refreshed CurrentUserModel.</summary>
    [CommandMethod]
    Task<CurrentUserModel> UpdateCurrent(UpdateCurrentUserModel model);

    /// <summary>A minimal id/name lookup (UserDirectoryEntryModel — no Email/RoleList) for
    /// resolving assignee display names on the board. Gated at the controller on
    /// ViewKanbanBoard, not ManageUsers — see UserAccountController.ListDirectory's own doc
    /// comment for why this is safe to expose more broadly than List().</summary>
    [QueryMethod]
    Task<ListItemsModel<UserDirectoryEntryModel>> ListDirectory();

    /// <summary>The union of Permissions across every Role in RoleList — what
    /// CheckPermissionFilter (RestApi/Attributes) checks a caller against.</summary>
    Task<HashSet<PermissionConstants>> GetEffectivePermissions(Guid userId);
}

/// <summary>ManageUsers-gated. Inviting/creating a user here uses the same
/// TenantUserProvisioning.CreateUser helper TenantProvisioningService uses for a tenant's very
/// first (admin) user — it mirrors a UserMapping row into the Admin DB with the same UserId,
/// per the brief. ServiceBase has no AdminContext escape hatch, so the Admin DB context this
/// service needs for that mirroring is taken as an explicit constructor dependency instead
/// (DataContextInstaller already registers AdminDataContextType as scoped).</summary>
[ScopedLifetime]
public class UserAccountService(IServiceConfiguration serviceConfiguration, AdminDataContextType adminContext)
    : ServiceBase(serviceConfiguration), IUserAccountService
{
    public async Task<ListItemsModel<UserAccountModel>> List()
        => new ListItemsModel<UserAccountModel> { Items = await TenantContext.UserAccount.AsNoTracking().OrderBy(x => x.LastName).Select(x => x.ToModel()).ToListAsync() };

    public async Task<ListItemsModel<UserDirectoryEntryModel>> ListDirectory()
        => new ListItemsModel<UserDirectoryEntryModel>
        {
            Items = await TenantContext.UserAccount.AsNoTracking()
                .OrderBy(x => x.LastName)
                .Select(x => new UserDirectoryEntryModel { UserId = x.UserId, FirstName = x.FirstName, LastName = x.LastName })
                .ToListAsync()
        };

    public async Task<UserAccountModel> Get(Guid id)
    {
        var entity = await TenantContext.UserAccount.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == id)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<UserAccountModel> Create(CreateUserAccountModel model)
    {
        var email = model.Email.Trim().ToLowerInvariant();

        var passwordError = PasswordPolicy.Validate(model.Password);
        if (passwordError != null)
            throw new UserAccountValidationException(passwordError);

        var duplicateEmail = await adminContext.UserMapping.AsNoTracking().AnyAsync(x => x.Email == email);
        if (duplicateEmail)
            throw new DuplicateUserEmailException($"An account with email '{email}' already exists.");

        var entity = TenantUserProvisioning.CreateUser(
            TenantContext, adminContext, UserContextService.TenantId,
            email, model.FirstName, model.LastName, model.Password, model.RoleList);

        await TenantContext.SaveChangesAsync();
        await adminContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<UserAccountModel> Update(Guid id, UpdateUserAccountModel model)
    {
        var entity = await TenantContext.UserAccount
            .FirstOrDefaultAsync(x => x.UserId == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.FirstName = model.FirstName;
        entity.LastName = model.LastName;
        entity.IsActive = model.IsActive;
        entity.RoleList = model.RoleList;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<CurrentUserModel> UpdateCurrent(UpdateCurrentUserModel model)
    {
        var firstName = model.FirstName?.Trim() ?? string.Empty;
        var lastName = model.LastName?.Trim() ?? string.Empty;
        if (firstName.Length == 0 || lastName.Length == 0)
            throw new UserAccountValidationException("First name and last name are required.");

        var userId = UserContextService.UserId;
        var entity = await TenantContext.UserAccount
            .FirstOrDefaultAsync(x => x.UserId == userId)
            .ThrowIfNotFoundAsync(nameof(UpdateCurrent));

        entity.FirstName = firstName;
        entity.LastName = lastName;
        if (model.LandingPage is { } landingPage)
            entity.LandingPage = landingPage;
        await TenantContext.SaveChangesAsync();

        return await GetCurrent();
    }

    public async Task<CurrentUserModel> GetCurrent()
    {
        var userId = UserContextService.UserId;
        var entity = await TenantContext.UserAccount.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId)
            .ThrowIfNotFoundAsync(nameof(GetCurrent));

        var permissions = await GetEffectivePermissions(userId);

        // The caller's own tenant slug, for the Angular app to build a public link (e.g. the
        // self-scheduling-offer builder's copyable /scheduling/{tenantSlug}/{token} link) --
        // see CurrentUserModel.TenantSlug's own doc comment for why this lives here rather than
        // on CompanyModel (GET /company is ManageCompanySettings-gated; this route is not).
        var tenantSlug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == UserContextService.TenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync() ?? string.Empty;

        var roles = entity.RoleList.Count == 0
            ? []
            : await TenantContext.Role.AsNoTracking()
                .Where(x => entity.RoleList.Contains(x.Id))
                .OrderBy(x => x.Name)
                .Select(x => new CurrentUserRoleModel { RoleId = x.Id, Name = x.Name })
                .ToListAsync();

        return new CurrentUserModel
        {
            UserId = entity.UserId,
            Email = entity.Email,
            FirstName = entity.FirstName,
            LastName = entity.LastName,
            TenantId = UserContextService.TenantId,
            TenantSlug = tenantSlug,
            RoleList = entity.RoleList,
            Roles = roles,
            Permissions = permissions.ToList(),
            LandingPage = entity.LandingPage,
        };
    }

    public async Task<HashSet<PermissionConstants>> GetEffectivePermissions(Guid userId)
        => await UserPermissionResolver.Resolve(TenantContext, userId);
}
