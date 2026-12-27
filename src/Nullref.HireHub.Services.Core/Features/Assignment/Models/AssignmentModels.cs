namespace Nullref.HireHub.Services.Core.Features.Assignment.Models;

/// <summary>One recorded extension of an assignment: the end date it had, the later one it moved to, who did it and why. Response-only.</summary>
public class AssignmentExtensionModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public DateOnly PreviousEndDate { get; set; }

    [Required]
    public DateOnly NewEndDate { get; set; }

    [Required]
    public Guid CreatedByUserId { get; set; }

    public string? CreatedByName { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    public string? Note { get; set; }

    /// <summary>Chunk 62a: the rates the extension changed from and to (the new ones apply from the day after <see cref="PreviousEndDate"/>). All four are null when the extension changed no rate and for a caller without the ViewRates permission.</summary>
    public decimal? PreviousPayRate { get; set; }

    public decimal? PreviousBillRate { get; set; }

    public decimal? NewPayRate { get; set; }

    public decimal? NewBillRate { get; set; }
}

/// <summary>
/// A placement after Hired (Chunk 54a): who works where, from when to when. <see cref="Status"/> is derived from the dates on read (Scheduled, Active, Completed) unless the assignment was
/// ended early or cancelled. <see cref="EndDate"/> is the last day worked, inclusive. The rate fields and the two margins are null for a caller without the ViewRates permission
/// (<see cref="CanViewRates"/> says which case it is) and also null when no rate was entered. Response-only.
/// </summary>
public class AssignmentModel : IModel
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

    /// <summary>The facility's name as text; the same as the facility record's name once <see cref="FacilityId"/> is set.</summary>
    public string? Facility { get; set; }

    /// <summary>Chunk 57a: the facility record the assignment is worked at, or null when it is only text.</summary>
    public Guid? FacilityId { get; set; }

    public Guid? ClientId { get; set; }

    public string? ClientName { get; set; }

    public string? Shift { get; set; }

    [Required]
    public DateOnly StartDate { get; set; }

    [Required]
    public DateOnly EndDate { get; set; }

    /// <summary>Both ends counted.</summary>
    [Required]
    public int DurationDays { get; set; }

    [Required]
    public AssignmentStatusConstants Status { get; set; }

    /// <summary>The reason given when the assignment was ended early or cancelled.</summary>
    public string? EndReason { get; set; }

    /// <summary>For an assignment ended early: the end date it was due to have (extensions included) before it was cut short, so "planned" can be shown beside the last day worked. Null otherwise.</summary>
    public DateOnly? PlannedEndDate { get; set; }

    /// <summary>Chunk 67a: the UTC moment the assignment was cancelled or ended early was recorded. Null otherwise, and on rows from before the chunk.</summary>
    public DateTime? CancelledAt { get; set; }

    /// <summary>Chunk 67a: who called it off; null otherwise and on rows from before the chunk ("Unknown").</summary>
    public AssignmentCancelledByConstants? CancelledBy { get; set; }

    public Guid? CancellationReasonId { get; set; }

    /// <summary>Chunk 67a: the name of the reason, kept even when the reason is retired later.</summary>
    public string? CancellationReasonName { get; set; }

    public decimal? GuaranteedHoursPerWeek { get; set; }

    /// <summary>False when the rate fields below were withheld because the caller lacks ViewRates.</summary>
    [Required]
    public bool CanViewRates { get; set; }

    public decimal? PayRate { get; set; }

    public decimal? BillRate { get; set; }

    public AssignmentRatePeriodConstants? RatePeriod { get; set; }

    /// <summary>Bill rate minus pay rate per hour; null unless both rates and the period are known (a weekly period also needs the guaranteed hours).</summary>
    public decimal? MarginPerHour { get; set; }

    /// <summary>Margin for the whole assignment, from the guaranteed hours and the dates: an estimate, not hours worked.</summary>
    public decimal? MarginPerAssignment { get; set; }

    /// <summary>The number of extensions, oldest history first in <see cref="Extensions"/>.</summary>
    [Required]
    public int ExtensionCount { get; set; }

    [Required]
    public List<AssignmentExtensionModel> Extensions { get; set; } = [];

    [Required]
    public DateTime CreatedAt { get; set; }

    [Required]
    public DateTime UpdatedAt { get; set; }
}

/// <summary>What the job would give a new assignment, for the "Record assignment" form when none was created automatically. The dates are null when the job has no start date or duration.</summary>
public class AssignmentSuggestionModel : IModel
{
    public string? Facility { get; set; }

    /// <summary>Chunk 57a: the job's facility record, so the form can pre-select it.</summary>
    public Guid? FacilityId { get; set; }

    public string? Shift { get; set; }

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}

/// <summary><c>GET tickets/{id}/assignment</c>: the ticket's assignment (null when there is none) and, when the ticket is Hired and has none, <see cref="CanRecord"/> with what the job suggests. Response-only.</summary>
public class TicketAssignmentModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    public AssignmentModel? Assignment { get; set; }

    /// <summary>True when the ticket sits in a Hired-kind stage and has no assignment (the job had no start date or duration, or the effect is not configured), so staff can record one by hand.</summary>
    [Required]
    public bool CanRecord { get; set; }

    public AssignmentSuggestionModel? Suggestion { get; set; }
}

/// <summary>The fields an assignment's create and edit forms share. Rates are optional and only accepted from a caller with ViewRates (403 <c>view_rates_required</c> otherwise).</summary>
public abstract class AssignmentDetailsModel : AbstractValidatableModel
{
    public const int MaxHoursPerWeek = 168;
    public const decimal MaxRate = 100000m;

    /// <summary>The facility as text. Ignored when <see cref="FacilityId"/> is set (the text is then the facility's name). A bare string with no id still works, so callers from before facilities keep working.</summary>
    public string? Facility { get; set; }

    /// <summary>Chunk 57a: the facility record. An edit is a full replace: leaving it out clears the record and keeps only the text. 422 <c>facility_not_found</c> / <c>facility_inactive</c>.</summary>
    public Guid? FacilityId { get; set; }

    public string? Shift { get; set; }

    [Required]
    public DateOnly StartDate { get; set; }

    /// <summary>Hours per week the clinician is guaranteed, above 0 and at most 168.</summary>
    public decimal? GuaranteedHoursPerWeek { get; set; }

    public decimal? PayRate { get; set; }

    public decimal? BillRate { get; set; }

    /// <summary>Required when a pay rate or a bill rate is given.</summary>
    public AssignmentRatePeriodConstants? RatePeriod { get; set; }

    /// <summary>True when any rate field carries a value (the service refuses those from a caller without ViewRates). A method, not a property, so it is not part of the request schema.</summary>
    public bool HasAnyRate() => PayRate != null || BillRate != null || RatePeriod != null;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Facility != null && Facility.Trim().Length > TenantDataContext.Entity.Assignment.MaxLengthValues.Facility)
            yield return new ValidationResult($"Facility must be {TenantDataContext.Entity.Assignment.MaxLengthValues.Facility} characters or fewer.", [nameof(Facility)]);

        if (Shift != null && Shift.Trim().Length > TenantDataContext.Entity.Assignment.MaxLengthValues.Shift)
            yield return new ValidationResult($"Shift must be {TenantDataContext.Entity.Assignment.MaxLengthValues.Shift} characters or fewer.", [nameof(Shift)]);

        if (StartDate == default)
            yield return new ValidationResult("A start date is required.", [nameof(StartDate)]);

        if (GuaranteedHoursPerWeek is { } hours && (hours <= 0 || hours > MaxHoursPerWeek))
            yield return new ValidationResult($"Guaranteed hours per week must be above 0 and at most {MaxHoursPerWeek}.", [nameof(GuaranteedHoursPerWeek)]);

        if (PayRate is { } pay && (pay < 0 || pay > MaxRate))
            yield return new ValidationResult($"The pay rate must be between 0 and {MaxRate:0}.", [nameof(PayRate)]);

        if (BillRate is { } bill && (bill < 0 || bill > MaxRate))
            yield return new ValidationResult($"The bill rate must be between 0 and {MaxRate:0}.", [nameof(BillRate)]);

        if ((PayRate != null || BillRate != null) && RatePeriod == null)
            yield return new ValidationResult("Say whether the rates are hourly or weekly.", [nameof(RatePeriod)]);
    }
}

/// <summary>The body of <c>POST tickets/{id}/assignment</c>: records an assignment by hand for a Hired ticket that has none. The end date is the last day worked and cannot be before the start date.</summary>
public class CreateAssignmentModel : AssignmentDetailsModel, IModel
{
    [Required]
    public DateOnly EndDate { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (EndDate == default)
            yield return new ValidationResult("An end date is required.", [nameof(EndDate)]);
        else if (StartDate != default && EndDate < StartDate)
            yield return new ValidationResult("The end date cannot be before the start date.", [nameof(EndDate)]);
    }
}

/// <summary>The body of <c>PUT tickets/{id}/assignment</c>: the editable fields. The end date is not one of them (use extend or end early, which keep the history). Null rate fields are left alone for a
/// caller without ViewRates and clear the stored value for one with it.</summary>
public class UpdateAssignmentModel : AssignmentDetailsModel, IModel
{
}

/// <summary>The body of <c>POST tickets/{id}/assignment/extend</c>: the new, later end date and an optional note.</summary>
public class ExtendAssignmentModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly NewEndDate { get; set; }

    public string? Note { get; set; }

    /// <summary>Chunk 62a: the pay rate from the day after the current end date, when the extension changes it (rates often change at an extension). Needs ViewRates (403 <c>view_rates_required</c>) and an assignment that already has a rate period (422 <c>rate_period_missing</c>); leave both rate fields out to keep the rates. A value equal to the current rate is not a change.</summary>
    public decimal? NewPayRate { get; set; }

    /// <summary>Chunk 62a: the bill rate from the day after the current end date; see <see cref="NewPayRate"/>.</summary>
    public decimal? NewBillRate { get; set; }

    /// <summary>True when a new rate is given. A method, not a property, so it is not part of the request schema.</summary>
    public bool HasAnyNewRate() => NewPayRate != null || NewBillRate != null;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (NewEndDate == default)
            yield return new ValidationResult("A new end date is required.", [nameof(NewEndDate)]);

        if (NewPayRate is { } pay && (pay < 0 || pay > AssignmentDetailsModel.MaxRate))
            yield return new ValidationResult($"The pay rate must be between 0 and {AssignmentDetailsModel.MaxRate:0}.", [nameof(NewPayRate)]);

        if (NewBillRate is { } bill && (bill < 0 || bill > AssignmentDetailsModel.MaxRate))
            yield return new ValidationResult($"The bill rate must be between 0 and {AssignmentDetailsModel.MaxRate:0}.", [nameof(NewBillRate)]);

        if (Note != null && Note.Trim().Length > TenantDataContext.Entity.AssignmentExtension.MaxLengthValues.Note)
            yield return new ValidationResult($"The note must be {TenantDataContext.Entity.AssignmentExtension.MaxLengthValues.Note} characters or fewer.", [nameof(Note)]);
    }
}

/// <summary>The body of <c>POST tickets/{id}/assignment/end-early</c>: the last day worked, who called it off, the reason from the catalog (Chunk 67a) and why in words (3 to 500 characters). Who and the reason are nullable in C# so that a missing value is a validation error, not a silent 0.</summary>
public class EndAssignmentEarlyModel : AbstractValidatableModel, IModel
{
    public const int MinReasonLength = 3;

    [Required]
    public DateOnly LastDay { get; set; }

    [Required]
    public string Reason { get; set; } = string.Empty;

    [Required(ErrorMessage = "Say who called it off.")]
    public AssignmentCancelledByConstants? CancelledBy { get; set; }

    [Required(ErrorMessage = "Pick a reason.")]
    public Guid? CancellationReasonId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (LastDay == default)
            yield return new ValidationResult("The last day worked is required.", [nameof(LastDay)]);

        var length = Reason?.Trim().Length ?? 0;
        if (length < MinReasonLength || length > TenantDataContext.Entity.Assignment.MaxLengthValues.EndReason)
            yield return new ValidationResult($"The reason must be {MinReasonLength} to {TenantDataContext.Entity.Assignment.MaxLengthValues.EndReason} characters.", [nameof(Reason)]);
    }
}

/// <summary>The body of <c>POST tickets/{id}/assignment/cancel</c>: who called it off and the reason from the catalog (Chunk 67a, both required), plus an optional reason in words.</summary>
public class CancelAssignmentModel : AbstractValidatableModel, IModel
{
    public string? Reason { get; set; }

    [Required(ErrorMessage = "Say who called it off.")]
    public AssignmentCancelledByConstants? CancelledBy { get; set; }

    [Required(ErrorMessage = "Pick a reason.")]
    public Guid? CancellationReasonId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Reason != null && Reason.Trim().Length > TenantDataContext.Entity.Assignment.MaxLengthValues.EndReason)
            yield return new ValidationResult($"The reason must be {TenantDataContext.Entity.Assignment.MaxLengthValues.EndReason} characters or fewer.", [nameof(Reason)]);
    }
}
