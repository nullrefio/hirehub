using Nullref.Common.ModelBases.Models;

namespace Nullref.HireHub.Infrastructure;

/// <summary>
/// The jsonb payload shape for AutomationAction.Config (TIER0-CHUNK17-SPEC.md §4/§1) — one
/// shared, all-nullable-fields class covering every field any of the six in-scope
/// AutomationActionKindConstants members read, mirroring TransitionEffectConfigModel's own
/// shape rather than a discriminated union of per-ActionKind subclasses.
///
/// Lives in Infrastructure for the same dependency-order reason TransitionEffectConfigModel does
/// (see that class's doc comment and FilterNodeModel.cs's) — this is the wire-facing model a
/// controller binds from/returns; AutomationService's own Utilities/Extensions.cs converts
/// between this and TenantDataContext.Entity.AutomationActionConfig (CONVENTIONS.md A11) at the
/// entity/model boundary.
///
/// Not an entity — no AuditableEntityBase, no IEntityTypeConfiguration&lt;T&gt;. Per
/// CONVENTIONS.md A9, every field here is nullable and therefore left unannotated (no
/// [Required]).
/// </summary>
public class AutomationActionConfigModel : IModel
{
    /// <summary>SendEmail.</summary>
    public Guid? EmailTemplateId { get; set; }

    /// <summary>SetCustomField.</summary>
    public Guid? CustomFieldId { get; set; }

    /// <summary>SetCustomField (the field value), AddNote (the note text), AddTag (the tag text), PostToChat (the message text;
    /// blank posts a default line naming the rule's ticket).</summary>
    public string? Value { get; set; }

    /// <summary>MoveStage.</summary>
    public Guid? TargetStageId { get; set; }

    /// <summary>PostToChat (Chunk 50b): the ChatChannel to post to.</summary>
    public Guid? ChatChannelId { get; set; }
}
