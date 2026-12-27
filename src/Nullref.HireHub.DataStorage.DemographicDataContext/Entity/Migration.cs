using System.ComponentModel.DataAnnotations;
using Nullref.EFCore.Extensions;
using Nullref.EFCore.Extensions.Attributes;

namespace Nullref.HireHub.DataStorage.DemographicDataContext.Entity;

/// <summary>
/// Tracks each applied EF/embedded-script/code migration for this tenant's demographic schema -
/// written to by DataStorage.MigrationBase's ScriptRunner/ManualRunner (raw SQL against
/// "__data_migration", see that project's InstallerWorker), mapped here only so the table is
/// also visible/queryable through the normal DbContext. Identical shape to
/// TenantDataContext.Entity.Migration/AdminDataContext.Entity.Migration - each DbContext gets
/// its own copy rather than a shared reference, matching the existing two.
/// </summary>
public class Migration : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    [MaxLength(500)]
    public string MigrationName { get; set; } = string.Empty;

    public DateTime? AppliedDate { get; set; }

    [Required]
    public int Elapsed { get; set; }

    [Required]
    public bool IsComplete { get; set; }

    [MaxLengthUnbounded]
    public string? Description { get; set; }

    [Required]
    public bool RunAlways { get; set; }

    [MaxLengthUnbounded]
    public string? Error { get; set; }
}
