using System.ComponentModel.DataAnnotations;
using Nullref.Common.ModelBases;
using Nullref.EFCore.Extensions;
using Nullref.EFCore.Extensions.Attributes;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Entity;

/// <summary>
/// The JWT-email → tenant lookup row (CONVENTIONS.md §6). Lives in the Admin DB. When a
/// UserAccount is created in a tenant's own schema (TenantDataContext), a matching UserMapping
/// row with the SAME UserId is also created here — this is what lets
/// UserFederationMiddleware (RestApi/Middleware) resolve a bearer token's Email claim to a
/// TenantId before the tenant's own TenantDataContext can be opened.
///
/// PK is intentionally named "UserId", not "Id" — the one documented exception to the base
/// entity's Id-naming convention (CONVENTIONS.md §10), because this row's identity IS the
/// user's identity (shared 1:1 with the tenant-side UserAccount.UserId), not a dependent FK.
/// </summary>
public class UserMapping : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Email = 300;
    }

    public UserMapping() { }

    public UserMapping(Guid userId) : this() => UserId = userId.ThrowIfEmpty();

    [PrimaryKeyExtended(clustered: false)]
    public Guid UserId { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "UserMappingTenantId", columnIndex: 0)]
    public Guid TenantId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Email)]
    [Indexed(name: "UserMappingEmail", columnIndex: 0, isUnique: true)]
    public string Email { get; set; } = string.Empty;
}
