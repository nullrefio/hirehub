using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// How a placement went, as the facility saw it (Chunk 67b, DATA-INSIGHTS-CHUNK67-SPEC.md): an optional rating (1 to 5), whether the facility would take the clinician back, a note and a <b>Do Not Return</b> flag.
/// One row per (<see cref="AssignmentId"/>, <see cref="Source"/>): staff record theirs through IAssignmentEvaluationService and a client contact answers the "How did they do?" e-mail (Chunk 67b-2) as the second row.
/// An active Do Not Return is <c>DoNotReturn &amp;&amp; DoNotReturnClearedAt == null</c>; it blocks the clinician (and every candidate row with the same e-mail) at the assignment's facility or at every facility of its client,
/// see <see cref="DoNotReturnScope"/>. Clearing sets <see cref="DoNotReturn"/> to false and stamps the cleared columns; setting it again re-stamps <see cref="DoNotReturnSetAt"/> and nulls the cleared columns.
/// Staff-only data: never returned to a candidate, the Integration API or the Mobile API. Write only through IAssignmentEvaluationService; removed only with its assignment (RetentionPurgeService).
/// </summary>
public class AssignmentEvaluation : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Note = 1000;
        public const int DoNotReturnClearedReason = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "AssignmentEvaluationAssignmentSource", columnIndex: 0, isUnique: true)]
    public Guid AssignmentId { get; set; }

    [Required]
    [Indexed(name: "AssignmentEvaluationAssignmentSource", columnIndex: 1, isUnique: true)]
    public AssignmentEvaluationSourceConstants Source { get; set; }

    /// <summary>1 (poor) to 5 (excellent); null when not rated.</summary>
    public int? Rating { get; set; }

    /// <summary>Would the facility take the clinician back? Null when not asked.</summary>
    public bool? WouldRehire { get; set; }

    /// <summary>True while a Do Not Return is in force (see the class comment); false once cleared or never set.</summary>
    [Required]
    public bool DoNotReturn { get; set; }

    /// <summary>How far the Do Not Return reaches; set whenever <see cref="DoNotReturn"/> is true and kept after it is cleared, for the history.</summary>
    public DoNotReturnScopeConstants? DoNotReturnScope { get; set; }

    [MaxLength(MaxLengthValues.Note)]
    public string? Note { get; set; }

    /// <summary>The staff account (UserAccount.UserId, a bare Guid like every other actor column) that recorded the evaluation; for a client contact's answer, the staff member who asked for it.</summary>
    [Required]
    public Guid RecordedByUserId { get; set; }

    [Required]
    public DateTime RecordedAt { get; set; }

    /// <summary>The client contact who answered (Chunk 67b-2); null for a staff evaluation. A bare Guid, no foreign key: a contact is retired, never deleted.</summary>
    public Guid? ClientContactId { get; set; }

    public DateTime? DoNotReturnSetAt { get; set; }

    public Guid? DoNotReturnSetByUserId { get; set; }

    public DateTime? DoNotReturnClearedAt { get; set; }

    public Guid? DoNotReturnClearedByUserId { get; set; }

    [MaxLength(MaxLengthValues.DoNotReturnClearedReason)]
    public string? DoNotReturnClearedReason { get; set; }

    public virtual Assignment? Assignment { get; set; }
}
