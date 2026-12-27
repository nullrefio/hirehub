using System.ComponentModel.DataAnnotations;
using Nullref.Common.ModelBases;
using Nullref.EFCore.Extensions;
using Nullref.EFCore.Extensions.Attributes;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Entity;

/// <summary>
/// A machine-to-machine API token (Chunk 45): a credential another system (for example a job
/// board feeding candidates into HireHub) presents as `Authorization: Bearer hh_...` on the
/// `/api/v1/machine/*` routes. Lives in the ADMIN database, not the tenant schema, because the
/// presented token is all the caller sends - HireHub must resolve it to a tenant BEFORE any
/// tenant schema can be opened, exactly like UserMapping does for a staff JWT's email.
///
/// Only the SHA-256 hex digest of the token is stored (<see cref="TokenHash"/>); the plaintext
/// exists solely in the create response. There are deliberately no scopes/permissions: a valid,
/// unexpired token grants API access for its tenant, nothing finer. Created time is the base class's
/// CreatedTimestamp; the creator is <see cref="CreatedByName"/> (see there).
/// </summary>
public class ApiToken : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 100;
        public const int Description = 500;
        public const int TokenHash = 64;
        public const int CreatedByName = 100;
    }

    public ApiToken() { }

    public ApiToken(Guid id) : this() => Id = id.ThrowIfEmpty();

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "ApiTokenTenantId", columnIndex: 0)]
    public Guid TenantId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Description)]
    public string? Description { get; set; }

    /// <summary>SHA-256 of the full token string, lowercase hex (64 chars). Unique - validation
    /// resolves a presented token by this value alone.</summary>
    [Required]
    [MaxLength(MaxLengthValues.TokenHash)]
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>UTC instant after which the token stops working. Null = never expires (the
    /// admin explicitly chose that).</summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>UTC time of the last validation that reached the database. Best effort and
    /// written at most once per validation-cache TTL, so it is "used within roughly the last
    /// five minutes", not an exact request log.</summary>
    public DateTime? LastUsedAt { get; set; }

    /// <summary>The tenant-schema <c>IntegrationClient</c> this token acts as (Chunk 46b). Deliberately NO foreign
    /// key: the client lives in the tenant schema, this row in the Admin database. Null = a legacy Chunk 45 token,
    /// still valid but bound to no client, so the IntegrationApi answers 403 <c>token_not_bound_to_client</c> everywhere
    /// except <c>GET /ping</c>. There is no re-bind operation: replace such a token with a bound one.</summary>
    public Guid? IntegrationClientId { get; set; }

    /// <summary>Display name of the admin who created the token. Its own column because the Admin
    /// DB context has no per-caller audit stamping, so the base class's CreatedBy stays empty for
    /// rows written here. A snapshot of the name at creation, not a foreign key.</summary>
    [MaxLength(MaxLengthValues.CreatedByName)]
    public string? CreatedByName { get; set; }
}
