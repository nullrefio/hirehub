using System.Diagnostics.CodeAnalysis;

namespace Nullref.HireHub.Services.Core.Features.Submittal.Models;

/// <summary>
/// One submittal: a candidate sent to a client contact for a job (Chunk 58a), with the client's answer. The presented rates are null for a caller without the ViewRates permission
/// (<see cref="CanViewRates"/> says which case it is) and also null when none were entered. Response-only.
/// </summary>
public class SubmittalModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    /// <summary>The business contact it was sent to; null when nobody was picked.</summary>
    public Guid? ClientContactId { get; set; }

    /// <summary>First and last name of that contact (a client contact, never a candidate).</summary>
    public string? ContactName { get; set; }

    public string? ContactTitle { get; set; }

    [Required]
    public DateTime SubmittedAt { get; set; }

    [Required]
    public Guid SubmittedByUserId { get; set; }

    public string? SubmittedByName { get; set; }

    public string? Note { get; set; }

    [Required]
    public bool CanViewRates { get; set; }

    public decimal? BillRatePresented { get; set; }

    public decimal? PayRatePresented { get; set; }

    [Required]
    public SubmittalStatusConstants Status { get; set; }

    public DateTime? ClientRespondedAt { get; set; }

    public string? ClientResponseNote { get; set; }
}

/// <summary>
/// A ticket's submittals, newest first, with what the record-a-submittal dialog needs: the job's facility and client, the contact to pre-select (the primary active contact of the facility, else of the
/// client) and whether the caller may see and enter rates. A ticket with no submittal is a 200 with no items. Response-only.
/// </summary>
public class TicketSubmittalsModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public bool CanViewRates { get; set; }

    public Guid? FacilityId { get; set; }

    public string? FacilityName { get; set; }

    public Guid? ClientId { get; set; }

    public string? ClientName { get; set; }

    /// <summary>The contact the dialog pre-selects; null when the job has no facility or the client has no primary contact.</summary>
    public Guid? SuggestedContactId { get; set; }

    [Required]
    public List<SubmittalModel> Items { get; set; } = [];
}

/// <summary>
/// What the person sending a candidate to a client supplies: the contact, a note and (with ViewRates) the rates presented. Used as the body of <c>POST tickets/{id}/submittals</c> and as the optional
/// <c>submittal</c> of a stage move into a Submitted-to-client stage. Everything is optional: a missing contact falls back to the facility's primary contact. Rates are only accepted from a caller with ViewRates
/// (403 <c>view_rates_required</c> otherwise).
/// </summary>
public class SubmittalDetailsModel : AbstractValidatableModel, IModel
{
    public const decimal MaxRate = 100000m;

    public Guid? ClientContactId { get; set; }

    public string? Note { get; set; }

    public decimal? BillRatePresented { get; set; }

    public decimal? PayRatePresented { get; set; }

    /// <summary>True when any rate carries a value. A method, not a property, so it is not part of the request schema.</summary>
    public bool HasAnyRate() => BillRatePresented != null || PayRatePresented != null;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Note != null && Note.Trim().Length > TenantDataContext.Entity.Submittal.MaxLengthValues.Note)
            yield return new ValidationResult($"The note must be {TenantDataContext.Entity.Submittal.MaxLengthValues.Note} characters or fewer.", [nameof(Note)]);

        if (BillRatePresented is { } bill && (bill < 0 || bill > MaxRate))
            yield return new ValidationResult($"The bill rate must be between 0 and {MaxRate:0}.", [nameof(BillRatePresented)]);

        if (PayRatePresented is { } pay && (pay < 0 || pay > MaxRate))
            yield return new ValidationResult($"The pay rate must be between 0 and {MaxRate:0}.", [nameof(PayRatePresented)]);
    }
}

/// <summary>The body of <c>PUT tickets/{id}/submittals/{submittalId}/status</c>: where the submittal stands now and, optionally, what the client said.</summary>
public class UpdateSubmittalStatusModel : AbstractValidatableModel, IModel
{
    [Required]
    public SubmittalStatusConstants Status { get; set; }

    public string? ResponseNote { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (!Enum.IsDefined(Status))
            yield return new ValidationResult("Unknown status.", [nameof(Status)]);

        if (ResponseNote != null && ResponseNote.Trim().Length > TenantDataContext.Entity.Submittal.MaxLengthValues.ResponseNote)
            yield return new ValidationResult($"The note must be {TenantDataContext.Entity.Submittal.MaxLengthValues.ResponseNote} characters or fewer.", [nameof(ResponseNote)]);
    }
}

/// <summary>
/// Filter and paging for <c>GET submittals</c> (Chunk 58b). Every filter is optional and they are ANDed. <c>Search</c> (inherited) matches the candidate's name, the job title, the facility or the client, case-insensitively.
/// <c>From</c> is inclusive and <c>To</c> exclusive (both on the time the submittal was sent). Implements <see cref="IValidatableObject"/> directly, like <c>ClientListQueryModel</c>.
/// </summary>
public class SubmittalListQueryModel : PagingCriteriaModel, IValidatableObject
{
    /// <summary>Only submittals the caller sent, or on candidates assigned to the caller or on jobs they run (the same "mine" as My Desk).</summary>
    public bool? Mine { get; set; }

    /// <summary>Only submittals still waiting for the client (Sent or Client reviewing), of any age.</summary>
    public bool? Awaiting { get; set; }

    /// <summary>Only the waiting submittals sent more than <c>Company.SubmittalFeedbackHours</c> hours ago: the ones marked "No reply".</summary>
    public bool? NoReply { get; set; }

    public SubmittalStatusConstants? Status { get; set; }

    /// <summary>Only submittals for jobs at this client's facilities.</summary>
    public Guid? ClientId { get; set; }

    public DateTime? From { get; set; }

    public DateTime? To { get; set; }

    [ExcludeFromCodeCoverage]
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}

/// <summary>
/// One row of the Submittals list (Chunk 58b): who was sent where, to whom, when, what the client said, and how long it has been waiting. Never carries a rate (open the ticket for those, behind ViewRates). Response-only.
/// </summary>
public class SubmittalListItemModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public Guid? FacilityId { get; set; }

    public string? FacilityName { get; set; }

    public Guid? ClientId { get; set; }

    public string? ClientName { get; set; }

    public Guid? ClientContactId { get; set; }

    /// <summary>First and last name of the client contact it was sent to (a business contact, never a candidate).</summary>
    public string? ContactName { get; set; }

    [Required]
    public DateTime SubmittedAt { get; set; }

    [Required]
    public Guid SubmittedByUserId { get; set; }

    public string? SubmittedByName { get; set; }

    [Required]
    public SubmittalStatusConstants Status { get; set; }

    public DateTime? ClientRespondedAt { get; set; }

    /// <summary>What the client said, when someone recorded it (so a status change from the list can keep it).</summary>
    public string? ClientResponseNote { get; set; }

    /// <summary>Still waiting for the client (Sent or Client reviewing).</summary>
    [Required]
    public bool IsAwaiting { get; set; }

    /// <summary>Waiting and sent more than the company's feedback window ago: shown as "No reply 3d". Text and icon on the page, never colour alone.</summary>
    [Required]
    public bool IsNoReply { get; set; }

    /// <summary>Whole days since it was sent while it is still waiting; null once the client has answered or it was withdrawn.</summary>
    public int? DaysWaiting { get; set; }
}

/// <summary>
/// One earlier submittal of the same candidate to the same client, inside the company's ownership window (Chunk 58c). "Same candidate" is the same candidate record or another record with the same email address. A withdrawn
/// submittal never appears. <see cref="Message"/> is the sentence to show as it is: "Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job)". Response-only.
/// </summary>
public class SubmittalDuplicateModel : IModel
{
    [Required]
    public Guid SubmittalId { get; set; }

    [Required]
    public DateTime SubmittedAt { get; set; }

    [Required]
    public Guid SubmittedByUserId { get; set; }

    public string? SubmittedByName { get; set; }

    public string? ClientName { get; set; }

    public string? FacilityName { get; set; }

    /// <summary>The job it was sent for; null when that job is confidential and the caller may not see it.</summary>
    public string? JobTitle { get; set; }

    [Required]
    public SubmittalStatusConstants Status { get; set; }

    /// <summary>True when it is an earlier submittal of this very ticket (the same candidate and job sent again), so the ticket's own Submittals list already shows it.</summary>
    [Required]
    public bool IsThisTicket { get; set; }

    /// <summary>True when it was found through another candidate record with the same email address, not the candidate's own record.</summary>
    [Required]
    public bool MatchedByEmail { get; set; }

    [Required]
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// The answer to "has anyone here already sent this candidate to this client?" for a ticket (Chunk 58c): the earlier submittals inside the window (newest first, at most 5), the window and whether the company refuses a
/// duplicate (<see cref="IsBlocked"/>) or only warns. A ticket whose job has no client is a 200 with no items. Response-only.
/// </summary>
public class SubmittalDuplicateCheckModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    public Guid? ClientId { get; set; }

    public string? ClientName { get; set; }

    /// <summary><c>Company.SubmittalOwnershipDays</c>.</summary>
    [Required]
    public int OwnershipDays { get; set; }

    /// <summary><c>Company.BlockDuplicateSubmittals</c>: when true and <see cref="Items"/> is not empty, submitting is refused (422 <c>transition_rule_failed</c>); otherwise the UI only warns.</summary>
    [Required]
    public bool BlockDuplicates { get; set; }

    /// <summary>True when submitting now would be refused: the company blocks duplicates and there is at least one.</summary>
    [Required]
    public bool IsBlocked { get; set; }

    [Required]
    public List<SubmittalDuplicateModel> Items { get; set; } = [];
}
