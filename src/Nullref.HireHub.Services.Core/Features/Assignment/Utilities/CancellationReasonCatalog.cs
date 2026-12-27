using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>The default reasons for calling a placement off (Chunk 67a): static data, installed by IAssignmentCancellationReasonService.EnsureDefaults (lazily for older tenants), at tenant provisioning and by the starter wizard's Reasons step.
/// Each carries the party that usually calls it off, which only pre-selects "who" in the dialog.</summary>
public static class CancellationReasonCatalog
{
    /// <summary>The default catalog, in picker order.</summary>
    public static IReadOnlyList<(string Name, AssignmentCancelledByConstants CancelledBy)> Defaults { get; } =
    [
        ("Found another job", AssignmentCancelledByConstants.Clinician),
        ("Personal or family", AssignmentCancelledByConstants.Clinician),
        ("Failed compliance", AssignmentCancelledByConstants.Agency),
        ("Facility cancelled the need", AssignmentCancelledByConstants.Facility),
        ("Census low", AssignmentCancelledByConstants.Facility),
        ("Did not show", AssignmentCancelledByConstants.Clinician),
        ("Terminated for cause", AssignmentCancelledByConstants.Facility),
    ];

    /// <summary>The entities for the defaults whose lower-case name is not in <paramref name="existingLowerNames"/>, in picker order starting at sort order 1.</summary>
    public static List<TenantEntity.AssignmentCancellationReason> Missing(IReadOnlySet<string> existingLowerNames)
    {
        var rows = new List<TenantEntity.AssignmentCancellationReason>();
        var order = 0;
        foreach (var (name, cancelledBy) in Defaults)
        {
            order++;
            if (existingLowerNames.Contains(name.ToLowerInvariant()))
                continue;

            rows.Add(new TenantEntity.AssignmentCancellationReason { Name = name, DefaultCancelledBy = cancelledBy, IsActive = true, SortOrder = order });
        }

        return rows;
    }
}
