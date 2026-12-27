using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Services;

public interface IAssignmentTimelineService
{
    /// <summary>The assignment timeline (Chunk 54b): one row per clinician with a bar per assignment that touches the window, and the markers on each bar. <paramref name="from"/> and <paramref name="to"/> default
    /// as described on <see cref="AssignmentTimelineRules"/> (at most 18 months; 422 <c>invalid_window</c> / <c>window_too_large</c> otherwise). <paramref name="recruiterUserId"/> keeps assignments whose application is
    /// assigned to that user or whose job they recruit for; <paramref name="facility"/> keeps one facility (case-insensitive); <paramref name="clientId"/> (Chunk 57b) keeps the assignments at any facility of one client. Only tickets the caller may see are used (confidential jobs included). No rate, amount or demographic
    /// field is ever returned; the bar's margin band (Chunk 62a) is a word filled only for a caller with ViewRates. The caller must hold ViewCandidates (the controller's gate).</summary>
    [QueryMethod]
    Task<AssignmentTimelineModel> Get(DateOnly? from = null, DateOnly? to = null, Guid? recruiterUserId = null, string? facility = null, Guid? clientId = null);
}

/// <summary>
/// Chunk 54b (PLACEMENT-INSIGHTS-PLAN.md): "who finishes when, and does anything go wrong in between?". Read-only. Assignments come from the 54a record through <see cref="TicketVisibility"/> (a ticket the caller may not
/// see contributes nothing, so a confidential job is never drawn for someone who cannot see it); status is derived from the dates (<see cref="AssignmentRules"/>); cancelled assignments (Chunk 67a) are drawn as bars too, hollow, with who called it off and why; they carry no markers because they never ran.
/// Credential markers reuse the 53b expiry radar (<see cref="ICredentialExpiryRadarService.GetExpiring(DateOnly, int, Guid?, bool)"/>) over its longest horizon, so they stop at the radar's horizon (reported as
/// <see cref="AssignmentTimelineModel.MarkerHorizonEnd"/>); the radar applies its own visibility. A radar row is matched to a clinician by candidate id or, because one person can have several candidate rows,
/// by e-mail. A fixed number of queries however many assignments there are. The model has no amounts; its one money-derived field is the margin band, left null for a caller without ViewRates.
/// </summary>
[ScopedLifetime]
public class AssignmentTimelineService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, ICredentialExpiryRadarService credentialExpiryRadarService)
    : ServiceBase(serviceConfiguration), IAssignmentTimelineService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    public async Task<AssignmentTimelineModel> Get(DateOnly? from = null, DateOnly? to = null, Guid? recruiterUserId = null, string? facility = null, Guid? clientId = null)
    {
        var today = Today();
        var (windowFrom, windowTo) = AssignmentTimelineRules.ResolveWindow(from, to, today);
        var facilityFilter = string.IsNullOrWhiteSpace(facility) ? null : facility.Trim().ToLowerInvariant();

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var visibleTickets = visibility.Apply(TenantContext.Ticket.AsNoTracking());

        // Everything that touches the window on a ticket the caller may see, cancelled ones included (Chunk 67a: they are drawn hollow and carry no markers). (Status is stored only for ended early / cancelled.)
        var scope = TenantContext.Assignment.AsNoTracking()
            .Where(a => a.StartDate <= windowTo && a.EndDate >= windowFrom)
            .Join(visibleTickets, a => a.TicketId, t => t.Id, (a, t) => new BarRow
            {
                AssignmentId = a.Id,
                TicketId = a.TicketId,
                CandidateId = a.CandidateId,
                JobId = a.JobId,
                JobTitle = t.Job!.Title,
                JobStartDate = t.Job!.StartDate,
                Facility = a.Facility,
                ClientId = a.FacilityId != null ? a.ClientFacility!.ClientId : null,
                Shift = a.Shift,
                StartDate = a.StartDate,
                EndDate = a.EndDate,
                StoredStatus = a.Status,
                PlannedEndDate = a.PlannedEndDate,
                CancelledBy = a.CancelledBy,
                CancellationReasonName = a.CancellationReasonId != null ? a.CancellationReason!.Name : null,
                RecruiterUserId = t.Job!.RecruiterUserId ?? t.AssignedToUserId,
                JobRecruiterUserId = t.Job!.RecruiterUserId,
                AssignedToUserId = t.AssignedToUserId,
            });

        var facilities = await scope.Where(x => x.Facility != null).Select(x => x.Facility!).Distinct().OrderBy(x => x).Take(AssignmentTimelineRules.MaxFilterEntries).ToListAsync();
        var recruiterIds = await scope.Where(x => x.RecruiterUserId != null).Select(x => x.RecruiterUserId!.Value).Distinct().Take(AssignmentTimelineRules.MaxFilterEntries).ToListAsync();

        var filtered = scope;
        if (recruiterUserId is { } recruiter)
            filtered = filtered.Where(x => x.AssignedToUserId == recruiter || x.JobRecruiterUserId == recruiter);
        if (facilityFilter != null)
            filtered = filtered.Where(x => x.Facility != null && x.Facility.ToLower() == facilityFilter);
        if (clientId is { } client)
            filtered = filtered.Where(x => x.ClientId == client);

        var found = await filtered.OrderBy(x => x.StartDate).ThenBy(x => x.AssignmentId).Take(AssignmentTimelineRules.MaxBars + 1).ToListAsync();
        var truncated = found.Count > AssignmentTimelineRules.MaxBars;
        var bars = found.Take(AssignmentTimelineRules.MaxBars).ToList();

        var candidateIds = bars.Select(x => x.CandidateId).Distinct().ToList();
        var assignmentIds = bars.Select(x => x.AssignmentId).ToList();
        var candidates = candidateIds.Count == 0
            ? []
            : await TenantContext.Candidate.AsNoTracking()
                .Where(x => candidateIds.Contains(x.Id))
                .Select(x => new CandidateFacts { Id = x.Id, Name = (x.FirstName + " " + x.LastName).Trim(), Email = x.Email })
                .ToListAsync();
        var extensions = assignmentIds.Count == 0
            ? new Dictionary<Guid, DateOnly[]>()
            : (await TenantContext.AssignmentExtension.AsNoTracking()
                    .Where(x => assignmentIds.Contains(x.AssignmentId))
                    .Select(x => new { x.AssignmentId, x.PreviousEndDate })
                    .ToListAsync())
                .GroupBy(x => x.AssignmentId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.PreviousEndDate).ToArray());

        var userIds = bars.Select(x => x.RecruiterUserId).Where(x => x != null).Select(x => x!.Value).Concat(recruiterIds).Distinct().ToList();
        var userNames = userIds.Count == 0
            ? []
            : (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => userIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        var canEdit = await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.EditCandidates);

        // Chunk 62a: the margin band, only for a caller who may see rates; the rates themselves never leave this method.
        var bands = await LoadMarginBands(assignmentIds, today);

        // Credential markers: the radar's rows, matched to a clinician by candidate id or e-mail, for bars that are still live.
        var barModels = bars.Select(x => (Row: x, Status: AssignmentRules.Derive(x.StartDate, x.EndDate, x.StoredStatus, today))).ToList();
        var markersFor = new Dictionary<string, List<ExpiringCredentialModel>>();
        var markerHorizonEnd = today.AddDays(CredentialExpiryRadar.MaxDays - 1);
        var markersMayBeIncomplete = false;
        string PersonKey(Guid candidateId, string? email) => string.IsNullOrWhiteSpace(email) ? candidateId.ToString("N") : email.Trim().ToLowerInvariant();
        var candidateKey = candidates.ToDictionary(x => x.Id, x => PersonKey(x.Id, x.Email));

        if (barModels.Any(x => AssignmentTimelineRules.ShowsCredentialMarkers(x.Status)))
        {
            var radar = await credentialExpiryRadarService.GetExpiring(today, CredentialExpiryRadar.MaxDays);
            markerHorizonEnd = today.AddDays(radar.Days);
            markersMayBeIncomplete = radar.Truncated;

            // The radar names a person by one candidate row; find the e-mail of every row it names that is not already known.
            var radarCandidateIds = radar.Items.Select(x => x.CandidateId).Distinct().Where(id => !candidateKey.ContainsKey(id)).ToList();
            if (radarCandidateIds.Count > 0)
            {
                var extra = await TenantContext.Candidate.AsNoTracking()
                    .Where(x => radarCandidateIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.Email })
                    .ToListAsync();
                foreach (var row in extra)
                    candidateKey[row.Id] = PersonKey(row.Id, row.Email);
            }

            foreach (var item in radar.Items)
            {
                if (!candidateKey.TryGetValue(item.CandidateId, out var key))
                    continue;
                if (!markersFor.TryGetValue(key, out var list))
                    markersFor[key] = list = [];
                list.Add(item);
            }
        }

        var models = barModels.Select(x =>
        {
            var row = x.Row;
            var key = candidateKey.GetValueOrDefault(row.CandidateId, row.CandidateId.ToString("N"));
            var bar = new AssignmentTimelineBarModel
            {
                AssignmentId = row.AssignmentId,
                TicketId = row.TicketId,
                JobId = row.JobId,
                JobTitle = row.JobTitle,
                Facility = row.Facility,
                Shift = row.Shift,
                StartDate = row.StartDate,
                EndDate = row.EndDate,
                Status = x.Status,
                PlannedEndDate = row.PlannedEndDate,
                CancelledBy = row.CancelledBy,
                CancellationReasonName = row.CancellationReasonName,
                OriginalEndDate = extensions.TryGetValue(row.AssignmentId, out var previous) ? AssignmentTimelineRules.OriginalEnd(previous) : null,
                ExtensionCount = extensions.TryGetValue(row.AssignmentId, out var all) ? all.Length : 0,
                RecruiterUserId = row.RecruiterUserId,
                RecruiterName = row.RecruiterUserId is { } id ? userNames.GetValueOrDefault(id) : null,
                CanExtend = canEdit && x.Status is not (AssignmentStatusConstants.EndedEarly or AssignmentStatusConstants.Cancelled),
                MarginBand = x.Status == AssignmentStatusConstants.Cancelled ? null : bands.GetValueOrDefault(row.AssignmentId),
            };

            if (AssignmentTimelineRules.ShowsCredentialMarkers(x.Status) && markersFor.TryGetValue(key, out var credentials))
            {
                foreach (var credential in credentials.Where(c => AssignmentTimelineRules.IsInside(c.ExpiresOn, row.StartDate, row.EndDate)))
                {
                    bar.Markers.Add(new AssignmentTimelineMarkerModel
                    {
                        Kind = AssignmentMarkerKindConstants.CredentialExpiry,
                        Date = credential.ExpiresOn,
                        Label = credential.CredentialType,
                        DaysBeforeEnd = AssignmentTimelineRules.DaysBeforeEnd(credential.ExpiresOn, row.EndDate),
                        IsExpired = credential.ExpiresOn < today,
                        CredentialId = credential.CredentialId,
                    });
                }
            }

            var jobStart = row.JobStartDate is { } started ? DateOnly.FromDateTime(started) : (DateOnly?)null;
            if (AssignmentTimelineRules.ShowsJobStart(x.Status, jobStart, row.StartDate, row.EndDate))
                bar.Markers.Add(new AssignmentTimelineMarkerModel { Kind = AssignmentMarkerKindConstants.JobStart, Date = jobStart!.Value, Label = "Job start" });

            bar.Markers = bar.Markers.OrderBy(m => m.Date).ThenBy(m => m.Kind).ThenBy(m => m.Label, StringComparer.OrdinalIgnoreCase).ToList();
            return (Key: key, Bar: bar, CandidateId: row.CandidateId);
        }).ToList();

        var names = candidates.ToDictionary(x => x.Id, x => x.Name);
        var rows = models
            .GroupBy(x => x.Key)
            .Select(g =>
            {
                var first = g.OrderBy(x => x.Bar.StartDate).ThenBy(x => x.Bar.AssignmentId).First();
                return new AssignmentTimelineRowModel
                {
                    CandidateId = first.CandidateId,
                    Name = names.GetValueOrDefault(first.CandidateId, string.Empty),
                    Bars = g.Select(x => x.Bar).OrderBy(b => b.StartDate).ThenBy(b => b.EndDate).ThenBy(b => b.AssignmentId).ToList(),
                };
            })
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.CandidateId)
            .ToList();

        if (rows.Count > AssignmentTimelineRules.MaxRows)
        {
            rows = rows.Take(AssignmentTimelineRules.MaxRows).ToList();
            truncated = true;
        }

        return new AssignmentTimelineModel
        {
            Today = today,
            From = windowFrom,
            To = windowTo,
            Rows = rows,
            Facilities = facilities,
            Recruiters = userNames.Where(x => recruiterIds.Contains(x.Key)).Select(x => new AssignmentTimelineRecruiterModel { UserId = x.Key, Name = x.Value })
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.UserId).ToList(),
            Truncated = truncated,
            MarkerHorizonEnd = markerHorizonEnd,
            MarkersMayBeIncomplete = markersMayBeIncomplete,
        };
    }

    /// <summary>The margin band of each assignment (Chunk 62a), from the rates in force on the day closest to today; an empty map for a caller without ViewRates.</summary>
    private async Task<Dictionary<Guid, MarginBandConstants?>> LoadMarginBands(List<Guid> assignmentIds, DateOnly today)
    {
        var result = new Dictionary<Guid, MarginBandConstants?>();
        if (assignmentIds.Count == 0 || !await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewRates))
            return result;

        var rates = await TenantContext.Assignment.AsNoTracking()
            .Where(x => assignmentIds.Contains(x.Id))
            .Select(x => new { x.Id, x.StartDate, x.EndDate, x.PayRate, x.BillRate })
            .ToListAsync();
        var changes = (await TenantContext.AssignmentExtension.AsNoTracking()
                .Where(x => assignmentIds.Contains(x.AssignmentId) && (x.NewPayRate != null || x.NewBillRate != null || x.PreviousPayRate != null || x.PreviousBillRate != null))
                .Select(x => new { x.AssignmentId, x.PreviousEndDate, x.PreviousPayRate, x.PreviousBillRate, x.NewPayRate, x.NewBillRate })
                .ToListAsync())
            .GroupBy(x => x.AssignmentId)
            .ToDictionary(g => g.Key, g => g.Select(x => new SpreadRateChange(x.PreviousEndDate.AddDays(1), x.PreviousPayRate, x.PreviousBillRate, x.NewPayRate, x.NewBillRate)).ToList());

        foreach (var rate in rates)
        {
            var assignment = new SpreadAssignment(rate.Id, rate.StartDate, rate.EndDate, rate.PayRate, rate.BillRate, null, null, changes.GetValueOrDefault(rate.Id) ?? []);
            result[rate.Id] = SpreadRules.BandAround(assignment, today);
        }

        return result;
    }

    private sealed class BarRow
    {
        public Guid AssignmentId { get; init; }
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
        public Guid JobId { get; init; }
        public Guid? ClientId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public DateTime? JobStartDate { get; init; }
        public string? Facility { get; init; }
        public string? Shift { get; init; }
        public DateOnly StartDate { get; init; }
        public DateOnly EndDate { get; init; }
        public AssignmentStatusConstants? StoredStatus { get; init; }
        public DateOnly? PlannedEndDate { get; init; }
        public AssignmentCancelledByConstants? CancelledBy { get; init; }
        public string? CancellationReasonName { get; init; }
        public Guid? RecruiterUserId { get; init; }
        public Guid? JobRecruiterUserId { get; init; }
        public Guid? AssignedToUserId { get; init; }
    }

    private sealed class CandidateFacts
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Email { get; init; }
    }
}
