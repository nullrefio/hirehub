using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One emailed one-click action link for a staff member (Chunk 51): approve or reject an offer, or advance a ticket to its
/// next stage, without signing in. The link is scoped to exactly one action (<see cref="Purpose"/> plus
/// <see cref="SubjectId"/>) and exactly one person (<see cref="UserId"/>). Only the SHA-256 (lowercase hex) of the opaque token
/// is stored, so a database read cannot be replayed. Single use: <see cref="ConsumedAt"/> is stamped atomically by
/// IStaffActionTokenService.Execute before the action runs. The tenant is implicit in the schema, so a token of tenant A never
/// resolves against tenant B. Nothing here grants anything by itself: every check (active user, permission, separation of
/// duties, current state) is repeated at the moment the link is used.
/// </summary>
public class StaffActionToken : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int TokenHash = 64;
        public const int ConsumedIp = 64;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>SHA-256 of the opaque token, lowercase hex (64 chars). Unique (fluent index in StaffActionTokenConfiguration):
    /// it is the only way a presented token is looked up.</summary>
    [Required]
    [MaxLength(MaxLengthValues.TokenHash)]
    public string TokenHash { get; set; } = string.Empty;

    [Required]
    public StaffActionPurposeConstants Purpose { get; set; }

    /// <summary>The staff member the link was issued to (UserAccount.UserId, a bare Guid like every other actor column). The
    /// action runs as this person and no one else.</summary>
    [Required]
    public Guid UserId { get; set; }

    /// <summary>OfferDecision: the Offer id. TicketAdvance: the Ticket id.</summary>
    [Required]
    [Indexed(name: "StaffActionTokenSubjectId", columnIndex: 0)]
    public Guid SubjectId { get; set; }

    /// <summary>TicketAdvance only: the stage the ticket was in when the link was issued. The link stops working once the
    /// ticket is anywhere else.</summary>
    public Guid? StageId { get; set; }

    /// <summary>TicketAdvance only: the stage the link moves the ticket to (the next Active stage after <see cref="StageId"/>
    /// at issue time). Checked against the pipeline again on use.</summary>
    public Guid? TargetStageId { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    /// <summary>72 hours after <see cref="CreatedAt"/>.</summary>
    [Required]
    public DateTime ExpiresAt { get; set; }

    /// <summary>Set once, when the link is claimed for use; a non-null value means it can never be used again, whether or not
    /// the action then succeeded.</summary>
    public DateTime? ConsumedAt { get; set; }

    /// <summary>Client address of the request that claimed the link, for investigation only.</summary>
    [MaxLength(MaxLengthValues.ConsumedIp)]
    public string? ConsumedIp { get; set; }
}
