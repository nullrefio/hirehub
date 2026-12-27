using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One Slack or Microsoft Teams channel that HireHub posts notifications to (Chunk 50b), through an incoming webhook.
/// The webhook URL is a secret (anyone holding it can post to the channel): <see cref="WebhookUrlProtected"/> holds it
/// encrypted, only the delivery code decrypts it, and the API only ever shows <see cref="WebhookUrlHint"/> (the last six
/// characters). <see cref="Events"/> lists what the channel subscribes to; <see cref="IncludeCandidateNames"/> decides whether
/// posts name the candidate. Compensation, scorecard content, notes and self-identification data are never posted.
/// <see cref="LastDeliveredAt"/> / <see cref="LastError"/> are the outcome of the latest delivery: a success clears the error.
/// Write only through IChatChannelService / IChatDeliveryService.
/// </summary>
public class ChatChannel : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 100;
        public const int WebhookUrlProtected = 4000;
        public const int WebhookUrlHint = 6;
        public const int LastError = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ChatProviderConstants Provider { get; set; }

    /// <summary>The webhook URL (at most 2000 characters), encrypted by ISecretProtector (base64 text, so 4000 is ample). Never returned by the API, never logged.</summary>
    [Required]
    [MaxLength(MaxLengthValues.WebhookUrlProtected)]
    public string WebhookUrlProtected { get; set; } = string.Empty;

    /// <summary>The last six characters of the URL, the only part the API shows back.</summary>
    [Required]
    [MaxLength(MaxLengthValues.WebhookUrlHint)]
    public string WebhookUrlHint { get; set; } = string.Empty;

    /// <summary>The events this channel subscribes to (integer array, like Role.Permissions). May be empty: such a channel only
    /// receives what an automation rule posts to it.</summary>
    [Required]
    public List<ChatEventKindConstants> Events { get; set; } = [];

    [Required]
    public bool IncludeCandidateNames { get; set; } = true;

    [Required]
    public bool IsActive { get; set; } = true;

    public DateTime? LastDeliveredAt { get; set; }

    /// <summary>Short description of why the latest delivery failed; null when the latest delivery worked (or none was tried).
    /// Never contains the URL.</summary>
    [MaxLength(MaxLengthValues.LastError)]
    public string? LastError { get; set; }
}
