namespace Nullref.HireHub.Services.Core.Features.SavedView.Models;

public class SavedViewModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public Guid OwnerUserId { get; set; }
    [Required]
    public SavedViewShareScopeConstants ShareScope { get; set; }
    [Required]
    public SavedViewSubjectConstants Subject { get; set; }
    public FilterNodeModel FilterAst { get; set; } = null!;

    /// <summary>Chunk 59a: the pipeline grid's columns for this view, in order; null when the view has none stored (the grid then shows its default columns).</summary>
    public List<string>? GridColumns { get; set; }

    /// <summary>Chunk 59a: the pipeline grid's stored sort, "{column}" or "{column}:desc"; null when none.</summary>
    public string? GridSort { get; set; }

    /// <summary>Chunk 60b: the owner pinned this view into the left rail of the Queues page as a custom queue.</summary>
    [Required]
    public bool QueuePinned { get; set; }
}

public class CreateSavedViewModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public SavedViewShareScopeConstants ShareScope { get; set; } = SavedViewShareScopeConstants.Private;
    [Required]
    public SavedViewSubjectConstants Subject { get; set; } = SavedViewSubjectConstants.TicketBoard;
    public FilterNodeModel FilterAst { get; set; } = null!;
}

/// <summary>No Subject field — TIER0-CHUNK5-SPEC.md §1 explicitly leaves "editing a SavedView's
/// Subject after creation" out of scope while there's only one value to move to/from.</summary>
public class UpdateSavedViewModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public SavedViewShareScopeConstants ShareScope { get; set; }
    public FilterNodeModel FilterAst { get; set; } = null!;
}

/// <summary>Body of <c>PUT saved-views/{id}/grid-state</c> (Chunk 59a): the pipeline grid's columns and sort for one saved view. Owner only. An empty or missing column list means "use the default columns"; a missing sort means "no stored sort".
/// Column keys are the grid's own (see TicketGridColumns), <c>cf:{id}</c> for a custom field; Candidate always stays first. The view's filter and sharing are not touched.</summary>
public class SaveSavedViewGridStateModel : AbstractValidatableModel, IModel
{
    public List<string>? Columns { get; set; }

    public string? Sort { get; set; }
}

/// <summary>Body of <c>PUT saved-views/{id}/queue-pin</c> (Chunk 60b): pins the view into the Queues page's left rail as a custom queue, or unpins it. Owner only; the view's filter and sharing are not touched.</summary>
public class SaveSavedViewQueuePinModel : AbstractValidatableModel, IModel
{
    [Required]
    public bool Pinned { get; set; }
}
