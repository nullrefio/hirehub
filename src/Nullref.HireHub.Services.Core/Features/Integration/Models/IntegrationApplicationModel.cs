using System.ComponentModel.DataAnnotations;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;

namespace Nullref.HireHub.Services.Core.Features.Integration.Models;

/// <summary>One question and answer from the client's own application form (INTEGRATION-API-SPEC.md 6.5
/// <c>supplementalAnswers</c>): shown read-only on the ticket as "Submitted via {client}". Not the HireHub screener questions.</summary>
public class IntegrationSupplementalAnswerModel : AbstractValidatableModel, IModel
{
    public const int QuestionMaxLength = 500;
    public const int AnswerMaxLength = 10_000;

    [Required]
    [System.ComponentModel.Description("Up to 500 characters.")]
    public string Question { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("Up to 10,000 characters.")]
    public string Answer { get; set; } = string.Empty;
}

/// <summary>The inline candidate of an item of <c>POST /applications:batch</c>: the body of <c>PUT /candidates/{externalId}</c> plus the id
/// it is sent under (<c>externalId</c>). It is upserted first, exactly as that endpoint would (matching by email, last write
/// wins), unless the application is a replay of one already accepted.</summary>
public class UpsertIntegrationApplicationCandidateModel : UpsertIntegrationCandidateModel
{
    /// <summary>The client's id for the candidate: 1 to 100 characters from A-Z a-z 0-9 . _ : -</summary>
    [Required]
    [System.ComponentModel.Description("Your id for the candidate: 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>
/// One application of <c>POST /applications:batch</c> (INTEGRATION-API-SPEC.md 6.5; the item adds the external id): create-once. The candidate is given
/// EITHER by <see cref="CandidateExternalId"/> (already sent through <c>/candidates</c>) OR inline in
/// <see cref="Candidate"/>; the job EITHER by <see cref="JobExternalId"/> (a job this client owns) OR by
/// <see cref="PostingId"/> (a HireHub posting, which needs <c>CanReadPostings</c>).
/// </summary>
public class UpsertIntegrationApplicationModel : AbstractValidatableModel, IModel
{
    public const int CoverLetterMaxLength = 10_000;
    public const int MaxSupplementalAnswers = 50;
    public const int MaxAnswerLength = 10_000;
    public const int SourceMaxLength = 100;

    [System.ComponentModel.Description("A candidate you already sent through PUT /candidates.")]
    public string? CandidateExternalId { get; set; }
    [System.ComponentModel.Description("Or the candidate inline, upserted first exactly like PUT /candidates.")]
    public UpsertIntegrationApplicationCandidateModel? Candidate { get; set; }

    [System.ComponentModel.Description("A job your client owns (any status except Cancelled).")]
    public string? JobExternalId { get; set; }
    [System.ComponentModel.Description("Or a HireHub posting that is visible right now. Needs the postings opt-in.")]
    public Guid? PostingId { get; set; }

    /// <summary>Answers to the HireHub screener questions of a <see cref="PostingId"/> job, keyed by question id (the custom
    /// field id from <c>GET /postings/{id}/questions</c>). Not accepted for a <see cref="JobExternalId"/> job.</summary>
    [System.ComponentModel.Description("Answers to the HireHub screener questions of a postingId job, keyed by question id from GET /postings/{id}/questions. Required questions must be answered; unknown keys are rejected. Not accepted for your own jobs.")]
    public Dictionary<Guid, string?> Answers
    {
        get => _answers;
        set => _answers = value ?? [];   // an explicit JSON null means "none", like an omitted member
    }

    private Dictionary<Guid, string?> _answers = [];

    /// <summary>The recruiter the new application is assigned to, by the client's own user id (M20).</summary>
    [System.ComponentModel.Description("Your id for the user the new application is assigned to, a user you pushed with PUT /users/{externalId}. Only applied when the application is created (a replay changes nothing). 422 user_not_found when you never pushed that user, user_inactive when the user is deactivated.")]
    public string? ExternalAssigneeUserId { get; set; }

    [System.ComponentModel.Description("Up to 10,000 characters.")]
    public string? CoverLetter { get; set; }

    /// <summary>What the client's own form asked and got, at most 50 items.</summary>
    [System.ComponentModel.Description("What your own application form asked and got, at most 50 items. Shown to recruiters read-only as \"Submitted via {your client}\".")]
    public List<IntegrationSupplementalAnswerModel> SupplementalAnswers
    {
        get => _supplementalAnswers;
        set => _supplementalAnswers = value ?? [];   // an explicit JSON null means "none", like an omitted member
    }

    private List<IntegrationSupplementalAnswerModel> _supplementalAnswers = [];

    /// <summary>Optional sub-source (for example the site the client itself got the applicant from), stored as
    /// "{SourceLabel} / {source}" in <c>Ticket.Source</c>.</summary>
    [System.ComponentModel.Description("Optional sub-source, up to 100 characters, kept as \"{your source label} / {source}\".")]
    public string? Source { get; set; }

    /// <summary>When the candidate applied on the client's site. Not more than five minutes in the future.</summary>
    [System.ComponentModel.Description("When the candidate applied on your site (UTC).")]
    public DateTime? AppliedAt { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var hasReference = !string.IsNullOrWhiteSpace(CandidateExternalId);
        if (hasReference == (Candidate != null))
            yield return new ValidationResult("Send exactly one of candidateExternalId and candidate.", [nameof(CandidateExternalId), nameof(Candidate)]);
        else if (hasReference && !IntegrationExternalId.IsValid(CandidateExternalId!.Trim()))
            yield return new ValidationResult("candidateExternalId must be 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.", [nameof(CandidateExternalId)]);
        else if (Candidate != null && !IntegrationExternalId.IsValid(Candidate.ExternalId))
            yield return new ValidationResult("candidate.externalId must be 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.", ["Candidate.ExternalId"]);

        var hasJob = !string.IsNullOrWhiteSpace(JobExternalId);
        if (hasJob == PostingId.HasValue)
            yield return new ValidationResult("Send exactly one of jobExternalId and postingId.", [nameof(JobExternalId), nameof(PostingId)]);
        else if (hasJob && !IntegrationExternalId.IsValid(JobExternalId!.Trim()))
            yield return new ValidationResult("jobExternalId must be 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.", [nameof(JobExternalId)]);
        else if (PostingId == Guid.Empty)
            yield return new ValidationResult("postingId must not be empty.", [nameof(PostingId)]);

        if (CoverLetter != null && CoverLetter.Length > CoverLetterMaxLength)
            yield return new ValidationResult($"coverLetter must be {CoverLetterMaxLength} characters or fewer.", [nameof(CoverLetter)]);

        if (SupplementalAnswers.Count > MaxSupplementalAnswers)
            yield return new ValidationResult($"supplementalAnswers may hold at most {MaxSupplementalAnswers} items.", [nameof(SupplementalAnswers)]);
        foreach (var answer in SupplementalAnswers)
        {
            if (answer == null || string.IsNullOrWhiteSpace(answer.Question))
                yield return new ValidationResult("Every supplemental answer needs a question.", [nameof(SupplementalAnswers)]);
            else if (answer.Question.Trim().Length > IntegrationSupplementalAnswerModel.QuestionMaxLength)
                yield return new ValidationResult($"A supplemental question must be {IntegrationSupplementalAnswerModel.QuestionMaxLength} characters or fewer.", [nameof(SupplementalAnswers)]);
            else if ((answer.Answer?.Length ?? 0) > IntegrationSupplementalAnswerModel.AnswerMaxLength)
                yield return new ValidationResult($"A supplemental answer must be {IntegrationSupplementalAnswerModel.AnswerMaxLength} characters or fewer.", [nameof(SupplementalAnswers)]);
        }

        if (Answers.Any(x => (x.Value?.Length ?? 0) > MaxAnswerLength))
            yield return new ValidationResult($"An answer must be {MaxAnswerLength} characters or fewer.", [nameof(Answers)]);

        if (ExternalAssigneeUserId != null && !IntegrationExternalId.IsValid(ExternalAssigneeUserId.Trim()))
            yield return new ValidationResult("externalAssigneeUserId must be 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.", [nameof(ExternalAssigneeUserId)]);

        if ((Source?.Trim().Length ?? 0) > SourceMaxLength)
            yield return new ValidationResult($"source must be {SourceMaxLength} characters or fewer.", [nameof(Source)]);

        if (AppliedAt.HasValue && IntegrationTime.ToUtc(AppliedAt.Value) > DateTime.UtcNow.AddMinutes(5))
            yield return new ValidationResult("appliedAt must not be in the future.", [nameof(AppliedAt)]);
    }
}

/// <summary>Something the candidate can do right now on an application, completed on HireHub's own candidate pages (v1 does
/// not relay interview booking or offer responses through the board).</summary>
public class IntegrationApplicationPendingActionModel : IModel
{
    /// <summary>ScheduleInterview (an open slot offer) or RespondToOffer (an extended offer).</summary>
    [Required]
    [System.ComponentModel.Description("What the candidate can do next (for example ScheduleInterview or RespondToOffer).")]
    public CandidatePendingActionKindConstants Kind { get; set; }
    /// <summary>The HireHub page for the action; null when the deployment has no <c>PublicSiteBaseUrl</c>.</summary>
    [System.ComponentModel.Description("The HireHub page where the candidate does it.")]
    public string? Url { get; set; }
    /// <summary>When the slot offer lapses (ScheduleInterview only).</summary>
    [System.ComponentModel.Description("When the action stops being available (UTC), if it does.")]
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>
/// An application as the client that submitted it sees it (INTEGRATION-API-SPEC.md 6.5): the response of
/// <c>POST /applications:batch</c> and <c>POST /applications:withdraw</c> (per item), <c>GET</c> and the feed. Everything is what a candidate may be told
/// (<c>CandidateFacingStatusBuilder</c>): the stage label is the candidate-facing name, never the internal one;
/// <see cref="OutcomeReason"/> only when the company shows outcome reasons to candidates; no recruiter notes, scores or
/// internal names.
/// </summary>
public class IntegrationApplicationModel : AbstractValidatableModel, IModel
{
    /// <summary>HireHub's id for the application (the ticket).</summary>
    [Required]
    [System.ComponentModel.Description("HireHub's id for the application.")]
    public Guid Id { get; set; }
    [Required]
    [System.ComponentModel.Description("Your id for the application.")]
    public string ExternalId { get; set; } = string.Empty;
    /// <summary>The client's id for the candidate; null only if the client has since unlinked the candidate.</summary>
    [System.ComponentModel.Description("Your id for the candidate.")]
    public string? CandidateExternalId { get; set; }
    /// <summary>The client's id for the job, when the job is one the client owns.</summary>
    [System.ComponentModel.Description("Your id for the job, when it is one of yours.")]
    public string? JobExternalId { get; set; }
    /// <summary>HireHub's id for the job, when it is a HireHub posting (not the client's own job).</summary>
    [System.ComponentModel.Description("HireHub's posting id, when the application is for a HireHub posting.")]
    public Guid? PostingId { get; set; }

    /// <summary>The client's id for the user the application is assigned to, when that user is one of the client's.</summary>
    [System.ComponentModel.Description("Your id for the user the application is assigned to, when that person is one of your users; null when it is unassigned or assigned to a HireHub-only user.")]
    public string? ExternalAssigneeUserId { get; set; }

    /// <summary>The stable summary a board can act on, from the stage kind and milestone.</summary>
    [Required]
    [System.ComponentModel.Description("A stable summary to act on: InReview, Interviewing, Offered, Hired, NotSelected, Withdrawn or OnHold.")]
    public IntegrationApplicationStatusConstants Status { get; set; }
    /// <summary>The candidate-facing stage name, or a kind-based fallback.</summary>
    [Required]
    [System.ComponentModel.Description("The candidate-facing name of the current stage.")]
    public string StageLabel { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("The finer mapping: Active, Hired, Rejected, Withdrawn or OnHold.")]
    public StageKindConstants StageKind { get; set; }
    [Required]
    [System.ComponentModel.Description("The stage's milestone, from Sourced to Archived.")]
    public StageMilestoneConstants Milestone { get; set; }
    [Required]
    [System.ComponentModel.Description("When the application reached this stage (UTC).")]
    public DateTime EnteredStageAt { get; set; }
    /// <summary>When the candidate applied (the payload's <c>appliedAt</c>, else when HireHub received it).</summary>
    [Required]
    [System.ComponentModel.Description("UTC.")]
    public DateTime AppliedAt { get; set; }
    /// <summary>The reason for a rejection or withdrawal, only when the company shows outcome reasons to candidates.</summary>
    [System.ComponentModel.Description("Only when the company shows outcome reasons to candidates.")]
    public string? OutcomeReason { get; set; }
    [Required]
    [System.ComponentModel.Description("Things the candidate can do on HireHub's candidate pages (schedule an interview, respond to an offer), each with the page to send them to.")]
    public List<IntegrationApplicationPendingActionModel> PendingActions { get; set; } = [];
    /// <summary>The candidate's status page on the HireHub career site; null when the deployment has no <c>PublicSiteBaseUrl</c>.</summary>
    [System.ComponentModel.Description("The candidate's HireHub status page for this application.")]
    public string? PortalUrl { get; set; }
    /// <summary>The feed cursor: when HireHub last changed the application (every stage move does).</summary>
    [Required]
    [System.ComponentModel.Description("UTC. Moves on every change to the application, so the feed cursor is inclusive and you must treat repeats as normal.")]
    public DateTime UpdatedAt { get; set; }

    /// <summary>True when this push created the application; false for a replay and for reads.</summary>
    [Required]
    [System.ComponentModel.Description("True only on the 201 response.")]
    public bool Created { get; set; }
}

public class ListIntegrationApplicationsModel : IntegrationFeedQueryModel, IModel
{
    /// <summary>Only applications whose current status is this one.</summary>
    public IntegrationApplicationStatusConstants? Status { get; set; }
}

/// <summary>Why the candidate withdrew, kept on the stage transition: the reason of one item of <c>POST /applications:withdraw</c>.</summary>
public class WithdrawIntegrationApplicationModel : AbstractValidatableModel, IModel
{
    public const int ReasonMaxLength = DataStorage.TenantDataContext.Entity.TicketStageTransition.MaxLengthValues.Note;

    [System.ComponentModel.Description("Optional, kept in the application's history. Not shown to the candidate.")]
    public string? Reason { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if ((Reason?.Trim().Length ?? 0) > ReasonMaxLength)
            yield return new ValidationResult($"reason must be {ReasonMaxLength} characters or fewer.", [nameof(Reason)]);
    }
}

/// <summary>One item of <c>POST /applications:batch</c>: the application's own external id and the fields of one submitted application.</summary>
public class BatchIntegrationApplicationItemModel : UpsertIntegrationApplicationModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the application: 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-', case-sensitive.")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>The body of <c>POST /applications:batch</c>: up to <see cref="MaxItems"/> applications, each create-once under its own external id, applied
/// in order and looked up and written together (the way to push applications: there is no single-application write route).</summary>
public class BatchUpsertIntegrationApplicationsModel : AbstractValidatableModel, IModel
{
    public const int MaxItems = 250;

    [Required]
    [System.ComponentModel.Description("1 to 250 applications. Items are independent: one that fails does not stop or undo the others, but they are applied in order (an application can use a candidate an earlier one sent inline).")]
    public List<BatchIntegrationApplicationItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Only the envelope is validated here; every item is validated on its own so that one bad item cannot refuse the whole batch.
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("items must hold at least one application.", [nameof(Items)]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"items may hold at most {MaxItems} applications.", [nameof(Items)]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("items must not contain null.", [nameof(Items)]);
    }
}

/// <summary>The outcome of one <c>POST /applications:batch</c> or <c>POST /applications:withdraw</c> item.</summary>
public class IntegrationApplicationBatchItemResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("The external id of the item (as sent; empty when the item had none).")]
    public string ExternalId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("applications:batch: Created, Ignored (the application already existed under this id: nothing was written and the stored application is returned) or Failed. applications:withdraw: Updated (moved to its Withdrawn stage), Ignored (already hired, rejected or withdrawn: nothing was written) or Failed.")]
    public IntegrationBatchItemStatusConstants Status { get; set; }
    [System.ComponentModel.Description("The application after the write (the stored one for an ignored item); left out for a failed item.")]
    public IntegrationApplicationModel? Application { get; set; }
    [System.ComponentModel.Description("Why the item failed; left out otherwise.")]
    public IntegrationBatchErrorModel? Error { get; set; }
}

/// <summary>The answer of <c>POST /applications:batch</c> and <c>POST /applications:withdraw</c>: always 200 once the envelope is valid, one result per item in the order sent.</summary>
public class IntegrationApplicationBatchResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("One result per item, in the order sent.")]
    public List<IntegrationApplicationBatchItemResultModel> Items { get; set; } = [];
    [Required]
    [System.ComponentModel.Description("How many items were applied (created or updated) or ignored as needing nothing.")]
    public int Succeeded { get; set; }
    [Required]
    [System.ComponentModel.Description("How many items failed.")]
    public int Failed { get; set; }
}

/// <summary>One item of <c>POST /applications:withdraw</c>: the application's own external id and the optional reason, kept on the stage transition.</summary>
public class IntegrationApplicationWithdrawItemModel : WithdrawIntegrationApplicationModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the application to withdraw (the one it was submitted under).")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>The body of <c>POST /applications:withdraw</c>: up to <see cref="MaxItems"/> withdrawals, each moving the application to the pipeline's first
/// Withdrawn stage, in order. The result is an <see cref="IntegrationApplicationBatchResultModel"/>.</summary>
public class IntegrationApplicationWithdrawBatchModel : AbstractValidatableModel, IModel
{
    public const int MaxItems = 250;

    [Required]
    [System.ComponentModel.Description("1 to 250 withdrawals. Items are independent: one that fails does not stop or undo the others. An application that is already hired, rejected or withdrawn is Ignored; an id listed twice fails its second item with duplicate_in_batch.")]
    public List<IntegrationApplicationWithdrawItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Only the envelope is validated here; every item is validated on its own so that one bad item cannot refuse the whole batch.
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("items must hold at least one withdrawal.", [nameof(Items)]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"items may hold at most {MaxItems} withdrawals.", [nameof(Items)]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("items must not contain null.", [nameof(Items)]);
    }
}
