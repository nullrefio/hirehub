using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// What came of asking an ending assignment's clinician "what's next?" (Chunk 54c, PLACEMENT-INSIGHTS-PLAN.md): not interested, extending, or placed elsewhere, with an optional note, who logged it and
/// (through the row's created timestamp) when. Rows are only ever added, so an assignment keeps its whole conversation history and the ending-soon queue shows the newest. Logging an outcome changes nothing
/// on the <see cref="Assignment"/> itself: "Extending" only sends the person to the extend dialog, which writes the real <see cref="AssignmentExtension"/>. Write only through IAssignmentRedeploymentService;
/// removed only with its assignment (RetentionPurgeService).
/// </summary>
public class AssignmentRedeployOutcome : AuditableEntityBase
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
    public RedeployOutcomeConstants Outcome { get; set; }

    [MaxLength(MaxLengthValues.Note)]
    public string? Note { get; set; }

    /// <summary>The staff account (UserAccount.UserId, a bare Guid like every other actor column) that logged the outcome.</summary>
    [Required]
    public Guid RecordedByUserId { get; set; }

    public virtual Assignment? Assignment { get; set; }
}
