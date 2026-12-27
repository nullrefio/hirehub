namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A general-purpose, tenant-configurable email catalog entry (TIER0-CHUNK9-SPEC.md §0 Decision
/// 4) — NOT rejection-only. A tenant can have an interview-invite template, a welcome template,
/// several differently-worded rejection templates, etc. <see cref="OutcomeReason.DefaultEmailTemplateId"/>
/// is one optional link between the two catalogs, not a constraint that templates only exist for
/// rejections.
///
/// Every field is plain, unbounded, tenant-authored text with a fixed, validated token set —
/// Decision 5 — enforced at save time by SaveEmailTemplateModel.Validate() (Services.Core), not
/// by anything in this entity/configuration. No HTML sanitisation/rich-text editor this chunk.
/// </summary>
public class EmailTemplate : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
        public const int Subject = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [Indexed(isUnique: true)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.Subject)]
    public string Subject { get; set; } = string.Empty;

    [Required]
    [MaxLengthUnbounded]
    public string Body { get; set; } = string.Empty;
}
