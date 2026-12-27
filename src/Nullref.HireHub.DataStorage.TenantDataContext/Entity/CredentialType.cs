using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One kind of document a candidate can keep in the credential wallet (MOBILE-APP-PLAN.md section 6.3): a state licence, BLS, a TB test and so on. A tenant lookup, seeded with the
/// medical defaults (ICredentialTypeService.EnsureDefaults: at provisioning, in the starter wizard and lazily for older tenants) and editable by the tenant afterwards. The three
/// Requires* flags drive the app's details form and the server's validation; <see cref="ReminderDays"/> is the expiry reminder schedule (days before the expiry date, 0 = the day it
/// expires). A type is never deleted once a credential uses it: it is deactivated (<see cref="IsActive"/>). Write only through ICredentialTypeService.
/// </summary>
public class CredentialType : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 120;
        public const int Description = 400;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Unique per tenant (case-insensitive; unique index in CredentialTypeConfiguration).</summary>
    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Description)]
    public string? Description { get; set; }

    [Required]
    public CredentialCategoryConstants Category { get; set; } = CredentialCategoryConstants.Other;

    /// <summary>The credential has an expiry date and the candidate must give it.</summary>
    [Required]
    public bool RequiresExpiry { get; set; }

    /// <summary>The credential has a licence / certificate number and the candidate must give it.</summary>
    [Required]
    public bool RequiresNumber { get; set; }

    /// <summary>The credential is issued by a state (or compact) and the candidate must give it.</summary>
    [Required]
    public bool RequiresIssuingState { get; set; }

    /// <summary>Days before the expiry date on which the candidate is reminded, largest first (default 60, 30, 14, 7, 0). A native Postgres array column like Candidate.Tags.</summary>
    [Required]
    public List<int> ReminderDays { get; set; } = [];

    /// <summary>The order the wallet's type picker lists them in.</summary>
    [Required]
    public int SortOrder { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    /// <summary>What the document proves for reports that must find it whatever the tenant calls it (Chunk 70: competency, background check). Null for most types.</summary>
    public CredentialTypeRoleConstants? Role { get; set; }
}
