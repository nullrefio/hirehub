using System.Text.Json;
using Nullref.HireHub.DataStorage.DemographicDataContext.Entity;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Demographic.Models;
using DemographicDataContextType = Nullref.HireHub.DataStorage.DemographicDataContext.DemographicDataContext;

namespace Nullref.HireHub.Services.Core.Features.Demographic.Services;

public interface IDemographicDataService
{
    [CommandMethod]
    Task Submit(Guid candidateId, SubmitDemographicModel model);
    [CommandMethod]
    Task Decline(Guid candidateId);
    [QueryMethod]
    Task<DemographicAggregateModel> GetAggregates(string groupByKey);
}

/// <summary>
/// The ONLY code path that constructs a DemographicDataContextType (TIER0-CHUNK3-SPEC.md §8).
/// Deliberately does NOT derive from ServiceBase/take IServiceConfiguration - it builds its own
/// per-tenant DemographicDataContextType instance directly, the same way ServiceConfiguration
/// builds TenantContext for every ordinary service, so that nothing about this store is
/// reachable from a service that only asked for the ordinary tenant config. Every call is
/// audited via IAuditService, in the tenant schema (not the demographic schema) - this service
/// logs that a demographic read/write happened, it never reads the audit log itself.
/// </summary>
[ScopedLifetime]
public class DemographicDataService : IDemographicDataService
{
    private readonly DemographicDataContextType _context;
    private readonly IAuditService _auditService;

    public DemographicDataService(
        DemographicDataContextType context,
        IAuditService auditService)
    {
        // DataContextInstaller already resolves and opens this against the caller's own
        // demographic schema (Username = that tenant's role, per DemographicDataContext's
        // schema-per-tenant connection strategy, same as TenantDataContext) - nothing left to
        // do here but take it.
        _context = context;
        _auditService = auditService;
    }

    public async Task Submit(Guid candidateId, SubmitDemographicModel model)
    {
        var entity = await GetOrCreate(candidateId);
        entity.ResponsesJson = model.ResponsesJson;
        entity.ResponseState = DemographicResponseStateConstants.Answered;
        entity.CollectedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        await _auditService.Log(AuditSubjectTypeConstants.CandidateDemographic, candidateId, AuditActionConstants.Update,
            DataClassConstants.DemographicSelfId, PurposeCodeConstants.RoutineRecruiting);
    }

    public async Task Decline(Guid candidateId)
    {
        var entity = await GetOrCreate(candidateId);
        entity.ResponseState = DemographicResponseStateConstants.Declined;
        entity.CollectedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        await _auditService.Log(AuditSubjectTypeConstants.CandidateDemographic, candidateId, AuditActionConstants.Update,
            DataClassConstants.DemographicSelfId, PurposeCodeConstants.RoutineRecruiting);
    }

    public async Task<DemographicAggregateModel> GetAggregates(string groupByKey)
    {
        // An aggregate pull is definitionally not routine day-to-day recruiting
        // (TIER0-CHUNK3-SPEC.md §6), unlike Submit/Decline above.
        await _auditService.Log(AuditSubjectTypeConstants.CandidateDemographic, Guid.Empty, AuditActionConstants.ListView,
            DataClassConstants.DemographicSelfId, PurposeCodeConstants.ComplianceReview);

        var answered = await _context.CandidateDemographic
            .AsNoTracking()
            .Where(x => x.ResponseState == DemographicResponseStateConstants.Answered && x.ResponsesJson != null)
            .Select(x => x.ResponsesJson!)
            .ToListAsync();

        var rawGroups = new Dictionary<string, int>();
        foreach (var json in answered)
        {
            string value;
            try
            {
                using var doc = JsonDocument.Parse(json);
                value = doc.RootElement.TryGetProperty(groupByKey, out var element)
                    ? element.ToString()
                    : "(unspecified)";
            }
            catch (JsonException)
            {
                value = "(unspecified)";
            }

            rawGroups[value] = rawGroups.GetValueOrDefault(value) + 1;
        }

        var counts = ApplySuppression(rawGroups);

        return new DemographicAggregateModel
        {
            GroupByKey = groupByKey,
            Counts = counts,
            TotalAnswered = answered.Count,
        };
    }

    /// <summary>Minimum cell size >=5, complementary suppression (FEATURES.md §8.4): any group
    /// under 5 is folded into "Other" rather than shown, and if exactly one group would
    /// otherwise be the only one folded in, a second (the smallest shown) group is folded in too
    /// - showing every-group-but-one next to a known total lets the hidden one be recovered by
    /// subtraction, so one suppression alone is not enough.</summary>
    internal static Dictionary<string, int> ApplySuppression(Dictionary<string, int> rawGroups)
    {
        var shown = rawGroups.Where(x => x.Value >= 5).ToDictionary(x => x.Key, x => x.Value);
        var suppressed = rawGroups.Where(x => x.Value < 5).ToList();

        if (suppressed.Count == 1 && shown.Count > 0)
        {
            var smallest = shown.OrderBy(x => x.Value).First();
            shown.Remove(smallest.Key);
            suppressed.Add(smallest);
        }

        var otherCount = suppressed.Sum(x => x.Value);
        if (otherCount > 0)
        {
            shown["Other"] = otherCount;
        }

        return shown;
    }

    private async Task<CandidateDemographic> GetOrCreate(Guid candidateId)
    {
        var entity = await _context.CandidateDemographic.FirstOrDefaultAsync(x => x.CandidateId == candidateId);
        if (entity != null)
        {
            return entity;
        }

        entity = new CandidateDemographic(candidateId);
        _context.CandidateDemographic.Add(entity);
        return entity;
    }
}
