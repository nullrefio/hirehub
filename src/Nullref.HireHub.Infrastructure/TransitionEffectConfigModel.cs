using Nullref.Common.ModelBases.Models;

namespace Nullref.HireHub.Infrastructure;

/// <summary>
/// The jsonb payload shape for TransitionEffect.Config (TIER0-CHUNK16-SPEC.md §4) — one shared,
/// all-nullable-fields class covering every field any of the three in-scope EffectKindConstants
/// members read, mirroring TransitionRuleConfigModel's own shape rather than a discriminated
/// union of per-EffectKind subclasses.
///
/// Lives in Infrastructure for the same dependency-order reason TransitionRuleConfigModel does
/// (see that class's doc comment and FilterNodeModel.cs's).
///
/// Not an entity — no AuditableEntityBase, no IEntityTypeConfiguration&lt;T&gt; — mapped instead
/// via an EF value converter on TransitionEffect.Config, copying SavedViewConfiguration's
/// FilterAst/FilterNodeModel converter pattern verbatim. Per CONVENTIONS.md A9, every field here is
/// nullable and therefore left unannotated (no [Required]).
/// </summary>
public class TransitionEffectConfigModel : IModel
{
    /// <summary>SendEmail.</summary>
    public Guid? EmailTemplateId { get; set; }

    /// <summary>SetCustomField.</summary>
    public Guid? CustomFieldId { get; set; }

    /// <summary>SetCustomField, AddNote (the note text).</summary>
    public string? Value { get; set; }
}
