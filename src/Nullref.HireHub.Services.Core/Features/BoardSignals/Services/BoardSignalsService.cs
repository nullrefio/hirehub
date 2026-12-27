using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Utilities;
using Nullref.HireHub.Services.Core.Features.Feedback.Utilities;
using Nullref.HireHub.Services.Core.Features.Message.Utilities;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Filtering;
using TicketEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity.Ticket;

namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Services;

public interface IBoardSignalsService
{
    /// <summary>The card signals for every ticket <c>ITicketService.ListBoard</c> returns to this caller, in the same visibility scope
    /// (the two share <see cref="TicketVisibility"/>), one <see cref="BoardCardSignalsModel"/> per ticket, computed in a fixed number of
    /// queries however many tickets there are. Authorization (ViewKanbanBoard) is enforced at the controller.</summary>
    /// <param name="colorMode">The colour mode the viewer has chosen for themselves (Chunk 52d), or null for the company's setting. The company
    /// colour rules are only evaluated (and <c>ColorRuleId</c> only filled) when the mode in effect is Rules, so a viewer who picks Rules on a
    /// board whose company mode is something else still gets them.</param>
    /// <param name="savedViewId">Chunk 52e: the same optional SavedView <c>ITicketService.ListBoard</c> takes (<see cref="SavedViewTicketFilter"/>): the signals
    /// then describe exactly the tickets that filtered board returns. Someone else's private view, or an unknown one, is a 404.</param>
    /// <param name="clientId">Chunk 57b: keeps the tickets whose job is at this client (<see cref="SavedViewTicketFilter.ApplyScope"/>), ANDed with the saved view; the same on <c>ITicketService.ListBoard</c>.</param>
    /// <param name="facilityId">Chunk 57b: keeps the tickets whose job is at this facility.</param>
    [QueryMethod]
    Task<ListItemsModel<BoardCardSignalsModel>> ListSignals(BoardCardColorModeConstants? colorMode = null, Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null);

    /// <summary>The same with the clock passed in, so the time rules are testable (the repo has no TimeProvider).</summary>
    /// <param name="onlyTicketIds">Chunk 59a: when not null, only these tickets (still limited to what the caller may see and to the saved view / scope) get signals: the pipeline grid asks for one page of rows. Null means every ticket the board returns.</param>
    Task<ListItemsModel<BoardCardSignalsModel>> ListSignals(DateTime nowUtc, BoardCardColorModeConstants? colorMode = null, Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null, IReadOnlyCollection<Guid>? onlyTicketIds = null);
}

/// <summary>
/// Chunk 52a (BOARD-SIGNALS-PLAN.md): the data behind the kanban card cues, in one batched read. It loads the visible tickets once,
/// then runs ONE query per signal family filtered by "ticket id in (...)", and joins everything in memory. The number of queries
/// therefore depends on which signal families exist, never on how many tickets there are (there is a test for this).
///
/// Permission rules (Decision 4), all enforced here and not by the UI:
/// - the scorecard tally needs ViewScorecards tenant-wide, and is also withheld from an interviewer of the ticket who has not submitted
///   their own scorecard yet (they must not be anchored by other people's votes);
/// - an offer contributes its status and start date only, never the amount (the amount is not even read);
/// - a confidential custom field is not counted as "missing" for a viewer without ViewConfidentialFields, and tickets of confidential jobs
///   the viewer may not see are filtered out by the shared TicketVisibility rule;
/// - unread counts are for the current user only.
///
/// It deliberately has no dependency on the demographic data context (a test enforces this): self-identification data never feeds a card.
/// </summary>
[ScopedLifetime]
public class BoardSignalsService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    ITicketFilterEvaluator filterEvaluator)
    : ServiceBase(serviceConfiguration), IBoardSignalsService
{
    /// <summary>How far back an automation run still counts towards "automation failed".</summary>
    public static readonly TimeSpan AutomationFailureWindow = TimeSpan.FromDays(7);

    /// <summary>An interview stays "next" until it has started this long ago, so a card does not lose its interview cue the minute it starts.</summary>
    public static readonly TimeSpan InterviewGrace = TimeSpan.FromHours(2);

    /// <summary>How many of the candidate's tags a card carries.</summary>
    public const int MaxTags = 3;

    /// <summary>The most colour rules a company can have (Chunk 52d), and so the most rule queries one request runs.</summary>
    public const int MaxColorRules = 10;

    public Task<ListItemsModel<BoardCardSignalsModel>> ListSignals(BoardCardColorModeConstants? colorMode = null, Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null)
        => ListSignals(DateTime.UtcNow, colorMode, savedViewId, clientId, facilityId);

    public async Task<ListItemsModel<BoardCardSignalsModel>> ListSignals(DateTime nowUtc, BoardCardColorModeConstants? colorMode = null, Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null, IReadOnlyCollection<Guid>? onlyTicketIds = null)
    {
        var userId = UserContextService.UserId;
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);

        // The two company settings the signals need, in one query: how long closed cards stay on the board (they are filtered out below,
        // exactly as ListBoard does) and the feedback-reminder delay.
        var company = await LoadCompanySettings();
        var evaluateRules = (colorMode ?? company.ColorMode) == BoardCardColorModeConstants.Rules;

        // Query 1: the visible tickets (minus closed cards past the hide setting) with the stage, job and candidate facts a card shows.
        var visibleTickets = TicketVisibility.ApplyAutoHide(visibility.Apply(TenantContext.Ticket.AsNoTracking()), company.HideClosedAfterDays, nowUtc);
        // Chunk 52e: the saved view narrows the board's tickets (and so everything below, which is keyed by these ids) exactly as ListBoard does.
        // "Other applications" is deliberately unaffected: it looks at the candidate's other tickets, not at this board.
        visibleTickets = await SavedViewTicketFilter.Apply(filterEvaluator, TenantContext, userId, visibleTickets, savedViewId);
        visibleTickets = await SavedViewTicketFilter.ApplyScope(filterEvaluator, TenantContext, visibleTickets, clientId, facilityId);
        // Chunk 59a: the pipeline grid asks for the signals of one page of rows. Narrowing here (before the rules query below, which reuses visibleTickets) keeps every later query keyed by these ids only.
        if (onlyTicketIds != null)
        {
            var wanted = onlyTicketIds.ToList();
            visibleTickets = visibleTickets.Where(x => wanted.Contains(x.Id));
        }

        var tickets = await visibleTickets
            .OrderBy(x => x.CurrentStageEnteredAt)
            .ThenBy(x => x.Id)
            .Select(x => new TicketRow
            {
                Id = x.Id,
                CandidateId = x.CandidateId,
                JobId = x.JobId,
                CurrentStageEnteredAt = x.CurrentStageEnteredAt,
                CustomFieldValues = x.CustomFieldValues,
                StageKind = x.CurrentStage!.Kind,
                TargetDays = x.CurrentStage!.TargetDays,
                JobIsConfidential = x.Job!.IsConfidential,
                JobShift = x.Job!.Shift,
                JobStartDate = x.Job!.StartDate,
                JobSpecialty = x.Job!.Specialty,
                JobColor = x.Job!.Color,
                ResumeUrl = x.Candidate!.ResumeUrl,
                Tags = x.Candidate!.Tags,
                ReferredByUserId = x.Candidate!.ReferredByUserId,
                BlockedReason = x.BlockedReason,
                CandidateEmail = x.Candidate!.Email,
                JobDurationWeeks = x.Job!.DurationWeeks,
                JobFacilityId = x.Job!.FacilityId,
                JobClientId = x.Job!.ClientFacility != null ? (Guid?)x.Job.ClientFacility.ClientId : null,
            })
            .ToListAsync();

        if (tickets.Count == 0)
            return new ListItemsModel<BoardCardSignalsModel> { Items = [] };

        var ticketIds = tickets.Select(x => x.Id).ToList();
        var candidateIds = tickets.Select(x => x.CandidateId).Distinct().ToList();
        var jobIds = tickets.Select(x => x.JobId).Distinct().ToList();

        var canViewScorecards = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewScorecards);
        var canViewConfidentialFields = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialFields);

        var interviews = await LoadInterviews(ticketIds);
        var pending = await LoadPendingCandidateActions(ticketIds, nowUtc);
        var offers = await LoadLatestOffers(ticketIds);
        var unread = await LoadUnread(userId, ticketIds);
        var notes = await LoadNoteCounts(candidateIds);
        var otherApplications = await LoadOtherActiveApplications(visibility, candidateIds);
        var holds = await LoadOpenLegalHolds(ticketIds, jobIds);
        var automationFailed = await LoadAutomationFailures(ticketIds, nowUtc);
        var requiredFields = await LoadRequiredFields(jobIds, canViewConfidentialFields);
        var readiness = await LoadReadiness(tickets, nowUtc);
        var submittals = await LoadLatestSubmittals(ticketIds, company.SubmittalFeedbackHours, nowUtc);
        var doNotReturn = await LoadDoNotReturn(tickets);
        var afterHours = company.FeedbackReminderAfterHours;
        var colorRules = evaluateRules ? await EvaluateColorRules(visibleTickets, ticketIds) : [];

        var items = new List<BoardCardSignalsModel>(tickets.Count);
        foreach (var ticket in tickets)
        {
            var days = BoardStageTime.Days(ticket.CurrentStageEnteredAt, nowUtc);
            var live = ticket.StageKind is StageKindConstants.Active or StageKindConstants.OnHold;
            var closed = ticket.StageKind is StageKindConstants.Hired or StageKindConstants.Rejected or StageKindConstants.Withdrawn;

            var model = new BoardCardSignalsModel
            {
                TicketId = ticket.Id,
                DaysInStage = (int)days,
                TargetDays = ticket.TargetDays,
                StageTimeState = BoardStageTime.State(ticket.StageKind, ticket.TargetDays, days),
                DueAt = SlaClock.StageDueAt(ticket.StageKind, ticket.TargetDays, ticket.CurrentStageEnteredAt),
                HasResume = !string.IsNullOrEmpty(ticket.ResumeUrl),
                IsReferral = ticket.ReferredByUserId != null,
                Tags = ticket.Tags.Take(MaxTags).ToList(),
                TagOverflowCount = Math.Max(0, ticket.Tags.Count - MaxTags),
                JobShift = ticket.JobShift,
                JobStartDate = ticket.JobStartDate,
                JobSpecialty = ticket.JobSpecialty,
                JobColor = ticket.JobColor,
                ColorRuleId = colorRules.TryGetValue(ticket.Id, out var ruleId) ? ruleId : null,
                JobIsConfidential = ticket.JobIsConfidential,
                UnreadMessageCount = unread.GetValueOrDefault(ticket.Id),
                NoteCount = notes.GetValueOrDefault(ticket.CandidateId),
                OtherActiveApplicationCount = otherApplications.Count(x => x.CandidateId == ticket.CandidateId && x.TicketId != ticket.Id),
                IsBlocked = ticket.BlockedReason != null,
                BlockedReason = ticket.BlockedReason,
                HasLegalHold = holds.Tickets.Contains(ticket.Id) || holds.Jobs.Contains(ticket.JobId),
                AutomationFailed = automationFailed.Contains(ticket.Id),
                RequiredFieldsMissingCount = CountMissingRequiredFields(ticket, requiredFields),
                Readiness = readiness.GetValueOrDefault(ticket.Id),
                LatestSubmittal = submittals.GetValueOrDefault(ticket.Id),
                DoNotReturn = doNotReturn.GetValueOrDefault(ticket.Id) ?? [],
            };

            model.DueState = SlaClock.StateOrNull(model.DueAt, nowUtc);

            interviews.Fill(model, ticket.Id, userId, closed, canViewScorecards, afterHours, nowUtc);

            if (offers.TryGetValue(ticket.Id, out var offer))
            {
                model.OfferStatus = offer.Status;
                model.OfferStartDate = offer.StartDate;
            }

            if (pending.SlotOfferExpiries.TryGetValue(ticket.Id, out var expiresAt) && live)
                model.SlotOfferExpiresAt = expiresAt;
            if (live)
                model.PendingCandidateAction = CandidatePendingActions.NextKind(
                    pending.SlotOfferExpiries.ContainsKey(ticket.Id), pending.TicketsWithExtendedOffer.Contains(ticket.Id));

            items.Add(model);
        }

        return new ListItemsModel<BoardCardSignalsModel> { Items = items };
    }

    // ---------------------------------------------------------------- signal families (one query each)

    /// <summary>Queries 2-6: Scheduled panels, their kits, participants, submitted scorecards and reminders. A cancelled panel is ignored.
    /// The later queries are skipped when there is no panel to ask about, which does not depend on the number of tickets.</summary>
    private async Task<InterviewData> LoadInterviews(List<Guid> ticketIds)
    {
        var panels = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId) && x.Status == InterviewPanelStatusConstants.Scheduled)
            .Select(x => new PanelRow { Id = x.Id, TicketId = x.TicketId, Start = x.ScheduledStart, End = x.ScheduledEnd })
            .ToListAsync();
        if (panels.Count == 0)
            return new InterviewData([], [], Enumerable.Empty<Guid>().ToLookup(x => x), [], []);

        var panelIds = panels.Select(x => x.Id).ToList();
        var kits = await TenantContext.InterviewKit.AsNoTracking()
            .Where(x => panelIds.Contains(x.InterviewPanelId))
            .Select(x => new { x.Id, x.InterviewPanelId })
            .ToListAsync();
        var participants = await TenantContext.InterviewPanelParticipant.AsNoTracking()
            .Where(x => panelIds.Contains(x.InterviewPanelId))
            .Select(x => new { x.InterviewPanelId, x.UserId })
            .ToListAsync();

        var kitIds = kits.Select(x => x.Id).ToList();
        var submissions = kitIds.Count == 0
            ? []
            : await TenantContext.ScorecardSubmission.AsNoTracking()
                .Where(x => kitIds.Contains(x.InterviewKitId) && x.Status == ScorecardSubmissionStatusConstants.Submitted)
                .Select(x => new SubmissionRow { KitId = x.InterviewKitId, UserId = x.InterviewerUserId, Recommendation = x.OverallRecommendation })
                .ToListAsync();

        var reminders = await TenantContext.FeedbackReminder.AsNoTracking()
            .Where(x => panelIds.Contains(x.InterviewPanelId))
            .Select(x => new { x.InterviewPanelId, x.ReminderNumber })
            .ToListAsync();

        return new InterviewData(
            panels,
            kits.ToDictionary(x => x.InterviewPanelId, x => x.Id),
            participants.ToLookup(x => x.InterviewPanelId, x => x.UserId),
            submissions,
            reminders.GroupBy(x => x.InterviewPanelId).ToDictionary(x => x.Key, x => x.Max(r => r.ReminderNumber)));
    }

    /// <summary>Queries 7-8: the shared "candidate's move" queries (CandidatePendingActions), reduced to what a card needs.</summary>
    private async Task<PendingData> LoadPendingCandidateActions(List<Guid> ticketIds, DateTime nowUtc)
    {
        var slotOffers = await CandidatePendingActions.OpenSlotOffers(TenantContext, ticketIds, nowUtc);
        var extended = await CandidatePendingActions.ExtendedOffers(TenantContext, ticketIds);

        return new PendingData(
            slotOffers.GroupBy(x => x.TicketId).ToDictionary(x => x.Key, x => x.Min(o => o.ExpiresAt)),
            extended.Select(x => x.TicketId).ToHashSet());
    }

    /// <summary>Query 9: each ticket's latest offer by creation time. The projection names Status and StartDate only, so the
    /// compensation amount is never read from the database, let alone sent.</summary>
    private async Task<Dictionary<Guid, OfferRow>> LoadLatestOffers(List<Guid> ticketIds)
    {
        var rows = await TenantContext.Offer.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId))
            .Select(x => new OfferRow { TicketId = x.TicketId, Status = x.Status, StartDate = x.StartDate, CreatedAt = x.CreatedTimestamp })
            .ToListAsync();

        return rows.GroupBy(x => x.TicketId).ToDictionary(x => x.Key, x => x.OrderByDescending(o => o.CreatedAt).First());
    }

    /// <summary>Queries 10-11: the current user's staff party, then their unread messages per ticket. No party means no conversation, so zero.</summary>
    private async Task<Dictionary<Guid, int>> LoadUnread(Guid userId, List<Guid> ticketIds)
    {
        var partyId = await TenantContext.Party.AsNoTracking()
            .Where(x => x.StaffUserId == userId)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();

        return partyId == null ? [] : await UnreadMessages.CountsByTicket(TenantContext, partyId.Value, ticketIds);
    }

    /// <summary>Query 12: notes per candidate.</summary>
    private async Task<Dictionary<Guid, int>> LoadNoteCounts(List<Guid> candidateIds)
    {
        var rows = await TenantContext.CandidateNote.AsNoTracking()
            .Where(x => candidateIds.Contains(x.CandidateId))
            .GroupBy(x => x.CandidateId)
            .Select(x => new { CandidateId = x.Key, Count = x.Count() })
            .ToListAsync();

        return rows.ToDictionary(x => x.CandidateId, x => x.Count);
    }

    /// <summary>Query 13: the candidates' live (Active-stage, not deleted) tickets. Run through the same visibility rule as the board, so a
    /// count never reveals an application to a job the viewer cannot see.</summary>
    private async Task<List<OtherApplicationRow>> LoadOtherActiveApplications(TicketVisibility visibility, List<Guid> candidateIds)
        => await visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(x => candidateIds.Contains(x.CandidateId) && x.CurrentStage!.Kind == StageKindConstants.Active)
            .Select(x => new OtherApplicationRow { TicketId = x.Id, CandidateId = x.CandidateId })
            .ToListAsync();

    /// <summary>Query 14: open legal holds on the tickets, or on their jobs (a hold on a job covers every ticket under it; there is no
    /// candidate-scoped hold in this codebase).</summary>
    private async Task<(HashSet<Guid> Tickets, HashSet<Guid> Jobs)> LoadOpenLegalHolds(List<Guid> ticketIds, List<Guid> jobIds)
    {
        var holds = await TenantContext.LegalHold.AsNoTracking()
            .Where(x => x.ClosedAt == null
                && ((x.Scope == LegalHoldScopeConstants.Ticket && ticketIds.Contains(x.ScopeId))
                    || (x.Scope == LegalHoldScopeConstants.Job && jobIds.Contains(x.ScopeId))))
            .Select(x => new { x.Scope, x.ScopeId })
            .ToListAsync();

        return (
            holds.Where(x => x.Scope == LegalHoldScopeConstants.Ticket).Select(x => x.ScopeId).ToHashSet(),
            holds.Where(x => x.Scope == LegalHoldScopeConstants.Job).Select(x => x.ScopeId).ToHashSet());
    }

    /// <summary>Query 15: the tickets whose LATEST automation run in the last 7 days has an action that failed. Action results are a jsonb
    /// list on the run, so the check happens in memory, after the window and ticket filters.</summary>
    private async Task<HashSet<Guid>> LoadAutomationFailures(List<Guid> ticketIds, DateTime nowUtc)
    {
        var since = nowUtc - AutomationFailureWindow;
        var runs = await TenantContext.AutomationRun.AsNoTracking()
            .Where(x => x.TicketId != null && ticketIds.Contains(x.TicketId.Value) && x.TriggeredAt >= since)
            .Select(x => new { TicketId = x.TicketId!.Value, x.TriggeredAt, x.ActionResults })
            .ToListAsync();

        return runs
            .GroupBy(x => x.TicketId)
            .Where(g => g.OrderByDescending(r => r.TriggeredAt).First().ActionResults.Any(a => !a.Succeeded))
            .Select(g => g.Key)
            .ToHashSet();
    }

    /// <summary>Query 16: each job's required custom fields, by the effective rule the public application form uses
    /// (JobCustomField.IsRequiredOverride, else CustomField.IsRequired). A confidential field is left out for a viewer without
    /// ViewConfidentialFields, the same rule TicketService applies to CustomFieldValues.</summary>
    private async Task<ILookup<Guid, Guid>> LoadRequiredFields(List<Guid> jobIds, bool canViewConfidentialFields)
    {
        var rows = await TenantContext.JobCustomField.AsNoTracking()
            .Where(x => jobIds.Contains(x.JobId))
            .Select(x => new
            {
                x.JobId,
                x.CustomFieldId,
                IsRequired = x.IsRequiredOverride ?? x.CustomField!.IsRequired,
                x.CustomField!.IsConfidential,
            })
            .ToListAsync();

        return rows
            .Where(x => x.IsRequired && (canViewConfidentialFields || !x.IsConfidential))
            .ToLookup(x => x.JobId, x => x.CustomFieldId);
    }

    /// <summary>Chunk 67b: the Do Not Return messages per live ticket (Active or OnHold stage), from one <see cref="DoNotReturnLookup.ForCandidates"/> call over the page's candidates, each hit matched to the ticket's job facility and client (a job with no facility is never
    /// matched). Skipped (no query) when no live ticket's job has a facility. Messages name a facility for staff; no candidate-facing contract carries them.</summary>
    private async Task<Dictionary<Guid, List<string>>> LoadDoNotReturn(List<TicketRow> tickets)
    {
        var live = tickets
            .Where(x => x.StageKind is StageKindConstants.Active or StageKindConstants.OnHold && x.JobFacilityId != null)
            .ToList();
        if (live.Count == 0)
            return [];

        var hits = await DoNotReturnLookup.ForCandidates(TenantContext, live.Select(x => x.CandidateId).Distinct().ToList());
        var result = new Dictionary<Guid, List<string>>();
        foreach (var ticket in live)
        {
            if (!hits.TryGetValue(ticket.CandidateId, out var own))
                continue;

            var messages = own.Where(x => DoNotReturnLookup.Matches(x, ticket.JobFacilityId, ticket.JobClientId)).Select(DoNotReturnLookup.Message).ToList();
            if (messages.Count > 0)
                result[ticket.Id] = messages;
        }

        return result;
    }

    /// <summary>Queries 17-18 (Chunk 53a): credential readiness of the live tickets (Active or OnHold stage), through <see cref="CredentialReadinessEngine"/>, the same code the
    /// workflow's block-on-missing-credentials check and the ticket drawer use. One query for the jobs' required credential types, one for the candidates' wallets of those types
    /// (skipped when no job has a requirement; nothing runs when no ticket is live). The clock is the one passed in, so the date rules are testable.</summary>
    /// <summary>Chunk 58a: each ticket's newest submittal (by SubmittedAt), with the contact's name. One query; no rate is read.</summary>
    private async Task<Dictionary<Guid, BoardSubmittalSignalModel>> LoadLatestSubmittals(List<Guid> ticketIds, int feedbackHours, DateTime nowUtc)
    {
        var rows = await TenantContext.Submittal.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId))
            .Select(x => new
            {
                x.TicketId,
                x.SubmittedAt,
                x.Status,
                FirstName = x.ClientContact != null ? x.ClientContact.FirstName : null,
                LastName = x.ClientContact != null ? x.ClientContact.LastName : null,
            })
            .ToListAsync();

        return rows
            .GroupBy(x => x.TicketId)
            .ToDictionary(g => g.Key, g =>
            {
                var latest = g.OrderByDescending(x => x.SubmittedAt).First();
                var name = $"{latest.FirstName} {latest.LastName}".Trim();
                var dueAt = SlaClock.SubmittalDueAt(latest.Status, latest.SubmittedAt, feedbackHours);
                return new BoardSubmittalSignalModel
                {
                    SubmittedAt = latest.SubmittedAt,
                    ContactName = name.Length == 0 ? null : name,
                    Status = latest.Status,
                    DueAt = dueAt,
                    DueState = SlaClock.StateOrNull(dueAt, nowUtc),
                };
            });
    }

    private async Task<Dictionary<Guid, CredentialReadinessModel>> LoadReadiness(List<TicketRow> tickets, DateTime nowUtc)
    {
        var live = tickets
            .Where(x => x.StageKind is StageKindConstants.Active or StageKindConstants.OnHold)
            .Select(x => new ReadinessTicket
            {
                TicketId = x.Id,
                JobId = x.JobId,
                CandidateEmail = x.CandidateEmail,
                JobStartDate = x.JobStartDate,
                JobDurationWeeks = x.JobDurationWeeks,
            })
            .ToList();

        return await CredentialReadinessEngine.ForTickets(TenantContext, live, DateOnly.FromDateTime(nowUtc));
    }

    /// <summary>Colour rules (Chunk 52d), only when the mode in effect is Rules: one query for the rules (Tenant-shared saved views only, in
    /// Ordinal order, at most <see cref="MaxColorRules"/>), then ONE query per rule: the rule's saved-view filter is applied to the SAME
    /// visible-ticket query the cards came from (so a rule can never colour, or reveal, a card the viewer may not see), selecting ids only.
    /// The first rule that matches a ticket wins. A filter with a stage-history node adds one small lookup of its own (the evaluator's
    /// behaviour), still independent of the number of tickets. Returns ticket id to rule id.</summary>
    private async Task<Dictionary<Guid, Guid>> EvaluateColorRules(IQueryable<TicketEntity> visibleTickets, List<Guid> ticketIds)
    {
        var rules = await TenantContext.BoardCardColorRule.AsNoTracking()
            .Where(x => x.SavedView!.ShareScope == SavedViewShareScopeConstants.Tenant && x.SavedView.Subject == SavedViewSubjectConstants.TicketBoard)
            .OrderBy(x => x.Ordinal)
            .Take(MaxColorRules)
            .Select(x => new { x.Id, x.SavedView!.FilterAst })
            .ToListAsync();

        var matched = new Dictionary<Guid, Guid>();
        foreach (var rule in rules)
        {
            if (matched.Count == ticketIds.Count)
                break;

            var filtered = await filterEvaluator.Apply(visibleTickets.Where(t => ticketIds.Contains(t.Id)), rule.FilterAst.ToModel(), TenantContext);
            var ids = await filtered.Select(t => t.Id).ToListAsync();
            foreach (var id in ids)
                matched.TryAdd(id, rule.Id);
        }

        return matched;
    }

    /// <summary>The company query (Query 0, it runs before the ticket query, so the count stays 17): the company's feedback-reminder delay (the same clamp FeedbackReminderService applies) and its
    /// "hide closed cards after N days" setting (Chunk 52c) and default colour mode (Chunk 52d). No Company row means the defaults: 24 hours and 14 days.</summary>
    private async Task<CompanySettings> LoadCompanySettings()
    {
        var rows = await TenantContext.Company.AsNoTracking()
            .Select(x => new { x.FeedbackReminderAfterHours, x.BoardHideClosedAfterDays, x.BoardCardColorMode, x.SubmittalFeedbackHours })
            .Take(1)
            .ToListAsync();

        return rows.Count == 0
            ? new CompanySettings(24, TicketVisibility.DefaultHideClosedAfterDays, BoardCardColorModeConstants.StageTime, SubmittalRules.DefaultFeedbackHours)
            : new CompanySettings(Math.Clamp(rows[0].FeedbackReminderAfterHours, 1, 168), rows[0].BoardHideClosedAfterDays, rows[0].BoardCardColorMode, rows[0].SubmittalFeedbackHours);
    }

    private static int CountMissingRequiredFields(TicketRow ticket, ILookup<Guid, Guid> requiredFields)
        => requiredFields[ticket.JobId].Count(fieldId =>
            !ticket.CustomFieldValues.TryGetValue(fieldId, out var value) || string.IsNullOrWhiteSpace(value));

    // ---------------------------------------------------------------- row shapes

    private sealed class TicketRow
    {
        public Guid Id { get; init; }
        public Guid CandidateId { get; init; }
        public Guid JobId { get; init; }
        public DateTime CurrentStageEnteredAt { get; init; }
        public Dictionary<Guid, string?> CustomFieldValues { get; init; } = [];
        public StageKindConstants StageKind { get; init; }
        public int? TargetDays { get; init; }
        public bool JobIsConfidential { get; init; }
        public string? JobShift { get; init; }
        public DateTime? JobStartDate { get; init; }
        public string? JobSpecialty { get; init; }
        public string? JobColor { get; init; }
        public string? ResumeUrl { get; init; }
        public List<string> Tags { get; init; } = [];
        public Guid? ReferredByUserId { get; init; }
        public string? BlockedReason { get; init; }
        public string? CandidateEmail { get; init; }
        public int? JobDurationWeeks { get; init; }
        public Guid? JobFacilityId { get; init; }
        public Guid? JobClientId { get; init; }
    }

    private sealed class PanelRow
    {
        public Guid Id { get; init; }
        public Guid TicketId { get; init; }
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
    }

    private sealed class SubmissionRow
    {
        public Guid KitId { get; init; }
        public Guid UserId { get; init; }
        public ScorecardRatingConstants? Recommendation { get; init; }
    }

    private sealed class OfferRow
    {
        public Guid TicketId { get; init; }
        public OfferStatusConstants Status { get; init; }
        public DateTime StartDate { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    private sealed class OtherApplicationRow
    {
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
    }

    private sealed record CompanySettings(int FeedbackReminderAfterHours, int? HideClosedAfterDays, BoardCardColorModeConstants ColorMode, int SubmittalFeedbackHours);

    private sealed record PendingData(Dictionary<Guid, DateTime> SlotOfferExpiries, HashSet<Guid> TicketsWithExtendedOffer);

    /// <summary>The interview-related rows, and the per-ticket rules that read them: next interview, feedback expected/submitted/overdue,
    /// reminders sent and the permission-gated scorecard tally.</summary>
    private sealed class InterviewData(
        List<PanelRow> panels,
        Dictionary<Guid, Guid> kitByPanel,
        ILookup<Guid, Guid> participantsByPanel,
        List<SubmissionRow> submissions,
        Dictionary<Guid, int> maxReminderByPanel)
    {
        private readonly ILookup<Guid, PanelRow> _panelsByTicket = panels.ToLookup(x => x.TicketId);
        private readonly HashSet<(Guid KitId, Guid UserId)> _submitted = submissions.Select(x => (x.KitId, x.UserId)).ToHashSet();
        private readonly ILookup<Guid, SubmissionRow> _submissionsByKit = submissions.ToLookup(x => x.KitId);

        public void Fill(BoardCardSignalsModel model, Guid ticketId, Guid viewerId, bool ticketClosed, bool canViewScorecards, int afterHours, DateTime nowUtc)
        {
            var ticketPanels = _panelsByTicket[ticketId].ToList();
            if (ticketPanels.Count == 0)
                return;

            model.NextInterviewStart = ticketPanels
                .Where(x => x.Start >= nowUtc - InterviewGrace)
                .OrderBy(x => x.Start)
                .Select(x => (DateTime?)x.Start)
                .FirstOrDefault();

            model.FeedbackRemindersSent = ticketPanels.Max(x => maxReminderByPanel.GetValueOrDefault(x.Id));

            // Only panels with a kit can receive a scorecard (the reminder service skips the rest for the same reason).
            var withKit = ticketPanels.Where(x => kitByPanel.ContainsKey(x.Id)).ToList();

            var ended = withKit.Where(x => x.End <= nowUtc).ToList();
            if (ended.Count > 0)
            {
                var expected = 0;
                var submitted = 0;
                var overdue = false;
                foreach (var panel in ended)
                {
                    var kitId = kitByPanel[panel.Id];
                    var interviewers = participantsByPanel[panel.Id].ToList();
                    var missing = interviewers.Count(u => !_submitted.Contains((kitId, u)));
                    expected += interviewers.Count;
                    submitted += interviewers.Count - missing;
                    if (missing > 0 && nowUtc >= FeedbackReminderRules.FirstDueAt(panel.End, afterHours))
                        overdue = true;
                }

                model.FeedbackExpected = expected;
                model.FeedbackSubmitted = submitted;
                model.FeedbackOverdue = overdue && !ticketClosed;
            }

            if (!canViewScorecards)
                return;

            // An interviewer who has not yet submitted on one of this ticket's panels must not see the others' tally.
            var anchored = withKit.Any(x => participantsByPanel[x.Id].Contains(viewerId) && !_submitted.Contains((kitByPanel[x.Id], viewerId)));
            if (anchored)
                return;

            var recommendations = withKit
                .SelectMany(x => _submissionsByKit[kitByPanel[x.Id]])
                .Select(x => x.Recommendation)
                .ToList();
            var yes = recommendations.Count(x => x is ScorecardRatingConstants.Yes or ScorecardRatingConstants.StrongYes);
            var no = recommendations.Count(x => x is ScorecardRatingConstants.No or ScorecardRatingConstants.StrongNo);
            if (yes + no == 0)
                return;

            model.ScorecardYesCount = yes;
            model.ScorecardNoCount = no;
        }
    }
}
