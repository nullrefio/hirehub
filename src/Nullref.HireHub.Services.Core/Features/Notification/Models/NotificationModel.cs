namespace Nullref.HireHub.Services.Core.Features.Notification.Models;

/// <summary>One inbox entry. Title and body are generic by design (no candidate names, nothing clinical); <see cref="Data"/> holds what the app needs to
/// open it: <c>type</c>, <c>route</c>, <c>tenantSlug</c> and entity ids.</summary>
public class NotificationModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public NotificationTypeConstants Type { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string Body { get; set; } = string.Empty;

    [Required]
    public Dictionary<string, string?> Data { get; set; } = [];

    [Required]
    public DateTime CreatedAt { get; set; }

    /// <summary>Null while unread.</summary>
    public DateTime? ReadAt { get; set; }
}

/// <summary>One page of the inbox, newest first, plus the unread total (for the badge).</summary>
public class NotificationInboxModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<NotificationModel> Items { get; set; } = [];

    /// <summary>The 1-based page returned.</summary>
    [Required]
    public int Page { get; set; }

    [Required]
    public int PageSize { get; set; }

    [Required]
    public bool HasMore { get; set; }

    /// <summary>Unread notifications of the caller in total, not only on this page.</summary>
    [Required]
    public int UnreadCount { get; set; }
}

/// <summary>The caller's choice for one notification type. A type the caller never changed is returned with the defaults (push and email on, no quiet hours).</summary>
public class NotificationPreferenceModel : AbstractValidatableModel, IModel
{
    [Required]
    public NotificationTypeConstants Type { get; set; }

    [Required]
    public bool PushEnabled { get; set; } = true;

    [Required]
    public bool EmailEnabled { get; set; } = true;

    /// <summary>Quiet hours in the time zone of the caller's device; both set or both null. A window that ends before it starts wraps past midnight.</summary>
    public TimeOnly? QuietHoursStart { get; set; }

    public TimeOnly? QuietHoursEnd { get; set; }
}

/// <summary>PUT notification-preferences: the types to change; types left out keep their current choice.</summary>
public class UpdateNotificationPreferencesModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<NotificationPreferenceModel> Preferences { get; set; } = [];
}
