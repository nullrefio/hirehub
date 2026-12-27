using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A weekly target for one number a recruiter is measured on (Chunk 62b, AGENCY-WORKFLOW-PLAN.md): "10 submittals a week". <see cref="UserId"/> null is the team default, a user id is that person's own target, which
/// overrides the team default for the same metric. Effective-dated: a row applies from <see cref="EffectiveFrom"/> until a later row for the same person and metric replaces it, so history is kept and a past week
/// is judged against the target that was in force then. A <see cref="PerWeek"/> of 0 means "no target from this date" (an explicit end, or a person exempted from the team default). A spread target is money and is only
/// visible to, and settable by, a caller with ViewRates. Nobody is a foreign key (a bare actor Guid, like every other user column). Write only through IRecruiterTargetService.
/// </summary>
public class RecruiterTarget : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The recruiter (UserAccount.UserId) the target is for; null is the team default every recruiter without their own target is held to.</summary>
    public Guid? UserId { get; set; }

    [Required]
    public RecruiterTargetMetricConstants Metric { get; set; }

    /// <summary>The target for a Monday-to-Sunday week: a count for the four counted metrics (halves are fine), money for Spread. 0 means no target from <see cref="EffectiveFrom"/>.</summary>
    [Required]
    public decimal PerWeek { get; set; }

    /// <summary>The first day the target applies (a calendar date, no time zone).</summary>
    [Required]
    public DateOnly EffectiveFrom { get; set; }
}
