using System.Globalization;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// M4/M5 notification inboxes (recruiters' and candidates'), for the last <see cref="WindowDays"/> days. The seeded history itself
/// wrote no notification rows (the stories' services are built without a notifier), so this replays, hour by hour on the timeline, the
/// triggers the live services fire after each save, against the REAL rows the stories created:
/// <list type="bullet">
/// <item>every hour a step looks at what happened in the hour before (tickets created, messages sent, slot offers created, offers
/// submitted/extended/accepted/declined, panels created from a picked slot, stage moves) and raises the real
/// <c>NotificationEvents</c> method for it (NewApplicant, CandidateMessage/NewMessage, InterviewInvite, ApprovalNeeded, OfferReceived,
/// CandidateActionDone, StatusChanged), which resolves the recipients and the generic copy exactly as production does. Only some
/// events get a notification (hash-derived dice and a cap per type), the way a busy inbox is a sample of everything that happened;
/// messages are all replayed so a thread's unread state matches its notification;</item>
/// <item>an interview that falls in the window gets, scheduled at its own start minus 30 minutes, 1 hour or 24 hours, the InterviewSoon
/// (to the panel) and InterviewReminder (to the candidate) rows the scheduler would have written, with the scheduler's own data keys,
/// and 25 hours after it a ScorecardDue (<c>FeedbackDue</c>) for each interviewer who has not submitted;</item>
/// <item><see cref="ScheduleDigests"/> adds the digest-style items no row of history triggers: the stalled-candidates digest and the
/// expiring-credentials digest for recruiters, job matches, availability checks and document reviewed/expiring for candidates
/// (ReferralUpdate comes from the referral flows themselves, see <c>EngagementStory.Referrals.cs</c>).</item>
/// </list>
/// Every publishing step ends in <see cref="Settle"/> (push outbox Skipped, reads scheduled).
/// </summary>
public static partial class EngagementStory
{
    private sealed class ReplayState
    {
        public int NewApplicants { get; set; }
        public int StageChanges { get; set; }
        public int SoonPanels { get; set; }
        public int HourReminders { get; set; }
        public int DayReminders { get; set; }
        public int FeedbackDue { get; set; }
        public required int MaxNewApplicants { get; init; }
        public required int MaxStageChanges { get; init; }
        public required int MaxSoonPanels { get; init; }
        public required int MaxReminders { get; init; }
        public required int MaxFeedbackDue { get; init; }
    }

    private static void ScheduleReplay(SeedContext ctx, EngagementServices svc)
    {
        var big = ctx.Profile.Jobs.Count >= 10;
        var state = new ReplayState
        {
            MaxNewApplicants = big ? 16 : 8,
            MaxStageChanges = big ? 14 : 6,
            MaxSoonPanels = big ? 10 : 5,
            MaxReminders = big ? 8 : 4,
            MaxFeedbackDue = big ? 8 : 4,
        };

        var first = TruncateToHour(Ago(ctx, WindowDays)).AddHours(1);
        var last = TruncateToHour(ctx.Latest.AddMinutes(-30));
        for (var h = first; h <= last; h = h.AddHours(1))
        {
            var hour = h;
            ctx.Timeline.At(hour, $"Notification replay {hour:MM-dd HH}:00", () => ReplayHour(ctx, svc, state, hour));
        }
    }

    /// <summary>One probe: raises the notifications for what happened in (hour - 1h, hour]. Runs after every other step of the same
    /// instant (it is scheduled last), so everything of that hour exists.</summary>
    private static async Task ReplayHour(SeedContext ctx, EngagementServices svc, ReplayState state, DateTime hour)
    {
        var db = ctx.TenantContext;
        var from = hour.AddHours(-1);
        ActAsPublic(ctx);

        // ---- NewApplicant: a ticket was created ----
        var created = await db.Ticket.AsNoTracking()
            .Where(x => !x.IsDeleted && x.CreatedTimestamp > from && x.CreatedTimestamp <= hour && !x.Job!.IsConfidential)
            .OrderBy(x => x.CreatedTimestamp)
            .Select(x => new { x.Id, x.CreatedTimestamp })
            .ToListAsync();
        foreach (var ticket in created)
        {
            if (state.NewApplicants >= state.MaxNewApplicants || Unit(svc.Seed, 1, ticket.CreatedTimestamp.Ticks) >= 0.55) continue;
            state.NewApplicants++;
            await svc.Events.TicketCreated(ticket.Id);
        }

        // ---- CandidateMessage / NewMessage: every message sent ----
        var messages = await db.Message.AsNoTracking()
            .Where(x => !x.IsDeleted && x.SentTimestamp > from && x.SentTimestamp <= hour)
            .OrderBy(x => x.SentTimestamp)
            .Select(x => new { x.ConversationId, x.SenderPartyId })
            .ToListAsync();
        foreach (var message in messages)
            await svc.Events.MessagePosted(message.ConversationId, message.SenderPartyId);

        // ---- InterviewInvite: a slot offer was created ----
        var slotOffers = await db.InterviewSlotOffer.AsNoTracking()
            .Where(x => x.CreatedTimestamp > from && x.CreatedTimestamp <= hour)
            .OrderBy(x => x.CreatedTimestamp)
            .Select(x => x.Id)
            .ToListAsync();
        foreach (var slotOfferId in slotOffers)
            await svc.Events.SlotOfferCreated(slotOfferId);

        // ---- CandidateActionDone: a slot was picked (the panel is created from the offer), an offer accepted or declined ----
        var picked = await db.InterviewPanel.AsNoTracking()
            .Where(x => x.InterviewSlotOfferId != null && x.CreatedTimestamp > from && x.CreatedTimestamp <= hour)
            .OrderBy(x => x.CreatedTimestamp)
            .Select(x => x.TicketId)
            .ToListAsync();
        foreach (var ticketId in picked)
            await svc.Events.CandidateActed(ticketId, CandidateActionKind.SlotSelected);

        var accepted = await db.Offer.AsNoTracking()
            .Where(x => x.SignedAt > from && x.SignedAt <= hour)
            .OrderBy(x => x.SignedAt)
            .Select(x => x.TicketId)
            .ToListAsync();
        foreach (var ticketId in accepted)
            await svc.Events.CandidateActed(ticketId, CandidateActionKind.OfferAccepted);

        var declined = await db.Offer.AsNoTracking()
            .Where(x => x.DeclinedAt > from && x.DeclinedAt <= hour)
            .OrderBy(x => x.DeclinedAt)
            .Select(x => x.TicketId)
            .ToListAsync();
        foreach (var ticketId in declined)
            await svc.Events.CandidateActed(ticketId, CandidateActionKind.OfferDeclined);

        // ---- ApprovalNeeded / OfferReceived ----
        var submitted = await db.Offer.AsNoTracking()
            .Where(x => x.Status == OfferStatusConstants.PendingApproval && x.SubmittedForApprovalAt > from && x.SubmittedForApprovalAt <= hour)
            .OrderBy(x => x.SubmittedForApprovalAt)
            .Select(x => x.Id)
            .ToListAsync();
        foreach (var offerId in submitted)
            await svc.Events.OfferNeedsApproval(offerId);

        var extended = await db.Offer.AsNoTracking()
            .Where(x => x.ExtendedAt > from && x.ExtendedAt <= hour)
            .OrderBy(x => x.ExtendedAt)
            .Select(x => x.Id)
            .ToListAsync();
        foreach (var offerId in extended)
            await svc.Events.OfferExtended(offerId);

        // ---- StatusChanged: the candidate's application moved on ----
        var moves = await db.TicketStageTransition.AsNoTracking()
            .Where(x => x.FromStageId != null && x.OccurredAt > from && x.OccurredAt <= hour)
            .OrderBy(x => x.OccurredAt)
            .Select(x => new { x.TicketId, x.FromStageId, x.ToStageId, x.OccurredAt })
            .ToListAsync();
        foreach (var move in moves)
        {
            if (state.StageChanges >= state.MaxStageChanges || Unit(svc.Seed, 2, move.OccurredAt.Ticks) >= 0.4) continue;
            state.StageChanges++;
            await svc.Events.StageChanged(move.TicketId, move.FromStageId, move.ToStageId);
        }

        // ---- Interview reminders, scheduled at the moment the scheduler would write them ----
        var ahead = await db.InterviewPanel.AsNoTracking()
            .Where(x => x.Status == InterviewPanelStatusConstants.Scheduled && x.ScheduledStart >= hour.AddMinutes(30) && x.ScheduledStart < hour.AddMinutes(120))
            .OrderBy(x => x.ScheduledStart)
            .Select(x => new { x.Id, x.ScheduledStart })
            .ToListAsync();
        foreach (var panel in ahead)
        {
            var start = panel.ScheduledStart;
            if (start > ctx.Latest.AddMinutes(-15)) continue; // has not happened yet: the live scheduler handles upcoming interviews
            var panelId = panel.Id;
            if (start < hour.AddMinutes(90) && state.SoonPanels < state.MaxSoonPanels && Unit(svc.Seed, 3, start.Ticks) < 0.6)
            {
                state.SoonPanels++;
                ctx.Timeline.At(start.AddMinutes(-30), "Interview starting soon", () => PublishInterviewSoon(ctx, svc, panelId));
            }
            if (start >= hour.AddMinutes(60) && state.HourReminders < state.MaxReminders && Unit(svc.Seed, 4, start.Ticks) < 0.6)
            {
                state.HourReminders++;
                ctx.Timeline.At(start.AddMinutes(-60), "Interview reminder (1h)", () => PublishInterviewReminder(ctx, svc, panelId, "1h"));
            }
        }

        var tomorrow = await db.InterviewPanel.AsNoTracking()
            .Where(x => x.Status == InterviewPanelStatusConstants.Scheduled && x.ScheduledStart >= hour.AddHours(24) && x.ScheduledStart < hour.AddHours(25))
            .OrderBy(x => x.ScheduledStart)
            .Select(x => new { x.Id, x.ScheduledStart, x.CreatedTimestamp })
            .ToListAsync();
        foreach (var panel in tomorrow)
        {
            // Like the scheduler: an interview booked less than 24 hours ahead gets no 24-hour reminder.
            if (panel.ScheduledStart > ctx.Latest.AddMinutes(-15) || panel.CreatedTimestamp > panel.ScheduledStart.AddHours(-24)) continue;
            if (state.DayReminders >= state.MaxReminders || Unit(svc.Seed, 5, panel.ScheduledStart.Ticks) >= 0.6) continue;
            state.DayReminders++;
            var panelId = panel.Id;
            ctx.Timeline.At(panel.ScheduledStart.AddHours(-24), "Interview reminder (24h)", () => PublishInterviewReminder(ctx, svc, panelId, "24h"));
        }

        // ---- ScorecardDue: 25 hours after the interview, to each interviewer who has not submitted ----
        var overdue = await db.InterviewPanel.AsNoTracking()
            .Where(x => x.Status == InterviewPanelStatusConstants.Scheduled && x.ScheduledStart >= hour.AddHours(-26) && x.ScheduledStart < hour.AddHours(-25))
            .OrderBy(x => x.ScheduledStart)
            .Select(x => new { x.Id, x.TicketId })
            .ToListAsync();
        foreach (var panel in overdue)
        {
            if (state.FeedbackDue >= state.MaxFeedbackDue) break;
            var submittedBy = await db.ScorecardSubmission.AsNoTracking()
                .Where(x => x.InterviewKit!.InterviewPanelId == panel.Id && x.Status == ScorecardSubmissionStatusConstants.Submitted)
                .Select(x => x.InterviewerUserId)
                .ToListAsync();
            var interviewers = await db.InterviewPanelParticipant.AsNoTracking()
                .Where(x => x.InterviewPanelId == panel.Id)
                .Select(x => x.UserId)
                .Distinct()
                .ToListAsync();
            foreach (var userId in interviewers.Where(x => !submittedBy.Contains(x)).OrderBy(x => x))
            {
                state.FeedbackDue++;
                await svc.Events.FeedbackDue(userId, panel.TicketId, panel.Id, false);
            }
        }

        await Settle(ctx, svc);
    }

    /// <summary>InterviewSoon, the way <c>ScheduledPushService</c> writes it: to every active staff user on the panel, with its data keys.</summary>
    private static async Task PublishInterviewSoon(SeedContext ctx, EngagementServices svc, Guid panelId)
    {
        var db = ctx.TenantContext;
        var panel = await db.InterviewPanel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == panelId && x.Status == InterviewPanelStatusConstants.Scheduled);
        if (panel == null) return;
        var ticket = await db.Ticket.AsNoTracking().Where(x => x.Id == panel.TicketId).Select(x => new { x.Id, x.CandidateId }).FirstOrDefaultAsync();
        if (ticket == null) return;

        var userIds = await db.InterviewPanelParticipant.AsNoTracking().Where(x => x.InterviewPanelId == panelId).Select(x => x.UserId).Distinct().ToListAsync();
        var active = (await db.UserAccount.AsNoTracking().Where(x => x.IsActive && userIds.Contains(x.UserId)).Select(x => x.UserId).ToListAsync()).ToHashSet();
        var parties = new List<Guid>();
        foreach (var userId in userIds.Where(active.Contains).OrderBy(x => x))
            parties.Add(await EnsureStaffParty(ctx, userId));
        if (parties.Count == 0) return;

        await svc.Publisher.Publish(parties, NotificationTypeConstants.InterviewSoon,
            new NotificationPayload("Interview starting soon", "An interview you are on starts in about 30 minutes.", NotificationRoutes.RecruiterInterviews,
                new Dictionary<string, string?>
                {
                    ["interviewPanelId"] = panel.Id.ToString(),
                    ["scheduledStart"] = panel.ScheduledStart.ToString("O", CultureInfo.InvariantCulture),
                    ["ticketId"] = ticket.Id.ToString(),
                    ["candidateId"] = ticket.CandidateId.ToString(),
                }));
        await Settle(ctx, svc);
    }

    /// <summary>InterviewReminder (1h or 24h before), to the candidate, the way <c>ScheduledPushService</c> writes it.</summary>
    private static async Task PublishInterviewReminder(SeedContext ctx, EngagementServices svc, Guid panelId, string reminder)
    {
        var db = ctx.TenantContext;
        var panel = await db.InterviewPanel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == panelId && x.Status == InterviewPanelStatusConstants.Scheduled);
        if (panel == null) return;
        var email = await db.Ticket.AsNoTracking().Where(x => x.Id == panel.TicketId).Select(x => x.Candidate!.Email).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(email)) return;

        var partyId = await EnsureCandidateParty(ctx, email);
        var (title, body) = reminder == "1h"
            ? ("Interview in 1 hour", "Your interview starts in about an hour. Open the app for the details.")
            : ("Interview tomorrow", "You have an interview coming up in about 24 hours. Open the app for the details.");
        await svc.Publisher.Publish([partyId], NotificationTypeConstants.InterviewReminder,
            new NotificationPayload(title, body, NotificationRoutes.CandidateApplication(panel.TicketId),
                new Dictionary<string, string?>
                {
                    ["interviewPanelId"] = panel.Id.ToString(),
                    ["scheduledStart"] = panel.ScheduledStart.ToString("O", CultureInfo.InvariantCulture),
                    ["ticketId"] = panel.TicketId.ToString(),
                    ["reminder"] = reminder,
                }));
        await Settle(ctx, svc);
    }

    // ------------------------------------------------------------------ digests

    private static readonly string[] HealthcareDocuments =
        ["state license", "BLS certification", "TB test result", "malpractice insurance certificate", "immunization record"];

    private static readonly string[] GeneralDocuments =
        ["identity document", "work authorization document", "professional certificate"];

    /// <summary>The digest-style items: per recruiter a stalled-candidates digest (counted from the live tickets) and an expiring-credentials
    /// digest (more of them for a healthcare tenant, where credentials are the daily work), and for a few candidates each of job
    /// matches, an availability check, a document reviewed (verified, or rejected with the reason a recruiter would give) and a document
    /// expiring. Candidate-side items use the real <c>NotificationEvents.JobMatchesDigest</c> or the real publisher with the events'
    /// own copy; the credential ones point at the candidate's document list because the demo wallet holds no credential rows to link.</summary>
    private static void ScheduleDigests(SeedContext ctx, IReadOnlyList<ApplicationStory> stories, Rng rng, EngagementServices svc)
    {
        var big = ctx.Profile.Jobs.Count >= 10;
        var recruiters = ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter).Select(x => x.Key).ToList();

        foreach (var key in recruiters)
        {
            var recruiterKey = key;
            foreach (var days in new[] { 8.0, 5.0, 2.0 })
            {
                var at = StaffedBefore(ctx, rng, Ago(ctx, days));
                ctx.Timeline.At(at, $"Stalled-candidates digest for {recruiterKey}", async () =>
                {
                    ActAsPublic(ctx);
                    var userId = ctx.Users[recruiterKey];
                    var cutoff = ctx.Clock.Now.AddDays(-5);
                    var stalled = await ctx.TenantContext.Ticket.AsNoTracking().CountAsync(x => !x.IsDeleted && x.AssignedToUserId == userId
                        && x.CurrentStage!.Kind == StageKindConstants.Active && x.CurrentStageEnteredAt < cutoff);
                    if (stalled == 0) return;
                    await svc.Events.StalledCandidates(userId, stalled);
                    await Settle(ctx, svc);
                });
            }

            double[] credentialDays = ctx.Profile.IsHealthcare ? [6.0, 1.0] : key == recruiters[0] ? [4.0] : [];
            foreach (var days in credentialDays)
            {
                var at = StaffedBefore(ctx, rng, Ago(ctx, days));
                var count = rng.Next(2, 7);
                ctx.Timeline.At(at, $"Expiring-credentials digest for {recruiterKey}", async () =>
                {
                    ActAsPublic(ctx);
                    await svc.Events.CredentialsExpiringDigest(ctx.Users[recruiterKey], count);
                    await Settle(ctx, svc);
                });
            }
        }

        var people = stories
            .Where(x => x.Outcome.IsActive() && !x.Job.Definition.IsConfidential && !string.IsNullOrWhiteSpace(x.Person.Email))
            .Select(x => x.Person)
            .DistinctBy(x => x.Email)
            .ToList();
        if (people.Count < 4) return;

        var perType = big ? 3 : 2;
        var documents = ctx.Profile.IsHealthcare ? HealthcareDocuments : GeneralDocuments;

        foreach (var person in rng.Sample(people, perType))
        {
            var email = person.Email;
            var matches = rng.Next(2, 6);
            ctx.Timeline.At(Staffed(ctx, rng, Between(rng, Ago(ctx, 9), Ago(ctx, 0.5))), $"Job matches digest for {person.FullName}", async () =>
            {
                ActAsPublic(ctx);
                await svc.Events.JobMatchesDigest(await EnsureCandidateParty(ctx, email), matches);
                await Settle(ctx, svc);
            });
        }

        foreach (var person in rng.Sample(people, perType))
        {
            var email = person.Email;
            ctx.Timeline.At(Staffed(ctx, rng, Between(rng, Ago(ctx, 9), Ago(ctx, 0.5))), $"Availability check for {person.FullName}", async () =>
            {
                ActAsPublic(ctx);
                await svc.Publisher.Publish([await EnsureCandidateParty(ctx, email)], NotificationTypeConstants.AvailabilityCheck,
                    new NotificationPayload("Is your availability still right?", "Confirm your dates and preferences so recruiters can match you with the right jobs.",
                        NotificationRoutes.CandidateAvailability));
                await Settle(ctx, svc);
            });
        }

        var reviewed = 0;
        foreach (var person in rng.Sample(people, perType))
        {
            var email = person.Email;
            var documentName = rng.Pick(documents);
            var rejected = reviewed++ % 3 == 2;
            var title = rejected ? "Document needs your attention" : "Document verified";
            var body = rejected
                ? $"Your {documentName} was not accepted: the image is too blurry to read. Please upload it again."
                : $"Your {documentName} was verified.";
            ctx.Timeline.At(Staffed(ctx, rng, Between(rng, Ago(ctx, 9), Ago(ctx, 0.5))), $"Document reviewed for {person.FullName}", async () =>
            {
                ActAsPublic(ctx);
                await svc.Publisher.Publish([await EnsureCandidateParty(ctx, email)], NotificationTypeConstants.DocumentReviewed,
                    new NotificationPayload(title, body, NotificationRoutes.CandidateCredentials,
                        new Dictionary<string, string?> { ["status"] = rejected ? "Rejected" : "Verified" }));
                await Settle(ctx, svc);
            });
        }

        foreach (var person in rng.Sample(people, perType))
        {
            var email = person.Email;
            var documentName = rng.Pick(documents);
            var daysLeft = rng.Pick(new[] { 30, 14, 7, 1 });
            var (title, body) = daysLeft switch
            {
                1 => ("Document expires tomorrow", $"Your {documentName} expires tomorrow. Upload the renewed one."),
                _ => ("Document expiring soon", $"Your {documentName} expires in {daysLeft} days. Upload the renewed one."),
            };
            ctx.Timeline.At(Staffed(ctx, rng, Between(rng, Ago(ctx, 9), Ago(ctx, 0.5))), $"Document expiring for {person.FullName}", async () =>
            {
                ActAsPublic(ctx);
                await svc.Publisher.Publish([await EnsureCandidateParty(ctx, email)], NotificationTypeConstants.DocumentExpiring,
                    new NotificationPayload(title, body, NotificationRoutes.CandidateCredentials,
                        new Dictionary<string, string?> { ["daysLeft"] = daysLeft.ToString(CultureInfo.InvariantCulture) }));
                await Settle(ctx, svc);
            });
        }
    }
}
