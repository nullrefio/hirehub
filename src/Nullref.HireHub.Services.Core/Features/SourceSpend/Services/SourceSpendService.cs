using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.SourceSpend.Services;

public interface ISourceSpendService
{
    /// <summary>The month by source grid between the months of two days (at most <see cref="SourceSpendRules.MaxMonths"/> months and not backwards, else 422). Rows: every integration client, every distinct non-integration <c>Ticket.Source</c> of the last
    /// 24 months (merged by key, the alphabetically first spelling shown) and every source that already has spend; never the manual label. Needs ViewRates tenant-wide (403 <c>view_rates_required</c>) on top of the controller's gate.</summary>
    [QueryMethod]
    Task<SourceSpendGridModel> List(DateOnly from, DateOnly to);

    /// <summary>Upserts one cell by (source key, month); an Amount of null deletes the row. Validated first (422). Needs ViewRates tenant-wide (403 <c>view_rates_required</c>); an unknown integration client is a 404.</summary>
    [CommandMethod]
    Task<SourceSpendCellModel> Save(SaveSourceSpendModel model);
}

/// <summary>
/// What the agency spends per application source per month (Chunk 69, DATA-INSIGHTS-CHUNK69-SPEC.md). The Source yield report's cost-per-start card reads these rows (<c>AnalyticsService.GetSourceRoi</c>); this service is the only writer.
/// A row is matched to tickets by <see cref="SourceSpendRules.KeyFor"/>, never by anything the caller supplies. Money: the controller stacks ManageSourceSpend and ViewRates, and the service re-checks ViewRates tenant-wide. Spend is agency cost
/// data, not personal data, so no audit entry is written (<c>CreatedBy</c>/<c>ModifiedBy</c> keep the trail).
/// </summary>
[ScopedLifetime]
public class SourceSpendService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService) : ServiceBase(serviceConfiguration), ISourceSpendService
{
    /// <summary>How far back a ticket's source is offered as a row of the grid.</summary>
    public const int TicketLookbackMonths = 24;

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<SourceSpendGridModel> List(DateOnly from, DateOnly to)
    {
        await RequireViewRates();

        var firstMonth = SourceSpendRules.FirstOfMonth(from);
        var lastMonth = SourceSpendRules.FirstOfMonth(to);
        if (firstMonth > lastMonth)
            throw new RequestValidationException(nameof(from), "The first month must not be after the last month.");

        var months = SourceSpendRules.Months(firstMonth, lastMonth);
        if (months.Count > SourceSpendRules.MaxMonths)
            throw new RequestValidationException(nameof(to), $"The grid can show at most {SourceSpendRules.MaxMonths} months.");

        var spendRows = await TenantContext.SourceSpend.AsNoTracking()
            .Select(x => new { x.Id, x.SourceKey, x.Source, x.IntegrationClientId, x.Month, x.Amount, x.Currency, x.Note })
            .ToListAsync();

        // Every row is keyed once; the name is the client's name for a client (the Yield report shows the same), else the alphabetically first spelling of the text.
        var rows = new Dictionary<string, (string Name, Guid? ClientId)>();
        void Offer(string key, string name, Guid? clientId)
        {
            if (!rows.TryGetValue(key, out var current) || (clientId == null && string.CompareOrdinal(name, current.Name) < 0))
                rows[key] = (name, clientId);
        }

        var clients = await TenantContext.IntegrationClient.AsNoTracking().Select(x => new { x.Id, x.Name }).ToListAsync();
        foreach (var client in clients)
            Offer(SourceSpendRules.KeyFor(client.Id, string.Empty), client.Name, client.Id);

        var since = DateOnly.FromDateTime(NowUtc()).AddMonths(-TicketLookbackMonths);
        var sinceUtc = since.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var ticketSources = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.IntegrationClientId == null && x.Source != null && x.Source != "" && x.CreatedTimestamp >= sinceUtc)
            .Select(x => x.Source!)
            .Distinct()
            .ToListAsync();
        foreach (var source in ticketSources.Where(x => !string.IsNullOrWhiteSpace(x) && !SourceSpendRules.IsManual(x)))
            Offer(SourceSpendRules.KeyFor(null, source), source.Trim(), null);

        foreach (var row in spendRows)
            Offer(row.SourceKey, row.Source, row.IntegrationClientId);

        var inWindow = spendRows.Where(x => x.Month >= firstMonth && x.Month <= lastMonth).ToList();
        var sources = rows
            .OrderBy(x => x.Value.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Key, StringComparer.Ordinal)
            .Select(x =>
            {
                var mine = inWindow.Where(r => r.SourceKey == x.Key).ToDictionary(r => r.Month);
                var cells = months.Select(month => mine.TryGetValue(month, out var r)
                        ? new SourceSpendCellModel { Id = r.Id, Month = month, Amount = r.Amount, Currency = r.Currency, Note = r.Note }
                        : new SourceSpendCellModel { Month = month })
                    .ToList();
                return new SourceSpendSourceModel
                {
                    SourceKey = x.Key,
                    Name = x.Value.Name,
                    IsIntegrationClient = x.Value.ClientId != null,
                    IntegrationClientId = x.Value.ClientId,
                    Cells = cells,
                    Total = SourceSpendRules.Sum(mine.Values.Select(r => (r.Amount, r.Currency))).Total,
                };
            })
            .ToList();

        return new SourceSpendGridModel
        {
            From = firstMonth,
            To = lastMonth,
            Months = months,
            DefaultCurrency = inWindow.GroupBy(x => x.Currency).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "USD",
            Sources = sources,
        };
    }

    public async Task<SourceSpendCellModel> Save(SaveSourceSpendModel model)
    {
        model.Validate();
        await RequireViewRates();

        Guid? clientId = model.IntegrationClientId;
        string source;
        if (clientId is { } id)
        {
            var client = await TenantContext.IntegrationClient.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Name, x.SourceLabel }).FirstOrDefaultAsync()
                ?? throw new EntityNotFoundException(nameof(model.IntegrationClientId));
            var label = string.IsNullOrWhiteSpace(client.SourceLabel) ? client.Name : client.SourceLabel;
            source = label.Trim();
            if (source.Length > TenantEntity.SourceSpend.MaxLengthValues.Source)
                source = source[..TenantEntity.SourceSpend.MaxLengthValues.Source];
        }
        else
        {
            source = model.Source!.Trim();
        }

        var key = SourceSpendRules.KeyFor(clientId, source);
        var amount = model.Amount is { } a ? SourceSpendRules.Normalise(a) : (decimal?)null;
        var currency = model.Currency.ToUpperInvariant();
        var note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();

        try
        {
            return await Upsert(key, source, clientId, model.Month, amount, currency, note);
        }
        catch (DbUpdateException)
        {
            // Two people entered the same new cell at once: the unique (key, month) index refused the second insert. Start clean and apply the second save as an update.
            TenantContext.ChangeTracker.Clear();
            return await Upsert(key, source, clientId, model.Month, amount, currency, note);
        }
    }

    private async Task<SourceSpendCellModel> Upsert(string key, string source, Guid? clientId, DateOnly month, decimal? amount, string currency, string? note)
    {
        var entity = await TenantContext.SourceSpend.FirstOrDefaultAsync(x => x.SourceKey == key && x.Month == month);

        if (amount is not { } value)
        {
            if (entity != null)
            {
                TenantContext.SourceSpend.Remove(entity);
                await TenantContext.SaveChangesAsync();
            }

            return new SourceSpendCellModel { Month = month };
        }

        if (entity == null)
        {
            entity = new TenantEntity.SourceSpend { Source = source, SourceKey = key, IntegrationClientId = clientId, Month = month };
            TenantContext.SourceSpend.Add(entity);
        }
        else if (clientId != null)
        {
            // A client row follows the client's current label; a text row keeps the spelling first typed.
            entity.Source = source;
        }

        entity.Amount = value;
        entity.Currency = currency;
        entity.Note = note;
        await TenantContext.SaveChangesAsync();
        return entity.ToCellModel();
    }

    private async Task RequireViewRates()
    {
        if (!await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewRates))
            throw new CodedForbiddenException("view_rates_required", "Source spend needs the View Rates permission.");
    }
}
