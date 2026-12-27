namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One overdue-interview-feedback reminder that was sent (Chunk 50a): the idempotency record of IFeedbackReminderService, and
/// nothing else. A row means "interviewer <see cref="UserId"/> was sent reminder number <see cref="ReminderNumber"/> for panel
/// <see cref="InterviewPanelId"/>"; the unique index on the three columns is what stops a second worker run (or a second host)
/// from sending the same reminder twice. Never more than two rows per interviewer per panel. Written only by
/// IFeedbackReminderService; removed only with its panel (RetentionPurgeService removes it explicitly, like every other child of
/// InterviewPanel).
/// </summary>
public class FeedbackReminder : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid InterviewPanelId { get; set; }

    /// <summary>The interviewer (UserAccount.UserId, a bare Guid like every other actor column) the reminder was addressed to.</summary>
    [Required]
    public Guid UserId { get; set; }

    /// <summary>1 = the first reminder (ScheduledEnd + N hours); 2 = the final reminder (ScheduledEnd + 3N hours), which also
    /// goes to the job's Recruiters as a copy.</summary>
    [Required]
    public int ReminderNumber { get; set; }

    [Required]
    public DateTime SentAt { get; set; }

    public virtual InterviewPanel? InterviewPanel { get; set; }
}
