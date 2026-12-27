using System.ComponentModel.DataAnnotations;
using Nullref.EFCore.Extensions;
using Nullref.EFCore.Extensions.Attributes;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Entity;

/// <summary>
/// Tracks each applied EF/embedded-script/code migration for the "admin" schema - written to by
/// DataStorage.MigrationBase's ScriptRunner/ManualRunner (raw SQL against "__data_migration",
/// see that project's InstallerWorker), mapped here only so the table is also visible/queryable
/// through the normal DbContext.
/// </summary>
public class Migration : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    [MaxLength(500)]
    [Indexed]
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
