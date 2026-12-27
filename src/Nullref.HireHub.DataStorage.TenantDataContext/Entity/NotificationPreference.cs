using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A party's choice for one <see cref="NotificationTypeConstants"/> (MOBILE-APP-PLAN.md section 7.1). No row means the defaults: push and email on,
/// no quiet hours. Unique per (PartyId, Type) (fluent index in NotificationPreferenceConfiguration). Quiet hours are wall-clock times in the
/// time zone of the party's device; a window that ends before it starts wraps past midnight. Write only through INotificationService.
/// </summary>
public class NotificationPreference : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Covered by the unique (PartyId, Type) index declared in NotificationPreferenceConfiguration, so no separate [Indexed] here.</summary>
    [Required]
    public Guid PartyId { get; set; }

    [Required]
    public NotificationTypeConstants Type { get; set; }

    [Required]
    public bool PushEnabled { get; set; } = true;

    [Required]
    public bool EmailEnabled { get; set; } = true;

    /// <summary>Both quiet-hours columns are set or both are null.</summary>
    public TimeOnly? QuietHoursStart { get; set; }

    public TimeOnly? QuietHoursEnd { get; set; }

    public virtual Party? Party { get; set; }
}
