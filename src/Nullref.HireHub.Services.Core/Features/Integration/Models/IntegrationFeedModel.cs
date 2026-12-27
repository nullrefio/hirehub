namespace Nullref.HireHub.Services.Core.Features.Integration.Models;

/// <summary>
/// One page of an IntegrationApi change feed (INTEGRATION-API-SPEC.md section 6). Deliberately not
/// <c>PaginatedResponseModel</c>: that type pages by <c>PageNumber</c> with a default of 10, while the spec fixes
/// <c>page</c> from 1 and <c>pageSize</c> default 50, max 200, and the feeds need <see cref="NextUpdatedSince"/>.
/// Feeds are ordered by <c>updatedAt</c> ascending (then id), so a poller walks the pages with a fixed
/// <c>updatedSince</c>, then passes the last page's <see cref="NextUpdatedSince"/> on its next poll.
/// </summary>
public class IntegrationFeedModel<T> : AbstractValidatableModel
{
    [Required]
    [System.ComponentModel.Description("This page of items, oldest change first.")]
    public List<T> Items { get; set; } = [];
    /// <summary>1-based.</summary>
    [Required]
    [System.ComponentModel.Description("The page number returned (from 1).")]
    public int Page { get; set; }
    [Required]
    [System.ComponentModel.Description("The page size used.")]
    public int PageSize { get; set; }
    /// <summary>Rows matching the filter across all pages.</summary>
    [Required]
    [System.ComponentModel.Description("How many items match in all.")]
    public int TotalItems { get; set; }
    [Required]
    [System.ComponentModel.Description("Whether another page follows.")]
    public bool HasMore { get; set; }
    /// <summary>The newest <c>updatedAt</c> on this page: pass it as <c>updatedSince</c> on the next poll. The
    /// filter is INCLUSIVE (<c>updatedAt &gt;= updatedSince</c>), so the newest row is returned again next time and
    /// a consumer must treat the feed as at-least-once (every write here is an idempotent upsert on the consumer
    /// side too). An empty page echoes the <c>updatedSince</c> it was asked for (null if none was given).</summary>
    [System.ComponentModel.Description("The cursor for your next poll: the largest updatedAt on this page (or the updatedSince you sent when the page is empty). Pass it as updatedSince. Overlap with the previous page is expected and safe.")]
    public DateTime? NextUpdatedSince { get; set; }
}

/// <summary>Paging and change-feed parameters shared by the IntegrationApi list endpoints.</summary>
public abstract class IntegrationFeedQueryModel : AbstractValidatableModel
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    /// <summary>Return only rows changed at or after this instant (UTC). Omitted = everything.</summary>
    public DateTime? UpdatedSince { get; set; }

    /// <summary>1-based.</summary>
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = DefaultPageSize;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Page < 1)
            yield return new ValidationResult("page must be 1 or greater.", [nameof(Page)]);

        if (PageSize < 1 || PageSize > MaxPageSize)
            yield return new ValidationResult($"pageSize must be between 1 and {MaxPageSize}.", [nameof(PageSize)]);
    }

    /// <summary><see cref="UpdatedSince"/> as a UTC instant (an unspecified kind is taken to be UTC).</summary>
    public DateTime? UpdatedSinceUtc => UpdatedSince.HasValue ? IntegrationTime.ToUtc(UpdatedSince.Value) : null;
}

/// <summary>Kind-safe UTC conversion: Npgsql refuses to write a non-UTC DateTime to timestamptz.</summary>
public static class IntegrationTime
{
    /// <summary>Drops the sub-microsecond ticks: Postgres keeps microseconds, so a value still held in memory after a save
    /// (100 ns ticks) would differ from the same value read back. Anything echoed right after a write goes through this.</summary>
    public static DateTime ToStoredPrecision(DateTime value) => new(value.Ticks / 10 * 10, value.Kind);

    public static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
