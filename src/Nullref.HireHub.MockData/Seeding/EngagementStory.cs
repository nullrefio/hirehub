using Nullref.Common.AwsFakes;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.HireHub.Services.Core.Features.Referral.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// The recruiter-mobile and candidate-engagement data of MOBILE-PROGRESS.md chunks M4-M5 (notifications), M7/M8 (call and text log),
/// M15/M18 (event CV capture), M16 (voice notes) and M17 (referrals), so the Today screen, the notification inbox, the candidate card
/// and the referral list all have content. Like <see cref="MessageStory"/> it is registered on the timeline BEFORE the history runs,
/// because everything here is backdated and the audit hash chain needs time-ordered writes; every entity (ticket, candidate, offer,
/// panel, conversation) is looked up only when its step runs. The pieces live in partial files: <c>.Referrals</c>, <c>.Notes</c>,
/// <c>.Capture</c>, <c>.Notifications</c>.
///
/// Everything goes through the real feature services as the actor the real endpoint needs (staff via <c>ctx.As</c>, a candidate via
/// <c>ctx.AsCandidate</c>, the public via <c>ctx.AsAnonymous</c>). The two things no service offers are done the way the services
/// themselves do them and are called out where they happen: a lazily created <c>Party</c> (the mobile session engine that creates it is
/// internal) and the push-outbox state of the notification rows (see <see cref="Settle"/>).
///
/// Uses its own RNGs (one per slice) and hash-derived dice for run-time decisions, so it never shifts the shared draw order.
/// </summary>
public static partial class EngagementStory
{
    /// <summary>How far back the notification inbox reaches.</summary>
    private const int WindowDays = 10;

    /// <summary>The call for the lead: after <c>MessageStory.Schedule</c> and before <c>timeline.Run</c>.</summary>
    public static void Schedule(SeedContext ctx, IReadOnlyList<ApplicationStory> stories)
    {
        var svc = EngagementServices.Create(ctx);
        ScheduleNotificationPreferences(ctx, stories, NewRng(ctx, 0xE46Au), svc);
        ScheduleReferrals(ctx, stories, NewRng(ctx, 0xE4F1u), svc);
        ScheduleCaptures(ctx, stories, NewRng(ctx, 0xE4C2u), svc);
        ScheduleNotes(ctx, stories, NewRng(ctx, 0xE470u), svc);
        ScheduleReplay(ctx, svc);
        ScheduleDigests(ctx, stories, NewRng(ctx, 0xE4D9u), svc);
    }

    // ------------------------------------------------------------------ services

    /// <summary>The services this slice composes on top of <see cref="SeedContext"/>, built exactly like Services.Core's DI does:
    /// the notification publisher and events (never constructed for the stories' own services, so the seeded history itself wrote no
    /// notification rows), referral tracking and the candidate referral service, the recruiter candidate/capture services of the
    /// mobile API, and a career-site apply service that DOES know about referrals and notifications.</summary>
    private sealed class EngagementServices
    {
        public required uint Seed { get; init; }
        public required NotificationPublisher Publisher { get; init; }
        public required NotificationEvents Events { get; init; }
        public required NotificationService Notifications { get; init; }
        public required ReferralTrackingService Tracking { get; init; }
        public required CandidateReferralService Referrals { get; init; }
        public required RecruiterCandidateService RecruiterCandidates { get; init; }
        public required RecruiterCaptureService Capture { get; init; }
        public required AnonymousApplicationService PublicApply { get; init; }
        public required IResumeStorageService ResumeStorage { get; init; }

        public static EngagementServices Create(SeedContext ctx)
        {
            var sc = ctx.ServiceConfig;
            var publisher = new NotificationPublisher(sc, ctx.AdminContext);
            var events = new NotificationEvents(sc, publisher, ctx.JobAuth);
            var tracking = new ReferralTrackingService(sc, events);
            // The same fake-S3 resume store SeedContext.Create wires into CandidateService (same folder, same bucket).
            var storage = new DocumentResumeStorageService(new DocumentStorageService(sc, new S3ServiceFake(DocumentStorageSettings.DefaultFakeFolder),
                new DocumentStorageSettings { BucketName = DocumentStorageSettings.DefaultFakeBucket }));
            var parser = new ResumeCaptureParser(ResumeDocumentParser.Default, ctx.Configuration, ctx.LoggerFactory.CreateLogger<ResumeCaptureParser>());
            var siteLinks = new IntegrationCareerSiteLinks(sc, ctx.AdminContext, ctx.Configuration);

            return new EngagementServices
            {
                Seed = ctx.Options.RandomSeed ^ 0xE46Eu ^ (uint)ctx.Profile.TenantName.Sum(c => (int)c),
                Publisher = publisher,
                Events = events,
                Notifications = new NotificationService(sc, ctx.CandidateContext),
                Tracking = tracking,
                Referrals = new CandidateReferralService(sc, ctx.CandidateContext, siteLinks),
                RecruiterCandidates = new RecruiterCandidateService(sc, ctx.JobAuth, ctx.UserAccountService, ctx.Audit, storage),
                Capture = new RecruiterCaptureService(sc, storage, parser, ctx.Candidate, ctx.Ticket),
                PublicApply = new AnonymousApplicationService(sc, ctx.Audit, ctx.Integrity,
                    new NoopIdentityVerificationService(ctx.LoggerFactory.CreateLogger<NoopIdentityVerificationService>()), ctx.Candidate, null, events, tracking),
                ResumeStorage = storage,
            };
        }
    }

    // ------------------------------------------------------------------ push outbox and read marks

    /// <summary>Called at the end of every step that published notifications. Two things, both about the rows that step just wrote
    /// (the only rows still Pending):
    /// 1. <b>Push outbox.</b> The publisher writes every row as Pending, which is what the RestApi's push dispatcher picks up. The demo
    /// parties have no device registration (and must never get a fake FCM token), so the dispatcher would only ever mark them Skipped -
    /// this writes that same Skipped state up front, so nothing is left for a worker to push or retry whatever the order in which the
    /// API and the seeded data meet. (No e-mail is queued by a notification row either: the one worker that e-mails from rows,
    /// HeldMessageEmailService, only looks at UNREAD NewMessage rows younger than 24 h, which is why such a row younger than 25 h is
    /// always marked read below.)
    /// 2. <b>Read state.</b> Older rows are mostly read, recent ones mostly unread, decided by a hash of (type, instant) so it is
    /// deterministic. A read is a later timeline step calling the real <c>NotificationService.MarkRead</c> as the recipient, so
    /// <c>ReadAt</c> is a believable few minutes to a day after the row.</summary>
    private static async Task Settle(SeedContext ctx, EngagementServices svc)
    {
        var db = ctx.TenantContext;
        var fresh = await db.Notification.Where(x => x.PushStatus == NotificationPushStatusConstants.Pending).ToListAsync();
        if (fresh.Count == 0) return;

        foreach (var row in fresh) row.PushStatus = NotificationPushStatusConstants.Skipped;
        await db.SaveChangesAsync();

        foreach (var row in fresh.OrderBy(x => x.CreatedAt).ThenBy(x => (int)x.Type).ThenBy(x => x.Title))
        {
            var created = row.CreatedAt;
            var ageDays = (ctx.Latest - created).TotalDays;
            var pRead = ageDays > 4 ? 0.9 : ageDays > 1.5 ? 0.55 : 0.2;
            var mustRead = row.Type == NotificationTypeConstants.NewMessage && created > ctx.Latest.AddHours(-25);
            if (!mustRead && Unit(svc.Seed, (uint)row.Type + 1, created.Ticks) >= pRead) continue;

            var readAt = ctx.Clamp(created.AddMinutes(8 + (int)(Unit(svc.Seed, 99, created.Ticks) * 1800)));
            // A row another slice published earlier (e.g. a credential review) may still be Pending here: the read cannot be
            // scheduled before the step that is running now, so it happens when this step runs at the earliest.
            if (ctx.Clock.IsActive && readAt < ctx.Clock.Now) readAt = ctx.Clamp(ctx.Clock.Now);
            var notificationId = row.Id;
            var partyId = row.PartyId;
            ctx.Timeline.At(readAt, "Notification read", () => MarkRead(ctx, svc, partyId, notificationId));
        }
    }

    private static async Task MarkRead(SeedContext ctx, EngagementServices svc, Guid partyId, Guid notificationId)
    {
        var party = await ctx.TenantContext.Party.AsNoTracking().FirstOrDefaultAsync(x => x.Id == partyId);
        if (party == null) return;

        if (!string.IsNullOrEmpty(party.CandidateEmail)) ctx.AsCandidate(party.CandidateEmail);
        else ActAsStaffUser(ctx, party.StaffUserId ?? Guid.Empty);
        await svc.Notifications.MarkRead(notificationId);
    }

    // ------------------------------------------------------------------ preferences

    /// <summary>Per-type choices for a few people, written (before the first notification of the window) through the real
    /// <c>NotificationService.UpdatePreferences</c> as each person: one recruiter mutes two types, one has quiet hours, a hiring manager
    /// has quiet hours on approvals and feedback, and two candidates switch a type off. The publisher honours them (push pre-Skipped).</summary>
    private static void ScheduleNotificationPreferences(SeedContext ctx, IReadOnlyList<ApplicationStory> stories, Rng rng, EngagementServices svc)
    {
        var at = StaffedBefore(ctx, rng, Ago(ctx, WindowDays + 1.5));
        var recruiters = ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter).Select(x => x.Key).ToList();
        var quietStart = new TimeOnly(21, 0);
        var quietEnd = new TimeOnly(7, 0);
        var staff = new List<(string Key, List<NotificationPreferenceModel> Items)>();

        if (recruiters.Count >= 2)
        {
            staff.Add((recruiters[1], new List<NotificationPreferenceModel>
            {
                Pref(NotificationTypeConstants.StageStalled, false, false),
                Pref(NotificationTypeConstants.CredentialsExpiring, false, false),
            }));
        }
        if (recruiters.Count >= 1)
        {
            var key = recruiters[^1];
            var items = new List<NotificationPreferenceModel>
            {
                Pref(NotificationTypeConstants.NewApplicant, true, true, quietStart, quietEnd),
                Pref(NotificationTypeConstants.CandidateMessage, true, true, quietStart, quietEnd),
            };
            // A one-recruiter agency: the same person also mutes the nightly stalled digest's push.
            if (recruiters.Count == 1) items.Add(Pref(NotificationTypeConstants.StageStalled, false, true));
            staff.Add((key, items));
        }
        var hiringManager = ctx.Profile.Users.FirstOrDefault(x => x.IsActive && x.IsHiringManager);
        if (hiringManager != null)
        {
            staff.Add((hiringManager.Key, new List<NotificationPreferenceModel>
            {
                Pref(NotificationTypeConstants.ApprovalNeeded, true, true, new TimeOnly(20, 0), new TimeOnly(8, 0)),
                Pref(NotificationTypeConstants.ScorecardDue, true, true, new TimeOnly(20, 0), new TimeOnly(8, 0)),
            }));
        }

        var n = 0;
        foreach (var (key, items) in staff)
        {
            var stepAt = at.AddMinutes(n++);
            var preferences = items;
            var staffKey = key;
            ctx.Timeline.At(stepAt, $"Notification preferences: {staffKey}", async () =>
            {
                ActAsStaff(ctx, staffKey);
                await svc.Notifications.UpdatePreferences(new UpdateNotificationPreferencesModel { Preferences = preferences });
            });
        }

        var people = stories.Where(x => x.Outcome.IsActive() && !x.Job.Definition.IsConfidential).Select(x => x.Person).DistinctBy(x => x.Email).ToList();
        if (people.Count < 2) return;
        var picks = rng.Sample(people, 2);
        var candidateChanges = new[]
        {
            (picks[0], new List<NotificationPreferenceModel> { Pref(NotificationTypeConstants.NewMessage, false, false) }),
            (picks[1], new List<NotificationPreferenceModel>
            {
                Pref(NotificationTypeConstants.JobMatches, false, true),
                Pref(NotificationTypeConstants.AvailabilityCheck, false, false),
            }),
        };
        foreach (var (person, items) in candidateChanges)
        {
            var stepAt = at.AddMinutes(n++);
            var email = person.Email;
            var preferences = items;
            ctx.Timeline.At(stepAt, $"Notification preferences: {person.FullName}", async () =>
            {
                ctx.AsCandidate(email);
                await svc.Notifications.UpdatePreferences(new UpdateNotificationPreferencesModel { Preferences = preferences });
            });
        }
    }

    private static NotificationPreferenceModel Pref(NotificationTypeConstants type, bool push, bool email, TimeOnly? quietStart = null, TimeOnly? quietEnd = null)
        => new() { Type = type, PushEnabled = push, EmailEnabled = email, QuietHoursStart = quietStart, QuietHoursEnd = quietEnd };

    // ------------------------------------------------------------------ acting and parties

    /// <summary><see cref="SeedContext.As"/> never clears the candidate-hub identity that <see cref="SeedContext.AsCandidate"/> left behind, and
    /// <c>NotificationService</c> picks the candidate over the staff user when one is set, so every staff action here clears it first.</summary>
    private static void ActAsStaff(SeedContext ctx, string key)
    {
        ClearCandidate(ctx);
        ctx.As(key);
    }

    private static void ActAsStaffUser(SeedContext ctx, Guid userId)
    {
        ClearCandidate(ctx);
        ctx.UserContext.UserId = userId;
        ctx.UserContext.IpAddress = "10.20.0.50";
    }

    private static void ActAsPublic(SeedContext ctx, string? ip = null)
    {
        ClearCandidate(ctx);
        ctx.AsAnonymous(ip);
    }

    private static void ClearCandidate(SeedContext ctx)
    {
        ctx.CandidateContext.Email = null;
        ctx.CandidateContext.TenantId = null;
    }

    /// <summary>The party of a candidate email, created when missing: the same lazy create the mobile session engine and the messaging
    /// resolver do (that engine is internal to Services.Core, so a seeding step that must address a candidate before they ever signed in
    /// writes the one-column row itself).</summary>
    private static async Task<Guid> EnsureCandidateParty(SeedContext ctx, string email)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var existing = await ctx.TenantContext.Party.AsNoTracking().Where(x => x.CandidateEmail == normalized).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
        if (existing != null) return existing.Value;

        var party = new TenantEntity.Party { CandidateEmail = normalized };
        ctx.TenantContext.Party.Add(party);
        await ctx.TenantContext.SaveChangesAsync();
        return party.Id;
    }

    private static async Task<Guid> EnsureStaffParty(SeedContext ctx, Guid userId)
    {
        var existing = await ctx.TenantContext.Party.AsNoTracking().Where(x => x.StaffUserId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
        if (existing != null) return existing.Value;

        var party = new TenantEntity.Party { StaffUserId = userId };
        ctx.TenantContext.Party.Add(party);
        await ctx.TenantContext.SaveChangesAsync();
        return party.Id;
    }

    // ------------------------------------------------------------------ small helpers

    private static Rng NewRng(SeedContext ctx, uint salt)
        => new(ctx.Options.RandomSeed ^ salt ^ (uint)ctx.Profile.TenantName.Sum(c => (int)c));

    /// <summary>A deterministic [0, 1) from a seed, a salt and a value (a run-time decision keyed by when something happened, so it does
    /// not depend on the order rows come back from the database).</summary>
    private static double Unit(uint seed, uint salt, long value)
    {
        unchecked
        {
            return new Rng(seed ^ (salt * 2654435761u) ^ (uint)value ^ (uint)(value >> 32)).NextDouble();
        }
    }

    private static DateTime Ago(SeedContext ctx, double days) => ctx.Latest.AddDays(-days);

    private static DateTime Between(Rng rng, DateTime lo, DateTime hi) => hi <= lo ? lo : lo.AddTicks((long)((hi - lo).Ticks * rng.NextDouble()));

    private static DateTime TruncateToHour(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerHour, DateTimeKind.Utc);

    /// <summary>Next weekday business-hours instant at or after <paramref name="at"/> (the staff day, 16:00-23:59 UTC), own RNG.</summary>
    private static DateTime Staffed(SeedContext ctx, Rng rng, DateTime at)
    {
        var t = at;
        if (t.Hour < 16) t = t.Date.AddHours(16).AddMinutes(rng.Next(0, 90));
        if (t.Hour >= 23 && t.Minute > 30) t = t.Date.AddDays(1).AddHours(16).AddMinutes(rng.Next(0, 90));
        while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            t = t.Date.AddDays(1).AddHours(16).AddMinutes(rng.Next(0, 120));
        return ctx.Clamp(t);
    }

    /// <summary>The latest weekday business-hours instant at or before <paramref name="at"/> (planning backwards from today, own RNG).</summary>
    private static DateTime StaffedBefore(SeedContext ctx, Rng rng, DateTime at)
    {
        var t = ctx.Clamp(at);
        if (t.Hour < 16) t = t.Date.AddDays(-1).AddHours(21).AddMinutes(rng.Next(0, 150));
        else if (t.Hour == 23 && t.Minute > 30) t = t.Date.AddHours(22).AddMinutes(rng.Next(0, 60));
        while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            t = t.Date.AddDays(-1).AddHours(19).AddMinutes(rng.Next(0, 240));
        return t > at ? at : t;
    }

    /// <summary>The tenant's earliest sensible simulated instant (setup runs in the first hours of the signup day).</summary>
    private static DateTime Earliest(SeedContext ctx) => ctx.Latest.Date.AddDays(-ctx.Profile.TenantAgeDays).AddDays(2);

    /// <summary>An invented person for this slice (own RNG), registered in the shared used-email/phone sets so nothing else collides with
    /// them. Same shape as <see cref="Person.Create"/>, which would draw from the shared RNG.</summary>
    private static Person NewPerson(SeedContext ctx, Rng rng, JobFamily family)
    {
        var first = rng.Pick(Pools.FirstNames);
        var last = rng.Pick(Pools.LastNames);
        var local = $"{first}.{last}".ToLowerInvariant().Replace(" ", "").Replace("'", "").Replace("-", "");
        string email;
        var n = 0;
        do
        {
            var suffix = n == 0 ? "" : rng.Next(2, 99).ToString();
            email = $"{local}{suffix}@{rng.Pick(ctx.Profile.CandidateEmailDomains)}";
            n++;
        } while (!ctx.UsedEmails.Add(email));

        string phone;
        do phone = $"+1 {rng.Pick(ctx.Profile.AreaCodes)}-555-01{rng.Next(0, 100):00}";
        while (!ctx.UsedPhones.Add(phone));

        var years = rng.Next(1, 15);
        var title = rng.Pick(Pools.CurrentTitles[family]);
        if (years >= 8 && family is not (JobFamily.Clinical or JobFamily.PatientServices)
            && !new[] { "Manager", "Lead", "Controller", "Associate", "Senior", "Assistant" }.Any(title.Contains))
            title = "Senior " + title;

        return new Person
        {
            FirstName = first,
            LastName = last,
            Email = email,
            Phone = phone,
            CurrentCompany = rng.Pick(Pools.CompaniesFor(ctx.Profile.IsHealthcare)),
            CurrentTitle = title,
            YearsExperience = years,
        };
    }

    /// <summary>Open, posted, non-confidential jobs that are applied for through HireHub itself (not one an integration client owns, which
    /// becomes read-only and "apply on the board" after the history).</summary>
    private static List<JobState> LinkableJobs(SeedContext ctx)
        => ctx.Jobs.Where(x => x.Definition.Lifecycle == DemoJobLifecycle.OpenPosted && !x.Definition.IsConfidential
            && x.Definition.IntegrationClientSlug == null && x.PostedAt != null).ToList();
}
