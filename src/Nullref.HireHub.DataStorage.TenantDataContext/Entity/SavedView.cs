using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A named, storable structured filter (TIER0-CHUNK5-SPEC.md, FEATURES.md §3.7). FilterAst is
/// the same FilterNodeModel wire shape TicketListQueryModel.FilterAst uses for an ad-hoc, unsaved
/// filter — a SavedView is just that same node, given a name, an owner, and a share scope, and
/// persisted. Subject exists so the same table can serve a second filterable list later without
/// a new entity, even though Ticket is the only value that exists today (Decision 1).
///
/// Ownership, not a permission, gates Update/Delete (Decision 7) — every user may create, list
/// and apply their own views and any Tenant-shared view; only OwnerUserId may rename, edit,
/// delete or reshare their own.
/// </summary>
public class SavedView : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
        public const int GridSort = 60;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Bare Guid, no FK — same reasoning as TicketStageTransition.ActorUserId/
    /// JobRoleActor.UserId: UserAccount lives in this same schema, but nothing here needs
    /// referential-integrity enforcement strong enough to justify the coupling.</summary>
    [Required]
    [Indexed]
    public Guid OwnerUserId { get; set; }

    [Required]
    [Indexed(name: "SavedViewSubjectShareScope", columnIndex: 1)]
    public SavedViewShareScopeConstants ShareScope { get; set; } = SavedViewShareScopeConstants.Private;

    [Required]
    [Indexed(name: "SavedViewSubjectShareScope", columnIndex: 0)]
    public SavedViewSubjectConstants Subject { get; set; } = SavedViewSubjectConstants.TicketBoard;

    /// <summary>Never null — a SavedView with no filter is meaningless, unlike
    /// Ticket.CustomFieldValues where an empty map is a valid "nothing set yet." Enforced by
    /// FilterNodeModel.Validate (Services.Core boundary) on Create/Update, not by nullability alone (the jsonb column itself
    /// still must be non-null; see SavedViewConfiguration for why IsRequired() covers both).</summary>
    [Required]
    public FilterNode FilterAst { get; set; } = null!;

    /// <summary>Chunk 59a: the columns the pipeline grid shows for this view, in order (keys from TicketGridColumns, "cf:{custom field id}" for a custom field); null means the default columns.
    /// Set only by the owner (PUT saved-views/{id}/grid-state). Nothing here narrows the tickets: the grid and the board show the same rows for the same filter.</summary>
    public List<string>? GridColumns { get; set; }

    /// <summary>Chunk 59a: the grid's sort for this view, "{column}" or "{column}:desc" (a sortable key from TicketGridColumns); null means the default sort.</summary>
    [MaxLength(MaxLengthValues.GridSort)]
    public string? GridSort { get; set; }

    /// <summary>Chunk 60b: the owner pinned this view into the left rail of the Queues page as a custom queue (its tickets, most urgent first). Only the owner's rail shows it, even when the view is shared.</summary>
    [Required]
    public bool QueuePinned { get; set; }
}
