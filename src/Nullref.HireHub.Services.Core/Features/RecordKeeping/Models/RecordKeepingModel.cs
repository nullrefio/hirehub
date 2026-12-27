namespace Nullref.HireHub.Services.Core.Features.RecordKeeping.Models;

/// <summary>A LegalHold as returned to a caller (TIER0-CHUNK21-SPEC.md §0 Decisions 6-9). See
/// TenantDataContext.Entity.LegalHold's own doc comment for the "opened, closed exactly once,
/// never re-opened" discipline this mirrors field for field.</summary>
public class LegalHoldModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public LegalHoldScopeConstants Scope { get; set; }

    [Required]
    public Guid ScopeId { get; set; }

    [Required]
    public DateTime OpenedAt { get; set; }

    [Required]
    public Guid OpenedByUserId { get; set; }

    [Required]
    public string MatterRef { get; set; } = string.Empty;

    public DateTime? ClosedAt { get; set; }

    public Guid? ClosedByUserId { get; set; }
}

/// <summary>Opens a new LegalHold (RecordKeepingService.OpenHold). Scope/ScopeId identify what's
/// protected (Decision 6); MatterRef is required, same "an auditor asks why" reasoning
/// AuditEntry.PurposeCode already established for a labelled record.</summary>
public class OpenLegalHoldModel : AbstractValidatableModel, IModel
{
    [Required]
    public LegalHoldScopeConstants Scope { get; set; }

    [Required]
    public Guid ScopeId { get; set; }

    [Required]
    public string MatterRef { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(MatterRef))
            yield return new ValidationResult("MatterRef is required.", [nameof(MatterRef)]);
    }
}

/// <summary>An effective-dated RetentionPolicy as returned to a caller (TIER0-CHUNK21-SPEC.md §0
/// Decision 10/11). Reuses JobRecruiterHistoryModel/CandidateSourceHistoryModel's own
/// ValidFrom/ValidTo shape.</summary>
public class RetentionPolicyModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public RecordClassConstants RecordClass { get; set; }

    [Required]
    public int DurationDays { get; set; }

    [Required]
    public string Basis { get; set; } = string.Empty;

    public string? Jurisdiction { get; set; }

    [Required]
    public Guid SetByUserId { get; set; }

    [Required]
    public DateTime ValidFrom { get; set; }

    public DateTime? ValidTo { get; set; }
}

/// <summary>Sets a new current RetentionPolicy for a RecordClass (RecordKeepingService.
/// SetRetentionPolicy) — closes whatever row is currently open for that RecordClass and opens a
/// new one, the same close-and-replace shape JobService.SetRecruiter already uses for
/// JobRecruiterHistory. DurationDays &gt; 0 is the only validation performed — no legal-floor
/// check (TIER0-CHUNK21-SPEC.md §1's own explicitly-not-enforcing-a-floor call).</summary>
public class SetRetentionPolicyModel : AbstractValidatableModel, IModel
{
    [Required]
    public RecordClassConstants RecordClass { get; set; }

    [Required]
    public int DurationDays { get; set; }

    [Required]
    public string Basis { get; set; } = string.Empty;

    public string? Jurisdiction { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (DurationDays <= 0)
            yield return new ValidationResult("DurationDays must be greater than zero.", [nameof(DurationDays)]);

        if (string.IsNullOrWhiteSpace(Basis))
            yield return new ValidationResult("Basis is required.", [nameof(Basis)]);
    }
}

/// <summary>One candidate's reconstructed position on a Job as of a past date, alongside their
/// current position, for a "was this candidate treated the same as similarly-situated
/// candidates on this req" comparison (TIER0-CHUNK21-SPEC.md §0 Decision 15,
/// RecordKeepingService.GetComparablePositions). Built entirely from TicketStageTransition — no
/// new table. Includes a Ticket tombstoned-but-not-yet-purged since the query is read with
/// .IgnoreQueryFilters() — a charge can legitimately ask about a candidate whose ticket was
/// later deleted.</summary>
public class ComparablePositionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateDisplayName { get; set; } = string.Empty;

    /// <summary>The stage this ticket's latest real (non-skip) transition had reached at or
    /// before AsOfDate.</summary>
    [Required]
    public Guid StageIdAsOfDate { get; set; }

    [Required]
    public string StageNameAsOfDate { get; set; } = string.Empty;

    [Required]
    public Guid CurrentStageId { get; set; }

    [Required]
    public string CurrentStageName { get; set; } = string.Empty;
}

/// <summary>A candidate's request, from the mobile app, to have their data deleted, as staff see it (MOBILE-APP-PLAN.md section 8). Nothing is deleted automatically: staff
/// carry the deletion out with the existing tools (and a legal hold or retention duty may forbid it). Resolving a request from the web is a follow-up.</summary>
public class DataDeletionRequestModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string CandidateEmail { get; set; } = string.Empty;

    [Required]
    public CandidateDataDeletionStatusConstants Status { get; set; }

    public string? Reason { get; set; }

    [Required]
    public DateTime RequestedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public Guid? ProcessedByUserId { get; set; }

    public string? ProcessingNote { get; set; }
}
