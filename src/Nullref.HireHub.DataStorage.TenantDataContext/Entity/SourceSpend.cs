using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// What the agency spent on one application source in one month (Chunk 69, DATA-INSIGHTS-CHUNK69-SPEC.md): "$1,200 on Northwind Therapy in October". The Source yield report groups tickets by
/// <c>SourceYieldRules.SourceKey</c> (an integration client by id, anything else by trimmed lower-case text), and <see cref="SourceKey"/> is that same key, computed by the service with the same function, so the
/// cost report and the yield report cannot drift. <see cref="Source"/> is display text only. One row per (<see cref="SourceKey"/>, <see cref="Month"/>); clearing a cell deletes its row. Agency cost data, not personal data:
/// no audit entry, <c>CreatedBy</c>/<c>ModifiedBy</c> from <see cref="AuditableEntityBase"/> are the trail. Write only through ISourceSpendService.
/// </summary>
public class SourceSpend : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Source = 100;
        public const int SourceKey = 120;
        public const int Currency = 3;
        public const int Note = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Display text: the integration client's <c>SourceLabel</c> (else its name), or the <c>Ticket.Source</c> text as typed.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Source)]
    public string Source { get; set; } = string.Empty;

    /// <summary><c>SourceYieldRules.SourceKey(IntegrationClientId, Source)</c>: what tickets are matched on. Computed by the service only, never supplied by a client.</summary>
    [Required]
    [MaxLength(MaxLengthValues.SourceKey)]
    public string SourceKey { get; set; } = string.Empty;

    /// <summary>The integration client this spend is for, or null for a text source. Clients are never deleted, so the foreign key is Restrict.</summary>
    public Guid? IntegrationClientId { get; set; }

    public virtual IntegrationClient? IntegrationClient { get; set; }

    /// <summary>Always the first day of the month.</summary>
    [Required]
    public DateOnly Month { get; set; }

    /// <summary>0 to 10,000,000 with at most two decimals (checked by the service).</summary>
    [Required]
    public decimal Amount { get; set; }

    /// <summary>Three upper-case letters, shape-only like <c>Offer.CompensationCurrency</c>. Mixed currencies are never summed.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Currency)]
    public string Currency { get; set; } = "USD";

    [MaxLength(MaxLengthValues.Note)]
    public string? Note { get; set; }
}
