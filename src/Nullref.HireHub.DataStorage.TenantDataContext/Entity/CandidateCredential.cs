using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One document in a candidate's credential wallet (MOBILE-APP-PLAN.md sections 6.3 and 7.1). The owner is a <see cref="Party"/> (the candidate's email in this tenant, decision D4), not a
/// Candidate row, so the wallet follows the person across all their applications. The file itself lives in the document store (IDocumentStorageService, S3 or the FakeAws fake) under
/// <see cref="DocumentId"/>; this row only keeps what is needed to list it without downloading. The file is only ever served through authenticated endpoints that check ownership
/// (candidate) or ViewCandidates (staff, audited). <c>Expiring</c> and <c>Expired</c> are derived from <see cref="ExpiresOn"/>, never stored. Write only through ICandidateCredentialService.
/// </summary>
public class CandidateCredential : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Number = 100;
        public const int IssuingState = 60;
        public const int RejectionReason = 500;
        public const int FileName = 255;
        public const int ContentType = 100;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The owner. Leading column of the "my wallet" composite index.</summary>
    [Required]
    [Indexed(name: "CandidateCredentialPartyIdCredentialTypeId", columnIndex: 0)]
    public Guid PartyId { get; set; }

    [Required]
    [Indexed(name: "CandidateCredentialPartyIdCredentialTypeId", columnIndex: 1)]
    public Guid CredentialTypeId { get; set; }

    [MaxLength(MaxLengthValues.Number)]
    public string? Number { get; set; }

    /// <summary>The state or compact the credential was issued by (free text, e.g. "TX" or "Compact (NLC)").</summary>
    [MaxLength(MaxLengthValues.IssuingState)]
    public string? IssuingState { get; set; }

    /// <summary>A calendar date without a time zone (DateOnly, a Postgres date column).</summary>
    public DateOnly? IssuedOn { get; set; }

    /// <summary>The day the credential stops being valid; the expiry reminders and the Expiring/Expired status are computed from it.</summary>
    [Indexed]
    public DateOnly? ExpiresOn { get; set; }

    [Required]
    [Indexed]
    public CandidateCredentialStatusConstants Status { get; set; } = CandidateCredentialStatusConstants.Submitted;

    /// <summary>The staff user who verified or rejected it. Bare Guid, no FK (same reasoning as TicketStageTransition.ActorUserId).</summary>
    public Guid? ReviewedByUserId { get; set; }

    public DateTime? ReviewedAt { get; set; }

    /// <summary>Why staff rejected it; shown to the candidate. Null unless the status is Rejected.</summary>
    [MaxLength(MaxLengthValues.RejectionReason)]
    public string? RejectionReason { get; set; }

    /// <summary>The id of the stored document (IDocumentStorageService). Server-generated, never client-supplied.</summary>
    [Required]
    public Guid DocumentId { get; set; }

    /// <summary>The client's file name, metadata only (it is never part of the storage key).</summary>
    [Required]
    [MaxLength(MaxLengthValues.FileName)]
    public string FileName { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.ContentType)]
    public string ContentType { get; set; } = string.Empty;

    [Required]
    public long SizeBytes { get; set; }

    [Required]
    public CredentialUploadSourceConstants UploadedVia { get; set; } = CredentialUploadSourceConstants.Mobile;

    /// <summary>The expiry-reminder threshold (one of the type's ReminderDays) last sent for the current <see cref="ExpiresOn"/>; null = none yet. The expiry job sends the next smaller threshold
    /// once the days left reach it, so a repeat run never repeats a reminder. Reset whenever the expiry date or the file changes.</summary>
    public int? LastReminderDays { get; set; }

    public DateTime? LastReminderAt { get; set; }

    public virtual Party? Party { get; set; }

    public virtual CredentialType? CredentialType { get; set; }
}
