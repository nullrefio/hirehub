namespace Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models;

/// <summary>One submission of <see cref="Services.IApplicationIntegrityService.EvaluateHeuristicsBatch"/>. <see cref="Key"/>
/// is the caller's own correlation id for the item (the result dictionary is keyed by it).</summary>
public sealed record ApplicationHeuristicInput(Guid Key, Guid CandidateId, Guid JobId, string? Email, string? Phone);
