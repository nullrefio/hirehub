using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.ApiToken.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.Services.Core.Features.ApiToken.Services;

public interface IApiTokenService
{
    [QueryMethod]
    Task<ListItemsModel<ApiTokenModel>> List();
    [CommandMethod]
    Task<CreatedApiTokenModel> Create(CreateApiTokenModel model);
    [CommandMethod]
    Task Delete(Guid id);
}

/// <summary>
/// Admin CRUD for the caller's tenant's machine-to-machine API tokens (ManageCompanySettings-gated
/// at the controller). Tokens live in the ADMIN database (a bare token has to be resolved to a
/// tenant before any tenant schema can be opened), which ServiceBase deliberately does not carry,
/// so the Admin DB context is an explicit constructor dependency, like UserAccountService's.
/// Every query is scoped to <c>UserContextService.TenantId</c>; a token id belonging to another
/// tenant is indistinguishable from an unknown one (not found), so ids cannot be probed.
/// The plaintext token exists only inside <see cref="Create"/> and its return value.
/// Since Chunk 46b every new token is bound to one of the tenant's integration clients (checked against the tenant
/// schema in <see cref="Create"/>); tokens created before that stay unbound and there is no re-bind operation.
/// </summary>
[ScopedLifetime]
public class ApiTokenService(IServiceConfiguration serviceConfiguration, AdminDataContextType adminContext, IApiTokenCache cache)
    : ServiceBase(serviceConfiguration), IApiTokenService
{
    /// <summary>Prefix that makes a leaked token recognizable (and scannable by secret scanners).</summary>
    public const string TokenPrefix = "hh_";

    /// <summary>Default lifetime when the admin neither picks a date nor "never expires".</summary>
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(365);

    public async Task<ListItemsModel<ApiTokenModel>> List()
    {
        var tenantId = UserContextService.TenantId;
        var entities = await adminContext.ApiToken.AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.CreatedTimestamp)
            .ToListAsync();

        // The clients live in the tenant schema; a legacy token has none.
        var clientIds = entities.Where(x => x.IntegrationClientId.HasValue).Select(x => x.IntegrationClientId!.Value).Distinct().ToList();
        var clientNames = clientIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await TenantContext.IntegrationClient.AsNoTracking()
                .Where(x => clientIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.Name);

        var now = DateTime.UtcNow;
        return new ListItemsModel<ApiTokenModel>
        {
            Items = entities.Select(x => x.ToModel(now, x.IntegrationClientId.HasValue ? clientNames.GetValueOrDefault(x.IntegrationClientId.Value) : null)).ToList()
        };
    }

    public async Task<CreatedApiTokenModel> Create(CreateApiTokenModel model)
    {
        model.Validate();

        // A token is always bound to a client of the CALLER's tenant (TenantContext is that tenant's schema, so a
        // client id of another tenant is simply unknown here).
        var clientName = await TenantContext.IntegrationClient.AsNoTracking()
            .Where(x => x.Id == model.IntegrationClientId)
            .Select(x => x.Name)
            .FirstOrDefaultAsync()
            ?? throw new RequestValidationException(nameof(CreateApiTokenModel.IntegrationClientId), "The integration client does not exist.");

        var now = DateTime.UtcNow;
        DateTime? expiresAt;
        if (model.NeverExpires)
            expiresAt = null;
        else if (model.ExpiresAt.HasValue)
            expiresAt = model.ExpiresAt.Value.ToUtcInstant();
        else
            expiresAt = now + DefaultLifetime;

        var token = TokenPrefix + OpaqueTokenGenerator.Generate();

        var entity = new DataStorage.AdminDataContext.Entity.ApiToken
        {
            TenantId = UserContextService.TenantId,
            Name = model.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            TokenHash = ApiTokenHasher.Hash(token),
            ExpiresAt = expiresAt,
            IntegrationClientId = model.IntegrationClientId,
            CreatedByName = await CreatorLabel(),
        };

        adminContext.ApiToken.Add(entity);
        await adminContext.SaveChangesAsync();

        return new CreatedApiTokenModel { Token = token, ApiToken = entity.ToModel(now, clientName) };
    }

    /// <summary>The Admin DB context has no per-caller audit stamping (unlike the tenant schema), so
    /// the creator is recorded explicitly in CreatedByName, as the admin's display name - what the token list shows
    /// - falling back to nothing rather than a bare id when the account cannot be found.</summary>
    private async Task<string?> CreatorLabel()
    {
        var userId = UserContextService.UserId;
        if (userId == Guid.Empty)
            return null;

        var user = await TenantContext.UserAccount.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.FirstName, x.LastName })
            .FirstOrDefaultAsync();
        if (user == null)
            return null;

        var label = $"{user.FirstName} {user.LastName}".Trim();
        return label.Length == 0 ? null : label[..Math.Min(label.Length, DataStorage.AdminDataContext.Entity.ApiToken.MaxLengthValues.CreatedByName)];
    }

    public async Task Delete(Guid id)
    {
        var tenantId = UserContextService.TenantId;
        var entity = await adminContext.ApiToken
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
            .ThrowIfNotFoundAsync(nameof(Delete));

        adminContext.ApiToken.Remove(entity);
        await adminContext.SaveChangesAsync();

        // Revocation takes effect at once in this process; other API instances keep their cached
        // copy until its TTL lapses (see ApiTokenCache).
        cache.Remove(entity.TokenHash);
    }
}
