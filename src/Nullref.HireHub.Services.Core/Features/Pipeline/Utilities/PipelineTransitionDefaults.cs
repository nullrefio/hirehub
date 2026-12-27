using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

/// <summary>One transition of a pipeline's workflow: a short verb label and where it goes. <see cref="FromStageId"/> null means
/// "from any Active-kind stage" (JIRA's "Any status" transition), so Reject and Withdraw need one arrow per target rather than one
/// per source stage. <see cref="CreatesAssignment"/> (Chunk 54a) is true for the transitions into a Hired-kind stage: the persisted row gets a
/// CreateAssignment effect, so hiring creates the placement record. <see cref="CreatesSubmittal"/> (Chunk 58a) is true for the forward moves into a ClientSubmitted-milestone stage: the persisted row gets a
/// CreateSubmittal effect, so sending the candidate to the client records the submittal.</summary>
public sealed record DefaultTransition(string Name, Guid? FromStageId, Guid ToStageId, bool CreatesAssignment = false, bool CreatesSubmittal = false);

/// <summary>
/// The default workflow of a pipeline, derived from its stages by Kind, Milestone and Ordinal, never by Name. The ONE definition
/// of "a sensible hiring workflow": tenant provisioning, the setup wizard's templates, PipelineService's stage edits, the
/// on-the-fly fallback for pipelines that have no persisted transitions yet, and the workflow endpoint all use it.
///
/// The rules, in the order they are generated (when two rules produce the same from/to pair the FIRST one keeps the pair and its
/// name, so "Extend offer" wins over "Advance" for the stage before Offer):
///   Extend offer  every Active stage at or after the Interview milestone and before an Offer-milestone stage -> that Offer stage.
///   Renegotiate   an Offer-milestone stage -> the last Interview/Onsite-milestone stage before it.
///   Accept offer  an Offer-milestone stage -> each Hired-kind stage. Hired is reachable ONLY from the Offer stage. A pipeline with
///                 no Offer-milestone stage gets "Hire" from its last Active stage instead, or nobody could ever be hired.
///   Advance       each Active stage -> the next Active stage by Ordinal.
///   Send back     each Active stage except the first -> the previous Active stage.
///   Fast-track    the first Active stage -> every later Interview/Onsite-milestone stage; a Screen-milestone stage -> every later
///                 Active stage that is not an Offer-milestone stage (never straight into Offer).
///   Reject        any Active-kind stage (FromStageId null) -> each Rejected-kind stage; an OnHold stage -> each Rejected stage too.
///   Withdraw      any Active-kind stage (FromStageId null) -> each Withdrawn-kind stage; an OnHold stage -> each Withdrawn stage too.
///   Put on hold   any Active-kind stage (FromStageId null) -> each OnHold-kind stage.
///   Resume        each OnHold stage -> each Active stage.
///   Reopen        each Rejected stage -> the first Active stage ("Reopen") and the first Screen-milestone stage ("Reopen at
///                 screening"); each Withdrawn stage -> the first Active stage.
/// Every Accept offer / Hire transition (the only ones into a Hired-kind stage) also carries a CreateAssignment effect (Chunk 54a), see
/// <see cref="DefaultTransition.CreatesAssignment"/>.
/// Submit to client (Chunk 58a)  the Advance and Fast-track arrows INTO a ClientSubmitted-milestone stage are named "Submit to client" and carry a CreateSubmittal effect
///               (<see cref="DefaultTransition.CreatesSubmittal"/>); Send back, Resume and Reopen into it do not, so moving a card back never records a second submittal.
/// Hired-kind stages are terminal: no rule leaves one. A rule that cannot apply to a pipeline (no Offer stage, no Rejected stage,
/// no interview stages, ...) is simply skipped, so any pipeline shape yields a valid (possibly small) set.
/// </summary>
public static class PipelineTransitionDefaults
{
    public const string ExtendOffer = "Extend offer";
    public const string Renegotiate = "Renegotiate";
    public const string AcceptOffer = "Accept offer";
    public const string Hire = "Hire";
    public const string SubmitToClient = "Submit to client";
    public const string Advance = "Advance";
    public const string SendBack = "Send back";
    public const string FastTrack = "Fast-track";
    public const string Reject = "Reject";
    public const string Withdraw = "Withdraw";
    public const string PutOnHold = "Put on hold";
    public const string Resume = "Resume";
    public const string Reopen = "Reopen";
    public const string ReopenAtScreening = "Reopen at screening";

    private readonly record struct StageRef(Guid Id, int Ordinal, StageKindConstants Kind, StageMilestoneConstants Milestone);

    /// <summary>The forward-move labels that become "Submit to client" when they lead into a ClientSubmitted stage.</summary>
    private static bool IsForwardMove(string name) => name is Advance or FastTrack;

    public static IReadOnlyList<DefaultTransition> Build(IEnumerable<TenantDataContext.Entity.PipelineStage> stages)
        => Build(stages.Select(x => new StageRef(x.Id, x.Ordinal, x.Kind, x.Milestone)));

    public static IReadOnlyList<DefaultTransition> Build(IEnumerable<PipelineStageModel> stages)
        => Build(stages.Select(x => new StageRef(x.Id, x.Ordinal, x.Kind, x.Milestone)));

    private static bool IsInterviewType(StageRef stage)
        => stage.Milestone is StageMilestoneConstants.Interview or StageMilestoneConstants.Onsite;

    private static IReadOnlyList<DefaultTransition> Build(IEnumerable<StageRef> stageRefs)
    {
        var ordered = stageRefs.OrderBy(x => x.Ordinal).ToList();
        var active = ordered.Where(x => x.Kind == StageKindConstants.Active).ToList();
        var offers = active.Where(x => x.Milestone == StageMilestoneConstants.Offer).ToList();
        var hired = ordered.Where(x => x.Kind == StageKindConstants.Hired).ToList();
        var rejected = ordered.Where(x => x.Kind == StageKindConstants.Rejected).ToList();
        var withdrawn = ordered.Where(x => x.Kind == StageKindConstants.Withdrawn).ToList();
        var onHold = ordered.Where(x => x.Kind == StageKindConstants.OnHold).ToList();

        var result = new List<DefaultTransition>();
        var seen = new HashSet<(Guid? From, Guid To)>();

        var submitStageIds = active.Where(x => x.Milestone == StageMilestoneConstants.ClientSubmitted).Select(x => x.Id).ToHashSet();

        void Add(string name, Guid? fromId, Guid to, bool createsAssignment = false)
        {
            if (fromId == to)
                return;
            if (!seen.Add((fromId, to)))
                return;

            var submits = IsForwardMove(name) && submitStageIds.Contains(to);
            result.Add(new DefaultTransition(submits ? SubmitToClient : name, fromId, to, createsAssignment, submits));
        }

        foreach (var offer in offers)
        {
            foreach (var stage in active.Where(x => x.Ordinal < offer.Ordinal && StageMilestoneOrder.AtOrAfter(x.Milestone, StageMilestoneConstants.Interview) && StageMilestoneOrder.Before(x.Milestone, StageMilestoneConstants.Offer)))
                Add(ExtendOffer, stage.Id, offer.Id);
        }

        foreach (var offer in offers)
        {
            var lastInterview = active.LastOrDefault(x => x.Ordinal < offer.Ordinal && IsInterviewType(x));
            if (lastInterview.Id != Guid.Empty)
                Add(Renegotiate, offer.Id, lastInterview.Id);
        }

        if (offers.Count > 0)
        {
            foreach (var offer in offers)
            {
                foreach (var stage in hired)
                    Add(AcceptOffer, offer.Id, stage.Id, createsAssignment: true);
            }
        }
        else if (active.Count > 0)
        {
            foreach (var stage in hired)
                Add(Hire, active[^1].Id, stage.Id, createsAssignment: true);
        }

        for (var i = 0; i + 1 < active.Count; i++)
            Add(Advance, active[i].Id, active[i + 1].Id);

        for (var i = 1; i < active.Count; i++)
            Add(SendBack, active[i].Id, active[i - 1].Id);

        if (active.Count > 0)
        {
            var first = active[0];
            foreach (var stage in active.Where(x => x.Ordinal > first.Ordinal && IsInterviewType(x)))
                Add(FastTrack, first.Id, stage.Id);
        }

        foreach (var screen in active.Where(x => x.Milestone == StageMilestoneConstants.Screen))
        {
            foreach (var stage in active.Where(x => x.Ordinal > screen.Ordinal && x.Milestone != StageMilestoneConstants.Offer))
                Add(FastTrack, screen.Id, stage.Id);
        }

        foreach (var stage in rejected)
        {
            Add(Reject, null, stage.Id);
            foreach (var hold in onHold)
                Add(Reject, hold.Id, stage.Id);
        }

        foreach (var stage in withdrawn)
        {
            Add(Withdraw, null, stage.Id);
            foreach (var hold in onHold)
                Add(Withdraw, hold.Id, stage.Id);
        }

        foreach (var hold in onHold)
        {
            Add(PutOnHold, null, hold.Id);
            foreach (var stage in active)
                Add(Resume, hold.Id, stage.Id);
        }

        if (active.Count > 0)
        {
            var first = active[0];
            var screen = active.FirstOrDefault(x => x.Milestone == StageMilestoneConstants.Screen);
            foreach (var stage in rejected)
            {
                Add(Reopen, stage.Id, first.Id);
                if (screen.Id != Guid.Empty)
                    Add(ReopenAtScreening, stage.Id, screen.Id);
            }

            foreach (var stage in withdrawn)
                Add(Reopen, stage.Id, first.Id);
        }

        return result;
    }
}
