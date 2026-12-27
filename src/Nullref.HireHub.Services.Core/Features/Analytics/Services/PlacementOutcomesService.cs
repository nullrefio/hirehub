using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Services;

public interface IPlacementOutcomesService
{
    /// <summary>Chunk 67a. The fall-off report: assignments cancelled before they started or ended early, over those due to start in the range, with who called it off and why, a 12-month trend and a recruiter, client or specialty split. <paramref name="groupBy"/> is
    /// recruiter (the default), client or specialty; anything else, a start after the end or more than 366 days is a 422. Counts only, so no ViewRates is involved. Tickets of a confidential job the caller cannot see are left out; a month, group or report under the
    /// minimum sample size shows only its N.</summary>
    [QueryMethod]
    Task<FallOffReportModel> GetFallOffs(DateOnly from, DateOnly to, string? groupBy);

    /// <summary>Chunk 67b. The evaluation report: facilities by average clinician rating (evaluations recorded in the range, both sources) and the Do Not Return rate by recruiter (non-cancelled placements that started in the range, credited at their start date). A start after the end or more than
    /// 366 days is a 422. A row under the minimum sample size shows only its N; tickets of a confidential job the caller cannot see are left out. Counts and ratings only (no rates of pay), so ViewAnalytics is all it needs. Staff-only (Chunk 67b, decision 9).</summary>
    [QueryMethod]
    Task<EvaluationReportModel> GetEvaluations(DateOnly from, DateOnly to);

    /// <summary>Chunk 67c. Retention cohorts: clinicians grouped by the calendar month of their first start (the last <paramref name="months"/> months, 3 to 24, else 422 <c>invalid_months</c>), with the share still on assignment (or back) in each following month, and the redeploy rate of the
    /// assignments that ended between <paramref name="from"/> and <paramref name="to"/> (a start after the end or more than 366 days is a 422), overall, by recruiter and by specialty. A clinician is one person by e-mail, else by candidate; cancelled assignments are ignored; a cohort or row under the minimum
    /// sample size shows only its N; tickets of a confidential job the caller cannot see are left out. Counts only (no ViewRates).</summary>
    [QueryMethod]
    Task<RetentionCohortReportModel> GetRetentionCohorts(int months, DateOnly from, DateOnly to);

    /// <summary>Chunk 67c. The top <paramref name="top"/> clinicians (5 to 100, else 422 <c>invalid_top</c>) by lifetime gross profit to date. A caller without ViewRates gets the table ranked by weeks on assignment with no gross profit (200, not 403). A named list, so no small-N rule;
    /// tickets of a confidential job the caller cannot see are left out.</summary>
    [QueryMethod]
    Task<ClinicianLtvReportModel> GetClinicianLtv(int top);
}

/// <summary>
/// Chunk 67a+ (DATA-INSIGHTS-CHUNK67-SPEC.md, decision 13): the placement-outcome reports of the Owner tab, kept out of the 1,700-line <c>AnalyticsService</c>. Read-only. The rules are pure (<see cref="FallOffRules"/>); this class only loads the rows the caller may see
/// (the confidential-job ticket filter of the spread report) and credits each to its recruiter, client or specialty. The recruiter is <see cref="RecruiterConversionRules.Attribute"/> at the assignment's start date, the rule the spread report uses; "Unassigned" is its own row.
/// </summary>
[ScopedLifetime]
public class PlacementOutcomesService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), IPlacementOutcomesService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    public async Task<FallOffReportModel> GetFallOffs(DateOnly from, DateOnly to, string? groupBy)
    {
        var grouping = FallOffRules.ParseGroupBy(groupBy)
            ?? throw new RequestValidationException(nameof(groupBy), "groupBy must be recruiter, client or specialty.");
        FallOffRules.ValidateRange(from, to);

        var today = Today();
        var tickets = await VisibleTickets();

        // The range and the 12 months of the trend in one read; the rules cut them apart. Only assignments due to start (planned start not after today).
        var loadFrom = from < FallOffRules.TrendStart(to) ? from : FallOffRules.TrendStart(to);
        var loadTo = FallOffRules.TrendEnd(to) < today ? FallOffRules.TrendEnd(to) : today;
        var loaded = loadFrom > loadTo
            ? []
            : await TenantContext.Assignment.AsNoTracking()
                .Where(a => a.StartDate >= loadFrom && a.StartDate <= loadTo)
                .Join(tickets, a => a.TicketId, t => t.Id, (a, t) => new LoadedRow
                {
                    Id = a.Id,
                    Start = a.StartDate,
                    Status = a.Status,
                    CancelledBy = a.CancelledBy,
                    ReasonId = a.CancellationReasonId,
                    ReasonName = a.CancellationReasonId != null ? a.CancellationReason!.Name : null,
                    JobId = a.JobId,
                    ClientId = a.FacilityId != null ? a.ClientFacility!.ClientId : null,
                    ClientName = a.FacilityId != null ? a.ClientFacility!.Client!.Name : null,
                    Specialty = t.Job!.Specialty,
                    JobRecruiterUserId = t.Job!.RecruiterUserId,
                    TicketAssigneeUserId = t.AssignedToUserId,
                })
                .ToListAsync();

        var groupOf = await GroupFor(grouping, loaded);
        var rows = loaded.Select(x =>
        {
            var (key, label) = groupOf(x);
            return new FallOffRow(x.Id, x.Start, x.Status, x.CancelledBy, x.ReasonId, x.ReasonName, key, label);
        }).ToList();

        return FallOffRules.Build(rows, from, to, today, grouping);
    }

    public async Task<EvaluationReportModel> GetEvaluations(DateOnly from, DateOnly to)
    {
        FallOffRules.ValidateRange(from, to);

        var today = Today();
        var tickets = await VisibleTickets();

        // Facility ratings: the evaluations recorded in the range, whoever recorded them (staff or the facility contact).
        var fromUtc = StageFlowReplay.StartOfDayUtc(from);
        var toUtc = StageFlowReplay.StartOfDayUtc(to.AddDays(1));
        var evaluations = await TenantContext.AssignmentEvaluation.AsNoTracking()
            .Where(e => e.RecordedAt >= fromUtc && e.RecordedAt < toUtc)
            .Join(tickets, e => e.Assignment!.TicketId, t => t.Id, (e, t) => new EvaluationRow(
                e.Id,
                e.Assignment!.FacilityId,
                e.Assignment.FacilityId != null ? e.Assignment.ClientFacility!.Name : null,
                e.Assignment.FacilityId != null && e.Assignment.ClientFacility!.Client != null ? e.Assignment.ClientFacility.Client.Name : null,
                e.Rating,
                e.WouldRehire,
                e.DoNotReturn || e.DoNotReturnSetAt != null))
            .ToListAsync();

        // Do Not Return rate: placements that started in the range (not after today, never cancelled), with whether any of their evaluations ever had a Do Not Return set.
        var last = to < today ? to : today;
        var started = from > last
            ? []
            : await TenantContext.Assignment.AsNoTracking()
                .Where(a => a.StartDate >= from && a.StartDate <= last && (a.Status == null || a.Status != AssignmentStatusConstants.Cancelled))
                .Join(tickets, a => a.TicketId, t => t.Id, (a, t) => new
                {
                    Row = new LoadedRow
                    {
                        Id = a.Id,
                        Start = a.StartDate,
                        JobId = a.JobId,
                        JobRecruiterUserId = t.Job!.RecruiterUserId,
                        TicketAssigneeUserId = t.AssignedToUserId,
                    },
                    HasDoNotReturn = TenantContext.AssignmentEvaluation.Any(e => e.AssignmentId == a.Id && (e.DoNotReturn || e.DoNotReturnSetAt != null)),
                })
                .ToListAsync();

        var groupOf = await RecruiterGroups(started.Select(x => x.Row).ToList());
        var placements = started.Select(x =>
        {
            var (key, label) = groupOf(x.Row);
            return new DnrPlacementRow(x.Row.Id, key, label, x.HasDoNotReturn);
        }).ToList();

        return EvaluationRules.Build(evaluations, placements, from, to);
    }

    public async Task<RetentionCohortReportModel> GetRetentionCohorts(int months, DateOnly from, DateOnly to)
    {
        RetentionRules.ValidateMonths(months);
        FallOffRules.ValidateRange(from, to);

        var today = Today();
        var tickets = await VisibleTickets();
        var loaded = await LoadNonCancelled(tickets);

        var groupOf = await RecruiterGroups(loaded);
        var recruiterNames = new Dictionary<Guid, string>();
        var assignments = loaded.Select(x =>
        {
            var (key, label) = groupOf(x);
            Guid? recruiter = key != null && Guid.TryParse(key, out var id) ? id : null;
            if (recruiter != null)
                recruiterNames[recruiter.Value] = label;
            return new RetentionAssignment(x.Id, PersonKey(x.CandidateId, x.Email), x.CandidateId, x.Start, x.End, recruiter, x.Specialty);
        }).ToList();

        return RetentionRules.Build(assignments, today, months, from, to, recruiterNames);
    }

    public async Task<ClinicianLtvReportModel> GetClinicianLtv(int top)
    {
        ClinicianLtvRules.ValidateTop(top);

        var userId = UserContextService.UserId;
        var canViewRates = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates);
        var today = Today();
        var tickets = await VisibleTickets();
        var loaded = await LoadNonCancelled(tickets, today);
        var assignments = loaded
            .Select(x => new LtvAssignment(x.Id, PersonKey(x.CandidateId, x.Email), x.CandidateId, $"{x.FirstName} {x.LastName}".Trim(), x.Start, x.End))
            .ToList();

        // Rates are read only for a caller who may see them; otherwise the table is ranked by weeks and the gross profit stays null.
        Dictionary<Guid, LtvSpread>? spreads = null;
        if (canViewRates)
        {
            var sources = await SpreadQueries.Load(TenantContext, tickets, DateOnly.MinValue, today);
            spreads = sources.ToDictionary(x => x.Assignment.Id, x =>
            {
                var (spread, days) = SpreadRules.SpreadIn(x.Assignment, x.Assignment.Start, x.Assignment.End < today ? x.Assignment.End : today);
                return new LtvSpread(spread, days);
            });
        }

        return ClinicianLtvRules.Build(assignments, spreads, today, top);
    }

    /// <summary>The same person rule as the assignment timeline: the normalized e-mail, else the candidate id.</summary>
    private static string PersonKey(Guid candidateId, string? email) => string.IsNullOrWhiteSpace(email) ? candidateId.ToString("N") : email.Trim().ToLowerInvariant();

    /// <summary>Every visible assignment that is not cancelled (started on or before <paramref name="startedBy"/> when given), with what the retention and lifetime tables need.</summary>
    private async Task<List<LoadedRow>> LoadNonCancelled(IQueryable<TenantEntity.Ticket> tickets, DateOnly? startedBy = null)
    {
        var assignments = TenantContext.Assignment.AsNoTracking().Where(a => a.Status != AssignmentStatusConstants.Cancelled);
        if (startedBy is { } last)
            assignments = assignments.Where(a => a.StartDate <= last);

        return await assignments
            .Join(tickets, a => a.TicketId, t => t.Id, (a, t) => new LoadedRow
            {
                Id = a.Id,
                Start = a.StartDate,
                End = a.EndDate,
                CandidateId = a.CandidateId,
                Email = a.Candidate!.Email,
                FirstName = a.Candidate.FirstName,
                LastName = a.Candidate.LastName,
                JobId = a.JobId,
                Specialty = t.Job!.Specialty,
                JobRecruiterUserId = t.Job!.RecruiterUserId,
                TicketAssigneeUserId = t.AssignedToUserId,
            })
            .ToListAsync();
    }

    /// <summary>The tickets the caller may see: all of them with tenant-wide ViewConfidentialJobs, else those of non-confidential jobs and of jobs they hold a grant on (the spread report's rule).</summary>
    private async Task<IQueryable<TenantEntity.Ticket>> VisibleTickets()
    {
        var userId = UserContextService.UserId;
        var tickets = TenantContext.Ticket.AsNoTracking().AsQueryable();
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        return tickets;
    }

    private async Task<Func<LoadedRow, (string? Key, string Label)>> GroupFor(string grouping, List<LoadedRow> loaded)
    {
        if (grouping == FallOffRules.GroupByClient)
            return x => x.ClientId is { } id ? (id.ToString(), string.IsNullOrWhiteSpace(x.ClientName) ? "Unnamed client" : x.ClientName) : (null, FallOffRules.UnknownLabel);

        if (grouping == FallOffRules.GroupBySpecialty)
            return x => string.IsNullOrWhiteSpace(x.Specialty) ? (null, FallOffRules.UnknownLabel) : (x.Specialty.Trim(), x.Specialty.Trim());

        return await RecruiterGroups(loaded);
    }

    /// <summary>Credits each assignment to its recruiter at its start date (<see cref="RecruiterConversionRules.Attribute"/>, decision 12); a null key is the "Unassigned" row.</summary>
    private async Task<Func<LoadedRow, (string? Key, string Label)>> RecruiterGroups(List<LoadedRow> loaded)
    {
        var jobIds = loaded.Select(x => x.JobId).Distinct().ToList();
        var historyByJob = jobIds.Count == 0
            ? []
            : (await TenantContext.JobRecruiterHistory.AsNoTracking()
                    .Where(x => jobIds.Contains(x.JobId))
                    .Select(x => new { x.JobId, x.RecruiterUserId, x.ValidFrom, x.ValidTo })
                    .ToListAsync())
                .GroupBy(x => x.JobId)
                .ToDictionary(g => g.Key, g => g.Select(x => new RecruiterSpan(x.RecruiterUserId, x.ValidFrom, x.ValidTo)).ToList());

        var recruiterOf = loaded.ToDictionary(x => x.Id, x =>
        {
            historyByJob.TryGetValue(x.JobId, out var spans);
            return RecruiterConversionRules.Attribute(StageFlowReplay.StartOfDayUtc(x.Start), spans ?? [], x.TicketAssigneeUserId, x.JobRecruiterUserId);
        });
        var recruiterIds = recruiterOf.Values.Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var names = recruiterIds.Count == 0
            ? []
            : (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => recruiterIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        return x => recruiterOf[x.Id] is { } id ? (id.ToString(), names.GetValueOrDefault(id, "Unknown user")) : (null, "Unassigned");
    }

    private sealed class LoadedRow
    {
        public Guid Id { get; init; }
        public DateOnly Start { get; init; }
        public DateOnly End { get; init; }
        public Guid CandidateId { get; init; }
        public string? Email { get; init; }
        public string FirstName { get; init; } = string.Empty;
        public string LastName { get; init; } = string.Empty;
        public AssignmentStatusConstants? Status { get; init; }
        public AssignmentCancelledByConstants? CancelledBy { get; init; }
        public Guid? ReasonId { get; init; }
        public string? ReasonName { get; init; }
        public Guid JobId { get; init; }
        public Guid? ClientId { get; init; }
        public string? ClientName { get; init; }
        public string? Specialty { get; init; }
        public Guid? JobRecruiterUserId { get; init; }
        public Guid? TicketAssigneeUserId { get; init; }
    }
}
