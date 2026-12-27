using Nullref.HireHub.Services.Core.Features.Referral.Models;
using Nullref.HireHub.Services.Core.Features.Referral.Services;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// M17 referrals. Existing candidates (people who already have a ticket) make referral links through the real
/// <c>CandidateReferralService</c> as <c>ctx.AsCandidate(email)</c>, and the links end in every status:
/// <list type="bullet">
/// <item>Created: a link nobody has opened.</item>
/// <item>Opened: the career site reported a visit (<c>RecordOpened</c>, the anonymous endpoint's service).</item>
/// <item>Applied: a REAL career-site application, submitted through <c>AnonymousApplicationService.Submit</c> with
/// <c>SubmitApplicationModel.ReferralCode</c> set. The service itself matches the code, labels the ticket source "Referral", attaches
/// the ticket and tells the referrer (ReferralUpdate), and tells the job's recruiter (NewApplicant). The stories' own apply service
/// (<c>SeedContext.Application</c>) has no referral tracking, hence the extra instance in <see cref="EngagementServices"/>.</item>
/// <item>Hired: a link made for the whole career site whose applicant is a story that ENDS Hired (ApplicationStory is untouched):
/// right after that application is made, <c>ReferralTrackingService.Attach</c> ties the existing ticket to the referral (the same call
/// the apply path makes), and once the hire has happened <c>Reconcile</c> (the 30-minute sweep's own method) flips it to Hired and
/// tells the referrer. No offer state machine is replayed.</item>
/// <item>Expired: a link made about 100 days ago and never used; the final <c>Reconcile</c> expires it after 90 days.</item>
/// </list>
/// Anti-abuse rules hold: nobody refers themselves (the referrer is never the applicant), at most a handful of links per candidate
/// (the limit is 20 per rolling day and the links are spread over days), and the codes are the service's own random ones. A link that
/// cannot be made (the job closed, the site address unknown) is logged and its follow-up steps skip, so a referral problem never aborts
/// the seed. The codes come from a cryptographic generator, so unlike the rest of the data they are the one thing that changes on every run.
/// </summary>
public static partial class EngagementStory
{
    private sealed class LinkState
    {
        public string? Code { get; set; }
        public Guid ReferralId { get; set; }
        public Guid TicketId { get; set; }
    }

    private static void ScheduleReferrals(SeedContext ctx, IReadOnlyList<ApplicationStory> stories, Rng rng, EngagementServices svc)
    {
        var big = ctx.Profile.Jobs.Count >= 10;
        var jobs = LinkableJobs(ctx);
        // A referrer is an existing candidate with a ticket: one entry per e-mail, earliest application first.
        var people = stories
            .Where(x => !x.Job.Definition.IsConfidential && !string.IsNullOrWhiteSpace(x.Person.Email))
            .GroupBy(x => x.Person.Email, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(x => x.AppliedAt).First())
            .OrderBy(x => x.AppliedAt)
            .ToList();
        if (people.Count < 6 || jobs.Count == 0) return;

        ApplicationStory? PickReferrer(DateTime createAt, string? exclude)
        {
            var eligible = people.Where(x => x.AppliedAt < createAt.AddDays(-5)
                && !string.Equals(x.Person.Email, exclude, StringComparison.OrdinalIgnoreCase)).ToList();
            return eligible.Count == 0 ? null : rng.Pick(eligible);
        }

        JobState? PickJob(DateTime at)
        {
            var eligible = jobs.Where(x => x.PostedAt!.Value.AddDays(1) < at).ToList();
            return eligible.Count == 0 ? null : rng.Pick(eligible);
        }

        // ---- Created (never opened) ----
        for (var i = 0; i < (big ? 2 : 1); i++)
        {
            var at = Between(rng, Ago(ctx, 3.5), Ago(ctx, 1.0));
            var job = PickJob(at);
            var referrer = PickReferrer(at, null);
            if (job == null || referrer == null) continue;
            ScheduleLinkCreate(ctx, svc, referrer, job, i == 0 ? HintEmail(rng) : null, at);
        }

        // ---- Opened (a visit was reported, nobody applied yet) ----
        for (var i = 0; i < (big ? 2 : 1); i++)
        {
            var at = Between(rng, Ago(ctx, 8), Ago(ctx, 4));
            var job = PickJob(at);
            var referrer = PickReferrer(at, null);
            if (job == null || referrer == null) continue;
            var link = ScheduleLinkCreate(ctx, svc, referrer, job, i == 0 ? null : HintEmail(rng), at);
            ScheduleLinkOpened(ctx, svc, link, at.AddHours(2 + rng.Next(0, 28)));
        }

        // ---- Applied: a real career-site application through the link ----
        for (var i = 0; i < (big ? 2 : 1); i++)
        {
            var at = Between(rng, Ago(ctx, 9.5), Ago(ctx, 6));
            var job = PickJob(at);
            var referrer = PickReferrer(at, null);
            if (job == null || referrer == null) continue;
            var person = NewPerson(ctx, rng, job.Definition.Family);
            var link = ScheduleLinkCreate(ctx, svc, referrer, job, person.Email, at);
            ScheduleLinkOpened(ctx, svc, link, at.AddHours(1 + rng.Next(0, 3)));
            ScheduleReferredApplication(ctx, svc, rng, job, person, link, at.AddHours(20 + rng.Next(0, 30)), advance: i == 0);
        }

        // ---- Hired: a link for the whole career site, attached to an application that ended in a hire ----
        var hiredStories = stories
            .Where(x => x.Outcome == Outcome.Hired && x.EndAt != null && x.EndAt.Value < Ago(ctx, 3) && x.Source != "Referral"
                && !x.Job.Definition.IsConfidential && x.AppliedAt > Earliest(ctx).AddDays(10) && !string.IsNullOrWhiteSpace(x.Person.Email))
            .OrderBy(x => x.AppliedAt)
            .ToList();
        foreach (var story in rng.Sample(hiredStories, big ? 2 : 1))
        {
            var createAt = story.AppliedAt.AddHours(-(30 + rng.Next(0, 40)));
            var referrer = PickReferrer(createAt, story.Person.Email);
            if (referrer == null) continue;
            var link = ScheduleLinkCreate(ctx, svc, referrer, null, story.Person.Email, createAt);
            ScheduleLinkOpened(ctx, svc, link, createAt.AddHours(3 + rng.Next(0, 10)));
            var applicant = story;
            ctx.Timeline.At(applicant.AppliedAt.AddMinutes(3), $"Referral attached to {applicant.Person.FullName}'s application", async () =>
            {
                if (link.ReferralId == Guid.Empty || applicant.TicketId == Guid.Empty) return;
                ActAsPublic(ctx);
                await svc.Tracking.Attach(new ReferralMatch(link.ReferralId), applicant.TicketId);
                await Settle(ctx, svc);
            });
            ctx.Timeline.At(ctx.Clamp(applicant.EndAt!.Value.AddMinutes(25)), $"Referral sweep after {applicant.Person.FullName}'s hire", async () =>
            {
                ActAsPublic(ctx);
                await svc.Tracking.Reconcile(ctx.Clock.Now);
                await Settle(ctx, svc);
            });
        }

        // ---- Expired: made about 100 days ago, never used ----
        var expiredAt = Ago(ctx, 100);
        if (expiredAt > Earliest(ctx).AddDays(5))
        {
            var referrer = PickReferrer(expiredAt, null) ?? people[0];
            ScheduleLinkCreate(ctx, svc, referrer, null, HintEmail(rng), expiredAt);
        }

        // The sweep's expiry half (and anything that became Hired in the last hours), just before Finishing starts.
        ctx.Timeline.At(ctx.Latest.AddMinutes(-12), "Referral sweep (expiry)", async () =>
        {
            ActAsPublic(ctx);
            await svc.Tracking.Reconcile(ctx.Clock.Now);
            await Settle(ctx, svc);
        });
    }

    private static string HintEmail(Rng rng)
        => $"{rng.Pick(Pools.FirstNames)}.{rng.Pick(Pools.LastNames)}@example.net".ToLowerInvariant().Replace(" ", "").Replace("'", "");

    private static LinkState ScheduleLinkCreate(SeedContext ctx, EngagementServices svc, ApplicationStory referrer, JobState? job, string? hint, DateTime at)
    {
        var link = new LinkState();
        var email = referrer.Person.Email;
        var normalizedHint = hint?.Trim().ToLowerInvariant();
        ctx.Timeline.At(at, $"Referral link by {referrer.Person.FullName}", async () =>
        {
            try
            {
                ctx.AsCandidate(email);
                var created = await svc.Referrals.Create(new CreateCandidateReferralModel { JobId = job?.JobId, ReferredEmail = normalizedHint });
                link.Code = created.Code;
                link.ReferralId = created.Id;
            }
            catch (Exception ex)
            {
                ctx.TenantContext.ChangeTracker.Clear();
                ctx.Logger.LogWarning(ex, "Referral link by {Referrer} could not be made; its follow-up steps are skipped.", email);
            }
        });
        return link;
    }

    private static void ScheduleLinkOpened(SeedContext ctx, EngagementServices svc, LinkState link, DateTime at)
        => ctx.Timeline.At(at, "Referral link opened on the career site", async () =>
        {
            if (link.Code == null) return;
            ActAsPublic(ctx, "203.0.113.77");
            await svc.Tracking.RecordOpened(link.Code);
        });

    /// <summary>The colleague applies through the link: the career-site submit with the referral code, a resume, then what the job's
    /// recruiter does with a new application (headline title, assigned to them, the first one moved on to screening a day later).</summary>
    private static void ScheduleReferredApplication(SeedContext ctx, EngagementServices svc, Rng rng, JobState job, Person person, LinkState link, DateTime at, bool advance)
    {
        var def = job.Definition;
        var ip = $"203.0.113.{rng.Next(2, 250)}";
        var questions = job.QuestionFieldIds.ToList();
        var answers = new Dictionary<Guid, string?>
        {
            [ctx.CustomFields["workauth"]] = rng.Pick(Pools.WorkAuthorization),
            [ctx.CustomFields["notice"]] = rng.Pick(Pools.NoticePeriods),
            [ctx.CustomFields["why"]] = $"A former colleague who works at {ctx.Profile.CompanyName} told me about the {def.Title} role and it fits what I have been doing at {person.CurrentCompany}.",
            [ctx.CustomFields["salary"]] = ((int)(def.CompensationMin + (def.CompensationMax - def.CompensationMin) * (decimal)rng.NextDouble())).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        var pdfSeed = ctx.Options.RandomSeed ^ 0xE4A0u ^ (uint)person.Email.Sum(c => (int)c);

        ctx.Timeline.At(at, $"{person.FullName} applies to {def.Title} through a referral link", async () =>
        {
            if (link.Code == null) return;
            ActAsPublic(ctx, ip);
            var ticket = await svc.PublicApply.Submit(job.JobId, new SubmitApplicationModel
            {
                FirstName = person.FirstName,
                LastName = person.LastName,
                Email = person.Email,
                Phone = person.Phone,
                Answers = questions.ToDictionary(x => x, x => answers.GetValueOrDefault(x)),
                ReferralCode = link.Code,
                OptOutOfIntegrityChecks = false,
            });
            link.TicketId = ticket.Id;
            person.CandidateId = ticket.CandidateId;
            ctx.Stats.Candidates++;
            ctx.Stats.Tickets++;
            ctx.Stats.PublicApplications++;

            if (!string.IsNullOrWhiteSpace(ctx.Options.ResumeStoragePath))
            {
                await ctx.Candidate.UploadResume(person.CandidateId, new UploadCandidateResumeModel
                {
                    FileBytes = ResumePdf.Build(person, def, new Rng(pdfSeed)),
                    FileExtension = ".pdf",
                    FileName = $"{person.FirstName}_{person.LastName}_Resume.pdf".Replace(" ", "_"),
                });
            }

            // The public form only knows a name: give the ticket the headline and an owner, like the other career-site applications.
            var recruiter = job.RecruiterAt(at);
            ActAsStaff(ctx, recruiter);
            await ctx.Ticket.Update(ticket.Id, new UpdateTicketModel { Title = person.Headline, AssignedToUserId = ctx.Users[recruiter] });
            await Settle(ctx, svc);
        });

        if (advance && job.Pipeline.Has(StageRole.Screen))
        {
            ctx.Timeline.At(Staffed(ctx, rng, at.AddHours(22)), $"{person.FullName} (referral) -> Screen ({def.Title})", async () =>
            {
                if (link.TicketId == Guid.Empty) return;
                var recruiter = job.RecruiterAt(at);
                ActAsStaff(ctx, recruiter);
                await ctx.Ticket.MoveStage(link.TicketId, new MoveTicketStageModel { StageId = job.Pipeline[StageRole.Screen] });
                await Settle(ctx, svc);
            });
        }
    }
}
