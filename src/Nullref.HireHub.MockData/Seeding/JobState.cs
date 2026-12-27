namespace Nullref.HireHub.MockData.Seeding;

/// <summary>A job's plan (fixed at planning time) plus the ids its steps fill in as they execute.
/// Application stories hold a reference and read the ids when THEIR steps run, which the timeline
/// guarantees is after the job's own creation steps.</summary>
public sealed class JobState(DemoJob definition, PipelineMap pipeline)
{
    public DemoJob Definition { get; } = definition;
    public PipelineMap Pipeline { get; } = pipeline;
    public Guid JobId { get; set; }

    // Planned lifecycle instants (simulated).
    public DateTime CreatedAt { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public DateTime? HandoffAt { get; set; }
    /// <summary>OnHold / Filled / Cancelled instant; applications stop before it.</summary>
    public DateTime? ClosedAt { get; set; }

    /// <summary>End of the window applications arrive in.</summary>
    public DateTime ApplicationWindowEnd { get; set; }

    public bool IsPosted => Definition.Lifecycle is DemoJobLifecycle.OpenPosted or DemoJobLifecycle.OnHold or DemoJobLifecycle.Filled or DemoJobLifecycle.Cancelled;

    public List<Guid> ApprovedOpeningIds { get; } = [];
    public HashSet<Guid> FilledOpeningIds { get; } = [];

    /// <summary>Scorecard attribute ids by name, for interview kits.</summary>
    public List<Guid> ScorecardAttributeIds { get; } = [];
    /// <summary>Custom field ids the job asks as screener questions on the career site.</summary>
    public List<Guid> QuestionFieldIds { get; } = [];

    public string RecruiterAt(DateTime at)
        => Definition.PreviousRecruiterKey != null && HandoffAt != null && at < HandoffAt ? Definition.PreviousRecruiterKey : Definition.RecruiterKey;

    /// <summary>Hiring manager + interviewers, de-duplicated: everyone who may sit on a panel.</summary>
    public IReadOnlyList<string> PanelPool => new[] { Definition.HiringManagerKey }.Concat(Definition.InterviewerKeys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public Guid? TakeOpening()
    {
        var opening = ApprovedOpeningIds.FirstOrDefault(x => !FilledOpeningIds.Contains(x));
        if (opening == Guid.Empty) return null;
        FilledOpeningIds.Add(opening);
        return opening;
    }
}
