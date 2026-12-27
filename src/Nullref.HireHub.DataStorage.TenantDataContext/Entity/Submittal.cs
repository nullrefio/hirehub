using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A candidate sent to a client for a job (Chunk 58a, AGENCY-WORKFLOW-PLAN.md): who it went to, when, who sent it, what the client said. The unit of work at a staffing agency. A ticket may have several
/// (a resubmission after a withdrawal); the newest is the live one. Created by the CreateSubmittal transition effect when a ticket enters a ClientSubmitted-milestone stage, or by hand from the ticket
/// drawer; moving a ticket past that stage writes none. The presented rates are optional and only ever returned to, or accepted from, a caller with the ViewRates permission. Write only through
/// ISubmittalService; removed only with its ticket (RetentionPurgeService). The row's created timestamp is the plan's CreatedAt.
/// </summary>
public class Submittal : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Note = 1000;
        public const int ResponseNote = 1000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid TicketId { get; set; }

    /// <summary>The client contact it was sent to (a business contact, never a candidate); null when nobody was picked and the facility has no primary contact.</summary>
    public Guid? ClientContactId { get; set; }

    [Required]
    public DateTime SubmittedAt { get; set; }

    /// <summary>The staff account (UserAccount.UserId, a bare Guid like every other actor column) that sent it.</summary>
    [Required]
    public Guid SubmittedByUserId { get; set; }

    [MaxLength(MaxLengthValues.Note)]
    public string? Note { get; set; }

    /// <summary>The hourly or period bill rate quoted to the client. ViewRates only; the period is the assignment's to set later.</summary>
    public decimal? BillRatePresented { get; set; }

    /// <summary>The pay rate shown in the submittal. ViewRates only.</summary>
    public decimal? PayRatePresented { get; set; }

    [Required]
    public SubmittalStatusConstants Status { get; set; } = SubmittalStatusConstants.Sent;

    /// <summary>When the client last answered (set when the status moves to anything but Sent / ClientReviewing); null while awaiting.</summary>
    public DateTime? ClientRespondedAt { get; set; }

    [MaxLength(MaxLengthValues.ResponseNote)]
    public string? ClientResponseNote { get; set; }

    public virtual Ticket? Ticket { get; set; }

    public virtual ClientContact? ClientContact { get; set; }
}
