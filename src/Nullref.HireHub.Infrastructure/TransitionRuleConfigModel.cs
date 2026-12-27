using Nullref.Common.ModelBases.Models;

namespace Nullref.HireHub.Infrastructure;

/// <summary>
/// The jsonb payload shape for TransitionRule.Config (TIER0-CHUNK16-SPEC.md §4) — one shared,
/// all-nullable-fields class covering every field any of the ten in-scope RuleKindConstants
/// members read, mirroring FilterNodeModel's own "every possible field, whichever ones a given
/// NodeType actually uses" shape rather than a discriminated union of per-RuleKind subclasses.
///
/// Lives in Infrastructure, not Services.Core, for the same dependency-order reason FilterNodeModel
/// does (see FilterNodeModel.cs's doc comment): TransitionRule (TenantDataContext) needs Config as a
/// strongly typed property, and TenantDataContext cannot depend on Services.Core.
///
/// Not an entity — no AuditableEntityBase, no IEntityTypeConfiguration&lt;T&gt; — mapped instead
/// via an EF value converter on TransitionRule.Config, copying SavedViewConfiguration's
/// FilterAst/FilterNodeModel converter pattern verbatim. Per CONVENTIONS.md A9, every field here is
/// nullable and therefore left unannotated (no [Required]).
/// </summary>
public class TransitionRuleConfigModel : IModel
{
    /// <summary>ActorHasJobRole, NotSameActorAs.</summary>
    public JobRoleConstants? JobRole { get; set; }

    /// <summary>HasPassedStage.</summary>
    public Guid? StageId { get; set; }

    /// <summary>FieldRequired, CustomFieldMatches.</summary>
    public Guid? CustomFieldId { get; set; }

    /// <summary>CustomFieldMatches.</summary>
    public FilterOperatorConstants? Operator { get; set; }

    /// <summary>CustomFieldMatches.</summary>
    public string? Value { get; set; }

    /// <summary>MinScorecards.</summary>
    public int? MinCount { get; set; }

    /// <summary>DaysInStageAtLeast.</summary>
    public int? Days { get; set; }

    /// <summary>NotSameActorAs — which prior actor the mover must not be.</summary>
    public NotSameActorAsSourceConstants? CompareTo { get; set; }
}
