namespace Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

/// <summary>What the IntegrationApi needs to know about a client on every request: who it is and the
/// defaults it applies to what it creates. Only ACTIVE clients are ever cached, so the snapshot has no
/// IsActive of its own.</summary>
public sealed record IntegrationClientSnapshot(
    Guid Id,
    string Name,
    string Slug,
    string SourceLabel,
    Guid? DefaultPipelineId,
    Guid? DefaultRecruiterUserId,
    bool CanReadPostings = false,
    bool CanManageUsers = false);
