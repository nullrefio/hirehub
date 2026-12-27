using Nullref.HireHub.Services.Core.Features.Message.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Recruiter/candidate message threads, so the Messages inbox has something in it whoever signs in.
/// Every active recruiter gets <see cref="ThreadsPerRecruiter"/> threads on tickets assigned to them:
/// some started by the candidate (a question about the role, the process, an interview, an offer),
/// some by the recruiter (an intro, a reminder), each answered in a realistic back-and-forth over the
/// last ~10 days. The first two threads per recruiter end on the candidate's message, so the inbox
/// also shows unread items. Everything goes through the real <see cref="MessageService"/> /
/// <see cref="CandidateMessageService"/> (the candidate is "signed in" via <see cref="SeedContext.AsCandidate"/>).
/// Uses its own RNG so it never shifts the draw order of the rest of the seed.
/// </summary>
public static class MessageStory
{
    private const int ThreadsPerRecruiter = 7;
    private const int WindowDays = 10;

    private enum Topic { Applied, Screen, Assessment, InterviewScheduling, PostInterview, Offer }

    private sealed record Template(Topic Topic, string? Subject, (char Who, string Body)[] Messages)
    {
        public bool EndsWithCandidate => Messages[^1].Who == 'C';
    }

    /// <summary>Topic order per recruiter; the repeat at the end uses a different template.</summary>
    private static readonly Topic[] TopicRotation =
        [Topic.InterviewScheduling, Topic.Applied, Topic.PostInterview, Topic.Screen, Topic.Offer, Topic.Assessment, Topic.Applied];

    private static Topic? TopicFor(Outcome outcome) => outcome switch
    {
        Outcome.New => Topic.Applied,
        Outcome.Screening => Topic.Screen,
        Outcome.Assessment => Topic.Assessment,
        Outcome.InterviewUpcoming or Outcome.InterviewSlotOffered or Outcome.InterviewSelfScheduled => Topic.InterviewScheduling,
        Outcome.InterviewFeedbackPending or Outcome.InterviewDebriefReady or Outcome.OfferDraft or Outcome.OfferPendingApproval or Outcome.OfferApproved => Topic.PostInterview,
        Outcome.OfferExtended or Outcome.OfferRevised => Topic.Offer,
        _ => null,
    };

    public static void Schedule(SeedContext ctx, IReadOnlyList<ApplicationStory> stories)
    {
        var rng = new Rng(ctx.Options.RandomSeed ^ 0x4D53u);
        var used = new HashSet<ApplicationStory>();

        foreach (var recruiter in ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter))
        {
            var mine = stories
                .Where(x => x.Outcome.IsActive() && TopicFor(x.Outcome) != null && !x.Job.Definition.IsConfidential
                    && x.AssignedFrom != null && string.Equals(x.AssigneeAt(ctx.Latest), recruiter.Key, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var usedTemplates = new HashSet<Template>();

            var scheduled = 0;
            for (var n = 0; n < TopicRotation.Length && scheduled < ThreadsPerRecruiter; n++)
            {
                var wantUnread = n < 2;
                var remaining = mine.Where(x => !used.Contains(x)).ToList();
                if (remaining.Count == 0) break;

                var ofTopic = remaining.Where(x => TopicFor(x.Outcome) == TopicRotation[n]).ToList();
                var pool = ofTopic.Count > 0 ? ofTopic : remaining;
                // A few tries: a story whose stage was entered too recently for the thread to fit is skipped.
                foreach (var story in rng.Shuffle(pool).Take(6))
                {
                    var topic = TopicFor(story.Outcome)!.Value;
                    var options = Templates.Where(t => t.Topic == topic && !usedTemplates.Contains(t) && (!wantUnread || t.EndsWithCandidate)).ToList();
                    if (options.Count == 0) options = Templates.Where(t => t.Topic == topic && !usedTemplates.Contains(t)).ToList();
                    if (options.Count == 0) options = Templates.Where(t => t.Topic == topic).ToList();
                    var template = rng.Pick(options);
                    if (!ScheduleThread(ctx, rng, story, template, recruiter.Key)) continue;
                    used.Add(story);
                    usedTemplates.Add(template);
                    scheduled++;
                    break;
                }
            }
        }
    }

    private static bool ScheduleThread(SeedContext ctx, Rng rng, ApplicationStory story, Template template, string recruiterKey)
    {
        var count = template.Messages.Length;
        // The ticket must exist, be assigned, and be in the stage the thread is about.
        var earliest = new[] { story.AssignedFrom!.Value, story.Moves[^1].At }.Max().AddMinutes(30);
        var lo = new[] { earliest, ctx.Latest.AddDays(-WindowDays) }.Max();
        var hi = ctx.Latest.AddHours(-(count - 1) * 7 - 2);
        if (hi <= earliest) return false;
        if (hi < lo) lo = earliest;

        var job = story.Job.Definition;
        var recruiterFirst = ctx.UserKey(recruiterKey).FirstName;
        string Fill(string text) => text
            .Replace("{first}", story.Person.FirstName)
            .Replace("{rec}", recruiterFirst)
            .Replace("{job}", job.Title)
            .Replace("{company}", ctx.Profile.CompanyName);

        var times = new DateTime[count];
        times[0] = lo.AddTicks((long)((hi - lo).Ticks * rng.NextDouble()));
        if (template.Messages[0].Who == 'R') times[0] = BusinessHours(ctx, rng, times[0]);
        for (var i = 1; i < count; i++)
        {
            var gap = times[i - 1].AddHours(1 + rng.NextDouble() * (template.Messages[i].Who == 'R' ? 10 : 9));
            times[i] = ctx.Clamp(template.Messages[i].Who == 'R' ? BusinessHours(ctx, rng, gap) : gap);
        }
        times[0] = ctx.Clamp(times[0]);

        var conversationId = Guid.Empty;
        for (var i = 0; i < count; i++)
        {
            var index = i;
            var (who, raw) = template.Messages[i];
            var body = Fill(raw);
            ctx.Timeline.At(times[i], $"{story.Person.FullName}: message {i + 1}/{count} ({job.Title})", async () =>
            {
                if (who == 'C')
                {
                    ctx.AsCandidate(story.Person.Email);
                    if (index == 0)
                        conversationId = (await ctx.CandidateMessages.CreateConversation(new CreateConversationModel { TicketId = story.TicketId, Subject = template.Subject, Body = body })).ConversationId;
                    else
                        await ctx.CandidateMessages.PostMessage(conversationId, new CreateMessageModel { Body = body });
                }
                else
                {
                    ctx.As(recruiterKey);
                    if (index == 0)
                        conversationId = (await ctx.Messages.CreateConversation(new CreateConversationModel { TicketId = story.TicketId, Subject = template.Subject, Body = body })).ConversationId;
                    else
                        await ctx.Messages.PostMessage(conversationId, new CreateMessageModel { Body = body });
                }
                ctx.Stats.Messages++;
                if (index == 0) ctx.Stats.Conversations++;
            });
        }
        return true;
    }

    /// <summary>Next weekday business-hours instant at or after <paramref name="at"/>, using the
    /// message RNG (SeedContext.Business would draw from the shared one).</summary>
    private static DateTime BusinessHours(SeedContext ctx, Rng rng, DateTime at)
    {
        var t = at;
        if (t.Hour < 16) t = t.Date.AddHours(16).AddMinutes(rng.Next(0, 90));
        if (t.Hour >= 23 && t.Minute > 30) t = t.Date.AddDays(1).AddHours(16).AddMinutes(rng.Next(0, 90));
        while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            t = t.Date.AddDays(1).AddHours(16).AddMinutes(rng.Next(0, 120));
        return ctx.Clamp(t);
    }

    private static Template T(Topic topic, string? subject, params (char Who, string Body)[] messages) => new(topic, subject, messages);

    // C = the candidate writes, R = the recruiter writes. Tokens: {first} {rec} {job} {company}.
    private static readonly Template[] Templates =
    [
        // ---- Applied: new applications ----
        T(Topic.Applied, "Did you receive my application?",
            ('C', "Hi, I applied for the {job} role a few days ago and wanted to confirm you received my application. Is there anything else you need from me?"),
            ('R', "Hi {first}, thanks for following up - yes, we have your application and it is in review this week. Nothing else needed right now; I'll be in touch by the end of the week."),
            ('C', "Great, thank you for letting me know!")),
        T(Topic.Applied, "Remote or in the office?",
            ('C', "Hello! Could you tell me whether the {job} position is fully remote, or is there an expected in-office schedule?"),
            ('R', "Good question, {first}. The team works hybrid with a couple of anchor days a week together, and we're flexible on the rest. Happy to go into detail on a call if you'd like.")),
        T(Topic.Applied, null,
            ('R', "Hi {first}, thanks for applying for the {job} role at {company}. Your background looks like a good match - do you have 20 minutes this week for an intro call?"),
            ('C', "Thanks {rec}! I'm free Wednesday or Thursday afternoon, any time after 1pm works for me.")),
        T(Topic.Applied, "Is the salary range flexible?",
            ('C', "Hi, quick question - is the salary range for this role negotiable depending on experience? I want to be sure we're aligned before going further."),
            ('R', "Thanks for asking, {first}. The posted range reflects the level we're hiring at, and there is some flexibility within it depending on experience. We'll go through specifics on the intro call so there are no surprises.")),

        // ---- Screen: recruiter screen stage ----
        T(Topic.Screen, null,
            ('R', "Hi {first}, great speaking with you today. As promised, here's a quick recap: the next step is a conversation with the hiring manager. I'll send over some times shortly."),
            ('C', "Sounds great, thanks {rec}. Looking forward to it - mornings Pacific time work best for me.")),
        T(Topic.Screen, "Next steps and timeline",
            ('C', "Hi {rec}, could you remind me what the next steps are after the recruiter screen and roughly how long the whole process takes?"),
            ('R', "Of course! After the screen, the usual flow is a hiring manager conversation, then a final round with the team. From start to finish it typically takes three to four weeks, and I'll keep you posted at each step.")),
        T(Topic.Screen, "Timing - I have another deadline",
            ('C', "Hello, I have an offer deadline with another company at the end of next week. Is there any chance of speeding up the process?"),
            ('R', "Thanks for letting me know, {first} - that's really helpful. I'll check with the hiring manager about availability and see what we can do to accelerate. I'll get back to you tomorrow."),
            ('C', "Thank you, I really appreciate it.")),
        T(Topic.Screen, "Still interested?",
            ('R', "Hi {first}, I wanted to check in - are you still interested in the {job} position? We'd love to keep the conversation going."),
            ('C', "Yes, still very interested! Sorry for the slow reply, it's been a busy week."),
            ('R', "No problem at all. I'll send a few times for a call with the hiring manager later today.")),

        // ---- Assessment: take-home exercise ----
        T(Topic.Assessment, "Take-home exercise question",
            ('C', "Hi {rec}, I've started the take-home exercise. Is it okay to use a language or framework other than the one mentioned in the instructions?"),
            ('R', "Yes, use whatever you're most comfortable with - we care more about clarity and testing than the specific stack. A short README on how to run it would help."),
            ('C', "Perfect, thank you! I'll send it over by Thursday.")),
        T(Topic.Assessment, "Extension on the take-home?",
            ('C', "Hi, I'm travelling this week and won't be able to finish the take-home within the 72 hours. Could I get a short extension?"),
            ('R', "No problem, {first}. I've extended your deadline by two days. Let me know if you need anything else.")),
        T(Topic.Assessment, null,
            ('R', "Hi {first}, just a friendly reminder that your take-home exercise is due in 24 hours. Let me know if you have any questions or need anything clarified."),
            ('C', "Thanks for the reminder! I do have one question about the expected scope - should I include tests, or is a working solution enough?")),
        T(Topic.Assessment, "Take-home submitted",
            ('C', "Hello, I submitted my take-home exercise this morning. Could you confirm that you received it?"),
            ('R', "Yes, we have it - thank you {first}! The team will review it over the next few days, and I'll let you know the outcome by early next week.")),

        // ---- Interview scheduling ----
        T(Topic.InterviewScheduling, "Need to reschedule my interview",
            ('C', "Hi {rec}, I need to reschedule my upcoming interview because of a conflict at work. Would it be possible to move it to later in the week?"),
            ('R', "Of course, {first}. I'll check the panel's availability and send you new options this afternoon."),
            ('C', "Thank you so much, I appreciate the flexibility.")),
        T(Topic.InterviewScheduling, "Who will I be meeting?",
            ('C', "Hi, who will I be meeting during the interview, and what format should I expect?"),
            ('R', "You'll meet with the hiring manager and a couple of team members, roughly 45 minutes each with short breaks in between. The calendar invite has the names, the format and the link or address.")),
        T(Topic.InterviewScheduling, null,
            ('R', "Hi {first}, your interview is coming up! The calendar invite has all the details. Please let me know if you have any accessibility needs or questions beforehand."),
            ('C', "Thanks {rec}! Is there anything specific I should prepare, like a presentation or work samples?")),
        T(Topic.InterviewScheduling, "Interview details",
            ('C', "Hello, I received the interview invitation. Just to confirm - is it in person or remote, and is there anything I need to bring?"),
            ('R', "Good to hear from you, {first}. The details are in the calendar invite - location or video link, plus who you'll be meeting. Just bring yourself and any questions you have for the team.")),

        // ---- Post-interview: waiting to hear back ----
        T(Topic.PostInterview, "Thank you - timeline?",
            ('C', "Hi {rec}, thanks again to everyone for the conversations this week. I really enjoyed learning about the team. Do you have an idea of the timeline for next steps?"),
            ('R', "Thank you {first}, the feedback has been positive so far. The team is wrapping up conversations and I expect to have an update for you by the end of the week."),
            ('C', "That's great to hear, thank you.")),
        T(Topic.PostInterview, "Checking in on my application",
            ('C', "Hi, just checking in on the status of my application for the {job} role. It's been a few days since my final interview."),
            ('R', "Thanks for checking in, {first}. We're collecting the last pieces of interviewer feedback and I'll have an update for you in the next couple of business days. Sorry for the wait!")),
        T(Topic.PostInterview, null,
            ('R', "Hi {first}, thank you for taking the time to interview with us. We're finishing up our discussions and I'll have an update for you soon. Feel free to reach out if you have questions in the meantime."),
            ('C', "Thanks {rec}! One thing - I have another interview process wrapping up next week, so I wanted to give you a heads-up on my timing.")),
        T(Topic.PostInterview, "Questions about the team",
            ('C', "Hello, could I get a little more detail about how the team is structured and who I'd be reporting to? It would help me think through next steps."),
            ('R', "Happy to, {first}. You'd report to the hiring manager you met and work closely with the team you spoke with. I can set up a quick follow-up call if you'd like to ask more.")),

        // ---- Offer: offer extended ----
        T(Topic.Offer, "Questions about the offer",
            ('C', "Hi {rec}, thank you for the offer - I'm really excited. Could you tell me a bit more about the benefits package and start date flexibility?"),
            ('R', "Great to hear, {first}! The benefits summary is with your offer details, and the start date is flexible within a few weeks. Happy to walk through anything on a call."),
            ('C', "Thanks, I'll review it tonight and get back to you tomorrow.")),
        T(Topic.Offer, "Base salary question",
            ('C', "Hello, I have a question about the offer - is there room to discuss the base salary?"),
            ('R', "Thanks for asking, {first}. I'll take that to the hiring manager and come back to you within a day or two. Is there a specific number you had in mind?")),
        T(Topic.Offer, null,
            ('R', "Hi {first}, just checking in on your offer - do you have any questions I can help with? We'd love to have you on the team."),
            ('C', "Thanks {rec}, I'm reviewing it with my family this weekend and should have an answer for you early next week.")),
        T(Topic.Offer, "More time to decide?",
            ('C', "Hi, could I get a few extra days to decide on the offer? I'm finishing up a conversation with another company."),
            ('R', "Understandable, {first}. I can extend the response deadline by a few days. Please let me know by then, and reach out if anything comes up.")),
    ];
}
