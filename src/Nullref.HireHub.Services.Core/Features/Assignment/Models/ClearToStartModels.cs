using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Models;

/// <summary>
/// <c>GET assignments/clear-to-start</c> (Chunk 64b): the scheduled assignments starting within <see cref="Days"/> days whose job's required credentials are not all ready, soonest start first, with the gross profit at stake.
/// Credentials are judged against the assignment's real end (a credential that expires before the last day counts as not ready). Money is filled only for a caller with ViewRates. Response-only.
/// </summary>
public class ClearToStartModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly Today { get; set; }

    [Required]
    public int Days { get; set; }

    /// <summary>True when the caller lacks ViewRates: every money field is null.</summary>
    [Required]
    public bool RatesHidden { get; set; }

    /// <summary>The GP of the whole assignments listed (all rows, also those cut by <see cref="Truncated"/>); null without ViewRates or when no row has usable rates.</summary>
    public decimal? TotalGpAtRisk { get; set; }

    /// <summary>The list was cut at the safety cap of rows.</summary>
    [Required]
    public bool Truncated { get; set; }

    [Required]
    public List<ClearToStartItemModel> Items { get; set; } = [];
}

/// <summary>One scheduled start whose required credentials are not all ready. States the credential types and the reasons only, never a document number, state or file.</summary>
public class ClearToStartItemModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid AssignmentId { get; set; }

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

    public string? ClientName { get; set; }

    [Required]
    public DateOnly StartDate { get; set; }

    [Required]
    public DateOnly EndDate { get; set; }

    /// <summary>Whole days from today (UTC) to the start date; at least 1.</summary>
    [Required]
    public int DaysToStart { get; set; }

    /// <summary>How many credentials the job requires.</summary>
    [Required]
    public int Required { get; set; }

    /// <summary>How many of them are ready for the whole assignment.</summary>
    [Required]
    public int Satisfied { get; set; }

    [Required]
    public List<CredentialReadinessMissingModel> Missing { get; set; } = [];

    /// <summary>The GP of the whole assignment (start to end date); null without ViewRates or without usable rates.</summary>
    public decimal? GpOverAssignment { get; set; }
}
