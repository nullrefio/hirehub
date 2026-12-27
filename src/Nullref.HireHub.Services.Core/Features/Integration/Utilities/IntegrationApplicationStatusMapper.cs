using System.Linq.Expressions;

namespace Nullref.HireHub.Services.Core.Features.Integration.Utilities;

/// <summary>
/// The one definition of an application's client-facing status (INTEGRATION-API-SPEC.md 6.5), from the current stage's
/// <see cref="StageKindConstants"/> and <see cref="StageMilestoneConstants"/> and never from its name:
/// Active + (Sourced, Applied, ApplicationReview, Screen, Assessment) = InReview; Active + (Interview, Onsite) =
/// Interviewing; Active + Offer = Offered; Hired = Hired; Rejected = NotSelected; Withdrawn = Withdrawn; OnHold = OnHold.
/// An Active stage on a milestone the table does not name (Hired or Archived; the stage editor does not forbid them) is
/// InReview: the neutral reading. <see cref="Matches"/> is the same rule as an expression for the feed's status filter, so
/// the filter runs in the database; a test proves the two agree for every kind and milestone.
/// </summary>
public static class IntegrationApplicationStatusMapper
{
    public static IntegrationApplicationStatusConstants Map(StageKindConstants kind, StageMilestoneConstants milestone) => kind switch
    {
        StageKindConstants.Hired => IntegrationApplicationStatusConstants.Hired,
        StageKindConstants.Rejected => IntegrationApplicationStatusConstants.NotSelected,
        StageKindConstants.Withdrawn => IntegrationApplicationStatusConstants.Withdrawn,
        StageKindConstants.OnHold => IntegrationApplicationStatusConstants.OnHold,
        _ => milestone switch
        {
            StageMilestoneConstants.Interview or StageMilestoneConstants.Onsite => IntegrationApplicationStatusConstants.Interviewing,
            StageMilestoneConstants.Offer => IntegrationApplicationStatusConstants.Offered,
            _ => IntegrationApplicationStatusConstants.InReview,
        },
    };

    /// <summary>The tickets whose current stage maps to <paramref name="status"/> (see <see cref="Map"/>).</summary>
    public static Expression<Func<TenantDataContext.Entity.Ticket, bool>> Matches(IntegrationApplicationStatusConstants status) => status switch
    {
        IntegrationApplicationStatusConstants.Hired => x => x.CurrentStage!.Kind == StageKindConstants.Hired,
        IntegrationApplicationStatusConstants.NotSelected => x => x.CurrentStage!.Kind == StageKindConstants.Rejected,
        IntegrationApplicationStatusConstants.Withdrawn => x => x.CurrentStage!.Kind == StageKindConstants.Withdrawn,
        IntegrationApplicationStatusConstants.OnHold => x => x.CurrentStage!.Kind == StageKindConstants.OnHold,
        IntegrationApplicationStatusConstants.Interviewing => x => x.CurrentStage!.Kind == StageKindConstants.Active
            && (x.CurrentStage!.Milestone == StageMilestoneConstants.Interview || x.CurrentStage!.Milestone == StageMilestoneConstants.Onsite),
        IntegrationApplicationStatusConstants.Offered => x => x.CurrentStage!.Kind == StageKindConstants.Active
            && x.CurrentStage!.Milestone == StageMilestoneConstants.Offer,
        _ => x => x.CurrentStage!.Kind == StageKindConstants.Active
            && x.CurrentStage!.Milestone != StageMilestoneConstants.Interview
            && x.CurrentStage!.Milestone != StageMilestoneConstants.Onsite
            && x.CurrentStage!.Milestone != StageMilestoneConstants.Offer,
    };
}
