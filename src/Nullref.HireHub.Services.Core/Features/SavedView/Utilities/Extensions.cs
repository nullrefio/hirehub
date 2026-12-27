using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using FilterNodeEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity.FilterNode;

namespace Nullref.HireHub.Services.Core.Features.SavedView.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the SavedView feature's services.</summary>
public static class Extensions
{
    public static SavedViewModel ToModel(this TenantDataContext.Entity.SavedView entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        OwnerUserId = entity.OwnerUserId,
        ShareScope = entity.ShareScope,
        Subject = entity.Subject,
        FilterAst = entity.FilterAst.ToModel(),
        GridColumns = entity.GridColumns == null ? null : [.. entity.GridColumns],
        GridSort = entity.GridSort,
        QueuePinned = entity.QueuePinned,
    };

    /// <summary>Recursively converts the persisted TenantDataContext.Entity.FilterNode tree
    /// (CONVENTIONS.md A11) into the wire/validated FilterNodeModel tree.</summary>
    public static FilterNodeModel ToModel(this FilterNodeEntity node) => new()
    {
        NodeType = node.NodeType,
        Clauses = node.Clauses?.Select(x => x.ToModel()).ToList(),
        Field = node.Field,
        Operator = node.Operator,
        Value = node.Value,
        StageId = node.StageId,
        StageKind = node.StageKind,
        HistoryMode = node.HistoryMode,
        OccurredAfter = node.OccurredAfter,
        OccurredBefore = node.OccurredBefore,
    };

    /// <summary>The reverse of ToModel() — converts an already-validated FilterNodeModel tree
    /// (validated once, at the API boundary, before a SavedView is ever created/updated) into the
    /// persisted TenantDataContext.Entity.FilterNode shape.</summary>
    public static FilterNodeEntity ToEntity(this FilterNodeModel node) => new()
    {
        NodeType = node.NodeType,
        Clauses = node.Clauses?.Select(x => x.ToEntity()).ToList(),
        Field = node.Field,
        Operator = node.Operator,
        Value = node.Value,
        StageId = node.StageId,
        StageKind = node.StageKind,
        HistoryMode = node.HistoryMode,
        OccurredAfter = node.OccurredAfter,
        OccurredBefore = node.OccurredBefore,
    };
}
