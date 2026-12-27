namespace Nullref.HireHub.MockData.Seeding;

/// <summary>Where one application ends up "today". Every value is guaranteed to appear somewhere in
/// the Brightwater tenant (see <see cref="OutcomeAllocator"/>), so each screen has a real example.</summary>
public enum Outcome
{
    // Still in play
    New, Screening, Assessment,
    Submitted,                  // Chunk 58a: sent to the client, answer pending (some for 3-5 days)
    InterviewUpcoming,          // panel scheduled in the (real) future
    InterviewSlotOffered,       // self-scheduling link sent, candidate hasn't picked yet
    InterviewSelfScheduled,     // candidate picked a slot via the token link -> upcoming panel
    InterviewFeedbackPending,   // panel happened, scorecards partly in (one draft, one missing)
    InterviewDebriefReady,      // panel happened, every scorecard submitted, decision pending
    OfferDraft, OfferPendingApproval, OfferApproved, OfferExtended,
    OfferRevised,               // approver rejected the first offer, recruiter drafted a new one

    // Finished
    Hired, OfferDeclined, OfferRescinded,
    RejectedApplied, RejectedScreen, RejectedAssessment,
    RejectedSubmitted,          // Chunk 58a: the client passed
    RejectedInterview,
    Withdrew,
    ClosedOut,                  // still active when the job was filled/cancelled -> closed out
}

public static class OutcomeExtensions
{
    public static bool IsActive(this Outcome o) => o <= Outcome.OfferRevised;

    public static bool IsInterviewOutcome(this Outcome o) => o is >= Outcome.InterviewUpcoming and <= Outcome.InterviewDebriefReady;

    public static bool IsOfferOutcome(this Outcome o) => o is >= Outcome.OfferDraft and <= Outcome.OfferRescinded;

    /// <summary>The furthest Active stage the application reaches.</summary>
    public static StageRole Reached(this Outcome o, Rng rng) => o switch
    {
        Outcome.New or Outcome.RejectedApplied => StageRole.Applied,
        Outcome.Screening or Outcome.RejectedScreen => StageRole.Screen,
        Outcome.Assessment or Outcome.RejectedAssessment => StageRole.Assessment,
        Outcome.Submitted or Outcome.RejectedSubmitted => StageRole.Submitted,
        Outcome.RejectedInterview => StageRole.Interview,
        Outcome.Withdrew => rng.Chance(0.5) ? StageRole.Screen : StageRole.Interview,
        Outcome.ClosedOut => rng.PickWeighted<StageRole>([(StageRole.Applied, 5), (StageRole.Screen, 3), (StageRole.Interview, 2)]),
        _ when o.IsInterviewOutcome() => StageRole.Interview,
        _ => StageRole.Offer, // offers + Hired
    };
}

/// <summary>Decides the outcome mix per job. Pinned outcomes first (rotated by job index so the
/// tenant as a whole covers every state), then a weighted draw for the rest.</summary>
public static class OutcomeAllocator
{
    private static readonly Outcome[] OfferRotation = [Outcome.OfferExtended, Outcome.OfferPendingApproval, Outcome.OfferDraft, Outcome.OfferApproved, Outcome.OfferRevised];
    private static readonly Outcome[] InterviewRotation = [Outcome.InterviewUpcoming, Outcome.InterviewFeedbackPending, Outcome.InterviewSlotOffered, Outcome.InterviewDebriefReady, Outcome.InterviewSelfScheduled];

    public static List<Outcome> Allocate(JobState job, int jobIndex, Rng rng)
    {
        var d = job.Definition;
        var target = Math.Max(0, (int)Math.Round(d.Applicants * (0.9 + rng.NextDouble() * 0.2)));
        if (target == 0) return [];
        var hasAssessment = job.Pipeline.Has(StageRole.Assessment);
        var hasSubmitted = job.Pipeline.Has(StageRole.Submitted);
        var list = new List<Outcome>();

        switch (d.Lifecycle)
        {
            case DemoJobLifecycle.OpenPosted or DemoJobLifecycle.OpenUnposted:
                {
                    // Older requisitions have already filled all but one of their openings.
                    var hires = d.CreatedDaysAgo >= 60 ? d.Openings - 1 : 0;
                    list.AddRange(Enumerable.Repeat(Outcome.Hired, hires));
                    list.Add(OfferRotation[jobIndex % OfferRotation.Length]);
                    if (target >= 20) list.Add(OfferRotation[(jobIndex + 2) % OfferRotation.Length]);
                    // Most extended offers are accepted; a few are turned down, one is rescinded.
                    if (target >= 15 && jobIndex % 3 == 1) list.Add(Outcome.OfferDeclined);
                    if (jobIndex == 2) list.Add(Outcome.OfferRescinded);
                    var interviews = target >= 10 ? 3 : 2;
                    for (var k = 0; k < interviews; k++) list.Add(InterviewRotation[(jobIndex + k) % InterviewRotation.Length]);
                    if (hasAssessment) list.AddRange([Outcome.Assessment, Outcome.Assessment, Outcome.RejectedAssessment]);
                    if (hasSubmitted) list.AddRange([Outcome.Submitted, Outcome.Submitted, Outcome.RejectedSubmitted]);
                    list.AddRange([Outcome.New, Outcome.Screening, Outcome.RejectedApplied, Outcome.RejectedInterview]);
                    while (list.Count < target)
                    {
                        list.Add(rng.PickWeighted<Outcome>(
                        [
                            (Outcome.New, 16), (Outcome.Screening, 16), (Outcome.RejectedApplied, 28), (Outcome.RejectedScreen, 18),
                        (Outcome.RejectedInterview, 10), (Outcome.Withdrew, 8), (Outcome.InterviewDebriefReady, 2), (Outcome.Assessment, hasAssessment ? 3 : 0), (Outcome.Submitted, hasSubmitted ? 3 : 0), (Outcome.RejectedSubmitted, hasSubmitted ? 2 : 0),
                    ]));
                    }
                    break;
                }
            case DemoJobLifecycle.OnHold:
                if (hasSubmitted) list.Add(Outcome.Submitted);
                list.AddRange([Outcome.New, Outcome.New, Outcome.Screening, Outcome.Screening, Outcome.InterviewDebriefReady, Outcome.RejectedApplied,
                    Outcome.RejectedApplied, Outcome.RejectedApplied, Outcome.RejectedScreen, Outcome.RejectedScreen, Outcome.RejectedInterview, Outcome.Withdrew]);
                break;
            case DemoJobLifecycle.Filled:
                list.AddRange(Enumerable.Repeat(Outcome.Hired, d.Openings));
                if (jobIndex % 2 == 0) list.Add(Outcome.OfferDeclined);
                list.AddRange([Outcome.RejectedInterview, Outcome.RejectedInterview, Outcome.RejectedInterview, Outcome.RejectedScreen,
                    Outcome.RejectedScreen, Outcome.RejectedScreen, Outcome.Withdrew, Outcome.ClosedOut, Outcome.ClosedOut, Outcome.ClosedOut]);
                while (list.Count < target) list.Add(rng.Chance(0.75) ? Outcome.RejectedApplied : Outcome.RejectedScreen);
                break;
            case DemoJobLifecycle.Cancelled:
                list.AddRange([Outcome.ClosedOut, Outcome.ClosedOut, Outcome.ClosedOut, Outcome.ClosedOut, Outcome.RejectedApplied, Outcome.RejectedApplied,
                    Outcome.RejectedApplied, Outcome.RejectedScreen, Outcome.RejectedScreen, Outcome.Withdrew, Outcome.RejectedInterview]);
                break;
        }

        if (!hasAssessment)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] == Outcome.Assessment) list[i] = Outcome.Screening;
                if (list[i] == Outcome.RejectedAssessment) list[i] = Outcome.RejectedScreen;
            }
        }

        if (!hasSubmitted)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] == Outcome.Submitted) list[i] = Outcome.Screening;
                if (list[i] == Outcome.RejectedSubmitted) list[i] = Outcome.RejectedScreen;
            }
        }

        // Pinned outcomes can push a small job slightly over its nominal applicant count; that's fine.
        return rng.Shuffle(list);
    }
}
