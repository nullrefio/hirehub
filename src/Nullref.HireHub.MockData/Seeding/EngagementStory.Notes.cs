using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// M16 recruiter voice notes and M7/M8 call/text logging. Every active recruiter gets a few dictated notes (<c>CandidateNote.Kind =
/// VoiceNote</c>: conversational, the way a recruiter talks into the phone after a call, but transcribed cleanly) and a longer run of
/// logged calls and texts with their outcomes, all on candidates whose ticket is assigned to them and still in play, backdated into the
/// last two weeks and written through the real <c>RecruiterCandidateService.AddNote</c> / <c>LogContact</c> (the services behind
/// <c>POST recruiter/candidates/{id}/notes</c> and <c>.../contact-log</c>) as that recruiter. The web candidate page shows the same rows.
/// A note is only placed after the ticket was assigned and had entered its current stage, so it never describes a stage the candidate
/// had not reached. Confidential jobs are skipped.
/// </summary>
public static partial class EngagementStory
{
    private const int VoiceNotesPerRecruiter = 7;
    private const int ContactLogsPerRecruiter = 10;
    private const int NotesWindowDays = 14;

    // {first} {company} {skill} {years} {job} {rec}. Dictated style: first person, contractions, a thought that trails off into the next.
    private static readonly string[] AppliedVoiceNotes =
    [
        "Quick one after the call. {first} is at {company} right now, about {years} years in, and says {skill} is most of what they do day to day. Free to start in a few weeks. I liked them, so I'm moving them to a proper screen this week.",
        "Just got off the phone with {first}. Friendly, well prepared, had read the whole posting for the {job} role. Asked about the team size and how we do reviews. Nothing worrying, I'll book the screen.",
        "Note to self on {first}: came in through the career site, background looks right for {job}, but their last move was only eight months ago so ask about that on the screen.",
    ];

    private static readonly string[] ScreenVoiceNotes =
    [
        "Spent about twenty minutes with {first}. Good communicator, strong on {skill}, and the reason they're looking is a reorg at {company}. Salary expectations are inside the range. I'd put them forward to the hiring manager.",
        "Screen with {first} done. They were honest that {skill} is newer for them than the resume suggests, but they learn quickly and have clearly shipped things. Leaning yes, mention the gap to the hiring manager.",
        "{first} called me back, which I appreciate. Confirmed they are still interested, notice period is a month. I told them to expect something from the team by Friday.",
    ];

    private static readonly string[] AssessmentVoiceNotes =
    [
        "{first} asked for an extra day on the take-home because of a work deadline. Told them that's fine and moved the due date. They sounded relaxed about it, not stressed.",
        "Checked in with {first} about the exercise. They're about halfway, happy with the scope, and asked if tests are expected. I said yes, a few good ones are better than many.",
    ];

    private static readonly string[] InterviewVoiceNotes =
    [
        "Caught up with {first} after the loop. They felt it went well, especially the {skill} session, and asked what happens next. I said the panel is writing up feedback and I'll have an answer within the week.",
        "Debrief thoughts on {first}: interviewers liked the depth on {skill}, one concern about working at our scale. I'll collect the scorecards before the end of the week and set up the decision call.",
        "{first} is waiting on us and getting a bit anxious. Called to say we haven't forgotten them and the feedback is nearly in. Good tone at the end of the call.",
    ];

    private static readonly string[] OfferVoiceNotes =
    [
        "Talked to {first} about the offer. They're comparing it with one other company but leaning our way. The base is fine, the question is the start date. Following up again Thursday.",
        "{first} had a few questions on the benefits package. Walked through it, sent the summary after. They'll decide over the weekend.",
    ];

    private static readonly string[] HealthcareVoiceNotes =
    [
        "Spoke with {first}. Active license, in good standing, and they're looking for thirteen week assignments, nights preferred. Credentials packet will follow by email. Strong fit for the {job} opening.",
        "{first} confirmed availability from next month and flexibility on location. Asked about housing stipends and the shift pattern. I'll check what the facility offers and call back tomorrow.",
        "Quick note on {first}: references from {company} were excellent, especially the charge nurse. Waiting on the license verification before I move them on.",
    ];

    private static readonly string[] ContactNoteConnected =
    [
        "Walked through the role and next steps. Good energy, no concerns.",
        "Confirmed they are still interested and available this month.",
        "Answered their questions about the team and the schedule.",
        "Talked through compensation expectations, in range.",
        "Went over the interview format and who they will meet.",
    ];

    private static readonly string[] ContactNoteVoicemail =
    [
        "Left a voicemail asking for a good time to talk this week.",
        "Voicemail, mentioned I'll try again tomorrow afternoon.",
    ];

    private static readonly string[] ContactNoteText =
    [
        "Texted the interview time and the parking details.",
        "Texted a reminder about the take-home due date.",
        "Texted to ask whether Thursday works for a quick call.",
        "Texted that the offer paperwork is on its way by email.",
    ];

    private static void ScheduleNotes(SeedContext ctx, IReadOnlyList<ApplicationStory> stories, Rng rng, EngagementServices svc)
    {
        foreach (var recruiter in ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter))
        {
            var mine = stories
                .Where(x => x.Outcome.IsActive() && !x.Job.Definition.IsConfidential && x.AssignedFrom != null
                    && string.Equals(x.AssigneeAt(ctx.Latest), recruiter.Key, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (mine.Count == 0) continue;

            // One-recruiter agencies have more tickets each, so a few more entries.
            var scale = ctx.Profile.Users.Count(x => x.IsActive && x.Role == DemoUserRole.Recruiter) == 1 ? 1.3 : 1.0;
            var voiceCount = (int)Math.Round(VoiceNotesPerRecruiter * scale);
            var contactCount = (int)Math.Round(ContactLogsPerRecruiter * scale);
            var order = rng.Shuffle(mine);
            var cursor = 0;

            for (var n = 0; n < voiceCount + contactCount; n++)
            {
                var isVoice = n < voiceCount;
                ApplicationStory? chosen = null;
                DateTime at = default;
                // A few tries: a ticket that entered its stage only minutes ago has no room for a note yet.
                for (var attempt = 0; attempt < 6 && chosen == null; attempt++)
                {
                    var story = order[cursor++ % order.Count];
                    var lo = new[] { story.AssignedFrom!.Value, story.Moves[^1].At }.Max().AddMinutes(45);
                    lo = lo > Ago(ctx, NotesWindowDays) ? lo : Ago(ctx, NotesWindowDays);
                    var hi = ctx.Latest.AddHours(-2);
                    if (hi <= lo) continue;
                    chosen = story;
                    at = Staffed(ctx, rng, Between(rng, lo, hi));
                }
                if (chosen == null) continue;

                var target = chosen;
                var recruiterKey = recruiter.Key;
                if (isVoice) ScheduleVoiceNote(ctx, svc, rng, target, recruiterKey, at);
                else ScheduleContactLog(ctx, svc, rng, target, recruiterKey, at);
            }
        }
    }

    private static void ScheduleVoiceNote(SeedContext ctx, EngagementServices svc, Rng rng, ApplicationStory story, string recruiterKey, DateTime at)
    {
        var role = story.Moves[^1].Role;
        var templates = ctx.Profile.IsHealthcare && rng.Chance(0.5)
            ? HealthcareVoiceNotes
            : role switch
            {
                StageRole.Applied => AppliedVoiceNotes,
                StageRole.Screen => ScreenVoiceNotes,
                StageRole.Assessment => AssessmentVoiceNotes,
                StageRole.Interview or StageRole.Submitted => InterviewVoiceNotes,
                _ => OfferVoiceNotes,
            };
        var skill = rng.Pick(story.Job.Definition.Skills);
        var body = templates[rng.Next(0, templates.Length)]
            .Replace("{first}", story.Person.FirstName)
            .Replace("{company}", story.Person.CurrentCompany)
            .Replace("{skill}", skill)
            .Replace("{years}", story.Person.YearsExperience.ToString())
            .Replace("{job}", story.Job.Definition.Title);

        ctx.Timeline.At(at, $"{story.Person.FullName}: voice note by {recruiterKey}", async () =>
        {
            if (story.Person.CandidateId == Guid.Empty) return;
            ActAsStaff(ctx, recruiterKey);
            await svc.RecruiterCandidates.AddNote(story.Person.CandidateId, new MobileAddNoteModel { Body = body, Kind = CandidateNoteKindConstants.VoiceNote });
            ctx.Stats.Notes++;
        });
    }

    private static void ScheduleContactLog(SeedContext ctx, EngagementServices svc, Rng rng, ApplicationStory story, string recruiterKey, DateTime at)
    {
        // Calls most often connect; voicemails and unanswered calls leave a trace too, and texts are the quick follow-up.
        var kind = rng.PickWeighted<(CandidateNoteKindConstants Kind, CandidateContactOutcomeConstants Outcome)>(
        [
            ((CandidateNoteKindConstants.Call, CandidateContactOutcomeConstants.Connected), 36),
            ((CandidateNoteKindConstants.Call, CandidateContactOutcomeConstants.Voicemail), 18),
            ((CandidateNoteKindConstants.Call, CandidateContactOutcomeConstants.NoAnswer), 14),
            ((CandidateNoteKindConstants.Text, CandidateContactOutcomeConstants.Texted), 32),
        ]);

        string? note;
        int? duration = null;
        switch (kind.Outcome)
        {
            case CandidateContactOutcomeConstants.Connected:
                note = rng.Chance(0.75) ? ContactNoteConnected[rng.Next(0, ContactNoteConnected.Length)] : null;
                duration = rng.Next(2, 24) * 60 + rng.Next(0, 60);
                break;
            case CandidateContactOutcomeConstants.Voicemail:
                note = rng.Chance(0.6) ? ContactNoteVoicemail[rng.Next(0, ContactNoteVoicemail.Length)] : null;
                break;
            case CandidateContactOutcomeConstants.NoAnswer:
                note = null; // reads "Call: No answer"
                break;
            default:
                note = ContactNoteText[rng.Next(0, ContactNoteText.Length)];
                break;
        }

        ctx.Timeline.At(at, $"{story.Person.FullName}: {kind.Kind} logged by {recruiterKey}", async () =>
        {
            if (story.Person.CandidateId == Guid.Empty) return;
            ActAsStaff(ctx, recruiterKey);
            await svc.RecruiterCandidates.LogContact(story.Person.CandidateId, new MobileContactLogModel
            {
                Kind = kind.Kind,
                Outcome = kind.Outcome,
                Note = note,
                DurationSeconds = duration,
            });
            ctx.Stats.Notes++;
        });
    }
}
