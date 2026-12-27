using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One weekly digest a staff user asked for (Chunk 63d, AGENCY-WORKFLOW-PLAN.md): "every Monday at 8, send me my numbers". It is sent on <see cref="DayOfWeek"/> at <see cref="Hour"/> o'clock in <see cref="TimeZone"/> (an IANA
/// id, UTC when unknown), by e-mail to the owner or into one chat channel, and holds the <see cref="Sections"/> the owner picked (the desk numbers, the queue counts and, for an owner who may see rates and analytics, the spread;
/// the spread is never posted to chat). <see cref="LastSlotStartUtc"/> is the start of the week slot last sent, which is what makes a digest go once per week however often the background loop ticks. The owner and the chat channel are
/// bare Guids (no foreign key, like every other actor column): a deleted channel or a deactivated owner simply stops the digest, with <see cref="LastError"/> saying why. Write only through IScheduledDigestService.
/// </summary>
public class ScheduledDigest : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int TimeZone = 64;
        public const int LastError = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The staff account (UserAccount.UserId) the digest is built for. The numbers are theirs, read with their permissions at send time.</summary>
    [Required]
    [Indexed]
    public Guid UserId { get; set; }

    [Required]
    public DayOfWeek DayOfWeek { get; set; } = DayOfWeek.Monday;

    /// <summary>0 to 23, the local hour (in <see cref="TimeZone"/>) from which the digest is due.</summary>
    [Required]
    public int Hour { get; set; } = 8;

    /// <summary>IANA time zone id the day and hour are read in ("America/Chicago"); UTC when blank or unknown.</summary>
    [Required]
    [MaxLength(MaxLengthValues.TimeZone)]
    public string TimeZone { get; set; } = "UTC";

    [Required]
    public DigestChannelConstants Channel { get; set; }

    /// <summary>The chat channel (ChatChannel.Id) a <see cref="DigestChannelConstants.Chat"/> digest is posted to; null for e-mail.</summary>
    public Guid? ChatChannelId { get; set; }

    /// <summary>What the digest holds (integer array, like ChatChannel.Events). At least one.</summary>
    [Required]
    public List<DigestSectionConstants> Sections { get; set; } = [];

    [Required]
    public bool IsActive { get; set; } = true;

    /// <summary>The start (UTC) of the week slot most recently sent or attempted; a slot at or before it is never sent again.</summary>
    public DateTime? LastSlotStartUtc { get; set; }

    /// <summary>When the latest digest actually went out.</summary>
    public DateTime? LastSentAt { get; set; }

    /// <summary>Why the latest scheduled send did not go out; null when it did (or none was tried). Never contains a webhook address.</summary>
    [MaxLength(MaxLengthValues.LastError)]
    public string? LastError { get; set; }
}
