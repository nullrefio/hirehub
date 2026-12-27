using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One in-app notification of a mobile user (MOBILE-APP-PLAN.md sections 5.4, 6.5, 7.1) and, at the same time, the push outbox: the
/// push dispatcher takes the rows whose <see cref="PushStatus"/> is Pending. The owner is a <see cref="Party"/> (a recruiter's
/// StaffUserId or a candidate's email). <see cref="Title"/> and <see cref="Body"/> are generic, shown on a lock screen, and never carry a
/// candidate's name or anything clinical; the identifiers the app needs (route, ticket id, tenant slug) are in <see cref="DataJson"/>.
/// Rows are written only through INotificationPublisher and read or marked read only through INotificationService.
/// </summary>
public class Notification : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Title = 120;
        public const int Body = 400;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The recipient. Leading column of the "my inbox, newest first" composite index.</summary>
    [Required]
    [Indexed(name: "NotificationPartyIdCreatedAt", columnIndex: 0)]
    public Guid PartyId { get; set; }

    [Required]
    public NotificationTypeConstants Type { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Title)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.Body)]
    public string Body { get; set; } = string.Empty;

    /// <summary>What the app needs to open the thing: <c>type</c>, <c>route</c>, <c>tenantSlug</c> and the entity ids, a jsonb object of strings.
    /// Mapped with PropertyJsonNeverNull (CONVENTIONS.md A12). No personal data.</summary>
    [Required]
    public Dictionary<string, string?> DataJson { get; set; } = [];

    [Required]
    [Indexed(name: "NotificationPartyIdCreatedAt", columnIndex: 1)]
    public DateTime CreatedAt { get; set; }

    /// <summary>Null while unread.</summary>
    public DateTime? ReadAt { get; set; }

    /// <summary>The push outbox state. Skipped is written at publish time when the party switched push off for the type.</summary>
    [Required]
    public NotificationPushStatusConstants PushStatus { get; set; } = NotificationPushStatusConstants.Pending;

    [Required]
    public int PushAttempts { get; set; }

    public DateTime? PushedAt { get; set; }

    public virtual Party? Party { get; set; }
}
