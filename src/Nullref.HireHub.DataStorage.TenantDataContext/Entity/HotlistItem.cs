namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One entry of a <see cref="Hotlist"/> (Chunk 59b): exactly one of <see cref="CandidateId"/>, <see cref="JobId"/> or <see cref="ClientContactId"/> is set (a database check constraint and HotlistRules both
/// enforce it). A target appears at most once per list (unique indexes per kind). <see cref="Ordinal"/> is the position, 1-based and gap-free per list; the service renumbers after a removal or a reorder.
/// Client contacts are business contacts, never candidates. Write only through IHotlistService; removed before its list (every FK is Restrict).
/// </summary>
public class HotlistItem : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid HotlistId { get; set; }

    public Guid? CandidateId { get; set; }

    public Guid? JobId { get; set; }

    public Guid? ClientContactId { get; set; }

    /// <summary>The staff account that added it.</summary>
    [Required]
    public Guid AddedByUserId { get; set; }

    [Required]
    public DateTime AddedAt { get; set; }

    /// <summary>Position in the list, 1-based.</summary>
    [Required]
    public int Ordinal { get; set; }

    public virtual Hotlist? Hotlist { get; set; }

    public virtual Candidate? Candidate { get; set; }

    public virtual Job? Job { get; set; }

    public virtual ClientContact? ClientContact { get; set; }
}
