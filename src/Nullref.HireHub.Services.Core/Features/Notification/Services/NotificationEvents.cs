using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Notification.Services;

/// <summary>
/// The trigger points of MOBILE-APP-PLAN.md sections 5.4 and 6.5: each method works out who should hear about something that just happened and what
/// the generic copy is, then hands it to <see cref="INotificationPublisher"/>. Every method is best effort and NEVER throws, so the existing slices call
/// them after their own save without any try/catch of their own. They run on the ambient tenant context and must be called after the originating
/// operation has saved. Nothing here reads a candidate name, compensation or anything clinical into a title or body.
/// </summary>
public interface INotificationEvents
{
    /// <summary>NewApplicant: a ticket was created. The job's owners (its recruiter, its Recruiter actors, the ticket's assignee) are told, the acting user excepted.</summary>
    Task TicketCreated(Guid ticketId);

    /// <summary>NewApplicant for a bulk import, called after the tickets were saved: ONE notification per (job, distinct recipient group) instead of one per ticket.
    /// The recipients and the acting-user rule are those of <see cref="TicketCreated"/>; a recipient who owns only some of a job's tickets (assignee) is told once, about the job,
    /// with the count of their own tickets. Best effort, never throws.</summary>
    Task TicketsCreated(IReadOnlyCollection<Guid> ticketIds);

    /// <summary>NewMessage (to a candidate) or CandidateMessage (to a recruiter): a message was posted in a conversation; every other, not archived participant is told.</summary>
    Task MessagePosted(Guid conversationId, Guid senderPartyId);

    /// <summary>ApprovalNeeded: an offer moved to PendingApproval. Told: users holding ApproveOffer, narrowed to the job's designated Approvers, minus the submitter,
    /// minus anyone separation of duties blocks, minus anyone who cannot see a confidential job (the same rule as the approval email).</summary>
    Task OfferNeedsApproval(Guid offerId);

    /// <summary>OfferReceived: an offer was extended to the candidate.</summary>
    Task OfferExtended(Guid offerId);

    /// <summary>InterviewInvite: a slot offer was created for the candidate.</summary>
    Task SlotOfferCreated(Guid slotOfferId);

    /// <summary>CandidateActionDone: the candidate picked an interview slot, or accepted or declined an offer; the ticket's owners are told.</summary>
    Task CandidateActed(Guid ticketId, CandidateActionKind action);

    /// <summary>StatusChanged: a ticket moved between stages. The candidate is told only when the candidate-facing label of the stage changed.</summary>
    Task StageChanged(Guid ticketId, Guid? fromStageId, Guid toStageId);

    /// <summary>ScorecardDue: an interviewer was sent an overdue-feedback reminder.</summary>
    Task FeedbackDue(Guid interviewerUserId, Guid ticketId, Guid interviewPanelId, bool isFinalReminder);

    /// <summary>StageStalled: the nightly SLA digest went to a recruiter.</summary>
    Task StalledCandidates(Guid recruiterUserId, int ticketCount);

    /// <summary>DocumentReviewed: staff verified or rejected a credential in the candidate's wallet. A rejection carries the reason in the body, so the candidate knows what to fix
    /// (the reason is staff-written text about a document, never a name or anything clinical read from the record).</summary>
    Task CredentialReviewed(Guid credentialId);

    /// <summary>DocumentExpiring: an expiry reminder for a credential (<paramref name="daysLeft"/> is negative once expired).</summary>
    Task CredentialExpiring(Guid credentialId, int daysLeft);

    /// <summary>CredentialsExpiring: the recruiter's digest of candidate credentials that reached a reminder today.</summary>
    Task CredentialsExpiringDigest(Guid recruiterUserId, int credentialCount);

    /// <summary>AvailabilityCheck: the candidate's availability has not been confirmed for 30 days ("Is this still right?"). Generic copy.</summary>
    Task AvailabilityStale(Guid availabilityId);

    /// <summary>JobMatches: the weekly digest for a candidate with new jobs that fit their availability. Generic copy with only the count (no job titles, places or pay on a lock screen).</summary>
    Task JobMatchesDigest(Guid partyId, int newMatches);

    /// <summary>ReferralUpdate: a candidate's referral moved on (somebody applied through the link, or the referred person was hired). Told: the referrer. Generic copy: never the referred person's name.</summary>
    Task ReferralUpdated(Guid referralId);
}

public enum CandidateActionKind
{
    SlotSelected = 0,
    OfferAccepted = 1,
    OfferDeclined = 2,
}

[ScopedLifetime]
public class NotificationEvents(
    IServiceConfiguration serviceConfiguration,
    INotificationPublisher publisher,
    IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), INotificationEvents
{
    private const int MaxRecipients = 50;

    public Task TicketCreated(Guid ticketId) => Safe(nameof(TicketCreated), async () =>
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
        var job = ticket == null ? null : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        if (ticket == null || job == null)
            return;

        var userIds = await JobOwnerUserIds(job, ticket.AssignedToUserId);
        userIds.Remove(UserContextService.UserId);
        userIds = await ActiveAndAllowed(userIds, job);
        if (userIds.Count == 0)
            return;

        var today = DateTime.UtcNow.Date;
        var newToday = Math.Max(1, await TenantContext.Ticket.AsNoTracking()
            .CountAsync(x => x.JobId == job.Id && !x.IsDeleted && x.CreatedTimestamp >= today));

        await publisher.Publish(
            await StaffParties(userIds),
            NotificationTypeConstants.NewApplicant,
            new NotificationPayload("New applicant", $"{job.Title}: {newToday} new today", NotificationRoutes.RecruiterJob(job.Id),
                Ids(("jobId", job.Id), ("ticketId", ticket.Id))));
    });

    public Task TicketsCreated(IReadOnlyCollection<Guid> ticketIds) => Safe(nameof(TicketsCreated), async () =>
    {
        if (ticketIds == null || ticketIds.Count == 0)
            return;

        var wanted = ticketIds.Distinct().ToList();
        var order = wanted.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        var tickets = (await TenantContext.Ticket.AsNoTracking().Where(x => wanted.Contains(x.Id)).ToListAsync())
            .OrderBy(x => order[x.Id])
            .ToList();
        if (tickets.Count == 0)
            return;

        var jobIds = tickets.Select(x => x.JobId).Distinct().ToList();
        var jobs = (await TenantContext.Job.AsNoTracking().Where(x => jobIds.Contains(x.Id)).ToListAsync()).ToDictionary(x => x.Id);

        var today = DateTime.UtcNow.Date;
        var todayCounts = (await TenantContext.Ticket.AsNoTracking()
                .Where(x => jobIds.Contains(x.JobId) && !x.IsDeleted && x.CreatedTimestamp >= today)
                .GroupBy(x => x.JobId)
                .Select(x => new { JobId = x.Key, Count = x.Count() })
                .ToListAsync())
            .ToDictionary(x => x.JobId, x => x.Count);

        var actingUserId = UserContextService.UserId;

        foreach (var jobTickets in tickets.GroupBy(x => x.JobId))
        {
            if (!jobs.TryGetValue(jobTickets.Key, out var job))
                continue;

            var ticketsOfJob = jobTickets.ToList();

            // The job's own owners once, then each ticket's assignee; the acting user is never told.
            var jobOwners = await JobOwnerUserIds(job, null);
            var candidates = jobOwners.ToList();
            foreach (var assignee in ticketsOfJob.Select(x => x.AssignedToUserId).Where(x => x != null && x != Guid.Empty).Select(x => x!.Value))
            {
                if (!candidates.Contains(assignee))
                    candidates.Add(assignee);
            }
            candidates.Remove(actingUserId);

            var recipients = await ActiveAndAllowed(candidates, job);
            if (recipients.Count == 0)
                continue;

            var newToday = Math.Max(1, todayCounts.GetValueOrDefault(job.Id));
            var jobOwnerSet = jobOwners.ToHashSet();

            // Recipients who are told about exactly the same tickets share one notification.
            var groups = new List<(List<Guid> UserIds, List<Guid> TicketIds)>();
            foreach (var userId in recipients)
            {
                var own = jobOwnerSet.Contains(userId)
                    ? ticketsOfJob.Select(x => x.Id).ToList()
                    : ticketsOfJob.Where(x => x.AssignedToUserId == userId).Select(x => x.Id).ToList();
                if (own.Count == 0)
                    continue;

                var group = groups.FirstOrDefault(x => x.TicketIds.SequenceEqual(own));
                if (group.UserIds == null)
                    groups.Add((new List<Guid> { userId }, own));
                else
                    group.UserIds.Add(userId);
            }

            foreach (var (userIds, groupTicketIds) in groups)
            {
                await publisher.Publish(
                    await StaffParties(userIds),
                    NotificationTypeConstants.NewApplicant,
                    new NotificationPayload(groupTicketIds.Count == 1 ? "New applicant" : "New applicants", $"{job.Title}: {newToday} new today",
                        NotificationRoutes.RecruiterJob(job.Id),
                        Ids(("jobId", job.Id), ("ticketId", groupTicketIds[0]))));
            }
        }
    });

    public Task MessagePosted(Guid conversationId, Guid senderPartyId) => Safe(nameof(MessagePosted), async () =>
    {
        var recipients = await TenantContext.ConversationParticipant.AsNoTracking()
            .Where(x => x.ConversationId == conversationId && x.PartyId != senderPartyId && !x.IsArchived)
            .Select(x => new { x.PartyId, IsCandidate = x.Party!.CandidateEmail != null })
            .ToListAsync();
        if (recipients.Count == 0)
            return;

        var ticketId = await TenantContext.Conversation.AsNoTracking().Where(x => x.Id == conversationId).Select(x => x.TicketId).FirstOrDefaultAsync();
        var ids = Ids(("conversationId", conversationId), ("ticketId", ticketId));

        var toCandidates = recipients.Where(x => x.IsCandidate).Select(x => x.PartyId).ToList();
        if (toCandidates.Count > 0)
        {
            await publisher.Publish(toCandidates, NotificationTypeConstants.NewMessage,
                new NotificationPayload("New message", "You have a new message about your application.", NotificationRoutes.CandidateConversation(conversationId), ids));
        }

        var toStaff = recipients.Where(x => !x.IsCandidate).Select(x => x.PartyId).ToList();
        if (toStaff.Count > 0)
        {
            await publisher.Publish(toStaff, NotificationTypeConstants.CandidateMessage,
                new NotificationPayload("New candidate message", "A candidate sent you a message.", NotificationRoutes.RecruiterConversation(conversationId), ids));
        }
    });

    public Task OfferNeedsApproval(Guid offerId) => Safe(nameof(OfferNeedsApproval), async () =>
    {
        var offer = await TenantContext.Offer.AsNoTracking().FirstOrDefaultAsync(x => x.Id == offerId);
        if (offer == null || offer.Status != OfferStatusConstants.PendingApproval)
            return;

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == offer.TicketId);
        var job = ticket == null ? null : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        if (ticket == null || job == null)
            return;

        var roleIds = (await TenantContext.Role.AsNoTracking().ToListAsync())
            .Where(x => x.Permissions.Contains(PermissionConstants.ApproveOffer))
            .Select(x => x.Id)
            .ToHashSet();
        var users = await TenantContext.UserAccount.AsNoTracking().Where(x => x.IsActive).ToListAsync();
        var userIds = users.Where(x => x.RoleList.Any(roleIds.Contains)).Select(x => x.UserId).ToList();

        var designated = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.JobId == job.Id && x.JobRole == JobRoleConstants.Approver)
            .Select(x => x.UserId)
            .ToListAsync();
        if (designated.Count > 0)
            userIds = userIds.Where(designated.Contains).ToList();

        userIds.Remove(UserContextService.UserId);

        var eligible = new List<Guid>();
        foreach (var userId in userIds)
        {
            if (!await OfferSeparationOfDuties.HasScorecardConflict(TenantContext, userId, ticket.Id))
                eligible.Add(userId);
        }

        eligible = await ActiveAndAllowed(eligible, job);
        if (eligible.Count == 0)
            return;

        await publisher.Publish(
            await StaffParties(eligible),
            NotificationTypeConstants.ApprovalNeeded,
            new NotificationPayload("Approval needed", "An offer is waiting for your approval.", NotificationRoutes.RecruiterApprovals,
                Ids(("offerId", offer.Id), ("ticketId", ticket.Id))));
    });

    public Task OfferExtended(Guid offerId) => Safe(nameof(OfferExtended), async () =>
    {
        var offer = await TenantContext.Offer.AsNoTracking().FirstOrDefaultAsync(x => x.Id == offerId);
        if (offer == null)
            return;

        var partyId = await CandidatePartyOfTicket(offer.TicketId);
        if (partyId == null)
            return;

        await publisher.Publish([partyId.Value], NotificationTypeConstants.OfferReceived,
            new NotificationPayload("You have an offer", "An offer is waiting for you.", NotificationRoutes.CandidateOffer(offer.Id),
                Ids(("offerId", offer.Id), ("ticketId", offer.TicketId))));
    });

    public Task SlotOfferCreated(Guid slotOfferId) => Safe(nameof(SlotOfferCreated), async () =>
    {
        var slotOffer = await TenantContext.InterviewSlotOffer.AsNoTracking().FirstOrDefaultAsync(x => x.Id == slotOfferId);
        if (slotOffer == null)
            return;

        var partyId = await CandidatePartyOfTicket(slotOffer.TicketId);
        if (partyId == null)
            return;

        await publisher.Publish([partyId.Value], NotificationTypeConstants.InterviewInvite,
            new NotificationPayload("Pick an interview time", "You are invited to interview. Choose a time that suits you.", NotificationRoutes.CandidateSlotOffer(slotOffer.Id),
                Ids(("slotOfferId", slotOffer.Id), ("ticketId", slotOffer.TicketId))));
    });

    public Task CandidateActed(Guid ticketId, CandidateActionKind action) => Safe(nameof(CandidateActed), async () =>
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
        var job = ticket == null ? null : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        if (ticket == null || job == null)
            return;

        var userIds = await ActiveAndAllowed(await JobOwnerUserIds(job, ticket.AssignedToUserId), job);
        if (userIds.Count == 0)
            return;

        var body = action switch
        {
            CandidateActionKind.SlotSelected => "A candidate picked an interview time.",
            CandidateActionKind.OfferAccepted => "A candidate accepted an offer.",
            _ => "A candidate declined an offer.",
        };

        var data = Ids(("ticketId", ticket.Id), ("candidateId", ticket.CandidateId));
        data["action"] = action.ToString();
        await publisher.Publish(
            await StaffParties(userIds),
            NotificationTypeConstants.CandidateActionDone,
            new NotificationPayload("Candidate responded", body, NotificationRoutes.RecruiterCandidate(ticket.CandidateId), data));
    });

    public Task StageChanged(Guid ticketId, Guid? fromStageId, Guid toStageId) => Safe(nameof(StageChanged), async () =>
    {
        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.Id == toStageId || x.Id == fromStageId)
            .ToListAsync();
        var to = stages.FirstOrDefault(x => x.Id == toStageId);
        if (to == null)
            return;

        // An internal-only move (the candidate-facing label stays the same) is silent.
        var from = fromStageId == null ? null : stages.FirstOrDefault(x => x.Id == fromStageId);
        if (from != null && CandidateFacingStatusBuilder.ResolveStageLabel(from) == CandidateFacingStatusBuilder.ResolveStageLabel(to))
            return;

        var partyId = await CandidatePartyOfTicket(ticketId);
        if (partyId == null)
            return;

        await publisher.Publish([partyId.Value], NotificationTypeConstants.StatusChanged,
            new NotificationPayload("Application update", "There is an update on your application.", NotificationRoutes.CandidateApplication(ticketId),
                Ids(("ticketId", ticketId))));
    });

    public Task FeedbackDue(Guid interviewerUserId, Guid ticketId, Guid interviewPanelId, bool isFinalReminder) => Safe(nameof(FeedbackDue), async () =>
    {
        await publisher.Publish(
            await StaffParties([interviewerUserId]),
            NotificationTypeConstants.ScorecardDue,
            new NotificationPayload(
                isFinalReminder ? "Final reminder: feedback due" : "Interview feedback due",
                "Please submit your interview scorecard.",
                NotificationRoutes.RecruiterScorecard(interviewPanelId),
                Ids(("ticketId", ticketId), ("interviewPanelId", interviewPanelId))));
    });

    public Task StalledCandidates(Guid recruiterUserId, int ticketCount) => Safe(nameof(StalledCandidates), async () =>
    {
        await publisher.Publish(
            await StaffParties([recruiterUserId]),
            NotificationTypeConstants.StageStalled,
            new NotificationPayload("Candidates need attention", $"{ticketCount} {(ticketCount == 1 ? "candidate is" : "candidates are")} past the target time in their stage.",
                NotificationRoutes.RecruiterToday));
    });

    public Task CredentialReviewed(Guid credentialId) => Safe(nameof(CredentialReviewed), async () =>
    {
        var credential = await TenantContext.CandidateCredential.AsNoTracking().Include(x => x.CredentialType).FirstOrDefaultAsync(x => x.Id == credentialId);
        if (credential == null || credential.Status == CandidateCredentialStatusConstants.Submitted)
            return;

        var typeName = credential.CredentialType?.Name ?? "document";
        var rejected = credential.Status == CandidateCredentialStatusConstants.Rejected;
        var (title, body) = rejected
            ? ("Document needs your attention", $"Your {typeName} was not accepted: {credential.RejectionReason?.TrimEnd('.', ' ')}. Please upload it again.")
            : ("Document verified", $"Your {typeName} was verified.");
        var data = Ids(("credentialId", credential.Id));
        data["status"] = credential.Status.ToString();
        await publisher.Publish([credential.PartyId], NotificationTypeConstants.DocumentReviewed,
            new NotificationPayload(title, body, NotificationRoutes.CandidateCredential(credential.Id), data));
    });

    public Task CredentialExpiring(Guid credentialId, int daysLeft) => Safe(nameof(CredentialExpiring), async () =>
    {
        var credential = await TenantContext.CandidateCredential.AsNoTracking().Include(x => x.CredentialType).FirstOrDefaultAsync(x => x.Id == credentialId);
        if (credential == null)
            return;

        var typeName = credential.CredentialType?.Name ?? "document";
        var (title, body) = daysLeft switch
        {
            < 0 => ("Document expired", $"Your {typeName} has expired. Upload the renewed one."),
            0 => ("Document expires today", $"Your {typeName} expires today. Upload the renewed one."),
            1 => ("Document expires tomorrow", $"Your {typeName} expires tomorrow. Upload the renewed one."),
            _ => ("Document expiring soon", $"Your {typeName} expires in {daysLeft} days. Upload the renewed one."),
        };
        var data = Ids(("credentialId", credential.Id));
        data["daysLeft"] = daysLeft.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await publisher.Publish([credential.PartyId], NotificationTypeConstants.DocumentExpiring,
            new NotificationPayload(title, body, NotificationRoutes.CandidateCredential(credential.Id), data));
    });

    public Task CredentialsExpiringDigest(Guid recruiterUserId, int credentialCount) => Safe(nameof(CredentialsExpiringDigest), async () =>
    {
        if (credentialCount <= 0)
            return;

        await publisher.Publish(
            await StaffParties([recruiterUserId]),
            NotificationTypeConstants.CredentialsExpiring,
            new NotificationPayload("Credentials expiring", $"{credentialCount} candidate {(credentialCount == 1 ? "document is" : "documents are")} expiring or expired.",
                NotificationRoutes.RecruiterToday));
    });

    public Task AvailabilityStale(Guid availabilityId) => Safe(nameof(AvailabilityStale), async () =>
    {
        var partyId = await TenantContext.CandidateAvailability.AsNoTracking().Where(x => x.Id == availabilityId).Select(x => (Guid?)x.PartyId).FirstOrDefaultAsync();
        if (partyId == null)
            return;

        await publisher.Publish([partyId.Value], NotificationTypeConstants.AvailabilityCheck,
            new NotificationPayload("Is your availability still right?", "Confirm your dates and preferences so recruiters can match you with the right jobs.", NotificationRoutes.CandidateAvailability));
    });

    public Task JobMatchesDigest(Guid partyId, int newMatches) => Safe(nameof(JobMatchesDigest), async () =>
    {
        if (newMatches <= 0)
            return;

        var body = newMatches == 1 ? "1 new assignment matches your availability." : $"{newMatches} new assignments match your availability.";
        await publisher.Publish([partyId], NotificationTypeConstants.JobMatches, new NotificationPayload("New jobs that match you", body, NotificationRoutes.CandidateJobMatches));
    });

    public Task ReferralUpdated(Guid referralId) => Safe(nameof(ReferralUpdated), async () =>
    {
        var referral = await TenantContext.Referral.AsNoTracking().FirstOrDefaultAsync(x => x.Id == referralId);
        if (referral == null)
            return;

        var (title, body) = referral.Status switch
        {
            ReferralStatusConstants.Applied => ("Your referral applied", "Someone you referred has applied. We will keep you posted."),
            ReferralStatusConstants.Hired => ("Your referral was hired", "Someone you referred has been hired. Thank you for the introduction."),
            _ => ((string?)null, (string?)null),
        };
        if (title == null || body == null)
            return;

        var data = Ids(("referralId", referral.Id));
        data["status"] = referral.Status.ToString();
        await publisher.Publish([referral.ReferrerPartyId], NotificationTypeConstants.ReferralUpdate, new NotificationPayload(title, body, NotificationRoutes.CandidateReferrals, data));
    });

    // ---------- recipients ----------

    /// <summary>The job's recruiter, its Recruiter actors and the ticket's assignee.</summary>
    private async Task<List<Guid>> JobOwnerUserIds(TenantEntity.Job job, Guid? assignedToUserId)
    {
        var ids = (await TenantContext.JobRoleActor.AsNoTracking()
                .Where(x => x.JobId == job.Id && x.JobRole == JobRoleConstants.Recruiter)
                .Select(x => x.UserId)
                .ToListAsync())
            .ToList();
        if (job.RecruiterUserId != null)
            ids.Add(job.RecruiterUserId.Value);
        if (assignedToUserId != null)
            ids.Add(assignedToUserId.Value);
        return ids.Where(x => x != Guid.Empty).Distinct().ToList();
    }

    /// <summary>Keeps the active accounts, and for a confidential job only those who may see it.</summary>
    private async Task<List<Guid>> ActiveAndAllowed(List<Guid> userIds, TenantEntity.Job job)
    {
        if (userIds.Count == 0)
            return userIds;

        var active = (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => x.IsActive && userIds.Contains(x.UserId))
                .Select(x => x.UserId)
                .ToListAsync())
            .ToHashSet();

        var result = new List<Guid>();
        foreach (var userId in userIds.Where(active.Contains).Distinct().Take(MaxRecipients))
        {
            if (job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(userId, job.Id))
                continue;
            result.Add(userId);
        }

        return result;
    }

    private async Task<List<Guid>> StaffParties(IEnumerable<Guid> userIds)
    {
        var parties = new List<Guid>();
        foreach (var userId in userIds.Distinct())
            parties.Add(await MobileSessionEngine.GetOrCreateStaffPartyId(TenantContext, userId));
        return parties;
    }

    /// <summary>The party of the ticket's candidate, or null when the candidate has no email on file.</summary>
    private async Task<Guid?> CandidatePartyOfTicket(Guid ticketId)
    {
        var email = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => x.Candidate!.Email)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(email))
            return null;

        return await MobileSessionEngine.GetOrCreateCandidatePartyId(TenantContext, email.Trim().ToLowerInvariant());
    }

    private static Dictionary<string, string?> Ids(params (string Key, Guid? Value)[] values)
        => values.Where(x => x.Value != null).ToDictionary(x => x.Key, x => (string?)x.Value!.Value.ToString());

    private async Task Safe(string name, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Notification event {Event} failed; the originating operation is unaffected.", name);
        }
    }
}
