namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Duplicate / ownership protection demo (Chunk 58c, Cedar Grove only): two applications that were just added for a candidate who was already submitted to the same client, so the "Already submitted to
/// Cedar Grove Health by Mara Ellison on 22 Sep (Registered Nurse - ICU job)" warning shows in the submit dialog and the ticket drawer on day one.
///
/// 1. <b>The same candidate record.</b> A candidate submitted to a facility of a client in the last 45 days is also added (by that job's recruiter, in the first stage, not yet submitted) to another open job at
///    the same client, preferring a different facility.
/// 2. <b>The same person entered twice.</b> Another submitted candidate gets a second candidate record with the same name and email, added by a different job's recruiter, with a card on another open job
///    at the same client. The warning then says "... , under another record with the same email".
///
/// Like <see cref="BoardStory"/> the cards are created by timeline steps on the last weekday evening through the real services (<c>CandidateService.Create</c>, <c>TicketService.Create</c>), after the history that
/// wrote the submittals, and the stories are chosen deterministically (no random numbers drawn, so no other seed shifts). A tenant whose data offers no such pair simply gets no demo.
/// </summary>
public static class DuplicateStory
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(45);
    private static readonly TimeSpan MinAge = TimeSpan.FromDays(3);

    public static void Schedule(SeedContext ctx, IReadOnlyList<ApplicationStory> stories)
    {
        if (!ctx.Profile.IsHealthcare || ctx.Profile.Clients.Count == 0)
            return;

        var latest = ctx.Latest;
        string? ClientOf(string? facility) => facility == null ? null : ctx.Profile.Clients.FirstOrDefault(c => c.Facilities.Any(f => string.Equals(f.Name, facility, StringComparison.OrdinalIgnoreCase)))?.Name;

        // Candidates submitted lately to a client, still in play, on a job that is not confidential. Newest first so the sent date is recent; ties by name for a stable pick.
        var submitted = stories
            .Where(x => x.Outcome.IsActive() && !x.Job.Definition.IsConfidential && ClientOf(x.Job.Definition.Facility) != null)
            .Select(x => new { Story = x, At = x.Moves.Where(m => m.Role == StageRole.Submitted).Select(m => (DateTime?)m.At).FirstOrDefault() })
            .Where(x => x.At != null && latest - x.At.Value <= MaxAge && latest - x.At.Value >= MinAge)
            .OrderByDescending(x => x.At)
            .ThenBy(x => x.Story.Person.Email, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Story)
            .ToList();

        var openJobs = ctx.Jobs
            .Where(x => x.Definition.Lifecycle == DemoJobLifecycle.OpenPosted && !x.Definition.IsConfidential && ClientOf(x.Definition.Facility) != null)
            .ToList();

        // A target job at the same client: not the one they were sent for, not one they already applied to, a different facility first.
        JobState? TargetFor(ApplicationStory source, ISet<JobState> taken)
        {
            var client = ClientOf(source.Job.Definition.Facility);
            var candidates = openJobs
                .Where(x => x != source.Job && !taken.Contains(x) && ClientOf(x.Definition.Facility) == client
                    && !stories.Any(s => s.Job == x && ReferenceEquals(s.Person, source.Person)))
                .OrderByDescending(x => !string.Equals(x.Definition.Facility, source.Job.Definition.Facility, StringComparison.OrdinalIgnoreCase))
                .ThenBy(x => x.Definition.Title, StringComparer.Ordinal)
                .ToList();
            return candidates.FirstOrDefault();
        }

        var taken = new HashSet<JobState>();
        var sameRecord = submitted.Select(x => (Source: x, Target: TargetFor(x, taken))).FirstOrDefault(x => x.Target != null);
        if (sameRecord.Target != null) taken.Add(sameRecord.Target);
        var twice = submitted.Where(x => x != sameRecord.Source && !ReferenceEquals(x.Person, sameRecord.Source?.Person))
            .Select(x => (Source: x, Target: TargetFor(x, taken))).FirstOrDefault(x => x.Target != null);

        // A weekday evening (UTC business hours are 16:00 to 23:00) at or before "now". Computed without the shared RNG so no later seed shifts.
        var day = latest.Hour >= 19 ? latest.Date : latest.Date.AddDays(-1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            day = day.AddDays(-1);
        var at = DateTime.SpecifyKind(day.AddHours(18).AddMinutes(11), DateTimeKind.Utc);
        if (sameRecord.Target != null)
        {
            var (source, target) = (sameRecord.Source, sameRecord.Target);
            ctx.Timeline.At(at, $"{source.Person.FullName}: also added to {target.Definition.Title} (already submitted to {ClientOf(source.Job.Definition.Facility)})", async () =>
            {
                var recruiter = target.Definition.RecruiterKey;
                ctx.As(recruiter);
                var ticket = await ctx.Ticket.Create(new CreateTicketModel
                {
                    Title = source.Person.Headline,
                    CandidateId = source.Person.CandidateId,
                    JobId = target.JobId,
                    AssignedToUserId = ctx.Users[recruiter],
                });
                ctx.Stats.Tickets++;
                ctx.Logger.LogInformation("Duplicate demo: ticket {Ticket} for {Name} on {Job}, already submitted on {Earlier}.", ticket.Id, source.Person.FullName, target.Definition.Title, source.Job.Definition.Title);
            });
        }

        if (twice.Target != null)
        {
            var (source, target) = (twice.Source, twice.Target);
            ctx.Timeline.At(at.AddMinutes(20), $"{source.Person.FullName}: entered again as a second record for {target.Definition.Title}", async () =>
            {
                var recruiter = target.Definition.RecruiterKey;
                ctx.As(recruiter);
                var candidate = await ctx.Candidate.Create(new CreateCandidateModel
                {
                    FirstName = source.Person.FirstName,
                    LastName = source.Person.LastName,
                    Email = source.Person.Email,
                    Phone = source.Person.Phone,
                    Source = "Sourced",
                });
                ctx.Stats.Candidates++;
                var ticket = await ctx.Ticket.Create(new CreateTicketModel
                {
                    Title = source.Person.Headline,
                    CandidateId = candidate.Id,
                    JobId = target.JobId,
                    AssignedToUserId = ctx.Users[recruiter],
                });
                ctx.Stats.Tickets++;
                ctx.Logger.LogInformation("Duplicate demo: second record {Candidate} with the email of {Name}, ticket {Ticket} on {Job}.", candidate.Id, source.Person.FullName, ticket.Id, target.Definition.Title);
            });
        }

        if (sameRecord.Target == null && twice.Target == null)
            ctx.Logger.LogInformation("Duplicate demo: no recently submitted candidate had another open job at the same client, so none was added.");
    }
}
