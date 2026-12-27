namespace Nullref.HireHub.Services.Core.Features.Geography.Models;

/// <summary>
/// How far a ticket's candidate lives from the ticket's job facility (Chunk 68a): straight-line miles between the two ZIP centres, whole miles, never driving distance. <see cref="Status"/> says why <see cref="Miles"/> is null.
/// Response-only. Needs ViewCandidates on the ticket's job; it carries the candidate's home city and state, never the ZIP or the coordinates.
/// </summary>
public class TicketDistanceModel : IModel
{
    public string? FacilityName { get; set; }

    public string? HomeCity { get; set; }

    public string? HomeState { get; set; }

    /// <summary>Whole miles, ZIP centre to ZIP centre; 0 means the same ZIP. Null when either point is missing.</summary>
    public int? Miles { get; set; }

    [Required]
    public TicketDistanceStatusConstants Status { get; set; }

    /// <summary>Chunk 68c: true when <see cref="Miles"/> is within the company's local radius. Null when the radius is off or <see cref="Miles"/> is null.</summary>
    public bool? IsLocal { get; set; }

    /// <summary>Chunk 68c: the company's local radius, null when off.</summary>
    public int? LocalRadiusMiles { get; set; }
}
