namespace Nullref.HireHub.Services.Core.Features.StaffAction.Utilities;

/// <summary>Constants and pure rules shared by the staff action token service and the notifier (Chunk 51).</summary>
public static class StaffActionRules
{
    /// <summary>How long a link lives.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(72);

    /// <summary>Most emails one event may send (a tenant with a huge approver group gets the first ones, in name order).</summary>
    public const int MaxRecipientsPerEvent = 25;

    /// <summary>The stage a one-click "advance" moves a ticket to: the very next stage of the pipeline, and only when both the
    /// current stage and that next stage are Active. Anything else (an on-hold, hired, rejected or withdrawn stage on either
    /// side, or no next stage) stays in the app, where the reasons, openings and rules those moves need can be handled.</summary>
    public static TenantDataContext.Entity.PipelineStage? FindAdvanceTarget(IEnumerable<TenantDataContext.Entity.PipelineStage> stages, Guid currentStageId)
    {
        var ordered = stages.OrderBy(x => x.Ordinal).ToList();
        var current = ordered.FirstOrDefault(x => x.Id == currentStageId);
        if (current == null || current.Kind != StageKindConstants.Active)
            return null;

        var next = ordered.FirstOrDefault(x => x.Ordinal > current.Ordinal);
        return next is { Kind: StageKindConstants.Active } ? next : null;
    }

    /// <summary>The address part of the link: <c>{baseUrl}/act/{slug}#token={token}</c>, plus an optional decision hint the
    /// page uses to pre-select a button (it never acts on it).</summary>
    public static string BuildLink(string baseUrl, string slug, string token, StaffActionDecisionConstants? decisionHint = null)
    {
        var link = $"{baseUrl.TrimEnd('/')}/act/{slug}#token={token}";
        return decisionHint == null ? link : $"{link}&decision={decisionHint.Value.ToString().ToLowerInvariant()}";
    }
}
