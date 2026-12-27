using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Models;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Services;

public interface IAssignmentRedeploymentService
{
    /// <summary>The ending-soon redeployment queue (Chunk 54c): Active assignments (never ended early or cancelled) whose last day is today or later and at most <paramref name="days"/> days away, on tickets
    /// the caller may see, soonest first, each with the top three open jobs that fit the clinician (and why) and the newest outcome logged. <paramref name="days"/> is 1 to 90 (422 <c>invalid_days</c>
    /// otherwise). The caller must hold ViewCandidates (the controller's gate); job visibility and confidential jobs are applied here. No rate, margin or demographic field is ever returned. <paramref name="clientId"/> (Chunk 57b) keeps the assignments at any facility of one client.</summary>
    [QueryMethod]
    Task<EndingSoonModel> ListEndingSoon(int days = 28, Guid? clientId = null);

    /// <summary>"Add to pipeline": gives the assignment's clinician a ticket for an open job the caller may see, through <see cref="ITicketService.Create"/> (so the new-applicant notification and the "ticket created"
    /// automations are the normal ones), with the source "Redeployment". Idempotent per clinician and job: when a ticket already exists (any stage) it is returned with <c>Created</c> false and nothing is added.
    /// 404 for an assignment or job the caller cannot see; 422 <c>same_job</c>, <c>assignment_cancelled</c>, <c>do_not_return</c> (Chunk 67b: the clinician is Do Not Return at the job's facility or client) or <c>job_closed</c> (a job that is not open). Audited when a ticket is created.</summary>
    [CommandMethod]
    Task<RedeployResultModel> Redeploy(Guid assignmentId, RedeployModel model);

    /// <summary>Logs what came of asking the clinician (not interested, extending, placed elsewhere) with an optional note. Rows are only added, so the history is kept and the newest shows in the queue. It does not change
    /// the assignment: "Extending" leads the person to the extend dialog, which does the extending. 404 for an assignment the caller cannot see. Audited as an update of the assignment.</summary>
    [CommandMethod]
    Task<RedeployOutcomeModel> RecordOutcome(Guid assignmentId, RecordRedeployOutcomeModel model);
}

/// <summary>
/// Chunk 54c (PLACEMENT-INSIGHTS-PLAN.md): "who is coming off contract, and what can I offer them?". The queue reads the 54a assignment record through <see cref="TicketVisibility"/> (a ticket the caller may not see
/// contributes nothing) and ranks the agency's open jobs for each clinician with the same rules the candidate app uses for job matches (<see cref="JobMatchFinder"/> over <see cref="JobMatchRules"/>), refined by
/// <see cref="RedeploymentRules"/> (the 21-day start window as a ranking term, licence states from the Chunk 53c licence map, staff-facing reasons). The jobs, availabilities, licences, existing tickets and outcomes are each loaded
/// once for the whole queue, so the number of queries does not grow with the number of rows. Rule-based only: no AI, nothing demographic, no pay or bill rate in any answer.
///
/// "Add to pipeline" composes <see cref="ITicketService.Create"/> rather than adding a second way to create applications, then relabels the ticket's source "Redeployment" (the same two-step the mobile "I'm interested"
/// and CV capture use). The relabel happens after the "ticket created" automations ran, so an automation cannot yet see the source.
/// </summary>
[ScopedLifetime]
public class AssignmentRedeploymentService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    ITicketService ticketService,
    IAuditService auditService)
    : ServiceBase(serviceConfiguration), IAssignmentRedeploymentService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    public async Task<EndingSoonModel> ListEndingSoon(int days = 28, Guid? clientId = null)
    {
        days = RedeploymentRules.ValidateDays(days);
        var today = Today();
        var windowEnd = today.AddDays(days);

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var visibleTickets = visibility.Apply(TenantContext.Ticket.AsNoTracking());

        // Active today means: never ended early or cancelled (no stored status), started, and the last day not yet passed. See RedeploymentRules.IsEndingSoon, which says the same for one row.
        var found = await TenantContext.Assignment.AsNoTracking()
            .Where(a => a.Status == null && a.StartDate <= today && a.EndDate >= today && a.EndDate <= windowEnd)
            .Where(a => clientId == null || (a.FacilityId != null && a.ClientFacility!.ClientId == clientId))
            .Join(visibleTickets, a => a.TicketId, t => t.Id, (a, t) => new EndingRow
            {
                AssignmentId = a.Id,
                TicketId = a.TicketId,
                CandidateId = a.CandidateId,
                JobId = a.JobId,
                JobTitle = t.Job!.Title,
                JobSpecialty = t.Job!.Specialty,
                Facility = a.Facility,
                Shift = a.Shift,
                StartDate = a.StartDate,
                EndDate = a.EndDate,
            })
            .OrderBy(x => x.EndDate).ThenBy(x => x.AssignmentId)
            .Take(RedeploymentRules.MaxRows + 1)
            .ToListAsync();

        var truncated = found.Count > RedeploymentRules.MaxRows;
        var rows = found.Take(RedeploymentRules.MaxRows).ToList();
        var result = new EndingSoonModel { Today = today, Days = days, Truncated = truncated };
        if (rows.Count == 0)
            return result;

        var assignmentIds = rows.Select(x => x.AssignmentId).ToList();
        var candidateIds = rows.Select(x => x.CandidateId).Distinct().ToList();

        // The clinicians, their party (the key of the availability form and the credential wallet is the e-mail) and what the wallet says about licences.
        var candidates = await TenantContext.Candidate.AsNoTracking()
            .Where(x => candidateIds.Contains(x.Id))
            .Select(x => new CandidateFacts { Id = x.Id, Name = (x.FirstName + " " + x.LastName).Trim(), Email = x.Email, HomeLatitude = x.HomeLatitude, HomeLongitude = x.HomeLongitude })
            .ToListAsync();
        var candidateById = candidates.ToDictionary(x => x.Id);

        var emails = candidates.Where(x => !string.IsNullOrWhiteSpace(x.Email)).Select(x => x.Email!.Trim().ToLowerInvariant()).Distinct().ToList();
        var partyByEmail = new Dictionary<string, Guid>();
        if (emails.Count > 0)
        {
            var parties = await TenantContext.Party.AsNoTracking()
                .Where(x => x.CandidateEmail != null && emails.Contains(x.CandidateEmail))
                .Select(x => new { x.Id, x.CandidateEmail })
                .ToListAsync();
            foreach (var party in parties)
                partyByEmail[party.CandidateEmail!] = party.Id;
        }

        var partyIds = partyByEmail.Values.ToList();
        var availabilityByParty = partyIds.Count == 0
            ? new Dictionary<Guid, TenantEntity.CandidateAvailability>()
            : await TenantContext.CandidateAvailability.AsNoTracking().Where(x => partyIds.Contains(x.PartyId)).ToDictionaryAsync(x => x.PartyId);
        // The licence map of Chunk 53c (Verified licences, compact/NLC expanded), the one place that decides which states a clinician may work in.
        var licenceMaps = await LicenceStateEngine.ForCandidates(TenantContext, candidateIds, today);

        // Open jobs the caller may see, loaded once and scored against every row.
        var jobs = await (await VisibleJobs()).Where(x => x.IsOpen).Include(x => x.ClientFacility)
            .OrderByDescending(x => x.PostedAt ?? x.CreatedTimestamp).ThenBy(x => x.Id)
            .Take(JobMatchFinder.MaxJobsScanned)
            .ToListAsync();

        // Chunk 67b: Do Not Return. One read for every clinician of the page, and the client of each job's facility (a client-scoped Do Not Return matches by client).
        var doNotReturn = await DoNotReturnLookup.ForCandidates(TenantContext, candidateIds);
        var facilityClient = await FacilityClients(jobs);

        // Chunk 68c: the distance reason and its ranking term use the clinician's own home point and the company's local radius.
        var localRadius = await GeoSearch.LocalRadius(TenantContext);

        var matched = new Dictionary<Guid, (List<RankedMatch> Top, bool UsedAvailability)>();
        var doNotReturnNotes = new Dictionary<Guid, List<string>>();
        foreach (var row in rows)
        {
            var facts = candidateById.GetValueOrDefault(row.CandidateId);
            var email = string.IsNullOrWhiteSpace(facts?.Email) ? null : facts.Email.Trim().ToLowerInvariant();
            Guid? partyId = email != null && partyByEmail.TryGetValue(email, out var partyGuid) ? partyGuid : null;
            var stored = partyId != null && availabilityByParty.TryGetValue(partyId.Value, out var availability) ? availability : null;
            var ownSpecialties = stored != null && stored.Specialties.Count > 0;

            var home = GeoPoints.Of(facts?.HomeLatitude, facts?.HomeLongitude);
            var effective = RedeploymentRules.EffectiveAvailability(stored, row.JobSpecialty, today);
            var licenceStates = RedeploymentRules.LicenceStates(licenceMaps.GetValueOrDefault(row.CandidateId) ?? [], row.EndDate);
            var hits = doNotReturn.GetValueOrDefault(row.CandidateId) ?? [];
            var context = new RedeployContext(effective, row.EndDate, licenceStates, ownSpecialties, JobMatchRules.ShiftOf(row.Shift), hits, facilityClient);
            if (hits.Count > 0)
                doNotReturnNotes[row.AssignmentId] = RedeploymentRules.DoNotReturnNotes(hits, jobs.Where(j => j.Id != row.JobId), facilityClient);

            var all = await JobMatchFinder.Find(
                TenantContext, jobs.Where(j => j.Id != row.JobId).ToList(), effective, string.Empty, today,
                (job, fit) => RedeploymentRules.Refine(job, fit, context),
                home, home == null ? null : localRadius);

            var top = all.Take(RedeploymentRules.TopMatches).Select(m => new RankedMatch(m, RedeploymentRules.StartsDaysAfterEnd(m.StartDate, row.EndDate))).ToList();
            matched[row.AssignmentId] = (top, stored != null);
        }

        // Which of the shown jobs the clinician already has a ticket for (any stage; the ticket query filter hides deleted ones).
        var shownJobIds = matched.Values.SelectMany(x => x.Top).Select(x => x.Match.JobId).Distinct().ToList();
        var ticketFor = new Dictionary<(Guid CandidateId, Guid JobId), Guid>();
        if (shownJobIds.Count > 0)
        {
            var existing = await TenantContext.Ticket.AsNoTracking()
                .Where(x => candidateIds.Contains(x.CandidateId) && shownJobIds.Contains(x.JobId))
                .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
                .Select(x => new { x.CandidateId, x.JobId, x.Id })
                .ToListAsync();
            foreach (var ticket in existing)
                ticketFor.TryAdd((ticket.CandidateId, ticket.JobId), ticket.Id);
        }

        // Newest outcome per assignment, the extension counts and the names that go with them.
        var outcomeRows = await TenantContext.AssignmentRedeployOutcome.AsNoTracking()
            .Where(x => assignmentIds.Contains(x.AssignmentId))
            .ToListAsync();
        var latestOutcome = outcomeRows
            .GroupBy(x => x.AssignmentId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedTimestamp).ThenByDescending(x => x.Id).First());
        var userNames = await UserNames(latestOutcome.Values.Select(x => x.RecordedByUserId).Distinct().ToList());
        var extensionCounts = (await TenantContext.AssignmentExtension.AsNoTracking()
                .Where(x => assignmentIds.Contains(x.AssignmentId))
                .GroupBy(x => x.AssignmentId)
                .Select(g => new { AssignmentId = g.Key, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => x.AssignmentId, x => x.Count);

        foreach (var row in rows)
        {
            var (top, usedAvailability) = matched[row.AssignmentId];
            result.Items.Add(new EndingSoonAssignmentModel
            {
                AssignmentId = row.AssignmentId,
                TicketId = row.TicketId,
                CandidateId = row.CandidateId,
                CandidateName = candidateById.GetValueOrDefault(row.CandidateId)?.Name ?? string.Empty,
                JobId = row.JobId,
                JobTitle = row.JobTitle,
                Facility = row.Facility,
                Shift = row.Shift,
                StartDate = row.StartDate,
                EndDate = row.EndDate,
                DaysLeft = RedeploymentRules.DaysLeft(row.EndDate, today),
                ExtensionCount = extensionCounts.GetValueOrDefault(row.AssignmentId),
                UsedAvailability = usedAvailability,
                DoNotReturnNotes = doNotReturnNotes.GetValueOrDefault(row.AssignmentId) ?? [],
                Matches = top.Select(x => ToMatchModel(x, ticketFor.TryGetValue((row.CandidateId, x.Match.JobId), out var ticketId) ? ticketId : null)).ToList(),
                LastOutcome = latestOutcome.TryGetValue(row.AssignmentId, out var outcome) ? ToOutcomeModel(outcome, userNames.GetValueOrDefault(outcome.RecordedByUserId)) : null,
            });
        }

        return result;
    }

    public async Task<RedeployResultModel> Redeploy(Guid assignmentId, RedeployModel model)
    {
        model.Validate();
        var assignment = await LoadVisibleAssignment(assignmentId, nameof(Redeploy));

        if (assignment.Status == AssignmentStatusConstants.Cancelled)
            throw new CodedUnprocessableException("assignment_cancelled", "This assignment was cancelled, so there is nobody to redeploy.");
        if (model.JobId == assignment.JobId)
            throw new CodedUnprocessableException("same_job", "This is the job the clinician is working now. To keep them on it, extend the assignment.");

        // A job the caller cannot see (a confidential one without access) is a 404, the same as one that does not exist.
        var job = await (await VisibleJobs()).Where(x => x.Id == model.JobId)
                .Select(x => new { x.Id, x.Title, x.IsOpen, x.FacilityId, ClientId = x.ClientFacility != null ? (Guid?)x.ClientFacility.ClientId : null })
                .FirstOrDefaultAsync()
            ?? throw new EntityNotFoundException(nameof(Redeploy));

        // Idempotent: exactly one ticket per clinician and job. An earlier one (whatever its stage or source) is the answer.
        var existing = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.CandidateId == assignment.CandidateId && x.JobId == job.Id)
            .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();
        if (existing != null)
            return new RedeployResultModel { TicketId = existing.Value, JobId = job.Id, JobTitle = job.Title, Created = false };

        // Chunk 67b: Do Not Return at this job's facility or client (staff screen, so the message may say why).
        var doNotReturn = (await DoNotReturnLookup.ForCandidates(TenantContext, [assignment.CandidateId])).GetValueOrDefault(assignment.CandidateId) ?? [];
        var barred = doNotReturn.FirstOrDefault(x => DoNotReturnLookup.Matches(x, job.FacilityId, job.ClientId));
        if (barred != null)
            throw new CodedUnprocessableException("do_not_return", DoNotReturnLookup.Message(barred));

        if (!job.IsOpen)
            throw new CodedUnprocessableException("job_closed", "This job is no longer open, so nobody can be added to it.");

        var name = await TenantContext.Candidate.AsNoTracking()
            .Where(x => x.Id == assignment.CandidateId)
            .Select(x => (x.FirstName + " " + x.LastName).Trim())
            .FirstOrDefaultAsync();
        var created = await ticketService.Create(new CreateTicketModel
        {
            Title = string.IsNullOrWhiteSpace(name) ? job.Title : name,
            CandidateId = assignment.CandidateId,
            JobId = job.Id,
        });

        var entity = await TenantContext.Ticket.FirstOrDefaultAsync(x => x.Id == created.Id);
        if (entity != null && entity.Source != RedeploymentRules.TicketSource)
        {
            entity.Source = RedeploymentRules.TicketSource;
            await TenantContext.SaveChangesAsync();
        }

        await auditService.Log(AuditSubjectTypeConstants.Ticket, created.Id, AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        return new RedeployResultModel { TicketId = created.Id, JobId = job.Id, JobTitle = job.Title, Created = true };
    }

    public async Task<RedeployOutcomeModel> RecordOutcome(Guid assignmentId, RecordRedeployOutcomeModel model)
    {
        model.Validate();
        var assignment = await LoadVisibleAssignment(assignmentId, nameof(RecordOutcome));

        var note = model.Note?.Trim();
        var entity = new TenantEntity.AssignmentRedeployOutcome
        {
            AssignmentId = assignment.Id,
            Outcome = model.Outcome,
            Note = string.IsNullOrEmpty(note) ? null : note,
            RecordedByUserId = UserContextService.UserId,
        };
        TenantContext.AssignmentRedeployOutcome.Add(entity);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Assignment, assignment.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        var names = await UserNames([entity.RecordedByUserId]);
        return ToOutcomeModel(entity, names.GetValueOrDefault(entity.RecordedByUserId));
    }

    /// <summary>Jobs the caller may see: every job except a confidential one they have no access to (tenant-wide ViewConfidentialJobs, or a role on that job). The same rule as the job list.</summary>
    private async Task<IQueryable<TenantEntity.Job>> VisibleJobs()
    {
        var userId = UserContextService.UserId;
        var jobs = TenantContext.Job.AsNoTracking();
        if (await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
            return jobs;

        var granted = (await jobAuthorizationService.GetJobIdsWithActorGrant(userId)).ToList();
        return jobs.Where(x => !x.IsConfidential || granted.Contains(x.Id));
    }

    /// <summary>The assignment, if its ticket is visible to the caller (job access, confidential job); a 404 otherwise, the same as one that does not exist.</summary>
    /// <summary>Facility id to client id for the facilities of the given jobs (Chunk 67b), so a client-scoped Do Not Return can be matched to a job.</summary>
    private async Task<Dictionary<Guid, Guid>> FacilityClients(List<TenantEntity.Job> jobs)
    {
        var facilityIds = jobs.Where(x => x.FacilityId != null).Select(x => x.FacilityId!.Value).Distinct().ToList();
        if (facilityIds.Count == 0)
            return [];

        return await TenantContext.Facility.AsNoTracking()
            .Where(x => facilityIds.Contains(x.Id))
            .Select(x => new { x.Id, x.ClientId })
            .ToDictionaryAsync(x => x.Id, x => x.ClientId);
    }

    private async Task<TenantEntity.Assignment> LoadVisibleAssignment(Guid assignmentId, string operation)
    {
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var visibleTickets = visibility.Apply(TenantContext.Ticket.AsNoTracking());
        return await TenantContext.Assignment.AsNoTracking()
            .Where(a => a.Id == assignmentId)
            .Join(visibleTickets, a => a.TicketId, t => t.Id, (a, t) => a)
            .FirstOrDefaultAsync()
            ?? throw new EntityNotFoundException(operation);
    }

    private async Task<Dictionary<Guid, string>> UserNames(List<Guid> userIds)
    {
        if (userIds.Count == 0)
            return [];

        return (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());
    }

    private static RedeployMatchModel ToMatchModel(RankedMatch match, Guid? ticketId) => new()
    {
        JobId = match.Match.JobId,
        Title = match.Match.Title,
        Facility = match.Match.Facility,
        Location = match.Match.Location,
        Specialty = match.Match.Specialty,
        Shift = match.Match.Shift,
        StartDate = match.Match.StartDate is { } start ? DateOnly.FromDateTime(start) : null,
        DurationWeeks = match.Match.DurationWeeks,
        StartsDaysAfterEnd = match.DaysAfterEnd,
        Reasons = match.Match.MatchReasons,
        InPipeline = ticketId != null,
        TicketId = ticketId,
    };

    private static RedeployOutcomeModel ToOutcomeModel(TenantEntity.AssignmentRedeployOutcome entity, string? recordedByName) => new()
    {
        Id = entity.Id,
        AssignmentId = entity.AssignmentId,
        Outcome = entity.Outcome,
        Note = entity.Note,
        RecordedByUserId = entity.RecordedByUserId,
        RecordedByName = recordedByName,
        RecordedAt = entity.CreatedTimestamp,
    };

    private sealed record RankedMatch(JobMatchModel Match, int? DaysAfterEnd);

    private sealed class EndingRow
    {
        public Guid AssignmentId { get; init; }
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
        public Guid JobId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public string? JobSpecialty { get; init; }
        public string? Facility { get; init; }
        public string? Shift { get; init; }
        public DateOnly StartDate { get; init; }
        public DateOnly EndDate { get; init; }
    }

    private sealed class CandidateFacts
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Email { get; init; }
        public double? HomeLatitude { get; init; }
        public double? HomeLongitude { get; init; }
    }

}
