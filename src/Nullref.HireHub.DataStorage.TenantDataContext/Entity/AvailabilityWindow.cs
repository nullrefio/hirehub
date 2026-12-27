namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One stretch of time a candidate can start and finish an assignment in ("Feb 1 - Apr 30"): the element of <see cref="CandidateAvailability.Windows"/>, a jsonb array. A plain, self-contained POCO
/// declared in this project (CONVENTIONS.md A11), never sent across the wire (the service maps it to its model). Calendar dates without a time zone.
/// [ModelIgnore]: same reasoning as FilterNode's own doc comment.
/// </summary>
[ModelIgnore]
public class AvailabilityWindow
{
    public DateOnly From { get; set; }

    public DateOnly To { get; set; }
}
