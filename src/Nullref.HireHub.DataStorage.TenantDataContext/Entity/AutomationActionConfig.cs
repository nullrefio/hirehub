namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// The persisted shape of AutomationAction.Config — a plain, self-contained POCO with no
/// validation, declared directly in this project per CONVENTIONS.md Amendment A11, the same
/// shape TransitionEffectConfig already established for TransitionEffect.Config
/// (TIER0-CHUNK17-SPEC.md §4). One shared, all-nullable-fields class per row type, not a
/// discriminated union per ActionKind — whichever fields a given AutomationActionKindConstants
/// value actually uses. This type is never sent across the wire — AutomationService converts
/// between this and its wire-facing counterpart at the entity/model boundary.
///
/// [ModelIgnore]: same reasoning as FilterNode's own doc comment.
/// </summary>
[ModelIgnore]
public class AutomationActionConfig
{
    /// <summary>SendEmail.</summary>
    public Guid? EmailTemplateId { get; set; }

    /// <summary>SetCustomField.</summary>
    public Guid? CustomFieldId { get; set; }

    /// <summary>SetCustomField (the field value), AddNote (the note text), AddTag (the tag text), PostToChat (the message text).</summary>
    public string? Value { get; set; }

    /// <summary>MoveStage.</summary>
    public Guid? TargetStageId { get; set; }

    /// <summary>PostToChat (Chunk 50b): the ChatChannel to post to.</summary>
    public Guid? ChatChannelId { get; set; }
}
