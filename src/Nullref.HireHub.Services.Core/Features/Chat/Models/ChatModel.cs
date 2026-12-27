using Nullref.HireHub.Services.Core.Features.Chat.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Chat.Models;

/// <summary>A Slack / Teams channel as the API shows it. The webhook address is never included: only its last six characters.</summary>
public class ChatChannelModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ChatProviderConstants Provider { get; set; }

    /// <summary>The last six characters of the saved webhook address, so an administrator can tell channels apart. The rest is a secret.</summary>
    [Required]
    public string WebhookUrlHint { get; set; } = string.Empty;

    [Required]
    public List<ChatEventKindConstants> Events { get; set; } = [];

    [Required]
    public bool IncludeCandidateNames { get; set; }

    [Required]
    public bool IsActive { get; set; }

    public DateTime? LastDeliveredAt { get; set; }

    /// <summary>Why the latest delivery failed; null when the latest delivery worked (or none was tried yet).</summary>
    public string? LastError { get; set; }
}

public class SaveChatChannelModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.ChatChannel.MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ChatProviderConstants Provider { get; set; }

    /// <summary>Required when creating. When updating, leave it out (null or blank) to keep the saved address; a value replaces it.</summary>
    [MaxLength(ChatWebhookUrlRules.MaxLength)]
    public string? WebhookUrl { get; set; }

    /// <summary>The events the channel subscribes to. May be empty (the channel then only receives automation posts).</summary>
    [Required]
    public List<ChatEventKindConstants> Events { get; set; } = [];

    [Required]
    public bool IncludeCandidateNames { get; set; } = true;

    [Required]
    public bool IsActive { get; set; } = true;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("Name is required.", [nameof(Name)]);

        if (!Enum.IsDefined(Provider))
            yield return new ValidationResult("Provider is not valid.", [nameof(Provider)]);

        if (Events.Any(x => !Enum.IsDefined(x)))
            yield return new ValidationResult("Events contains an unknown event.", [nameof(Events)]);

        // Syntax and allowlist only when an address is supplied; "keep the saved one" is decided by the service.
        if (!string.IsNullOrWhiteSpace(WebhookUrl) && Enum.IsDefined(Provider))
        {
            var error = ChatWebhookUrlRules.Validate(Provider, WebhookUrl.Trim());
            if (error != null)
                yield return new ValidationResult(error, [nameof(WebhookUrl)]);
        }
    }
}

/// <summary>The outcome of "Send test": whether Slack / Teams accepted the message, and the updated channel row.</summary>
public class ChatChannelTestResultModel : AbstractValidatableModel, IModel
{
    [Required]
    public bool Succeeded { get; set; }

    /// <summary>Why the test message was not accepted; null on success. Never contains the webhook address.</summary>
    public string? Error { get; set; }

    [Required]
    public ChatChannelModel Channel { get; set; } = new();
}
