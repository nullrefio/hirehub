namespace Nullref.HireHub.Services.Core.Features.Assignment.Models;

/// <summary>
/// One open job that fits a clinician whose assignment is ending (Chunk 54c). <see cref="Reasons"/> says why in plain words ("ICU", "TX licence", "Nights", "Starts 3 days after the end date"), best reason first;
/// the list is already ranked. The model has no pay, bill rate or margin field and says nothing about the person beyond their work preferences and credentials, whatever the caller's permissions. Response-only.
/// </summary>
public class RedeployMatchModel : IModel
{
    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    public string? Facility { get; set; }

    public string? Location { get; set; }

    public string? Specialty { get; set; }

    public string? Shift { get; set; }

    public DateOnly? StartDate { get; set; }

    public int? DurationWeeks { get; set; }

    /// <summary>Whole days from the ending assignment's last day to this job's start date (1 = the day after). Null when the job has no start date. Negative when it starts before the assignment ends.</summary>
    public int? StartsDaysAfterEnd { get; set; }

    /// <summary>Why the job is on the list, in plain words, for people to read as a line ("ICU • TX licence • Nights • Starts 3 days after the end date"). Never empty: a job with no reason is not listed.</summary>
    [Required]
    public List<string> Reasons { get; set; } = [];

    /// <summary>True when the clinician already has a ticket for this job (any stage): "Add to pipeline" then does nothing but return it.</summary>
    [Required]
    public bool InPipeline { get; set; }

    /// <summary>The existing ticket when <see cref="InPipeline"/>.</summary>
    public Guid? TicketId { get; set; }
}

/// <summary>The newest "what's next?" outcome logged for an ending assignment (Chunk 54c). Response-only.</summary>
public class RedeployOutcomeModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid AssignmentId { get; set; }

    [Required]
    public RedeployOutcomeConstants Outcome { get; set; }

    public string? Note { get; set; }

    [Required]
    public Guid RecordedByUserId { get; set; }

    public string? RecordedByName { get; set; }

    [Required]
    public DateTime RecordedAt { get; set; }
}

/// <summary>One row of the ending-soon queue (Chunk 54c): an Active assignment with <see cref="DaysLeft"/> days to go, the top three open jobs that fit the clinician and the newest outcome logged, if any. Response-only.</summary>
public class EndingSoonAssignmentModel : IModel
{
    [Required]
    public Guid AssignmentId { get; set; }

    /// <summary>The ticket the clinician was hired on; the assignment is edited through it (the extend dialog takes this id).</summary>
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

    public string? Facility { get; set; }

    public string? Shift { get; set; }

    [Required]
    public DateOnly StartDate { get; set; }

    /// <summary>The last day worked, inclusive.</summary>
    [Required]
    public DateOnly EndDate { get; set; }

    /// <summary>Whole days from today to the end date: 0 on the last day.</summary>
    [Required]
    public int DaysLeft { get; set; }

    [Required]
    public int ExtensionCount { get; set; }

    /// <summary>True when the matches used the clinician's own availability and preferences; false when there are none on file and the matches rest on the current job's specialty (and the credentials in the wallet).</summary>
    [Required]
    public bool UsedAvailability { get; set; }

    /// <summary>The best three open jobs the caller may see, best first. Empty when none fit.</summary>
    [Required]
    public List<RedeployMatchModel> Matches { get; set; } = [];

    /// <summary>Staff-only (Chunk 67b): one line for each Do Not Return that kept an open job off the list, "Not matched at St. Mary's: Do Not Return". Empty when none.</summary>
    [Required]
    public List<string> DoNotReturnNotes { get; set; } = [];

    public RedeployOutcomeModel? LastOutcome { get; set; }
}

/// <summary>The ending-soon queue (<c>GET assignments/ending-soon</c>, Chunk 54c): Active assignments whose last day falls between today and today plus <see cref="Days"/>, soonest first. Response-only.</summary>
public class EndingSoonModel : IModel
{
    [Required]
    public DateOnly Today { get; set; }

    /// <summary>The look-ahead that was applied (1 to 90, 28 by default).</summary>
    [Required]
    public int Days { get; set; }

    [Required]
    public List<EndingSoonAssignmentModel> Items { get; set; } = [];

    /// <summary>True when more assignments qualify than the most rows returned.</summary>
    [Required]
    public bool Truncated { get; set; }
}

/// <summary>The body of <c>POST assignments/{id}/redeploy</c>: the open job to add the clinician to.</summary>
public class RedeployModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid JobId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (JobId == Guid.Empty)
            yield return new ValidationResult("A job is required.", [nameof(JobId)]);
    }
}

/// <summary>The answer of <c>POST assignments/{id}/redeploy</c>. <see cref="Created"/> is false when the clinician already had a ticket for the job: that one is returned and nothing was added.</summary>
public class RedeployResultModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public bool Created { get; set; }
}

/// <summary>The body of <c>POST assignments/{id}/redeploy-outcome</c>: what came of asking the clinician, and an optional note (500 characters at most).</summary>
public class RecordRedeployOutcomeModel : AbstractValidatableModel, IModel
{
    [Required]
    public RedeployOutcomeConstants Outcome { get; set; }

    public string? Note { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (!Enum.IsDefined(Outcome))
            yield return new ValidationResult("Choose Not interested, Extending or Placed elsewhere.", [nameof(Outcome)]);

        if (Note != null && Note.Trim().Length > TenantDataContext.Entity.AssignmentRedeployOutcome.MaxLengthValues.Note)
            yield return new ValidationResult($"The note must be {TenantDataContext.Entity.AssignmentRedeployOutcome.MaxLengthValues.Note} characters or fewer.", [nameof(Note)]);
    }
}
