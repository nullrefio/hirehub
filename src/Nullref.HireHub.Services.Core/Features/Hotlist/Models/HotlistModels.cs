using System.Diagnostics.CodeAnalysis;
using Nullref.HireHub.Services.Core.Features.Hotlist.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Hotlist.Models;

/// <summary>
/// One hotlist as the list and the page header show it (Chunk 59b). The counts are the items the <b>caller</b> may see (a candidate needs ViewCandidates, a job must be one they can open, a confidential job needs access
/// to it), so a shared list never reveals how many hidden entries it holds. Response-only.
/// </summary>
public class HotlistModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Required]
    public Guid OwnerUserId { get; set; }

    public string? OwnerName { get; set; }

    [Required]
    public SavedViewShareScopeConstants ShareScope { get; set; }

    /// <summary>True when the caller owns it and so may change it. A list shared with the company is read-only for everyone else.</summary>
    [Required]
    public bool IsOwner { get; set; }

    [Required]
    public int CandidateCount { get; set; }

    [Required]
    public int JobCount { get; set; }

    [Required]
    public int ClientContactCount { get; set; }

    /// <summary>Candidates, jobs and contacts together (the visible ones).</summary>
    [Required]
    public int ItemCount { get; set; }

    [Required]
    public DateTime ModifiedTimestamp { get; set; }
}

/// <summary>One entry of a hotlist with what its row needs to show (Chunk 59b). Exactly one of the three ids is set, matching <see cref="Kind"/>. Response-only.</summary>
public class HotlistItemModel : IModel
{
    /// <summary>The hotlist item's own id (what remove and reorder take).</summary>
    [Required]
    public Guid Id { get; set; }

    [Required]
    public HotlistItemKindConstants Kind { get; set; }

    /// <summary>1-based position in the list.</summary>
    [Required]
    public int Ordinal { get; set; }

    public Guid? CandidateId { get; set; }

    public Guid? JobId { get; set; }

    public Guid? ClientContactId { get; set; }

    /// <summary>For a contact, the client it belongs to (so the row can link to the client page).</summary>
    public Guid? ClientId { get; set; }

    /// <summary>The candidate's, contact's or job's name.</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>A candidate: their source; a job: client and facility; a contact: title and client.</summary>
    public string? Detail { get; set; }

    /// <summary>A candidate's or contact's email.</summary>
    public string? Email { get; set; }

    public string? Phone { get; set; }

    /// <summary>A candidate's first open availability day (from their availability wallet), when they have one.</summary>
    public DateOnly? AvailableFrom { get; set; }

    [Required]
    public Guid AddedByUserId { get; set; }

    public string? AddedByName { get; set; }

    [Required]
    public DateTime AddedAt { get; set; }
}

/// <summary>Paging for <c>GET hotlists/{id}/items</c>: <c>Kind</c> narrows to one kind of entry; <c>Search</c> (inherited) matches the name.</summary>
public class HotlistItemListQueryModel : PagingCriteriaModel, IValidatableObject
{
    public HotlistItemKindConstants? Kind { get; set; }

    [ExcludeFromCodeCoverage]
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}

/// <summary>The body of <c>POST hotlists</c> and <c>PUT hotlists/{id}</c>. The name is unique per owner (409 <c>hotlist_name_taken</c>).</summary>
public class SaveHotlistModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantEntity.Hotlist.MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(TenantEntity.Hotlist.MaxLengthValues.Description)]
    public string? Description { get; set; }

    [Required]
    public SavedViewShareScopeConstants ShareScope { get; set; } = SavedViewShareScopeConstants.Private;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("A hotlist needs a name.", [nameof(Name)]);
        else if (Name.Trim().Length > TenantEntity.Hotlist.MaxLengthValues.Name)
            yield return new ValidationResult($"The name must be {TenantEntity.Hotlist.MaxLengthValues.Name} characters or fewer.", [nameof(Name)]);

        if (Description != null && Description.Trim().Length > TenantEntity.Hotlist.MaxLengthValues.Description)
            yield return new ValidationResult($"The description must be {TenantEntity.Hotlist.MaxLengthValues.Description} characters or fewer.", [nameof(Description)]);
    }
}

/// <summary>
/// The body of <c>POST hotlists/{id}/items</c>: what to add, in any mix, at most <see cref="HotlistRules.MaxBatch"/> in total. <c>TicketIds</c> are board / grid selections: each ticket adds its candidate (once, however many tickets the
/// candidate has). Duplicates in the request and entries already on the list are reported, never errors.
/// </summary>
public class AddHotlistItemsModel : AbstractValidatableModel, IModel
{
    public List<Guid>? CandidateIds { get; set; }

    public List<Guid>? JobIds { get; set; }

    public List<Guid>? ClientContactIds { get; set; }

    public List<Guid>? TicketIds { get; set; }

    public int Total() => (CandidateIds?.Count ?? 0) + (JobIds?.Count ?? 0) + (ClientContactIds?.Count ?? 0) + (TicketIds?.Count ?? 0);

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var total = Total();
        if (total == 0)
            yield return new ValidationResult("Choose at least one candidate, job or contact to add.", [nameof(CandidateIds)]);
        else if (total > HotlistRules.MaxBatch)
            yield return new ValidationResult($"Add at most {HotlistRules.MaxBatch} entries at a time.", [nameof(CandidateIds)]);
    }
}

/// <summary>The body of <c>POST hotlists/{id}/items/remove</c>: the hotlist item ids (<see cref="HotlistItemModel.Id"/>) to take off the list.</summary>
public class RemoveHotlistItemsModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<Guid> ItemIds { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (ItemIds.Count == 0)
            yield return new ValidationResult("Choose at least one entry to remove.", [nameof(ItemIds)]);
        else if (ItemIds.Count > HotlistRules.MaxBatch)
            yield return new ValidationResult($"Remove at most {HotlistRules.MaxBatch} entries at a time.", [nameof(ItemIds)]);
    }
}

/// <summary>Where <c>PUT hotlists/{id}/items/order</c> moves the chosen entries: to the top or bottom of the list, or one place up or down past the neighbour the caller can see.</summary>
public enum HotlistMoveDirectionConstants
{
    Top = 0,
    Up = 1,
    Down = 2,
    Bottom = 3,
}

/// <summary>The body of <c>PUT hotlists/{id}/items/order</c>: the entries to move and where. The chosen entries keep their order among themselves.</summary>
public class MoveHotlistItemsModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<Guid> ItemIds { get; set; } = [];

    [Required]
    public HotlistMoveDirectionConstants Direction { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (ItemIds.Count == 0)
            yield return new ValidationResult("Choose at least one entry to move.", [nameof(ItemIds)]);
        else if (ItemIds.Count > HotlistRules.MaxBatch)
            yield return new ValidationResult($"Move at most {HotlistRules.MaxBatch} entries at a time.", [nameof(ItemIds)]);
    }
}

/// <summary>The body of <c>POST hotlists/{id}/email</c>: send one of the company's email templates to the candidates among the chosen entries.</summary>
public class EmailHotlistModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<Guid> ItemIds { get; set; } = [];

    [Required]
    public Guid EmailTemplateId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (ItemIds.Count == 0)
            yield return new ValidationResult("Choose at least one candidate to email.", [nameof(ItemIds)]);
        else if (ItemIds.Count > HotlistRules.MaxBatch)
            yield return new ValidationResult($"Email at most {HotlistRules.MaxBatch} entries at a time.", [nameof(ItemIds)]);
        if (EmailTemplateId == Guid.Empty)
            yield return new ValidationResult("Choose an email template.", [nameof(EmailTemplateId)]);
    }
}

/// <summary>What happened to one entry of a bulk hotlist action. <c>TargetId</c> is the candidate, job or contact id (for an add) or the hotlist item id (for a remove or an email). <c>Message</c> says why not (or "Already on the list").</summary>
public class HotlistItemResultModel : IModel
{
    [Required]
    public Guid TargetId { get; set; }

    [Required]
    public HotlistItemKindConstants Kind { get; set; }

    public string? Name { get; set; }

    [Required]
    public bool Succeeded { get; set; }

    public string? Message { get; set; }
}

/// <summary>The outcome of a bulk hotlist action: one row per entry asked for, and the counts. Response-only.</summary>
public class HotlistBulkResultModel : IModel
{
    [Required]
    public int SucceededCount { get; set; }

    [Required]
    public int FailedCount { get; set; }

    [Required]
    public List<HotlistItemResultModel> Items { get; set; } = [];
}
