using System.ComponentModel.DataAnnotations;

namespace Nullref.HireHub.Services.Core.Features.Integration.Models;

/// <summary>
/// One placement of a candidate you submitted, read-only (<c>GET /assignments</c>): the dates the person works and where it stands. Deliberately small: no pay or bill rates, no facility or shift,
/// and nothing about the people involved. It is created by HireHub when the application reaches a Hired stage and kept up to date by the recruiters there; your system never writes it.
/// </summary>
public class IntegrationAssignmentModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the application this placement came from.")]
    public string ApplicationExternalId { get; set; } = string.Empty;

    [System.ComponentModel.Description("Your id for the candidate, when you sent the candidate through /candidates. Empty when HireHub does not know one.")]
    public string? CandidateExternalId { get; set; }

    [System.ComponentModel.Description("Your id for the job, when the job is one you own. Empty for a job HireHub published itself.")]
    public string? JobExternalId { get; set; }

    [Required]
    [System.ComponentModel.Description("Scheduled (not started yet), Active, Completed, EndedEarly or Cancelled. The first three follow from the dates and change by themselves; the last two are set by a recruiter.")]
    public AssignmentStatusConstants Status { get; set; }

    [Required]
    [System.ComponentModel.Description("The first day of the placement.")]
    public DateOnly StartDate { get; set; }

    [Required]
    [System.ComponentModel.Description("The last day of the placement, inclusive. It moves later when the placement is extended and earlier when it ends early.")]
    public DateOnly EndDate { get; set; }

    [Required]
    [System.ComponentModel.Description("How many times the placement has been extended.")]
    public int ExtensionCount { get; set; }

    [Required]
    [System.ComponentModel.Description("When the placement last changed (UTC). Feed order and the cursor for updatedSince.")]
    public DateTime UpdatedAt { get; set; }
}

public class ListIntegrationAssignmentsModel : IntegrationFeedQueryModel, IModel
{
    /// <summary>Only placements in this status (derived from the dates for Scheduled, Active and Completed).</summary>
    public AssignmentStatusConstants? Status { get; set; }
}
