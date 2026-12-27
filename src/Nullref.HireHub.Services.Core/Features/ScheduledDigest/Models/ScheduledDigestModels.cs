using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Utilities;

namespace Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models;

/// <summary>One weekly digest of the signed-in user as the settings page shows it (Chunk 63d). Response-only.</summary>
public class ScheduledDigestModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    /// <summary>0 = Sunday ... 6 = Saturday, as .NET numbers days.</summary>
    [Required]
    public int DayOfWeek { get; set; }

    /// <summary>0 to 23, the local hour in <see cref="TimeZone"/> from which the digest is due.</summary>
    [Required]
    public int Hour { get; set; }

    [Required]
    public string TimeZone { get; set; } = "UTC";

    [Required]
    public DigestChannelConstants Channel { get; set; }

    public Guid? ChatChannelId { get; set; }

    /// <summary>The chat channel's name; null for e-mail, or when the channel no longer exists.</summary>
    public string? ChatChannelName { get; set; }

    [Required]
    public List<DigestSectionConstants> Sections { get; set; } = [];

    [Required]
    public bool IsActive { get; set; }

    /// <summary>When the next scheduled send is due (UTC); null for a digest that is switched off.</summary>
    public DateTime? NextSendAt { get; set; }

    public DateTime? LastSentAt { get; set; }

    /// <summary>Why the latest scheduled send did not go out; null when it did (or none was tried).</summary>
    public string? LastError { get; set; }
}

/// <summary>The body of <c>POST digests</c> and <c>PUT digests/{id}</c>: when, where and what. The owner is always the signed-in user.</summary>
public class SaveScheduledDigestModel : AbstractValidatableModel, IModel
{
    /// <summary>0 = Sunday ... 6 = Saturday.</summary>
    [Required]
    public int DayOfWeek { get; set; } = 1;

    /// <summary>0 to 23, in <see cref="TimeZone"/>.</summary>
    [Required]
    public int Hour { get; set; } = 8;

    /// <summary>IANA time zone id ("America/Chicago"). An unknown id is refused so a digest never goes out at a surprising hour.</summary>
    [Required]
    [MaxLength(TenantDataContext.Entity.ScheduledDigest.MaxLengthValues.TimeZone)]
    public string TimeZone { get; set; } = "UTC";

    [Required]
    public DigestChannelConstants Channel { get; set; }

    /// <summary>Required for a chat digest: an active chat channel. Ignored (and cleared) for e-mail.</summary>
    public Guid? ChatChannelId { get; set; }

    /// <summary>At least one, no repeats. Spread needs View Rates and View Analytics, and cannot go to chat.</summary>
    [Required]
    public List<DigestSectionConstants> Sections { get; set; } = [];

    [Required]
    public bool IsActive { get; set; } = true;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        foreach (var result in ScheduledDigestRules.CheckSchedule(DayOfWeek, Hour, TimeZone, Channel, ChatChannelId, Sections))
            yield return result;
    }
}

/// <summary>An active chat channel a digest may be posted to. Only the name and product are shown, never the webhook address.</summary>
public class DigestChannelChoiceModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ChatProviderConstants Provider { get; set; }
}

/// <summary>
/// What the settings page needs besides the digests themselves: the chat channels a digest can use (empty when the company has none or the signed-in user may not post digests to chat) and which sections this user
/// may pick. Response-only.
/// </summary>
public class DigestOptionsModel : IModel
{
    [Required]
    public List<DigestChannelChoiceModel> Channels { get; set; } = [];

    /// <summary>True when the user holds both View Rates and View Analytics, so the Spread section is theirs to pick. Also governs the GP booked section (no separate flag).</summary>
    [Required]
    public bool CanIncludeSpread { get; set; }

    /// <summary>True when the user may work the queues (View Kanban Board), so the Queues section has something to say.</summary>
    [Required]
    public bool CanIncludeQueues { get; set; }

    /// <summary>The most digests one user may keep.</summary>
    [Required]
    public int MaxDigests { get; set; }
}

/// <summary>The outcome of <c>POST digests/{id}/send-now</c>. A digest that could not go out is reported here (and a 4xx is never used for it), so the page can say why next to the button.</summary>
public class DigestSendResultModel : IModel
{
    [Required]
    public bool Sent { get; set; }

    /// <summary>Why nothing was sent; null when it was.</summary>
    public string? Error { get; set; }

    [Required]
    public ScheduledDigestModel Digest { get; set; } = new();
}
