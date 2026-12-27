using System.ComponentModel.DataAnnotations;
using Nullref.Common.ModelBases;
using Nullref.EFCore.Extensions;
using Nullref.EFCore.Extensions.Attributes;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Entity;

/// <summary>
/// A HireHub tenant (customer organization). Lives in the Admin DB. Its business/display data
/// lives in the tenant's own schema as a single Company row (TenantDataContext) — this row is
/// just the cross-tenant registry entry + provisioning state. No Azure AD integration mapping
/// fields — HireHub has no external IdP, see CONVENTIONS.md §5/§7 and root src/AGENTS.md.
/// </summary>
public class Tenant : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 100;
        public const int CreationErrorReason = 2000;
        public const int Slug = 80;
    }

    public Tenant() { }

    public Tenant(Guid id) : this() => Id = id.ThrowIfEmpty();

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [Indexed(name: "TenantName", columnIndex: 0, isUnique: true)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Public, URL-safe tenant identifier (TIER0-CHUNK6-SPEC.md §0 Decision 2) — how a
    /// request with no JWT (a career-site visitor) identifies which tenant it wants, via
    /// PublicTenantResolutionMiddleware. Lowercase ASCII letters/digits/hyphens only, generated
    /// server-side from CompanyName at TenantProvisioningService.CreateTenant time (see
    /// SlugGenerator), never client-supplied. No rename endpoint exists — permanent for now,
    /// see this property's own spec decision for why.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Slug)]
    [Indexed(name: "TenantSlug", columnIndex: 0, isUnique: true)]
    public string Slug { get; set; } = string.Empty;

    /// <summary>Set once the tenant's PostgreSQL schema has been created and its TenantDataContext
    /// migrations + default seed data (Permission catalog, default Roles) have been applied by
    /// TenantProvisioningService / DataStorage.Migrations.</summary>
    [Required]
    public bool IsCreated { get; set; }

    [Required]
    public bool HasCreationError { get; set; }

    [MaxLength(MaxLengthValues.CreationErrorReason)]
    public string? CreationErrorReason { get; set; }
}
