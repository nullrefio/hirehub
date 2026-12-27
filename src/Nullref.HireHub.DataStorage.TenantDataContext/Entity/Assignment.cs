using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A placement after "Hired" (Chunk 54a, PLACEMENT-INSIGHTS-PLAN.md): where a hired clinician works, from when to when. One row per ticket (<see cref="TicketId"/> is unique, which is what makes
/// the CreateAssignment transition effect idempotent), created by that effect when the ticket enters a Hired-kind stage (copied from the job's facility, shift, start date and duration) or by hand
/// when the job had no dates. Write only through IAssignmentService; AssignmentExtension rows are its history.
///
/// <b>Status is derived on read.</b> <see cref="Status"/> is stored only for <see cref="AssignmentStatusConstants.EndedEarly"/> and <see cref="AssignmentStatusConstants.Cancelled"/> (no date says so);
/// null means "let the dates decide": Scheduled before <see cref="StartDate"/>, Active from <see cref="StartDate"/> to <see cref="EndDate"/> inclusive, Completed after it. No nightly job.
/// <see cref="EndDate"/> is the last day worked, inclusive (13 weeks from Oct 6 ends Jan 4); an early end overwrites it with the real last day.
/// <see cref="CancelledAt"/>, <see cref="CancelledBy"/> and <see cref="CancellationReasonId"/> are set together by Cancel and EndEarly (Chunk 67a); null on rows from before it.
///
/// <see cref="PayRate"/>, <see cref="BillRate"/> and <see cref="RatePeriod"/> are optional and only ever returned to, or accepted from, a caller with the ViewRates permission. Timesheets, housing and
/// pay stubs are out of scope. The row's created/modified timestamps are the plan's CreatedAt/UpdatedAt.
/// </summary>
public class Assignment : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Facility = Job.MaxLengthValues.Facility;
        public const int Shift = Job.MaxLengthValues.Shift;
        public const int EndReason = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The hire this assignment belongs to; unique (declared fluently in AssignmentConfiguration).</summary>
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public Guid JobId { get; set; }

    /// <summary>Copied from the job when the assignment is created, then editable here without touching the job.</summary>
    [MaxLength(MaxLengthValues.Facility)]
    public string? Facility { get; set; }

    /// <summary>The facility record the assignment is worked at (Chunk 57a), copied from the job and editable here; <see cref="Facility"/> holds its name. Null for an assignment with no facility record.</summary>
    public Guid? FacilityId { get; set; }

    public virtual Facility? ClientFacility { get; set; }

    [MaxLength(MaxLengthValues.Shift)]
    public string? Shift { get; set; }

    [Required]
    public DateOnly StartDate { get; set; }

    /// <summary>The last day worked, inclusive. Moved forward only by Extend (which writes an AssignmentExtension) and backward only by EndEarly (which keeps the old value in PlannedEndDate).</summary>
    [Required]
    public DateOnly EndDate { get; set; }

    /// <summary>Stored only as EndedEarly or Cancelled; null means the dates decide (see the class comment).</summary>
    public AssignmentStatusConstants? Status { get; set; }

    /// <summary>Set only by EndEarly: the end date the assignment had when it was cut short (extensions included), kept so the record still shows what was planned. Null otherwise.</summary>
    public DateOnly? PlannedEndDate { get; set; }

    [MaxLength(MaxLengthValues.EndReason)]
    public string? EndReason { get; set; }

    /// <summary>The UTC moment Cancel or EndEarly was recorded (Chunk 67a). Never a billing date: money and heads use the dates and the status. Null on rows from before the chunk.</summary>
    public DateTime? CancelledAt { get; set; }

    /// <summary>Who called it off (Chunk 67a); null on rows from before the chunk, reported as "Unknown".</summary>
    public AssignmentCancelledByConstants? CancelledBy { get; set; }

    /// <summary>Why it was called off (Chunk 67a); a catalog row that is retired, never deleted. Null on rows from before the chunk.</summary>
    [Indexed]
    public Guid? CancellationReasonId { get; set; }

    public virtual AssignmentCancellationReason? CancellationReason { get; set; }

    public decimal? GuaranteedHoursPerWeek { get; set; }

    public decimal? PayRate { get; set; }

    public decimal? BillRate { get; set; }

    public AssignmentRatePeriodConstants? RatePeriod { get; set; }

    public virtual Ticket? Ticket { get; set; }

    public virtual Candidate? Candidate { get; set; }

    public virtual Job? Job { get; set; }

    public virtual List<AssignmentExtension> Extensions { get; set; } = [];
}
