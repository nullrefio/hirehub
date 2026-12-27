using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// The persisted shape of SavedView.FilterAst's structured filter AST — a plain, self-contained
/// POCO with no validation and no base class, declared directly in this project per
/// CONVENTIONS.md Amendment A11 ("database projects should be self-contained with their own
/// database objects"). Field-for-field the same shape as Infrastructure's FilterNodeModel (the
/// wire/validated type TicketListQueryModel.FilterAst and SavedViewModel.FilterAst expose over
/// the API), but this type is never sent across the wire and never validated directly — a
/// SavedView's FilterAst is validated once, as a FilterNodeModel, before SavedViewService ever
/// converts it to this type for storage (see SavedView's ToModel()/ToEntity() extensions).
///
/// [ModelIgnore] because this is a plain reference-typed model, not a BCL collection like
/// Ticket.CustomFieldValues' Dictionary&lt;Guid,string?&gt;, so ContextBase's own entity-discovery
/// convention would otherwise treat it as an undeclared entity type. Unlike the old
/// Infrastructure.FilterNodeModel this replaces, [ModelIgnore] is enough on its own — no manual
/// modelBuilder.Ignore&lt;T&gt;() call needed — because TenantDataContext.OnModelCreating's
/// ApplyIgnoreConfigurations scan only covers types declared in this same assembly.
///
/// Still references Infrastructure's FilterNodeTypeConstants/FilterFieldConstants/
/// FilterOperatorConstants/StageKindConstants/StageHistoryModeConstants — Amendment A11 is about
/// not referencing Infrastructure's *model* types (FilterNodeModel itself), not about the shared
/// *Constants enums every entity in this project already depends on (CONVENTIONS.md A3).
/// </summary>
[ModelIgnore]
public class FilterNode
{
    public FilterNodeTypeConstants NodeType { get; set; }

    public List<FilterNode>? Clauses { get; set; }

    public FilterFieldConstants? Field { get; set; }

    public FilterOperatorConstants? Operator { get; set; }

    public string? Value { get; set; }

    public Guid? StageId { get; set; }

    public StageKindConstants? StageKind { get; set; }

    public StageHistoryModeConstants? HistoryMode { get; set; }

    public DateTime? OccurredAfter { get; set; }

    public DateTime? OccurredBefore { get; set; }
}
