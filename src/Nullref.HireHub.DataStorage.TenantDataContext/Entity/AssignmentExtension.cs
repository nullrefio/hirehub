namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One recorded extension of an <see cref="Assignment"/> (Chunk 54a): the end date it had, the later one it was moved to, who did it and an optional note. Rows are only ever added, in the same
/// save as the end-date change, so the history always explains the current <see cref="Assignment.EndDate"/>. <see cref="NewEndDate"/> is always after <see cref="PreviousEndDate"/>; an early end
/// is not an extension and has no row. The row's created timestamp is the plan's CreatedAt. Write only through IAssignmentService; removed only with its assignment (RetentionPurgeService).
/// </summary>
public class AssignmentExtension : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Note = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid AssignmentId { get; set; }

    [Required]
    public DateOnly PreviousEndDate { get; set; }

    [Required]
    public DateOnly NewEndDate { get; set; }

    /// <summary>The staff account (UserAccount.UserId, a bare Guid like every other actor column) that recorded the extension.</summary>
    [Required]
    public Guid CreatedByUserId { get; set; }

    [MaxLength(MaxLengthValues.Note)]
    public string? Note { get; set; }

    /// <summary>Chunk 62a: the pay rate the assignment had before this extension. Filled together with the other three rate columns when the extension changed a rate (a rate change at extension is normal in travel nursing), else all four are null.
    /// Same period as <see cref="Assignment.RatePeriod"/>. Only ever read by, or accepted from, a caller with ViewRates. The new rates apply from the day after <see cref="PreviousEndDate"/>.</summary>
    public decimal? PreviousPayRate { get; set; }

    public decimal? PreviousBillRate { get; set; }

    /// <summary>Chunk 62a: the pay rate in force from the day after <see cref="PreviousEndDate"/> (it equals <see cref="PreviousPayRate"/> when only the bill rate changed). Null with the other rate columns when the extension changed no rate.</summary>
    public decimal? NewPayRate { get; set; }

    public decimal? NewBillRate { get; set; }

    public virtual Assignment? Assignment { get; set; }
}
