namespace Nullref.HireHub.MockData.Seeding;

/// <summary>What a pipeline stage means to a story, independent of what the tenant named it
/// ("Screening" vs "Recruiter screen"). Resolved per pipeline by Milestone/Kind.</summary>
public enum StageRole { Applied, Screen, Assessment, Submitted, Interview, Offer, Hired, Rejected, Withdrawn }

public sealed class PipelineMap(Guid pipelineId, string name, IReadOnlyDictionary<StageRole, (Guid Id, string Name)> stages)
{
    public Guid PipelineId { get; } = pipelineId;
    public string Name { get; } = name;
    public bool Has(StageRole role) => stages.ContainsKey(role);
    public Guid this[StageRole role] => stages[role].Id;
    public string NameOf(StageRole role) => stages[role].Name;

    /// <summary>The Active stages a candidate walks through, in order.</summary>
    public IReadOnlyList<StageRole> ActivePath =>
        new[] { StageRole.Applied, StageRole.Screen, StageRole.Assessment, StageRole.Submitted, StageRole.Interview, StageRole.Offer }.Where(Has).ToList();

    public static PipelineMap From(PipelineModel pipeline)
    {
        var map = new Dictionary<StageRole, (Guid, string)>();
        foreach (var stage in pipeline.Stages.OrderBy(x => x.Ordinal))
        {
            StageRole? role = stage.Kind switch
            {
                StageKindConstants.Hired => StageRole.Hired,
                StageKindConstants.Rejected => StageRole.Rejected,
                StageKindConstants.Withdrawn => StageRole.Withdrawn,
                StageKindConstants.Active => stage.Milestone switch
                {
                    StageMilestoneConstants.Sourced or StageMilestoneConstants.Applied or StageMilestoneConstants.ApplicationReview => StageRole.Applied,
                    StageMilestoneConstants.Screen => StageRole.Screen,
                    StageMilestoneConstants.Assessment => StageRole.Assessment,
                    StageMilestoneConstants.ClientSubmitted => StageRole.Submitted,
                    StageMilestoneConstants.Interview or StageMilestoneConstants.Onsite => StageRole.Interview,
                    StageMilestoneConstants.Offer => StageRole.Offer,
                    _ => null,
                },
                _ => null,
            };
            if (role != null && !map.ContainsKey(role.Value))
                map[role.Value] = (stage.Id, stage.Name);
        }
        return new PipelineMap(pipeline.Id, pipeline.Name, map);
    }
}
