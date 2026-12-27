using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// M15/M18 event CV capture: a handful of candidates a recruiter met at a conference or career fair and added from the phone. The app's
/// flow is draft (<c>capture</c>: store the scan, parse it) then <c>capture/confirm</c>; the draft only returns what the parser read, so
/// here the sample resume PDF (<see cref="ResumePdf"/>) is stored through the real resume storage to get its capture key and the
/// reviewed details go straight to <c>RecruiterCaptureService.Confirm</c> - the same data the draft would have returned. Confirm creates
/// the candidate with source "Event", attaches the scan as the resume, tags the specialty, saves the note and, for about half of them,
/// applies the candidate to an open job (ticket source "Event"). One capture per tenant is a DUPLICATE: the recruiter scans somebody who
/// is already in HireHub (same e-mail as an existing candidate), Confirm answers 409 duplicate_candidate, and - as the app does after
/// "yes, that is them" - the call is repeated with <c>ExistingCandidateId</c>, which adds the note, specialty and application to the
/// existing candidate instead of creating a second one. After a capture with a job the new ticket gets the headline title and its owner
/// (the real endpoint's ticket service also raises the NewApplicant notification; the seeder's ticket service has no notifier, so
/// <c>TicketCreated</c> is raised here).
/// </summary>
public static partial class EngagementStory
{
    private static readonly string[] GeneralEvents =
    [
        "Tech Career Fair, State University",
        "Data and AI Meetup, downtown",
        "Product Leaders Summit",
        "Women in Tech Networking Night",
        "Startup Hiring Expo",
        "Open Source Community Day",
    ];

    private static readonly string[] HealthcareEvents =
    [
        "Nurse Expo, Dallas",
        "Allied Health Career Fair, Portland",
        "Travel Nursing Summit",
        "Rural Health Conference",
        "Clinical Staffing Expo",
        "State Nursing Association Meeting",
    ];

    private static readonly string[] CaptureNotes =
    [
        "Met at {event}. Stopped by the booth and handed over a printed CV. Interested in {specialty} work and available in about a month.",
        "Spoke for ten minutes at {event}. Strong background in {specialty}, asked about remote and hybrid options.",
        "Met at {event} after the panel. Great questions, currently at {company}, open to moving for the right team. Follow up next week.",
        "Scanned a CV at {event}. Experienced in {specialty}; said best reached by email in the evenings.",
        "Talked at {event}. Recently relocated and looking for {specialty} roles near the city. Warm lead.",
    ];

    private static void ScheduleCaptures(SeedContext ctx, IReadOnlyList<ApplicationStory> stories, Rng rng, EngagementServices svc)
    {
        var recruiters = ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter).Select(x => x.Key).ToList();
        if (recruiters.Count == 0 || ctx.Profile.Jobs.Count == 0) return;

        var events = ctx.Profile.IsHealthcare ? HealthcareEvents : GeneralEvents;
        var jobs = LinkableJobs(ctx);
        var count = ctx.Profile.Jobs.Count >= 10 ? 6 : 4;
        var daysAgo = new[] { 2.5, 4.5, 7.0, 11.0, 16.0, 22.0 };
        const int duplicateIndex = 2;

        // The duplicate scans somebody who is already a candidate with a ticket (and has been for a while).
        var existing = stories
            .Where(x => !x.Job.Definition.IsConfidential && !string.IsNullOrWhiteSpace(x.Person.Email) && x.AppliedAt < Ago(ctx, 16))
            .ToList();
        var duplicate = existing.Count == 0 ? null : rng.Pick(existing);

        for (var i = 0; i < count; i++)
        {
            var at = StaffedBefore(ctx, rng, Ago(ctx, daysAgo[i]));
            var recruiterKey = recruiters[i % recruiters.Count];
            var eventName = events[i % events.Length];
            var isDuplicate = i == duplicateIndex && duplicate != null;

            // About half of the captures also apply the candidate to an open job.
            var postedBefore = jobs.Where(x => x.PostedAt!.Value.AddDays(1) < at && (!isDuplicate || x.Definition != duplicate!.Job.Definition)).ToList();
            var job = i % 2 == 0 && postedBefore.Count > 0 ? rng.Pick(postedBefore) : null;

            var resumeJob = job?.Definition ?? rng.Pick(ctx.Profile.Jobs);
            var person = isDuplicate ? duplicate!.Person : NewPerson(ctx, rng, resumeJob.Family);
            var specialty = resumeJob.Specialty ?? rng.Pick(resumeJob.Skills);
            var note = rng.Pick(CaptureNotes)
                .Replace("{event}", eventName)
                .Replace("{specialty}", specialty)
                .Replace("{company}", person.CurrentCompany);
            var pdfSeed = ctx.Options.RandomSeed ^ 0xE4B0u ^ (uint)(person.Email.Sum(c => (int)c) + i);
            var person0 = person;

            ctx.Timeline.At(at, $"Event capture: {person.FullName} at {eventName}", async () =>
            {
                ActAsStaff(ctx, recruiterKey);

                string? captureKey = null;
                var fileName = $"{person0.FirstName}_{person0.LastName}_CV.pdf".Replace(" ", "_");
                if (!string.IsNullOrWhiteSpace(ctx.Options.ResumeStoragePath))
                    captureKey = await svc.ResumeStorage.Store(ResumePdf.Build(person0, resumeJob, new Rng(pdfSeed)), "application/pdf");

                var model = new CaptureConfirmModel
                {
                    CaptureKey = captureKey,
                    FileName = captureKey == null ? null : fileName,
                    FirstName = person0.FirstName,
                    LastName = person0.LastName,
                    Email = person0.Email,
                    Phone = person0.Phone,
                    Specialty = specialty,
                    Note = note,
                    JobId = job?.JobId,
                };

                CaptureResultModel result;
                try
                {
                    result = await svc.Capture.Confirm(model);
                }
                catch (ConflictException) when (isDuplicate)
                {
                    // "A candidate with this email is already in HireHub": the recruiter taps "yes, that is them".
                    ctx.TenantContext.ChangeTracker.Clear();
                    model.ExistingCandidateId = await ctx.TenantContext.Candidate.AsNoTracking()
                        .Where(x => x.Email != null && x.Email.ToLower() == person0.Email.ToLower())
                        .OrderBy(x => x.CreatedTimestamp)
                        .Select(x => (Guid?)x.Id)
                        .FirstOrDefaultAsync();
                    result = await svc.Capture.Confirm(model);
                }

                if (result.CandidateCreated)
                {
                    person0.CandidateId = result.CandidateId;
                    ctx.Stats.Candidates++;
                }
                ctx.Stats.Notes++;

                if (result.ApplicationId is { } ticketId && !result.AlreadyApplied)
                {
                    ctx.Stats.Tickets++;
                    await ctx.Ticket.Update(ticketId, new UpdateTicketModel { Title = person0.Headline, AssignedToUserId = ctx.Users[recruiterKey] });
                    await svc.Events.TicketCreated(ticketId);
                    await Settle(ctx, svc);
                }
            });
        }
    }
}
