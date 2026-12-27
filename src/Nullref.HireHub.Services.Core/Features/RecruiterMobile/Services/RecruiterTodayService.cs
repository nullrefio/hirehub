using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterTodayService
{
    /// <summary>The Today feed of the signed-in recruiter (MOBILE-APP-PLAN.md sections 5.2 and 5.3). <paramref name="timeZone"/> is the caller's IANA
    /// time zone (the device's), used only to decide what "today" is for the interview list; unknown or missing means UTC.</summary>
    [QueryMethod]
    Task<RecruiterTodayModel> Get(string? timeZone);

    /// <summary>The same with the clock passed in, so the time rules are testable.</summary>
    Task<RecruiterTodayModel> GetAt(DateTime nowUtc, string? timeZone);

    /// <summary>Chunk 55a, the web My Desk's to-do list: only the sections the desk shows, built by the very same code as <see cref="GetAt"/> and so with the same rules.
    /// Stalled candidates and unread messages are filled for a recruiter (never in hiring-manager mode); scorecards owed for everyone; every other section (new applicants,
    /// offers, interviews, credentials) stays empty, so the desk does not pay for queries it does not show. <c>GetAt</c> and the mobile feed are unchanged.</summary>
    Task<RecruiterTodayModel> GetDeskSectionsAt(DateTime nowUtc);
}

/// <summary>
/// The aggregate behind <c>GET recruiter/today</c>. A fixed number of queries whatever the data (no query per ticket): the caller's permissions once, the
/// board visibility, then per section one count and one capped list, projected straight into the card models. The sections:
///
/// New applicants: tickets of the last 7 days still in an Applied-milestone Active stage on my open jobs (RecruiterUserId or any JobRoleActor row).
/// Stalled: Active-stage tickets on my jobs past the stage's TargetDays (the board's rule); the longest overdue first; looks at the 500 oldest candidates.
/// Scorecards owed: interviews I sat on (a Scheduled panel with me as participant, ended in the last 60 days, with a kit) where I have no Submitted
/// scorecard, on a ticket that is not closed.
/// Offers: PendingApproval offers the caller may approve (<c>ApproveOffer</c>, the web's pending queue, narrowed to the job's designated Approvers when
/// there are any, and without any offer on a ticket where the caller submitted a scorecard: separation of duties).
/// Interviews today: my Scheduled panels starting between local midnight and the next, in the caller's time zone.
/// Unread messages: conversations with a candidate that I am in (not archived) with messages from others newer than my last read.
///
/// Hiring-manager mode (neither ViewKanbanBoard nor MoveTicketStage tenant-wide): only ToReview (active tickets in Applied or ApplicationReview stages
/// on open jobs where I am the HiringManager), scorecards owed and offer approvals.
/// </summary>
[ScopedLifetime]
public class RecruiterTodayService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IUserAccountService userAccountService,
    IOfferService offerService)
    : ServiceBase(serviceConfiguration), IRecruiterTodayService
{
    /// <summary>The most items of one section the response lists (the totals are exact).</summary>
    public const int SectionCap = 10;

    /// <summary>How long an application counts as new.</summary>
    public const int NewApplicantDays = 7;

    /// <summary>How far back a finished interview still counts as "scorecard owed".</summary>
    public const int ScorecardLookbackDays = 60;

    /// <summary>The most stalled candidates looked at (the oldest first): a bound for a tenant with a huge backlog.</summary>
    public const int StalledScanLimit = 500;

    private static readonly StageMilestoneConstants[] ReviewMilestones = [StageMilestoneConstants.Applied, StageMilestoneConstants.ApplicationReview];

    public Task<RecruiterTodayModel> Get(string? timeZone) => GetAt(DateTime.UtcNow, timeZone);

    public async Task<RecruiterTodayModel> GetAt(DateTime nowUtc, string? timeZone)
    {
        var userId = UserContextService.UserId;
        var permissions = await userAccountService.GetEffectivePermissions(userId);
        var hiringManagerMode = !permissions.Contains(PermissionConstants.ViewKanbanBoard) && !permissions.Contains(PermissionConstants.MoveTicketStage);

        var model = new RecruiterTodayModel { GeneratedAt = nowUtc, IsHiringManagerMode = hiringManagerMode };

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var grants = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.JobId, x.JobRole })
            .ToListAsync();

        if (hiringManagerMode)
        {
            var managedJobIds = grants.Where(x => x.JobRole == JobRoleConstants.HiringManager).Select(x => x.JobId).Distinct().ToList();
            await FillToReview(model, visibility, managedJobIds, nowUtc);
        }
        else
        {
            var grantedJobIds = grants.Select(x => x.JobId).Distinct().ToList();
            var myOpenJobs = TenantContext.Job.AsNoTracking()
                .Where(j => j.IsOpen && (j.RecruiterUserId == userId || grantedJobIds.Contains(j.Id)))
                .Select(j => j.Id);

            await FillNewApplicants(model, visibility, myOpenJobs, nowUtc);
            await FillStalled(model, visibility, myOpenJobs, nowUtc);
            await FillCredentialsExpiring(model, visibility, myOpenJobs, nowUtc);
        }

        await FillScorecardsOwed(model, userId, nowUtc);

        if (permissions.Contains(PermissionConstants.ApproveOffer))
            await FillOfferApprovals(model, userId);

        if (!hiringManagerMode)
        {
            await FillInterviewsToday(model, userId, nowUtc, timeZone);
            await FillUnreadMessages(model, userId);
        }

        model.ActionCount = model.NewApplicantsTotal + model.StalledTotal + model.ToReviewTotal + model.ScorecardsOwedTotal + model.OfferApprovalsTotal
            + model.UnreadMessagesConversations + model.CredentialsExpiringTotal;
        return model;
    }

    public async Task<RecruiterTodayModel> GetDeskSectionsAt(DateTime nowUtc)
    {
        var userId = UserContextService.UserId;
        var permissions = await userAccountService.GetEffectivePermissions(userId);
        var hiringManagerMode = !permissions.Contains(PermissionConstants.ViewKanbanBoard) && !permissions.Contains(PermissionConstants.MoveTicketStage);

        var model = new RecruiterTodayModel { GeneratedAt = nowUtc, IsHiringManagerMode = hiringManagerMode };

        if (!hiringManagerMode)
        {
            var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
            var grantedJobIds = await TenantContext.JobRoleActor.AsNoTracking()
                .Where(x => x.UserId == userId)
                .Select(x => x.JobId)
                .Distinct()
                .ToListAsync();
            var myOpenJobs = TenantContext.Job.AsNoTracking()
                .Where(j => j.IsOpen && (j.RecruiterUserId == userId || grantedJobIds.Contains(j.Id)))
                .Select(j => j.Id);

            await FillStalled(model, visibility, myOpenJobs, nowUtc);
        }

        await FillScorecardsOwed(model, userId, nowUtc);

        if (!hiringManagerMode)
            await FillUnreadMessages(model, userId);

        model.ActionCount = model.StalledTotal + model.ScorecardsOwedTotal + model.UnreadMessagesConversations;
        return model;
    }

    private async Task FillNewApplicants(RecruiterTodayModel model, TicketVisibility visibility, IQueryable<Guid> myOpenJobs, DateTime nowUtc)
    {
        var since = nowUtc.AddDays(-NewApplicantDays);
        var fresh = visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(t => myOpenJobs.Contains(t.JobId)
                && t.CurrentStage!.Kind == StageKindConstants.Active
                && t.CurrentStage.Milestone == StageMilestoneConstants.Applied
                && t.CreatedTimestamp >= since);

        model.NewApplicantsTotal = await fresh.CountAsync();
        if (model.NewApplicantsTotal == 0)
            return;

        model.NewApplicants = RecruiterTicketCards.Finish(
            await RecruiterTicketCards.Project(fresh.OrderByDescending(t => t.CreatedTimestamp).Take(SectionCap)).ToListAsync(), nowUtc);
    }

    /// <summary>The credential-expiry card: documents of the candidates on my open jobs that are expiring (30 days or fewer) or expired within the last 30 days. Three bounded queries: the candidates
    /// of my active tickets, their expiring credentials, and which of those were already renewed by a later credential of the same type.</summary>
    private async Task FillCredentialsExpiring(RecruiterTodayModel model, TicketVisibility visibility, IQueryable<Guid> myOpenJobs, DateTime nowUtc)
    {
        var people = await visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(t => myOpenJobs.Contains(t.JobId) && t.CurrentStage!.Kind == StageKindConstants.Active && t.Candidate!.Email != null)
            .Select(t => new { t.CandidateId, Email = t.Candidate!.Email!.ToLower(), t.Candidate.FirstName, t.Candidate.LastName })
            .Take(StalledScanLimit)
            .ToListAsync();
        if (people.Count == 0)
            return;

        var emails = people.Select(x => x.Email).Distinct().ToList();
        var parties = await TenantContext.Party.AsNoTracking()
            .Where(p => p.CandidateEmail != null && emails.Contains(p.CandidateEmail))
            .Select(p => new { p.Id, p.CandidateEmail })
            .ToListAsync();
        if (parties.Count == 0)
            return;

        var today = DateOnly.FromDateTime(nowUtc);
        var horizon = today.AddDays(CredentialExpiry.ExpiringWithinDays);
        var floor = today.AddDays(-CredentialExpiry.ExpiringWithinDays);
        var partyIds = parties.Select(x => x.Id).ToList();

        var expiring = await TenantContext.CandidateCredential.AsNoTracking()
            .Where(c => partyIds.Contains(c.PartyId) && c.ExpiresOn != null && c.ExpiresOn >= floor && c.ExpiresOn <= horizon
                && c.Status != CandidateCredentialStatusConstants.Rejected)
            .OrderBy(c => c.ExpiresOn)
            .Select(c => new { c.Id, c.PartyId, c.CredentialTypeId, TypeName = c.CredentialType!.Name, ExpiresOn = c.ExpiresOn!.Value, c.Status })
            .Take(StalledScanLimit)
            .ToListAsync();
        if (expiring.Count == 0)
            return;

        var typeIds = expiring.Select(x => x.CredentialTypeId).Distinct().ToList();
        var renewed = (await TenantContext.CandidateCredential.AsNoTracking()
                .Where(c => partyIds.Contains(c.PartyId) && typeIds.Contains(c.CredentialTypeId) && c.Status != CandidateCredentialStatusConstants.Rejected
                    && (c.ExpiresOn == null || c.ExpiresOn > horizon))
                .Select(c => new { c.PartyId, c.CredentialTypeId })
                .ToListAsync())
            .Select(x => (x.PartyId, x.CredentialTypeId))
            .ToHashSet();

        // Of several expiring credentials of one type, only the one that lasts longest matters.
        var live = expiring
            .Where(x => !renewed.Contains((x.PartyId, x.CredentialTypeId)))
            .GroupBy(x => (x.PartyId, x.CredentialTypeId))
            .Select(g => g.OrderByDescending(x => x.ExpiresOn).First())
            .OrderBy(x => x.ExpiresOn)
            .ToList();

        var emailOfParty = parties.ToDictionary(x => x.Id, x => x.CandidateEmail!);
        var personOfEmail = people.GroupBy(x => x.Email).ToDictionary(g => g.Key, g => g.First());
        model.CredentialsExpiringTotal = live.Count;
        model.CredentialsExpiring = live.Take(SectionCap).Select(x =>
        {
            var person = personOfEmail[emailOfParty[x.PartyId]];
            var days = CredentialExpiry.DaysUntil(x.ExpiresOn, today)!.Value;
            return new TodayCredentialExpiringModel
            {
                CredentialId = x.Id,
                CandidateId = person.CandidateId,
                CandidateName = $"{person.FirstName} {person.LastName}".Trim(),
                TypeName = x.TypeName,
                ExpiresOn = x.ExpiresOn,
                DaysLeft = days,
                IsExpired = days < 0,
                Status = x.Status,
            };
        }).ToList();
    }

    private async Task FillStalled(RecruiterTodayModel model, TicketVisibility visibility, IQueryable<Guid> myOpenJobs, DateTime nowUtc)
    {
        // The exact rule (days in stage greater than that stage's own TargetDays) compares two columns of different tables with date arithmetic, which is
        // not portable in SQL. So the query narrows by the smallest target any Active stage has (an index-friendly range on the entered time), and the
        // exact comparison runs on the narrowed rows.
        var minTarget = await TenantContext.PipelineStage.AsNoTracking()
            .Where(s => s.Kind == StageKindConstants.Active && s.TargetDays != null)
            .MinAsync(s => s.TargetDays);
        if (minTarget == null)
            return;

        var bound = nowUtc.AddDays(-minTarget.Value);
        var candidates = visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(t => myOpenJobs.Contains(t.JobId)
                && t.CurrentStage!.Kind == StageKindConstants.Active
                && t.CurrentStage.TargetDays != null
                && t.CurrentStageEnteredAt < bound)
            .OrderBy(t => t.CurrentStageEnteredAt)
            .Take(StalledScanLimit);

        var stalled = RecruiterTicketCards.Finish(await RecruiterTicketCards.Project(candidates).ToListAsync(), nowUtc)
            .Where(x => x.IsStalled)
            .OrderByDescending(x => x.DaysInStage - x.TargetDays!.Value)
            .ThenBy(x => x.StageEnteredAt)
            .ToList();

        model.StalledTotal = stalled.Count;
        model.Stalled = stalled.Take(SectionCap).ToList();
    }

    private async Task FillToReview(RecruiterTodayModel model, TicketVisibility visibility, List<Guid> managedJobIds, DateTime nowUtc)
    {
        if (managedJobIds.Count == 0)
            return;

        var review = visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(t => managedJobIds.Contains(t.JobId)
                && t.Job!.IsOpen
                && t.CurrentStage!.Kind == StageKindConstants.Active
                && ReviewMilestones.Contains(t.CurrentStage.Milestone));

        model.ToReviewTotal = await review.CountAsync();
        if (model.ToReviewTotal == 0)
            return;

        model.ToReview = RecruiterTicketCards.Finish(
            await RecruiterTicketCards.Project(review.OrderBy(t => t.CurrentStageEnteredAt).Take(SectionCap)).ToListAsync(), nowUtc);
    }

    private async Task FillScorecardsOwed(RecruiterTodayModel model, Guid userId, DateTime nowUtc)
    {
        var since = nowUtc.AddDays(-ScorecardLookbackDays);
        var kits = TenantContext.InterviewKit.AsNoTracking();
        var submitted = TenantContext.ScorecardSubmission.AsNoTracking().Where(s => s.InterviewerUserId == userId && s.Status == ScorecardSubmissionStatusConstants.Submitted);

        var owed = TenantContext.InterviewPanel.AsNoTracking()
            .Where(p => p.Status == InterviewPanelStatusConstants.Scheduled
                && p.ScheduledEnd < nowUtc
                && p.ScheduledEnd >= since
                && p.Participants.Any(x => x.UserId == userId)
                && kits.Any(k => k.InterviewPanelId == p.Id)
                && !submitted.Any(s => s.InterviewKit!.InterviewPanelId == p.Id)
                && (p.Ticket!.CurrentStage!.Kind == StageKindConstants.Active || p.Ticket.CurrentStage.Kind == StageKindConstants.OnHold));

        model.ScorecardsOwedTotal = await owed.CountAsync();
        if (model.ScorecardsOwedTotal == 0)
            return;

        model.ScorecardsOwed = await owed
            .OrderBy(p => p.ScheduledEnd)
            .Take(SectionCap)
            .Select(p => new TodayScorecardDueModel
            {
                InterviewPanelId = p.Id,
                TicketId = p.TicketId,
                CandidateId = p.Ticket!.CandidateId,
                CandidateName = p.Ticket.Candidate!.FirstName + " " + p.Ticket.Candidate.LastName,
                JobId = p.Ticket.JobId,
                JobTitle = p.Ticket.Job!.Title,
                InterviewEndedAt = p.ScheduledEnd,
            })
            .ToListAsync();
    }

    private async Task FillOfferApprovals(RecruiterTodayModel model, Guid userId)
    {
        // The web's pending queue already applies job confidentiality and hides the compensation from callers without ViewCompensation.
        var pending = (await offerService.ListPendingApproval()).Items;
        if (pending.Count == 0)
            return;

        var mine = await ApprovalRules.OffersForApprover(TenantContext, userId, pending);

        model.OfferApprovalsTotal = mine.Count;
        model.OfferApprovals = mine.Take(SectionCap).Select(x => new TodayOfferApprovalModel
        {
            OfferId = x.OfferId,
            TicketId = x.TicketId,
            CandidateId = x.CandidateId,
            CandidateName = x.CandidateDisplayName,
            JobId = x.JobId,
            JobTitle = x.JobTitle,
            CompensationAmount = x.CompensationAmount,
            CompensationCurrency = x.CompensationCurrency,
            StartDate = x.StartDate,
            SubmittedAt = x.SubmittedForApprovalAt,
        }).ToList();
    }

    private async Task FillInterviewsToday(RecruiterTodayModel model, Guid userId, DateTime nowUtc, string? timeZone)
    {
        var (startUtc, endUtc) = LocalDayBounds(nowUtc, timeZone);
        var today = TenantContext.InterviewPanel.AsNoTracking()
            .Where(p => p.Status == InterviewPanelStatusConstants.Scheduled
                && p.ScheduledStart >= startUtc
                && p.ScheduledStart < endUtc
                && p.Participants.Any(x => x.UserId == userId));

        model.InterviewsTodayTotal = await today.CountAsync();
        if (model.InterviewsTodayTotal == 0)
            return;

        model.InterviewsToday = await today
            .OrderBy(p => p.ScheduledStart)
            .Take(SectionCap)
            .Select(p => new TodayInterviewModel
            {
                InterviewPanelId = p.Id,
                TicketId = p.TicketId,
                CandidateId = p.Ticket!.CandidateId,
                CandidateName = p.Ticket.Candidate!.FirstName + " " + p.Ticket.Candidate.LastName,
                JobId = p.Ticket.JobId,
                JobTitle = p.Ticket.Job!.Title,
                ScheduledStart = p.ScheduledStart,
                ScheduledEnd = p.ScheduledEnd,
                Location = p.Location,
            })
            .ToListAsync();
    }

    private async Task FillUnreadMessages(RecruiterTodayModel model, Guid userId)
    {
        var partyId = await TenantContext.Party.AsNoTracking()
            .Where(x => x.StaffUserId == userId)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();
        if (partyId == null)
            return;

        var me = partyId.Value;
        var unread = await TenantContext.ConversationParticipant.AsNoTracking()
            .Where(cp => cp.PartyId == me
                && !cp.IsArchived
                && cp.Conversation!.ParticipantList.Any(o => o.Party!.CandidateEmail != null))
            .Select(cp => new
            {
                cp.ConversationId,
                cp.Conversation!.Subject,
                cp.Conversation.TicketId,
                cp.Conversation.LastMessageTimestamp,
                cp.Conversation.LastMessagePreview,
                Unread = cp.Conversation.MessageList.Count(m => !m.IsDeleted && m.SenderPartyId != me
                    && (cp.LastReadTimestamp == null || m.SentTimestamp > cp.LastReadTimestamp)),
            })
            .Where(x => x.Unread > 0)
            .OrderByDescending(x => x.LastMessageTimestamp)
            .Take(200)
            .ToListAsync();

        model.UnreadMessagesConversations = unread.Count;
        model.UnreadMessagesTotal = unread.Sum(x => x.Unread);
        model.UnreadMessages = unread.Take(SectionCap).Select(x => new TodayUnreadConversationModel
        {
            ConversationId = x.ConversationId,
            Subject = x.Subject,
            TicketId = x.TicketId,
            UnreadCount = x.Unread,
            LastMessageAt = x.LastMessageTimestamp,
            LastMessagePreview = x.LastMessagePreview,
        }).ToList();
    }

    /// <summary>The UTC bounds of the caller's current local day. An unknown zone is UTC. The offset is read at the local midnight itself, so a day
    /// with a daylight-saving change is still one calendar day (and a midnight that does not exist, as in some zones, does not throw).</summary>
    public static (DateTime StartUtc, DateTime EndUtc) LocalDayBounds(DateTime nowUtc, string? timeZone)
    {
        var zone = TimeZoneInfo.Utc;
        if (!string.IsNullOrWhiteSpace(timeZone))
        {
            try
            {
                zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone.Trim());
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                zone = TimeZoneInfo.Utc;
            }
        }

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone);
        var localStart = DateTime.SpecifyKind(localNow.Date, DateTimeKind.Unspecified);
        var localEnd = localStart.AddDays(1);
        return (
            new DateTimeOffset(localStart, zone.GetUtcOffset(localStart)).UtcDateTime,
            new DateTimeOffset(localEnd, zone.GetUtcOffset(localEnd)).UtcDateTime);
    }
}
