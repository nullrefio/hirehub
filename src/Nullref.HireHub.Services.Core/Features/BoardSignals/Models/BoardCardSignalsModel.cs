using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;

namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Models;

/// <summary>The newest submittal of a ticket as the board card shows it (Chunk 58a). Response-only.</summary>
public class BoardSubmittalSignalModel : IModel
{
    [Required]
    public DateTime SubmittedAt { get; set; }

    /// <summary>First and last name of the client contact it was sent to; null when it went to nobody in particular.</summary>
    public string? ContactName { get; set; }

    [Required]
    public SubmittalStatusConstants Status { get; set; }

    /// <summary>Chunk 60a: when the client's answer is due (SubmittedAt + Company.SubmittalFeedbackHours); null once the client has answered or the submittal was withdrawn.</summary>
    public DateTime? DueAt { get; set; }

    /// <summary>Where that reply clock stands (OnTrack, DueSoon within 24 hours, Late); null exactly when <see cref="DueAt"/> is null.</summary>
    public BoardDueStateConstants? DueState { get; set; }
}

/// <summary>
/// Everything one kanban card needs beyond the ticket itself (Chunk 52a, BOARD-SIGNALS-PLAN.md), one row per visible ticket, keyed
/// by <see cref="TicketId"/>. Response-only. A signal the viewer may not see is sent as null (never merely hidden by the UI):
/// the scorecard tally needs ViewScorecards, and the offer's amount is never sent at all. Nullable means "absent / not allowed /
/// not applicable"; the counts that are not nullable are zero when there is nothing to count.
/// </summary>
public class BoardCardSignalsModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    // ---- stage time

    /// <summary>Whole days since the ticket entered its current stage (the same number the SLA report shows).</summary>
    [Required]
    public int DaysInStage { get; set; }

    /// <summary>The current stage's TargetDays; null when the stage has none.</summary>
    public int? TargetDays { get; set; }

    [Required]
    public BoardStageTimeStateConstants StageTimeState { get; set; }

    /// <summary>Chunk 60a, the SLA clock: when the ticket is due to leave its stage (CurrentStageEnteredAt + TargetDays calendar days). Null for a stage with no target, an OnHold stage (paused) and every closed stage.</summary>
    public DateTime? DueAt { get; set; }

    /// <summary>Where the stage clock stands: OnTrack, DueSoon (less than 24 hours left) or Late (past <see cref="DueAt"/>). Null exactly when <see cref="DueAt"/> is null.</summary>
    public BoardDueStateConstants? DueState { get; set; }

    // ---- interview and scheduling

    /// <summary>Start of the next Scheduled interview panel that has not ended more than two hours ago; null when there is none.</summary>
    public DateTime? NextInterviewStart { get; set; }

    /// <summary>Earliest expiry among the ticket's Open, unexpired slot offers (the candidate has yet to pick a time); null when none.</summary>
    public DateTime? SlotOfferExpiresAt { get; set; }

    /// <summary>What the candidate can act on right now (pick a slot, respond to an offer), for a ticket that is still live
    /// (Active or OnHold stage); null when there is nothing to do. Same rule as the candidate hub.</summary>
    public CandidatePendingActionKindConstants? PendingCandidateAction { get; set; }

    // ---- offer (status and start date only; the amount is never sent)

    /// <summary>Status of the ticket's latest offer (by creation time). Workflow state, visible to anyone who can see the board.</summary>
    public OfferStatusConstants? OfferStatus { get; set; }

    public DateTime? OfferStartDate { get; set; }

    // ---- feedback

    /// <summary>Interviewers expected to submit a scorecard, across the ticket's Scheduled panels that have a kit and have ended; null when there is none such panel.</summary>
    public int? FeedbackExpected { get; set; }

    /// <summary>How many of those interviewers have submitted; null exactly when <see cref="FeedbackExpected"/> is null.</summary>
    public int? FeedbackSubmitted { get; set; }

    /// <summary>An interviewer of an ended panel has not submitted, and the company's feedback-reminder delay has passed since the panel ended. Never true once the ticket is Hired, Rejected or Withdrawn.</summary>
    [Required]
    public bool FeedbackOverdue { get; set; }

    /// <summary>The highest reminder number sent for any of the ticket's panels (0 none, 1 first, 2 final).</summary>
    [Required]
    public int FeedbackRemindersSent { get; set; }

    /// <summary>Submitted scorecards recommending Yes or Strong Yes. Null without ViewScorecards, and null for a viewer who is an interviewer on one of the ticket's panels and has not submitted their own scorecard yet (so they are not anchored by others' votes).</summary>
    public int? ScorecardYesCount { get; set; }

    /// <summary>Submitted scorecards recommending No or Strong No. Null under the same rules as <see cref="ScorecardYesCount"/>.</summary>
    public int? ScorecardNoCount { get; set; }

    // ---- conversation, notes, other applications

    /// <summary>Other people's unread messages on this ticket's conversations, for the current user only.</summary>
    [Required]
    public int UnreadMessageCount { get; set; }

    [Required]
    public int NoteCount { get; set; }

    /// <summary>The candidate's other live applications (Active stage) that the viewer can see.</summary>
    [Required]
    public int OtherActiveApplicationCount { get; set; }

    // ---- candidate

    [Required]
    public bool HasResume { get; set; }

    [Required]
    public bool IsReferral { get; set; }

    /// <summary>The candidate's first three tags.</summary>
    [Required]
    public List<string> Tags { get; set; } = [];

    /// <summary>How many tags were left out of <see cref="Tags"/>.</summary>
    [Required]
    public int TagOverflowCount { get; set; }

    // ---- job

    public string? JobShift { get; set; }

    public DateTime? JobStartDate { get; set; }

    public string? JobSpecialty { get; set; }

    /// <summary>The job's colour, a palette key (Chunk 52d), or null. The card uses it in Specialty colour mode.</summary>
    public string? JobColor { get; set; }

    [Required]
    public bool JobIsConfidential { get; set; }

    // ---- flags

    /// <summary>The ticket is marked blocked (Chunk 52c). A blocked ticket keeps its stage-time state: the card shows both.</summary>
    [Required]
    public bool IsBlocked { get; set; }

    /// <summary>Why it is blocked; null exactly when <see cref="IsBlocked"/> is false.</summary>
    public string? BlockedReason { get; set; }

    /// <summary>An open legal hold on the ticket or on its job.</summary>
    [Required]
    public bool HasLegalHold { get; set; }

    /// <summary>The latest automation run for the ticket in the last 7 days has a failed action.</summary>
    [Required]
    public bool AutomationFailed { get; set; }

    /// <summary>Required custom fields of the ticket's job with no value (a confidential field is not counted for a viewer without ViewConfidentialFields).</summary>
    [Required]
    public int RequiredFieldsMissingCount { get; set; }

    // ---- credential readiness (Chunk 53a)

    /// <summary>How many of the job's required credentials the candidate is ready for, and which ones are not and why. Null when the job has no required
    /// credential, and for a ticket that is no longer live (Hired, Rejected, Withdrawn). Workflow state like the offer status: it names credential types and reasons only, never a
    /// document, number or file.</summary>
    public CredentialReadinessModel? Readiness { get; set; }

    // ---- latest submittal (Chunk 58a)

    /// <summary>The ticket's newest submittal to a client, for the card line "Sent to J. Ortiz · 2d". Null when it has none. Names the contact and the status only, never a rate.</summary>
    public BoardSubmittalSignalModel? LatestSubmittal { get; set; }

    // ---- do not return (Chunk 67b)

    /// <summary>Staff-only: one message for each active Do Not Return the ticket's person has at this job's facility or at its client ("Do Not Return at St. Mary's (facility), set 2026-09-12."), newest first. Empty when none, and for a ticket that is no longer live (Active or OnHold stage).
    /// The card always shows it first, outside the company's pill choice. Never part of any candidate-facing contract.</summary>
    [Required]
    public List<string> DoNotReturn { get; set; } = [];

    // ---- colour (Chunk 52d)

    /// <summary>The company colour rule that colours this card: the first rule (by Ordinal) whose saved view matches it. Null when no rule
    /// matches, and always null unless the colour mode in effect is Rules (the rules are only evaluated then). The card looks the rule's colour and
    /// saved-view name up in the board's colour settings.</summary>
    public Guid? ColorRuleId { get; set; }
}
