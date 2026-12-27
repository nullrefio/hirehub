namespace Nullref.HireHub.MockData.Seeding;

/// <summary>Turns each job's outcome mix into planned <see cref="ApplicationStory"/>s, then adds the
/// cross-story touches: returning candidates, deliberately integrity-flagged applications, the
/// talent pool, abandoned career-site sessions and one blocklisted application attempt.</summary>
public static class StoryPlanner
{
    public static List<ApplicationStory> Plan(SeedContext ctx)
    {
        var rng = ctx.Rng;
        var stories = new List<ApplicationStory>();
        var referrers = ctx.Profile.Users.Where(x => x.IsActive && x.Role != DemoUserRole.Admin).Select(x => x.Key).ToList();
        // Own RNG: assignment must not shift the shared draw order (the stories' steps draw from ctx.Rng when they run).
        var assignRng = new Rng(ctx.Options.RandomSeed ^ 0xA551u);
        var assignable = ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter).Select(x => x.Key).ToList();

        for (var i = 0; i < ctx.Jobs.Count; i++)
        {
            var job = ctx.Jobs[i];
            foreach (var outcome in OutcomeAllocator.Allocate(job, i, rng))
            {
                var isPublic = job.IsPosted && rng.Chance(0.45);
                var source = isPublic ? null : rng.PickWeighted(Pools.Sources);
                var positive = outcome switch
                {
                    Outcome.RejectedInterview => false,
                    Outcome.InterviewDebriefReady => rng.Chance(0.6),
                    _ when outcome.IsOfferOutcome() || outcome == Outcome.Hired => true,
                    _ => rng.Chance(0.5),
                };
                var story = new ApplicationStory
                {
                    Job = job,
                    Outcome = outcome,
                    Person = Person.Create(ctx, job.Definition.Family),
                    IsPublic = isPublic,
                    Source = source,
                    Positive = positive,
                    ReferrerKey = source == "Referral" ? rng.Pick(referrers) : null,
                };
                story.Plan(ctx);
                story.AssigneeKey = PickAssignee(assignRng, assignable, job, story);
                stories.Add(story);
                ctx.Stats.Outcome(outcome.ToString());
            }
        }

        // A few people apply twice: turned down (or turned us down) for one job, then re-engaged for
        // another later. Their second ticket hangs off the same Candidate.
        var earlier = stories.Where(x => !x.IsPublic && x.EndAt != null && x.Source != "Referral"
            && x.Outcome is Outcome.RejectedInterview or Outcome.OfferDeclined or Outcome.Withdrew or Outcome.RejectedScreen).OrderBy(x => x.EndAt).ToList();
        var pairs = 0;
        foreach (var first in earlier)
        {
            if (pairs >= 5) break;
            var second = stories.FirstOrDefault(x => !x.IsPublic && !x.IsReturningCandidate && x.Source != "Referral" && x.Job != first.Job
                && x.AppliedAt > first.EndAt!.Value.AddDays(5) && x.Person != first.Person && !stories.Any(s => s.Person == x.Person && s != x));
            if (second == null) continue;
            second.Person = first.Person;
            second.IsReturningCandidate = true;
            pairs++;
        }

        // Two career-site applications reuse an existing candidate's phone number, which the
        // application-integrity heuristics flag (IntegrityFlagged + reason on the ticket).
        var publicStories = stories.Where(x => x.IsPublic).OrderBy(x => x.AppliedAt).ToList();
        foreach (var flagged in publicStories.Skip(publicStories.Count / 2).Where((_, i) => i % 7 == 3).Take(2))
        {
            var donor = stories.Where(x => x.AppliedAt < flagged.AppliedAt.AddDays(-2) && x.Person != flagged.Person).OrderBy(_ => rng.NextDouble()).FirstOrDefault();
            if (donor == null) continue;
            flagged.Person.Phone = donor.Person.Phone;
            flagged.ForceIntegrityFlag = true;
        }

        return stories;
    }

    /// <summary>Spreads tickets over every active recruiter on BOTH pipelines: the requisition's own
    /// recruiter keeps the biggest share (40%), the others split the rest. Applications that arrived
    /// before a recruiter handoff are sometimes the departed recruiter's (so the handoff has tickets
    /// to reassign).</summary>
    private static string? PickAssignee(Rng rng, IReadOnlyList<string> recruiters, JobState job, ApplicationStory story)
    {
        if (job.Definition.PreviousRecruiterKey is { } previous && job.HandoffAt is { } handoff && story.AppliedAt < handoff && rng.Chance(0.4))
            return previous;
        if (recruiters.Count == 0) return null;
        var others = Math.Max(1, recruiters.Count - 1);
        return rng.PickWeighted<string>(recruiters
            .Select(key => (key, string.Equals(key, job.Definition.RecruiterKey, StringComparison.OrdinalIgnoreCase) ? 40.0 : 60.0 / others))
            .ToList());
    }

    public static void ScheduleTalentPool(SeedContext ctx, DateTime tenantStart)
    {
        var rng = ctx.Rng;
        var staff = ctx.Profile.Users.Where(x => x.IsActive && x.Role != DemoUserRole.Admin).Select(x => x.Key).ToList();
        var recruiters = ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter).Select(x => x.Key).ToList();
        var skills = ctx.Profile.Jobs.SelectMany(x => x.Skills).Distinct().ToList();

        for (var i = 0; i < ctx.Profile.TalentPoolCandidates; i++)
        {
            var person = Person.Create(ctx);
            var at = ctx.Business(tenantStart.AddDays(10 + rng.NextDouble() * ((ctx.Latest - tenantStart).TotalDays - 11)));
            var skill = rng.Pick(skills);
            var referral = rng.Chance(0.45);
            var referrer = rng.Pick(staff);
            var recruiter = rng.Pick(recruiters);
            ctx.Timeline.At(at, $"Talent pool: {person.FullName}", async () =>
            {
                if (referral)
                {
                    ctx.As(referrer);
                    person.CandidateId = (await ctx.Candidate.Refer(new ReferCandidateModel
                    {
                        FirstName = person.FirstName,
                        LastName = person.LastName,
                        Email = person.Email,
                        Phone = person.Phone,
                        Note = Pools.Fill(rng.Pick(Pools.ReferralNotes), rng, skill, person.CurrentCompany),
                    })).Id;
                }
                else
                {
                    ctx.As(recruiter);
                    person.CandidateId = (await ctx.Candidate.Create(new CreateCandidateModel
                    {
                        FirstName = person.FirstName,
                        LastName = person.LastName,
                        Email = person.Email,
                        Phone = person.Phone,
                        Source = rng.Pick(new[] { "Sourced (outbound)", "LinkedIn", "Meetup / community event" }),
                    })).Id;
                    await ctx.Candidate.AddNote(person.CandidateId, new AddCandidateNoteModel
                    {
                        Body = $"Reached out about future roles - strong {skill} background at {person.CurrentCompany}. Not looking until next quarter; follow up then.",
                    });
                    ctx.Stats.Notes++;
                }
                ctx.As(recruiter);
                await ctx.Candidate.AddTag(person.CandidateId, new AddCandidateTagModel { Tag = skill });
                if (rng.Chance(0.4)) await ctx.Candidate.AddTag(person.CandidateId, new AddCandidateTagModel { Tag = rng.Pick(Pools.GeneralTags) });
                ctx.Stats.Candidates++;
            });
        }

        // One CSV import from a university career fair.
        if (ctx.Profile.TalentPoolCandidates >= 10)
        {
            var people = Enumerable.Range(0, 4).Select(_ => Person.Create(ctx)).ToList();
            var at = ctx.Business(ctx.Latest.AddDays(-rng.Next(20, 40)));
            ctx.Timeline.At(at, "Talent pool: career-fair CSV import", async () =>
            {
                ctx.As(rng.Pick(recruiters));
                var csv = "FirstName,LastName,Email,Phone,Source\n" + string.Join("\n", people.Select(p => $"{p.FirstName},{p.LastName},{p.Email},{p.Phone},University career fair"));
                using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv));
                var results = await ctx.Candidate.ImportCsv(stream);
                var failed = results.Items.Where(x => !x.Succeeded).ToList();
                if (failed.Count > 0) throw new InvalidOperationException("CSV import rows failed: " + string.Join("; ", failed.Select(x => x.Error)));
                ctx.Stats.Candidates += results.Items.Count;
            });
        }
    }

    /// <summary>Career-site visitors who opened the form and left - the Application drop-off report's
    /// denominator. Roughly half as many again as real submissions.</summary>
    public static void ScheduleAbandonedApplications(SeedContext ctx, IReadOnlyList<ApplicationStory> stories)
    {
        var rng = ctx.Rng;
        foreach (var job in ctx.Jobs.Where(x => x.PostedAt != null))
        {
            var count = (int)Math.Round(stories.Count(x => x.Job == job && x.IsPublic) * 0.6);
            for (var i = 0; i < count; i++)
            {
                var start = job.PostedAt!.Value.AddHours(2).AddDays(rng.NextDouble() * Math.Max(0.5, (job.ApplicationWindowEnd - job.PostedAt.Value).TotalDays - 1));
                start = ctx.Clamp(start);
                var session = ApplicationStory.NewGuid(rng);
                var depth = rng.Next(0, 3); // how far they got
                var ip = $"203.0.113.{rng.Next(2, 250)}";
                ctx.Timeline.At(start, $"{job.Definition.Title}: abandoned application session", async () =>
                {
                    ctx.AsAnonymous(ip);
                    var events = new List<FunnelEventModel> { new() { SessionId = session, EventType = ApplicationFunnelEventTypeConstants.Started } };
                    foreach (var fieldId in job.QuestionFieldIds.Take(depth + 1))
                    {
                        events.Add(new FunnelEventModel { SessionId = session, CustomFieldId = fieldId, EventType = ApplicationFunnelEventTypeConstants.QuestionViewed });
                        if (rng.Chance(0.5)) events.Add(new FunnelEventModel { SessionId = session, CustomFieldId = fieldId, EventType = ApplicationFunnelEventTypeConstants.QuestionAnswered });
                    }
                    await ctx.Application.RecordFunnelEvents(job.JobId, new RecordFunnelEventsAnonymousApplicationModel { Events = events });
                    ctx.Stats.AbandonedApplications++;
                });
            }
        }
    }

    /// <summary>A bot submission from a blocklisted domain + IP: rejected by the service and recorded
    /// as a Denied audit entry - what the integrity admin screen shows.</summary>
    public static void ScheduleBlockedAttempt(SeedContext ctx)
    {
        var job = ctx.Jobs.FirstOrDefault(x => x.Definition.Lifecycle == DemoJobLifecycle.OpenPosted);
        if (job == null) return;
        var at = ctx.Latest.AddDays(-3).AddHours(-5);
        ctx.Timeline.At(at, "Blocked application attempt", async () =>
        {
            ctx.AsAnonymous("198.51.100.66");
            try
            {
                await ctx.Application.Submit(job.JobId, new SubmitApplicationModel
                {
                    FirstName = "Best",
                    LastName = "Offer",
                    Email = "jobs@spam-applications.example",
                    Phone = "+1 000-555-0000",
                    Answers = job.QuestionFieldIds.ToDictionary(x => x, _ => (string?)"yes"),
                    OptOutOfIntegrityChecks = false,
                });
                throw new InvalidOperationException("Expected the blocklisted application to be rejected, but it was accepted.");
            }
            catch (ApplicationBlockedException)
            {
                // Expected - the service audits it as Denied.
            }
        });
    }
}
