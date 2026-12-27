using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface ICredentialExpiryRadarService
{
    /// <summary>The credential expiry radar (Chunk 53b): every candidate credential that expires in the next <paramref name="days"/> days (rounded up to whole weeks; 7 to 182, 90 by default) or expired
    /// within the last 90 days and was not renewed, with the weekly buckets for the chart. <paramref name="recruiterUserId"/> keeps only candidates who have a live application the caller may see
    /// that the user is assigned to or recruits for. The caller must hold ViewCandidates (the controller's gate); job visibility is applied here.</summary>
    [QueryMethod]
    Task<CredentialExpiryRadarModel> GetExpiring(int days = 90, Guid? recruiterUserId = null);

    /// <summary>The same with "today" passed in, so the week edges are testable. <paramref name="includeGpAtRisk"/> (Chunk 64b, false by default so the desk, the queue, the calendar and the timeline do no extra work) also fills
    /// <c>GpAtRisk</c> per row, <c>TotalGpAtRisk</c> and <c>GpAtRiskAvailable</c>, but only for a caller who holds ViewRates tenant-wide; for anyone else they stay empty.</summary>
    Task<CredentialExpiryRadarModel> GetExpiring(DateOnly today, int days = 90, Guid? recruiterUserId = null, bool includeGpAtRisk = false);
}

/// <summary>
/// Chunk 53b (PLACEMENT-INSIGHTS-PLAN.md): "whose credentials expire in the next 90 days?". A credential is on the radar when it has an expiry date, is not rejected, is of an active type, belongs to a
/// person who is also a candidate (the wallet is found by email, MOBILE-APP-PLAN.md decision D4) and is not superseded by a newer credential of the same type (a renewal removes the old one, the same
/// rule the reminder job uses). Visibility: the active-application job is only taken from tickets <see cref="TicketVisibility"/> lets the caller see, so a confidential job is never named to someone who
/// cannot see it, and the recruiter filter cannot be used to probe one. Five queries however many credentials there are; at most <see cref="MaxRows"/> rows. It reads no document, number or file.
/// </summary>
[ScopedLifetime]
public class CredentialExpiryRadarService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), ICredentialExpiryRadarService
{
    /// <summary>The safety cap on rows; above it <see cref="CredentialExpiryRadarModel.Truncated"/> is true.</summary>
    public const int MaxRows = 2000;

    public Task<CredentialExpiryRadarModel> GetExpiring(int days = 90, Guid? recruiterUserId = null)
        => GetExpiring(CredentialMapping.TodayUtc(), days, recruiterUserId, includeGpAtRisk: true);

    public async Task<CredentialExpiryRadarModel> GetExpiring(DateOnly today, int days = 90, Guid? recruiterUserId = null, bool includeGpAtRisk = false)
    {
        var weekCount = CredentialExpiryRadar.WeekCount(days);
        var first = CredentialExpiryRadar.FirstExpiredDay(today);
        var last = CredentialExpiryRadar.LastDay(today, weekCount);

        var found = await TenantContext.CandidateCredential.AsNoTracking()
            .Where(x => x.ExpiresOn != null && x.ExpiresOn >= first && x.ExpiresOn <= last
                && x.Status != CandidateCredentialStatusConstants.Rejected
                && x.CredentialType!.IsActive
                && x.Party!.CandidateEmail != null
                && !TenantContext.CandidateCredential.Any(y => y.PartyId == x.PartyId && y.CredentialTypeId == x.CredentialTypeId && y.Id != x.Id
                    && y.Status != CandidateCredentialStatusConstants.Rejected && (y.ExpiresOn == null || y.ExpiresOn > x.ExpiresOn)))
            .OrderBy(x => x.ExpiresOn).ThenBy(x => x.Id)
            .Select(x => new CredentialRow
            {
                CredentialId = x.Id,
                PartyId = x.PartyId,
                TypeId = x.CredentialTypeId,
                TypeName = x.CredentialType!.Name,
                Category = x.CredentialType!.Category,
                Email = x.Party!.CandidateEmail!,
                ExpiresOn = x.ExpiresOn!.Value,
                Status = x.Status,
                LastReminderAt = x.LastReminderAt,
            })
            .Take(MaxRows + 1)
            .ToListAsync();

        var truncated = found.Count > MaxRows;
        // Two documents of one type with the very same expiry date are both "newest"; the person has one credential of that type on the radar.
        var credentials = found.Take(MaxRows).GroupBy(x => (x.PartyId, x.TypeId)).Select(g => g.First()).ToList();

        var people = await LoadPeople(credentials.Select(x => x.Email.Trim().ToLowerInvariant()).Distinct().ToList());
        var allCandidateIds = people.Values.SelectMany(x => x.CandidateIds).ToList();
        var visibility = allCandidateIds.Count == 0 ? null : await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var tickets = await LoadVisibleLiveTickets(visibility, allCandidateIds);
        var windows = await LoadAssignmentWindows(visibility, allCandidateIds, today);

        var gpAtRiskAvailable = includeGpAtRisk && await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewRates);
        var rowSources = new List<(ExpiringCredentialModel Item, CredentialRow Credential, Person Person)>();
        var items = new List<ExpiringCredentialModel>(credentials.Count);
        foreach (var credential in credentials)
        {
            if (!people.TryGetValue(credential.Email.Trim().ToLowerInvariant(), out var person))
                continue;

            var live = tickets.Where(t => person.CandidateIds.Contains(t.CandidateId)).ToList();
            if (recruiterUserId is { } recruiter)
                live = live.Where(t => t.AssignedToUserId == recruiter || t.JobRecruiterUserId == recruiter).ToList();
            if (recruiterUserId != null && live.Count == 0)
                continue;

            var ticket = live.OrderByDescending(t => t.CurrentStageEnteredAt).FirstOrDefault();
            var daysLeft = CredentialExpiry.DaysUntil(credential.ExpiresOn, today)!.Value;
            items.Add(new ExpiringCredentialModel
            {
                CredentialId = credential.CredentialId,
                CandidateId = person.CandidateId,
                Name = person.Name,
                CredentialType = credential.TypeName,
                Category = credential.Category,
                Group = CredentialExpiryRadar.GroupOf(credential.Category),
                ExpiresOn = credential.ExpiresOn,
                DaysUntilExpiry = daysLeft,
                IsExpired = daysLeft < 0,
                Status = credential.Status,
                LastReminderAt = credential.LastReminderAt,
                ActiveTicketJob = ticket?.JobTitle,
                ActiveTicketId = ticket?.TicketId,
                // The expiry date falls inside a live (Scheduled or Active) assignment of this person that the caller may see.
                OnAssignment = windows.Any(w => person.CandidateIds.Contains(w.CandidateId) && w.Start <= credential.ExpiresOn && credential.ExpiresOn <= w.End),
            });
            rowSources.Add((items[^1], credential, person));
        }

        decimal? totalGpAtRisk = null;
        if (gpAtRiskAvailable)
            totalGpAtRisk = await ApplyGpAtRisk(visibility, rowSources, windows, today);

        var (weeks, expired) = CredentialExpiryRadar.Bucket(items.Select(x => (x.ExpiresOn, x.Group)), today, weekCount);
        return new CredentialExpiryRadarModel
        {
            Today = today,
            Days = last.DayNumber - today.DayNumber,
            Weeks = weeks,
            AlreadyExpired = expired,
            LookbackDays = CredentialExpiryRadar.ExpiredLookbackDays,
            Items = items.OrderBy(x => x.ExpiresOn).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            Truncated = truncated,
            OnAssignmentAvailable = true,
            TotalGpAtRisk = totalGpAtRisk,
            GpAtRiskAvailable = gpAtRiskAvailable,
        };
    }

    /// <summary>Chunk 64b: fills <see cref="ExpiringCredentialModel.GpAtRisk"/> on the rows (see <see cref="GpAtRiskRules"/>) and returns the total, each assignment once from its earliest at-risk expiry; null when nothing is at risk. Four queries however many
    /// rows there are (readiness, licence maps, rates; the windows were already loaded), none when no credential expires inside a live assignment.</summary>
    private async Task<decimal?> ApplyGpAtRisk(
        TicketVisibility? visibility, List<(ExpiringCredentialModel Item, CredentialRow Credential, Person Person)> rows, List<AssignmentWindow> windows, DateOnly today)
    {
        var candidates = new List<(ExpiringCredentialModel Item, CredentialRow Credential, AssignmentWindow Window)>();
        foreach (var (item, credential, person) in rows)
        {
            foreach (var window in windows.Where(w => person.CandidateIds.Contains(w.CandidateId) && w.Start <= credential.ExpiresOn && credential.ExpiresOn < w.End))
                candidates.Add((item, credential, window));
        }

        if (candidates.Count == 0 || visibility is null)
            return null;

        var used = candidates.Select(x => x.Window).DistinctBy(x => x.Id).ToList();
        var readiness = await CredentialReadinessEngine.Evaluate(
            TenantContext,
            used.Select(w => new ReadinessTicket
            {
                TicketId = w.Id,
                JobId = w.JobId,
                CandidateEmail = w.CandidateEmail,
                JobStartDate = w.Start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                EndsOn = w.End,
            }).ToList(),
            today,
            includeOptional: false);

        var licenceMaps = await LicenceStateEngine.ForCandidates(TenantContext, used.Select(x => x.CandidateId).Distinct().ToList(), today);
        var ticketIds = used.Select(x => x.TicketId).Distinct().ToList();
        var sources = await SpreadQueries.Load(
            TenantContext, visibility.Apply(TenantContext.Ticket.AsNoTracking()).Where(t => ticketIds.Contains(t.Id)), used.Min(x => x.Start), used.Max(x => x.End));
        var rates = sources.ToDictionary(x => x.Assignment.Id, x => x.Assignment);

        var counted = new List<(Guid AssignmentId, DateOnly RiskFrom, decimal Value)>();
        foreach (var group in candidates.GroupBy(x => x.Item))
        {
            decimal? rowValue = null;
            foreach (var (_, credential, window) in group)
            {
                var atRisk = readiness.TryGetValue(window.Id, out var requirements)
                    && requirements.Any(r => r.IsRequired && r.TypeId == credential.TypeId && GpAtRiskRules.IsRiskReason(r.Verdict.Reason));
                if (!atRisk)
                    continue;

                var state = window.FacilityState ?? JobLocationState.Parse(window.JobLocation);
                var map = licenceMaps.TryGetValue(window.CandidateId, out var licences) ? licences : [];
                if (GpAtRiskRules.IsCoveredElsewhere(credential.Category, state, map, window.End))
                    continue;

                if (!rates.TryGetValue(window.Id, out var assignment))
                    continue;

                var from = GpAtRiskRules.RiskFrom(credential.ExpiresOn, today);
                var (spread, days) = SpreadRules.SpreadIn(assignment, from, window.End);
                if (days == 0)
                    continue;

                rowValue = (rowValue ?? 0m) + spread;
                counted.Add((window.Id, from, spread));
            }

            group.Key.GpAtRisk = rowValue;
        }

        return counted.Count == 0 ? null : GpAtRiskRules.TotalOncePerAssignment(counted);
    }

    /// <summary>The candidates behind the wallets, by normalized email. When several candidate rows share an email (one person, several applications) the oldest row names the person.</summary>
    private async Task<Dictionary<string, Person>> LoadPeople(List<string> emails)
    {
        if (emails.Count == 0)
            return [];

        var rows = await TenantContext.Candidate.AsNoTracking()
            .Where(x => x.Email != null && emails.Contains(x.Email.ToLower()))
            .Select(x => new { x.Id, x.FirstName, x.LastName, Email = x.Email!, x.CreatedTimestamp })
            .ToListAsync();

        return rows
            .GroupBy(x => x.Email.Trim().ToLowerInvariant())
            .Where(g => emails.Contains(g.Key))
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var main = g.OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id).First();
                    return new Person(main.Id, $"{main.FirstName} {main.LastName}".Trim(), g.Select(x => x.Id).ToHashSet());
                });
    }

    /// <summary>The live (Active stage) applications of the candidates that the caller may see; one query.</summary>
    private async Task<List<LiveTicket>> LoadVisibleLiveTickets(TicketVisibility? visibility, List<Guid> candidateIds)
    {
        if (visibility is null || candidateIds.Count == 0)
            return [];

        return await visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(t => candidateIds.Contains(t.CandidateId) && t.CurrentStage!.Kind == StageKindConstants.Active)
            .Select(t => new LiveTicket
            {
                TicketId = t.Id,
                CandidateId = t.CandidateId,
                JobTitle = t.Job!.Title,
                AssignedToUserId = t.AssignedToUserId,
                JobRecruiterUserId = t.Job!.RecruiterUserId,
                CurrentStageEnteredAt = t.CurrentStageEnteredAt,
            })
            .ToListAsync();
    }

    /// <summary>The live assignment windows (Chunk 54a) of those candidates on tickets the caller may see: not ended early or cancelled, and not yet over. The Hired application is no longer in an Active
    /// stage, so this is its own query. Status is stored only for ended-early and cancelled, so a null Status plus an end date that has not passed is Scheduled or Active.</summary>
    private async Task<List<AssignmentWindow>> LoadAssignmentWindows(TicketVisibility? visibility, List<Guid> candidateIds, DateOnly today)
    {
        if (visibility is null || candidateIds.Count == 0)
            return [];

        var ticketIds = visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(t => candidateIds.Contains(t.CandidateId))
            .Select(t => t.Id);
        return await TenantContext.Assignment.AsNoTracking()
            .Where(a => ticketIds.Contains(a.TicketId) && a.Status == null && a.EndDate >= today)
            .Select(a => new AssignmentWindow
            {
                Id = a.Id,
                TicketId = a.TicketId,
                JobId = a.JobId,
                CandidateId = a.CandidateId,
                CandidateEmail = a.Candidate!.Email,
                Start = a.StartDate,
                End = a.EndDate,
                FacilityState = a.FacilityId != null ? a.ClientFacility!.State : null,
                JobLocation = a.Job!.Location,
            })
            .ToListAsync();
    }

    private sealed class AssignmentWindow
    {
        public Guid Id { get; init; }
        public Guid TicketId { get; init; }
        public Guid JobId { get; init; }
        public string? CandidateEmail { get; init; }
        public string? FacilityState { get; init; }
        public string? JobLocation { get; init; }
        public Guid CandidateId { get; init; }
        public DateOnly Start { get; init; }
        public DateOnly End { get; init; }
    }

    private sealed record Person(Guid CandidateId, string Name, HashSet<Guid> CandidateIds);

    private sealed class CredentialRow
    {
        public Guid CredentialId { get; init; }
        public Guid PartyId { get; init; }
        public Guid TypeId { get; init; }
        public string TypeName { get; init; } = string.Empty;
        public CredentialCategoryConstants Category { get; init; }
        public string Email { get; init; } = string.Empty;
        public DateOnly ExpiresOn { get; init; }
        public CandidateCredentialStatusConstants Status { get; init; }
        public DateTime? LastReminderAt { get; init; }
    }

    private sealed class LiveTicket
    {
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public Guid? AssignedToUserId { get; init; }
        public Guid? JobRecruiterUserId { get; init; }
        public DateTime CurrentStageEnteredAt { get; init; }
    }
}
