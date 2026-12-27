using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A candidate's request to have their data deleted, made in the mobile app's Profile screen (MOBILE-APP-PLAN.md section 8; Apple App Store guideline 5.1.1(v)
/// requires an in-app way to ask). Nothing is deleted automatically: the row is the to-do for staff (<c>GET record-keeping/data-deletion-requests</c>), who
/// decide against legal holds and retention duties. Identified by the candidate's normalized email, like the candidate hub, because Candidate.Email is not unique
/// and one person can be several Candidate rows. At most one Pending row exists per email (asking again returns it).
/// </summary>
public class CandidateDataDeletionRequest : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int EmailNormalized = 300;
        public const int Reason = 1000;
        public const int ProcessingNote = 1000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Trimmed, lowercase email of the signed-in candidate session.</summary>
    [Required]
    [MaxLength(MaxLengthValues.EmailNormalized)]
    [Indexed]
    public string EmailNormalized { get; set; } = string.Empty;

    [Required]
    [Indexed]
    public CandidateDataDeletionStatusConstants Status { get; set; } = CandidateDataDeletionStatusConstants.Pending;

    /// <summary>Why the candidate asked, when they said.</summary>
    [MaxLength(MaxLengthValues.Reason)]
    public string? Reason { get; set; }

    [Required]
    public DateTime RequestedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    /// <summary>The staff user who completed or declined it. Bare Guid, no FK (same reasoning as TicketStageTransition.ActorUserId).</summary>
    public Guid? ProcessedByUserId { get; set; }

    [MaxLength(MaxLengthValues.ProcessingNote)]
    public string? ProcessingNote { get; set; }
}
