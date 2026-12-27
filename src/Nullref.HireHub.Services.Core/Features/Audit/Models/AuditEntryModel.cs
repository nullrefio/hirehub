using System.Diagnostics.CodeAnalysis;

namespace Nullref.HireHub.Services.Core.Features.Audit.Models;

public class AuditEntryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public long SequenceNumber { get; set; }
    public Guid? ActorUserId { get; set; }
    /// <summary>The API token a machine write came in on (Chunk 46d); null for staff and public actions.</summary>
    public Guid? ActorApiTokenId { get; set; }
    /// <summary>The integration client behind <see cref="ActorApiTokenId"/> (Chunk 46d).</summary>
    public Guid? ActorIntegrationClientId { get; set; }
    [Required]
    public AuditSubjectTypeConstants SubjectType { get; set; }
    [Required]
    public Guid SubjectId { get; set; }
    [Required]
    public AuditActionConstants Action { get; set; }
    [Required]
    public DataClassConstants DataClass { get; set; }
    [Required]
    public PurposeCodeConstants PurposeCode { get; set; }
    [Required]
    public DateTime OccurredAt { get; set; }
    [Required]
    public string RequestId { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
    [Required]
    public AuditResultConstants Result { get; set; }

    // PreviousHash/Hash are deliberately NOT exposed here - this model is for the ViewAuditLog
    // read surface (RestApi/AGENTS.md), and verifying the chain is a different, offline concern
    // (TIER0-CHUNK3-SPEC.md doesn't build a chain-verification endpoint this chunk).
}

/// <summary>Query params for IAuditService.Search. All optional; PageNumber/PageSize follow
/// PagingCriteriaModel's own defaults (PageNumber=1, PageSize=10) used elsewhere in this
/// project.</summary>
public class AuditEntrySearchModel : PagingCriteriaModel, IValidatableObject
{
    public AuditSubjectTypeConstants? SubjectType { get; set; }
    public Guid? SubjectId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }

    [ExcludeFromCodeCoverage]
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}
