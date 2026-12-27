using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Models;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Utilities;

namespace Nullref.HireHub.Services.Core.Features.RecordKeeping.Services;

public interface IRecordKeepingService
{
    [CommandMethod]
    Task<LegalHoldModel> OpenHold(OpenLegalHoldModel model);

    [CommandMethod]
    Task<LegalHoldModel> CloseHold(Guid holdId);

    [QueryMethod]
    Task<ListItemsModel<LegalHoldModel>> ListHolds(LegalHoldScopeConstants? scope, Guid? scopeId);

    [CommandMethod]
    Task<RetentionPolicyModel> SetRetentionPolicy(SetRetentionPolicyModel model);

    [QueryMethod]
    Task<RetentionPolicyModel?> GetCurrentRetentionPolicy(RecordClassConstants recordClass);

    [QueryMethod]
    Task<ListItemsModel<RetentionPolicyModel>> GetRetentionPolicyHistory(RecordClassConstants recordClass);

    /// <summary>FEATURES.md §8.2 — reuses TIER0-CHUNK1-SPEC.md's TicketStageTransition verbatim
    /// (no new table, no new index). Every Ticket with JobId == jobId, INCLUDING tombstoned ones
    /// not yet purged (.IgnoreQueryFilters() — a charge can legitimately ask about a candidate
    /// whose ticket was later deleted), each one's stage as of asOfDate (its latest real, non-
    /// skip TicketStageTransition with OccurredAt &lt;= asOfDate; a ticket with none is excluded
    /// — it hadn't applied yet) alongside its actual current stage, for comparison. Gated by
    /// ViewAuditLog at the controller (RecordKeepingController, Session 5) — not a new
    /// permission (TIER0-CHUNK21-SPEC.md §0 Decision 15).</summary>
    [QueryMethod]
    Task<ListItemsModel<ComparablePositionModel>> GetComparablePositions(Guid jobId, DateTime asOfDate);

    /// <summary>The candidates' data-deletion requests made in the mobile app (<c>CandidateDataDeletionRequest</c>), oldest first so the longest-waiting is on top,
    /// optionally just one status. Gated by ManageRecordRetention at the controller.</summary>
    [QueryMethod]
    Task<ListItemsModel<DataDeletionRequestModel>> ListDataDeletionRequests(CandidateDataDeletionStatusConstants? status);
}

/// <summary>
/// Legal-hold and retention-policy administration, plus the "comparable position" compliance
/// lookup (TIER0-CHUNK21-SPEC.md §0 Decision 16, FEATURES.md §8.1/§8.2). Every hold/policy write
/// is audited via IAuditService — the same explicit-sibling-service-dependency shape
/// DemographicDataService already uses, since compliance-sensitive writes in this codebase are
/// always logged (TicketService.Delete, Decision 11, is the other example). Gated by
/// PermissionConstants.ManageRecordRetention at the controller (RecordKeepingController, Session
/// 5) — this service, like every other ServiceBase-derived service, trusts that the caller was
/// already authorized and does not re-check permissions itself.
///
/// Deliberately does NOT check LegalHold against anything here — opening/closing a hold and
/// setting a retention policy are the CRUD surface the hold/purge machinery is built out of, not
/// consumers of it. Checking a hold before a purge is IRetentionPurgeService's own job
/// (TIER0-CHUNK21-SPEC.md §0 Decision 9), a later session's scope.
/// </summary>
[ScopedLifetime]
public class RecordKeepingService(IServiceConfiguration serviceConfiguration, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IRecordKeepingService
{
    public async Task<LegalHoldModel> OpenHold(OpenLegalHoldModel model)
    {
        model.Validate();

        // A hold must be able to protect a Ticket that has already been tombstoned (the exact
        // scenario a litigation hold opened mid-matter needs to cover) — IgnoreQueryFilters()
        // here, not a bare lookup, or an already-deleted-but-not-yet-purged ticket could never
        // be held at all, defeating the point of the purge worker's own hold check
        // (TIER0-CHUNK21-SPEC.md §0 Decision 9).
        if (model.Scope == LegalHoldScopeConstants.Ticket)
        {
            await TenantContext.Ticket
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == model.ScopeId)
                .ThrowIfNotFoundAsync(nameof(OpenHold));
        }
        else
        {
            await TenantContext.Job
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == model.ScopeId)
                .ThrowIfNotFoundAsync(nameof(OpenHold));
        }

        var entity = new TenantDataContext.Entity.LegalHold
        {
            Scope = model.Scope,
            ScopeId = model.ScopeId,
            OpenedByUserId = UserContextService.UserId,
            MatterRef = model.MatterRef,
        };

        TenantContext.LegalHold.Add(entity);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.LegalHold, entity.Id, AuditActionConstants.Create,
            DataClassConstants.Administrative, PurposeCodeConstants.Investigation);

        return entity.ToModel();
    }

    public async Task<LegalHoldModel> CloseHold(Guid holdId)
    {
        var entity = await TenantContext.LegalHold
            .FirstOrDefaultAsync(x => x.Id == holdId)
            .ThrowIfNotFoundAsync(nameof(CloseHold));

        // A closed hold is never re-opened — a matter held again later opens a new row instead
        // (TIER0-CHUNK21-SPEC.md §0 Decision 8), so closing an already-closed hold is a caller
        // error, not a no-op.
        if (entity.ClosedAt != null)
            throw new InvalidOperationException($"{nameof(CloseHold)}: LegalHold {holdId} is already closed.");

        entity.ClosedAt = DateTime.UtcNow;
        entity.ClosedByUserId = UserContextService.UserId;
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.LegalHold, holdId, AuditActionConstants.Update,
            DataClassConstants.Administrative, PurposeCodeConstants.ComplianceReview);

        return entity.ToModel();
    }

    public async Task<ListItemsModel<LegalHoldModel>> ListHolds(LegalHoldScopeConstants? scope, Guid? scopeId)
        => new ListItemsModel<LegalHoldModel>
        {
            Items = await TenantContext.LegalHold.AsNoTracking()
                .WhereNotNull(scope, value => x => x.Scope == value)
                .WhereNotNull(scopeId, value => x => x.ScopeId == value)
                .OrderByDescending(x => x.OpenedAt)
                .Select(x => x.ToModel())
                .ToListAsync()
        };

    /// <summary>Closes the current open row for this RecordClass (if any) and opens a new one —
    /// the same close-and-replace shape JobService.SetRecruiter already uses for
    /// JobRecruiterHistory (TIER0-CHUNK21-SPEC.md §0 Decision 10). Unlike SetRecruiter, this
    /// always writes a new row even if the values are unchanged — every deliberate retention-
    /// policy-setting action (however it turns out) is its own event worth its own effective-
    /// dated record for an auditor to see later.</summary>
    public async Task<RetentionPolicyModel> SetRetentionPolicy(SetRetentionPolicyModel model)
    {
        model.Validate();

        var occurredAt = DateTime.UtcNow;

        var currentPolicy = await TenantContext.RetentionPolicy
            .FirstOrDefaultAsync(x => x.RecordClass == model.RecordClass && x.ValidTo == null);
        if (currentPolicy != null)
            currentPolicy.ValidTo = occurredAt;

        var entity = new TenantDataContext.Entity.RetentionPolicy
        {
            RecordClass = model.RecordClass,
            DurationDays = model.DurationDays,
            Basis = model.Basis,
            Jurisdiction = model.Jurisdiction,
            SetByUserId = UserContextService.UserId,
            ValidFrom = occurredAt,
            ValidTo = null,
        };

        TenantContext.RetentionPolicy.Add(entity);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.RetentionPolicy, entity.Id, AuditActionConstants.Create,
            DataClassConstants.Administrative, PurposeCodeConstants.ComplianceReview);

        return entity.ToModel();
    }

    public async Task<RetentionPolicyModel?> GetCurrentRetentionPolicy(RecordClassConstants recordClass)
    {
        var entity = await TenantContext.RetentionPolicy.AsNoTracking()
            .FirstOrDefaultAsync(x => x.RecordClass == recordClass && x.ValidTo == null);

        return entity?.ToModel();
    }

    public async Task<ListItemsModel<RetentionPolicyModel>> GetRetentionPolicyHistory(RecordClassConstants recordClass)
        => new ListItemsModel<RetentionPolicyModel>
        {
            Items = await TenantContext.RetentionPolicy.AsNoTracking()
                .Where(x => x.RecordClass == recordClass)
                .OrderByDescending(x => x.ValidFrom)
                .Select(x => x.ToModel())
                .ToListAsync()
        };

    public async Task<ListItemsModel<DataDeletionRequestModel>> ListDataDeletionRequests(CandidateDataDeletionStatusConstants? status)
    {
        var query = TenantContext.CandidateDataDeletionRequest.AsNoTracking();
        if (status != null)
            query = query.Where(x => x.Status == status);

        return new ListItemsModel<DataDeletionRequestModel>
        {
            Items = await query
                .OrderBy(x => x.RequestedAt)
                .Select(x => new DataDeletionRequestModel
                {
                    Id = x.Id,
                    CandidateEmail = x.EmailNormalized,
                    Status = x.Status,
                    Reason = x.Reason,
                    RequestedAt = x.RequestedAt,
                    ProcessedAt = x.ProcessedAt,
                    ProcessedByUserId = x.ProcessedByUserId,
                    ProcessingNote = x.ProcessingNote,
                })
                .ToListAsync()
        };
    }

    public async Task<ListItemsModel<ComparablePositionModel>> GetComparablePositions(Guid jobId, DateTime asOfDate)
    {
        var tickets = await TenantContext.Ticket
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(x => x.JobId == jobId)
            .Select(x => new { x.Id, x.CandidateId, x.CurrentStageId })
            .ToListAsync();

        var result = new ListItemsModel<ComparablePositionModel>();
        if (tickets.Count == 0)
            return result;

        var ticketIds = tickets.Select(x => x.Id).ToList();

        // Skip rows (WasSkipped) share the exact OccurredAt of the real move that caused them
        // and target a stage the ticket never actually rested on — excluded here for the same
        // reason AnalyticsService excludes them from its own dwell-time/current-position
        // calculations, so a stage jump doesn't get misreported as "as of that instant, this
        // candidate was on the skipped-over stage."
        var transitions = await TenantContext.TicketStageTransition
            .AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId) && !x.WasSkipped && x.OccurredAt <= asOfDate)
            .Select(x => new { x.TicketId, x.ToStageId, x.OccurredAt })
            .ToListAsync();

        var candidateIds = tickets.Select(x => x.CandidateId).Distinct().ToList();
        var candidateNames = await TenantContext.Candidate.AsNoTracking()
            .Where(x => candidateIds.Contains(x.Id))
            .Select(x => new { x.Id, x.FirstName, x.LastName })
            .ToDictionaryAsync(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());

        var stageIds = tickets.Select(x => x.CurrentStageId)
            .Concat(transitions.Select(x => x.ToStageId))
            .Distinct()
            .ToList();
        var stageNames = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => stageIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name);

        foreach (var ticket in tickets)
        {
            var asOf = transitions
                .Where(x => x.TicketId == ticket.Id)
                .OrderByDescending(x => x.OccurredAt)
                .FirstOrDefault();

            if (asOf == null)
                continue; // hadn't applied yet as of asOfDate

            result.Items.Add(new ComparablePositionModel
            {
                TicketId = ticket.Id,
                CandidateId = ticket.CandidateId,
                CandidateDisplayName = candidateNames.TryGetValue(ticket.CandidateId, out var name) ? name : string.Empty,
                StageIdAsOfDate = asOf.ToStageId,
                StageNameAsOfDate = stageNames.TryGetValue(asOf.ToStageId, out var asOfName) ? asOfName : string.Empty,
                CurrentStageId = ticket.CurrentStageId,
                CurrentStageName = stageNames.TryGetValue(ticket.CurrentStageId, out var currentName) ? currentName : string.Empty,
            });
        }

        return result;
    }
}
