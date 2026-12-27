namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// One candidate applying to one job, from first contact to wherever <see cref="Outcome"/> says they
/// are today. <see cref="Plan"/> fixes every instant up front (working BACKWARDS from today for
/// applications still in play, so the time-in-stage a recruiter sees is exactly what was planned;
/// forwards inside the job's open window for finished ones). <see cref="Schedule"/> then registers
/// each step - apply, move, note, e-mail, interview, scorecard, offer - on the timeline, where it
/// runs through the real service as the person who would really do it.
/// </summary>
public sealed class ApplicationStory
{
    public required JobState Job { get; init; }
    public required Outcome Outcome { get; init; }
    public required Person Person { get; set; }
    public required bool IsPublic { get; init; }
    public string? Source { get; init; }
    /// <summary>For Source = Referral: the employee who referred them.</summary>
    public string? ReferrerKey { get; init; }
    /// <summary>Interviewers liked them (drives scorecard ratings and debrief notes).</summary>
    public required bool Positive { get; init; }

    /// <summary>Active stages entered, in order, with the instant each was entered. [0] = Applied.</summary>
    public List<(StageRole Role, DateTime At)> Moves { get; } = [];
    /// <summary>Instant of the terminal move (Hired/Rejected/Withdrawn), null while still in play.</summary>
    public DateTime? EndAt { get; private set; }
    public DateTime AppliedAt => Moves[0].At;
    /// <summary>A second application by a person who applied to another job earlier.</summary>
    public bool IsReturningCandidate { get; set; }
    /// <summary>Deliberately reuses another candidate's phone so the integrity heuristic flags it.</summary>
    public bool ForceIntegrityFlag { get; set; }

    /// <summary>A staff action at about <paramref name="t"/>: snapped to business hours - backwards for
    /// applications still in play (their "recent" steps must stay in the past), forwards otherwise -
    /// and never before <paramref name="notBefore"/>.</summary>
    private DateTime Staff(SeedContext ctx, DateTime t, DateTime notBefore)
    {
        var snapped = Outcome.IsActive() ? ctx.BusinessBefore(t) : ctx.Business(t);
        if (snapped <= notBefore) snapped = notBefore.AddMinutes(10 + ctx.Rng.Next(0, 50));
        return ctx.Clamp(snapped);
    }

    private Guid _ticketId;

    /// <summary>The ticket's id once its creating step has run (messages are scheduled against it).</summary>
    public Guid TicketId => _ticketId;

    /// <summary>The recruiter this application is assigned to (planned in <see cref="StoryPlanner"/>).
    /// Null = the job's recruiter of the moment. Spreading tickets over every recruiter, not just the
    /// requisition's owner, is what makes the board's assignee avatars and each recruiter's "my
    /// applications" view look like a real team.</summary>
    public string? AssigneeKey { get; set; }

    /// <summary>Who the ticket belongs to at <paramref name="at"/>: the planned assignee, except that a
    /// departed recruiter's open tickets moved to the job's new recruiter at the handoff.</summary>
    public string AssigneeAt(DateTime at)
    {
        var key = AssigneeKey ?? Job.RecruiterAt(at);
        var previous = Job.Definition.PreviousRecruiterKey;
        return previous != null && string.Equals(key, previous, StringComparison.OrdinalIgnoreCase) && Job.HandoffAt is { } handoff && at >= handoff
            ? Job.Definition.RecruiterKey
            : key;
    }

    /// <summary>When the ticket first has an assignee: at creation for staff-added applications, at the
    /// first stage move for career-site ones (they arrive unassigned). Null while that has not happened.</summary>
    public DateTime? AssignedFrom => !IsPublic ? Moves[0].At : Moves.Count > 1 ? Moves[1].At : null;
    private DateTime? _lastOfferStepAt;
    private string Title => Person.FullName;
    /// <summary>What the board card shows as its headline: the candidate's current role, not their name.</summary>
    private string TicketTitle => Person.Headline;

    // ------------------------------------------------------------------ planning

    private static double Dwell(StageRole role, Rng rng) => role switch
    {
        StageRole.Applied => 0.5 + rng.NextDouble() * 3.5,
        StageRole.Screen => 2 + rng.NextDouble() * 5,
        StageRole.Assessment => 3 + rng.NextDouble() * 5,
        StageRole.Submitted => 1.5 + rng.NextDouble() * 2.5, // Chunk 58a: the client takes a day or three to answer
        StageRole.Interview => 5 + rng.NextDouble() * 7,
        _ => 3 + rng.NextDouble() * 4, // Offer
    };

    /// <summary>Days the application has already spent in its CURRENT stage today. A share of each
    /// state is deliberately past the stage's SLA target so "stalled" views and digests have rows.</summary>
    private static double CurrentDwell(Outcome outcome, Rng rng)
    {
        var stale = rng.Chance(0.28);
        return outcome switch
        {
            Outcome.New => stale ? 4 + rng.NextDouble() * 10 : 0.1 + rng.NextDouble() * 2.4,
            Outcome.Screening => stale ? 6 + rng.NextDouble() * 9 : 0.5 + rng.NextDouble() * 3.5,
            Outcome.Assessment => stale ? 8 + rng.NextDouble() * 6 : 2 + rng.NextDouble() * 4,
            // Chunk 58a: sent to the client; about half are still unanswered after 3-5 days (the "no reply" cases), the rest went out in the last day or two.
            Outcome.Submitted => stale || rng.Chance(0.4) ? 3 + rng.NextDouble() * 2 : 0.3 + rng.NextDouble() * 1.5,
            Outcome.InterviewUpcoming => 1 + rng.NextDouble() * 2,
            Outcome.InterviewSlotOffered => 0.7 + rng.NextDouble() * 1.3,
            Outcome.InterviewSelfScheduled => 2 + rng.NextDouble() * 2,
            Outcome.InterviewFeedbackPending => 4 + rng.NextDouble() * 3,
            Outcome.InterviewDebriefReady => stale ? 11 + rng.NextDouble() * 5 : 5 + rng.NextDouble() * 4,
            Outcome.OfferDraft => 0.4 + rng.NextDouble() * 0.8,
            Outcome.OfferPendingApproval => 1 + rng.NextDouble() * 1.5,
            Outcome.OfferApproved => 1.5 + rng.NextDouble() * 1.5,
            Outcome.OfferExtended => 2.5 + rng.NextDouble() * 2.5,
            Outcome.OfferRevised => 3 + rng.NextDouble() * 2,
            _ => 1,
        };
    }

    public void Plan(SeedContext ctx)
    {
        var rng = ctx.Rng;
        var pipeline = Job.Pipeline;
        var reached = Outcome.Reached(rng);
        if (!pipeline.Has(reached)) reached = StageRole.Screen;
        var path = pipeline.ActivePath.TakeWhile(x => x != reached).Append(reached).ToList();

        var windowStart = (Job.PostedAt ?? Job.OpenedAt).AddHours(6);
        var windowEnd = Job.ApplicationWindowEnd;
        var dwells = path.Select(r => Dwell(r, rng)).ToList();
        DateTime start;

        if (Outcome.IsActive())
        {
            // Backwards from today (or from the hold date - an on-hold job's pipeline froze then).
            var refNow = Job.Definition.Lifecycle == DemoJobLifecycle.OnHold ? windowEnd.AddHours(-8) : ctx.Latest;
            var current = CurrentDwell(Outcome, rng);
            dwells[^1] = current;
            var previous = dwells.Take(dwells.Count - 1).Sum();
            var room = (refNow - windowStart).TotalDays - 3; // margin for backward business-hour snapping
            if (current + previous > room)
            {
                var scale = Math.Max(0.05, room * 0.95) / (current + previous);
                for (var i = 0; i < dwells.Count; i++) dwells[i] *= scale;
            }
            start = refNow.AddDays(-dwells.Sum());
        }
        else if (Outcome == Outcome.ClosedOut)
        {
            // Stuck mid-pipeline when the job closed; closed out right after.
            var closedAt = Job.ClosedAt!.Value;
            var previous = dwells.Take(dwells.Count - 1).Sum();
            var latestStart = closedAt.AddDays(-previous - 1);
            start = latestStart <= windowStart ? windowStart : windowStart.AddDays(rng.NextDouble() * (latestStart - windowStart).TotalDays);
            dwells[^1] = Math.Max(0.5, (closedAt - start).TotalDays - previous) + 0.2 + rng.NextDouble() * 0.8;
        }
        else
        {
            var total = dwells.Sum();
            // Leave margin for business-hour snapping (weekends push steps forward).
            var latestStart = windowEnd.AddDays(-total - 2.5);
            if (latestStart <= windowStart)
            {
                var scale = Math.Max(0.1, (windowEnd - windowStart).TotalDays - 2.5) / total;
                for (var i = 0; i < dwells.Count; i++) dwells[i] *= scale;
                start = windowStart;
            }
            else
            {
                start = windowStart.AddDays(rng.NextDouble() * (latestStart - windowStart).TotalDays);
            }
        }

        if (Outcome.IsActive())
        {
            // Backwards from today with backward business-hour snapping, so the most recent move is
            // genuinely in the past and time-in-stage is what was planned.
            var refNow = start.AddDays(dwells.Sum());
            var entries = new DateTime[path.Count];
            var e = refNow.AddDays(-dwells[^1]);
            for (var i = path.Count - 1; i >= 0; i--)
            {
                entries[i] = i == 0 && IsPublic ? ctx.Clamp(e) : ctx.BusinessBefore(e);
                if (i > 0) e = entries[i].AddDays(-dwells[i - 1]);
            }
            // Backward business-hour snapping can walk the first entries to before the job was even posted (a run before 16:00 UTC snaps every step to the
            // previous evening, and each snap adds up), which fails a career-site application with "not found". Keep every entry at or after the start of the
            // application window and in order. Draws no random numbers, and changes nothing when the plan was already inside the window.
            var floor = windowStart;
            for (var i = 0; i < path.Count; i++)
            {
                if (entries[i] < floor) entries[i] = ctx.Clamp(floor);
                floor = entries[i].AddMinutes(10);
            }

            for (var i = 0; i < path.Count; i++) Moves.Add((path[i], entries[i]));
            return;
        }

        // Finished stories plan forwards. Candidates apply whenever they like; staff act in business hours.
        var t = IsPublic ? ctx.Clamp(start) : ctx.Business(start);
        Moves.Add((path[0], t));
        for (var i = 1; i < path.Count; i++)
        {
            t = ctx.Business(t.AddDays(dwells[i - 1]));
            Moves.Add((path[i], t));
        }
        EndAt = ctx.Business(t.AddDays(dwells[^1]));
    }

    // ------------------------------------------------------------------ scheduling

    public void Schedule(SeedContext ctx)
    {
        var rng = ctx.Rng;
        var job = Job.Definition;
        var skill = rng.Pick(job.Skills);

        if (IsPublic) SchedulePublicApplication(ctx);
        else ScheduleStaffApplication(ctx, skill);

        // Stage moves.
        for (var i = 1; i < Moves.Count; i++)
        {
            var (role, at) = Moves[i];
            var from = Moves[i - 1].Role;
            var assignOnMove = IsPublic && i == 1;
            var submittal = role == StageRole.Submitted ? PlanSubmittal(ctx) : null;
            ctx.Timeline.At(at, $"{Title} -> {role} ({job.Title})", async () =>
            {
                var actor = role == StageRole.Offer ? job.HiringManagerKey : Job.RecruiterAt(at);
                if (from == StageRole.Screen)
                    await Note(ctx, Pools.Fill(rng.Pick(Pools.ScreenNotes), rng, skill, Person.CurrentCompany), Job.RecruiterAt(at));
                if (from == StageRole.Assessment)
                    await Note(ctx, $"Take-home reviewed by {ctx.UserKey(rng.Pick(Job.PanelPool)).FirstName}: clean, well-tested solution; good write-up of trade-offs.", Job.RecruiterAt(at));
                ctx.As(actor);
                if (assignOnMove)
                    await ctx.Ticket.Update(_ticketId, new UpdateTicketModel { Title = TicketTitle, AssignedToUserId = ctx.Users[AssigneeAt(at)] });
                await ctx.Ticket.MoveStage(_ticketId, new MoveTicketStageModel { StageId = Job.Pipeline[role], Submittal = submittal });
                if (role == StageRole.Assessment)
                    await Note(ctx, "Sent the take-home exercise (72h window).", Job.RecruiterAt(at));
            });
            if (role == StageRole.Interview && rng.Chance(0.7))
                SendEmail(ctx, at.AddMinutes(20), "invite");
        }

        ScheduleSubmittalResponses(ctx);

        var interviewIndex = Moves.FindIndex(x => x.Role == StageRole.Interview);
        if (interviewIndex >= 0) ScheduleInterviews(ctx, interviewIndex, skill);

        var offerIndex = Moves.FindIndex(x => x.Role == StageRole.Offer);
        if (offerIndex >= 0) ScheduleOffer(ctx, Moves[offerIndex].At);

        ScheduleEnding(ctx, skill);
    }

    private static readonly string[] SubmittalNotes =
    [
        "Six years of med-surg and ICU, BLS and ACLS current, available to start in two weeks.",
        "Strong references from her last two travel assignments. Prefers nights, flexible on start date.",
        "Licensed in the facility's state, credentials verified. Happy to do a video call with the unit manager.",
        "Experienced with the unit's charting system. Looking for a 13-week assignment with extension option.",
        "Float-pool background, comfortable across units. Can start on a Monday.",
    ];

    private static readonly string[] DeclineNotes =
    [
        "The unit chose a candidate who can start sooner.",
        "Manager wants more recent ICU experience.",
        "Facility filled the order with an internal float.",
        "Schedule did not match what the unit needs.",
    ];

    /// <summary>Chunk 58a: what the move dialog would send for a submittal: a contact at the job's facility and a short note. Drawn at planning time so the sequence of random numbers does not depend on when the step runs.
    /// Recruiters do not hold ViewRates, so no rate is presented.</summary>
    private SubmittalDetailsModel PlanSubmittal(SeedContext ctx)
    {
        var rng = ctx.Rng;
        var details = new SubmittalDetailsModel { Note = rng.Pick(SubmittalNotes) };
        if (ctx.FacilityIdFor(Job.Definition.Facility) is { } facilityId && ctx.SubmittalContactIds.TryGetValue(facilityId, out var contacts) && contacts.Count > 0)
            details.ClientContactId = rng.Pick(contacts);
        return details;
    }

    /// <summary>
    /// Chunk 58a: what the client says. An application that moved on past Submitted was answered with "interview requested" shortly before it moved; one the client passed on was declined shortly before it was
    /// rejected; one that reached an offer was accepted when the offer went out; one still sitting at Submitted is left alone (some for 3-5 days: the "no reply" rows), or acknowledged as "client reviewing".
    /// Everything goes through <see cref="SubmittalService"/> as the job's recruiter, at its own simulated moment, so the response time is the simulated one.
    /// </summary>
    private void ScheduleSubmittalResponses(SeedContext ctx)
    {
        var index = Moves.FindIndex(x => x.Role == StageRole.Submitted);
        if (index < 1)
            return;

        var rng = ctx.Rng;
        var submittedAt = Moves[index].At;
        var cutoff = ctx.Latest.AddMinutes(-13);

        void Respond(DateTime at, SubmittalStatusConstants status, string? note)
        {
            if (at <= submittedAt) at = submittedAt.AddMinutes(20);
            if (at > cutoff) return;
            ctx.Timeline.At(at, $"{Title}: client response ({status})", async () =>
            {
                ctx.As(Job.RecruiterAt(at));
                var latest = (await ctx.Submittals.ListForTicket(_ticketId)).Items.FirstOrDefault();
                if (latest == null) return;
                await ctx.Submittals.UpdateStatus(_ticketId, latest.Id, new UpdateSubmittalStatusModel { Status = status, ResponseNote = note });
            });
        }

        if (index + 1 < Moves.Count)
        {
            var answer = submittedAt.AddHours(20 + rng.NextDouble() * 40);
            var latestAnswer = Moves[index + 1].At.AddHours(-1);
            Respond(answer < latestAnswer ? answer : latestAnswer, SubmittalStatusConstants.InterviewRequested, "Manager would like to interview");

            var offerIndex = Moves.FindIndex(x => x.Role == StageRole.Offer);
            if (offerIndex > index)
                Respond(Moves[offerIndex].At.AddMinutes(2), SubmittalStatusConstants.Accepted, "Facility accepted the candidate for the assignment");
        }
        else if (Outcome == Outcome.RejectedSubmitted && EndAt is { } end)
        {
            Respond(end.AddHours(-2), SubmittalStatusConstants.Declined, rng.Pick(DeclineNotes));
        }
        else if (Outcome == Outcome.Submitted && rng.Chance(0.25))
        {
            Respond(submittedAt.AddHours(18), SubmittalStatusConstants.ClientReviewing, "Acknowledged by the unit manager");
        }
    }

    private void ScheduleStaffApplication(SeedContext ctx, string skill)
    {
        var rng = ctx.Rng;
        var job = Job.Definition;
        var at = AppliedAt;
        var tags = rng.Sample(job.Skills, rng.Next(1, 4));
        if (rng.Chance(0.15)) tags.Add(rng.Pick(Pools.GeneralTags));
        var values = new Dictionary<Guid, string?>
        {
            [ctx.CustomFields["workauth"]] = rng.Pick(Pools.WorkAuthorization),
            [ctx.CustomFields["notice"]] = rng.Pick(Pools.NoticePeriods),
            [ctx.CustomFields["start"]] = at.AddDays(rng.Next(21, 60)).ToString("yyyy-MM-dd"),
        };
        if (rng.Chance(0.7))
            values[ctx.CustomFields["salary"]] = SalaryExpectation(rng).ToString(System.Globalization.CultureInfo.InvariantCulture);

        ctx.Timeline.At(at, $"{Title} added to {job.Title} ({Source})", async () =>
        {
            var recruiter = Job.RecruiterAt(at);
            if (Person.CandidateId == Guid.Empty)
            {
                if (Source == "Referral" && ReferrerKey != null)
                {
                    ctx.As(ReferrerKey);
                    Person.CandidateId = (await ctx.Candidate.Refer(new ReferCandidateModel
                    {
                        FirstName = Person.FirstName,
                        LastName = Person.LastName,
                        Email = Person.Email,
                        Phone = Person.Phone,
                        Note = Pools.Fill(rng.Pick(Pools.ReferralNotes), rng, skill, Person.CurrentCompany),
                    })).Id;
                }
                else
                {
                    ctx.As(recruiter);
                    Person.CandidateId = (await ctx.Candidate.Create(new CreateCandidateModel
                    {
                        FirstName = Person.FirstName,
                        LastName = Person.LastName,
                        Email = Person.Email,
                        Phone = Person.Phone,
                        Source = Source,
                    })).Id;
                }
                ctx.Stats.Candidates++;
                await UploadResume(ctx);
            }

            ctx.As(recruiter);
            foreach (var tag in tags) await ctx.Candidate.AddTag(Person.CandidateId, new AddCandidateTagModel { Tag = tag });
            if (IsReturningCandidate)
            {
                await ctx.Candidate.AddTag(Person.CandidateId, new AddCandidateTagModel { Tag = "Silver medalist" });
                await Note(ctx, $"Re-engaging for {job.Title} - came close on a previous role here.", recruiter);
            }
            var ticket = await ctx.Ticket.Create(new CreateTicketModel
            {
                Title = TicketTitle,
                CandidateId = Person.CandidateId,
                JobId = Job.JobId,
                AssignedToUserId = ctx.Users[AssigneeAt(at)],
                CustomFieldValues = values,
            });
            _ticketId = ticket.Id;
            ctx.Stats.Tickets++;
        });
    }

    private void SchedulePublicApplication(SeedContext ctx)
    {
        var rng = ctx.Rng;
        var job = Job.Definition;
        var at = AppliedAt;
        var ip = $"203.0.113.{rng.Next(2, 250)}";
        var session = NewGuid(rng);
        var questions = Job.QuestionFieldIds.ToList();
        var answers = new Dictionary<Guid, string?>
        {
            [ctx.CustomFields["workauth"]] = rng.Pick(Pools.WorkAuthorization),
            [ctx.CustomFields["notice"]] = rng.Pick(Pools.NoticePeriods),
            [ctx.CustomFields["why"]] = $"I've followed {ctx.Profile.CompanyName} for a while and the {job.Title} role lines up with what I've been doing at {Person.CurrentCompany}.",
            [ctx.CustomFields["salary"]] = SalaryExpectation(rng).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        var demographic = rng.PickWeighted<string>([("submit", 60), ("decline", 15), ("none", 25)]);
        var demographicJson = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["gender"] = rng.PickWeighted(Pools.Gender),
            ["race_ethnicity"] = rng.PickWeighted(Pools.RaceEthnicity),
            ["veteran_status"] = rng.PickWeighted(Pools.Veteran),
            ["disability_status"] = rng.PickWeighted(Pools.Disability),
        });

        // Career-site funnel: started, each question viewed + answered, submitted.
        var funnelStart = at.AddMinutes(-3 - questions.Count * 2 - rng.Next(0, 6));
        ctx.Timeline.At(funnelStart, $"{Title}: opens application form", async () =>
        {
            ctx.AsAnonymous(ip);
            await ctx.Application.RecordFunnelEvents(Job.JobId, Funnel(session, ApplicationFunnelEventTypeConstants.Started));
        });
        for (var q = 0; q < questions.Count; q++)
        {
            var fieldId = questions[q];
            ctx.Timeline.At(funnelStart.AddMinutes(1 + q * 2), $"{Title}: answers question {q + 1}", async () =>
            {
                ctx.AsAnonymous(ip);
                await ctx.Application.RecordFunnelEvents(Job.JobId, new RecordFunnelEventsAnonymousApplicationModel
                {
                    Events =
                    [
                        new FunnelEventModel { SessionId = session, CustomFieldId = fieldId, EventType = ApplicationFunnelEventTypeConstants.QuestionViewed },
                        new FunnelEventModel { SessionId = session, CustomFieldId = fieldId, EventType = ApplicationFunnelEventTypeConstants.QuestionAnswered },
                    ],
                });
            });
        }

        ctx.Timeline.At(at, $"{Title} applies to {job.Title} on the career site", async () =>
        {
            ctx.AsAnonymous(ip);
            var ticket = await ctx.Application.Submit(Job.JobId, new SubmitApplicationModel
            {
                FirstName = Person.FirstName,
                LastName = Person.LastName,
                Email = Person.Email,
                Phone = Person.Phone,
                Answers = questions.ToDictionary(x => x, x => answers.GetValueOrDefault(x)),
                OptOutOfIntegrityChecks = false,
            });
            _ticketId = ticket.Id;
            if (Person.CandidateId == Guid.Empty) ctx.Stats.Candidates++;
            Person.CandidateId = ticket.CandidateId;
            ctx.Stats.Tickets++;
            ctx.Stats.PublicApplications++;
            // The public form only knows a name, so the service titled the ticket with it; give it the headline.
            ctx.As(Job.RecruiterAt(at));
            await ctx.Ticket.Update(_ticketId, new UpdateTicketModel { Title = TicketTitle, AssignedToUserId = null });
            ctx.AsAnonymous(ip);
            await ctx.Application.RecordFunnelEvents(Job.JobId, Funnel(session, ApplicationFunnelEventTypeConstants.Submitted));
            await UploadResume(ctx);
            if (demographic == "submit") await ctx.Demographic.Submit(Person.CandidateId, new SubmitDemographicModel { ResponsesJson = demographicJson });
            else if (demographic == "decline") await ctx.Demographic.Decline(Person.CandidateId);
        });

        if (rng.Chance(0.8)) SendEmail(ctx, ctx.Business(at.AddHours(1 + rng.Next(0, 20))), "received", onlyIfStillAt: StageRole.Applied);
    }

    private void ScheduleInterviews(SeedContext ctx, int interviewIndex, string skill)
    {
        var rng = ctx.Rng;
        var entered = Moves[interviewIndex].At;
        var leave = interviewIndex + 1 < Moves.Count ? Moves[interviewIndex + 1].At : EndAt;
        var span = ((leave ?? ctx.Latest) - entered).TotalDays;
        var scheduler = Job.Definition.CoordinatorKey ?? Job.RecruiterAt(entered);
        var pool = Job.PanelPool;
        var participants = rng.Sample(pool, Math.Min(pool.Count, rng.Next(2, 4)));

        switch (Outcome)
        {
            case Outcome.InterviewUpcoming:
                {
                    var at = Staff(ctx, entered.AddDays(span * 0.4), entered);
                    var start = ctx.FutureBusinessSlot(1, 7);
                    ctx.Timeline.At(at, $"{Title}: schedule upcoming interview", async () =>
                    {
                        ctx.As(scheduler);
                        var panel = await CreatePanel(ctx, start, participants);
                        await CreateKit(ctx, panel.Id, skill);
                    });
                    return;
                }
            case Outcome.InterviewSlotOffered or Outcome.InterviewSelfScheduled:
                {
                    var at = Staff(ctx, entered.AddDays(span * 0.25), entered);
                    var options = Enumerable.Range(0, 3).Select(_ => ctx.FutureBusinessSlot(2, 9)).Distinct().OrderBy(x => x).ToList();
                    var expires = DateTime.UtcNow.Date.AddDays(rng.Next(4, 8)).AddHours(23);
                    string? token = null;
                    List<Guid> optionIds = [];
                    ctx.Timeline.At(at, $"{Title}: send self-scheduling link", async () =>
                    {
                        ctx.As(scheduler);
                        var offer = await ctx.SlotOffer.Create(_ticketId, new SaveInterviewSlotOfferModel
                        {
                            ExpiresAt = expires,
                            ParticipantUserIds = participants.Select(x => ctx.Users[x]).ToList(),
                            Options = options.Select(x => new InterviewSlotOptionInputModel { Start = x, End = x.AddMinutes(60) }).ToList(),
                        });
                        token = offer.Token;
                        optionIds = offer.Options.Select(x => x.Id).ToList();
                    });
                    if (Outcome == Outcome.InterviewSelfScheduled)
                    {
                        var pick = ctx.Clamp(at.AddHours(3 + rng.Next(0, 30)));
                        ctx.Timeline.At(pick, $"{Title}: picks an interview slot", async () =>
                        {
                            ctx.AsAnonymous($"203.0.113.{rng.Next(2, 250)}");
                            await ctx.SlotOffer.SelectSlot(token!, new SelectInterviewSlotModel { InterviewSlotOptionId = rng.Pick(optionIds) });
                            ctx.Stats.InterviewPanels++;
                        });
                        ctx.Timeline.At(ctx.Business(pick.AddHours(1)), $"{Title}: prepare interview kit", async () =>
                        {
                            ctx.As(scheduler);
                            var panel = (await ctx.Interview.List(_ticketId)).Items.Single();
                            await CreateKit(ctx, panel.Id, skill);
                        });
                    }
                    return;
                }
        }

        // Everything else: the interview already happened.
        var scheduleAt = Staff(ctx, entered.AddDays(Math.Min(1, span * 0.12)), entered);
        var panelStart = ctx.PastBusinessSlot(entered.AddDays(span * 0.45));
        if (panelStart <= scheduleAt) panelStart = scheduleAt.AddHours(3);
        if (panelStart > ctx.Latest.AddHours(-3)) panelStart = ctx.Latest.AddHours(-3 - rng.Next(0, 20));
        var reschedule = span >= 6 && rng.Chance(0.2);
        ctx.Timeline.At(scheduleAt, $"{Title}: schedule interview", async () =>
        {
            ctx.As(scheduler);
            if (reschedule)
            {
                // First slot fell through - cancelled and rebooked, kept on the record.
                var first = await CreatePanel(ctx, panelStart.AddDays(-1), participants);
                await ctx.Interview.Cancel(_ticketId, new CancelInterviewSchedulingModel { PanelId = first.Id });
            }
            var panel = await CreatePanel(ctx, panelStart, participants);
            await CreateKit(ctx, panel.Id, skill);
        });

        var panelEnd = panelStart.AddMinutes(90);
        for (var p = 0; p < participants.Count; p++)
        {
            var interviewer = participants[p];
            var mode = Outcome switch
            {
                Outcome.InterviewFeedbackPending => p == 0 ? "submit" : p == 1 ? "draft" : "none",
                _ => "submit",
            };
            if (mode == "none") continue;
            var positive = Positive ? rng.Chance(0.85) : rng.Chance(0.2);
            var at = ctx.Clamp(panelEnd.AddHours(1 + rng.NextDouble() * Math.Max(2, span * 24 * 0.25)));
            if (leave != null && at >= leave) at = leave.Value.AddMinutes(-30 - p * 10);
            if (at <= panelEnd) at = panelEnd.AddMinutes(20 + p * 5);
            ctx.Timeline.At(at, $"{Title}: {interviewer} scorecard ({mode})", async () =>
            {
                ctx.As(interviewer);
                var kit = await ctx.InterviewKit.Get((await ctx.Interview.List(_ticketId)).Items.Single(x => x.Status == InterviewPanelStatusConstants.Scheduled).Id);
                await ctx.ScorecardSubmission.CreateOrUpdateMine(kit.Id, new SaveScorecardSubmissionModel
                {
                    OverallRecommendation = mode == "draft" && rng.Chance(0.5) ? null : Rating(rng, positive),
                    GeneralNotes = Pools.Fill(rng.Pick(positive ? Pools.ScorecardPositive : Pools.ScorecardNegative), rng, skill),
                    Ratings = kit.FocusAttributeIds.Select(x => new ScorecardSubmissionRatingModel { ScorecardAttributeId = x, Rating = Rating(rng, positive) }).ToList(),
                    Answers = kit.CustomQuestions.Select(x => new ScorecardSubmissionAnswerModel { CustomQuestionId = x.Id, AnswerText = positive ? "Clear, well-structured answer with concrete examples." : "Answer stayed high level; follow-ups didn't add much." }).ToList(),
                });
                if (mode == "submit")
                {
                    await ctx.ScorecardSubmission.SubmitMine(kit.Id);
                    ctx.Stats.ScorecardsSubmitted++;
                }
            });
        }

        // Debrief note from the hiring manager when the interview stage is decided.
        if (leave != null && Outcome != Outcome.Withdrew)
        {
            var hm = Job.Definition.HiringManagerKey;
            var advancing = Moves.Count > interviewIndex + 1;
            ctx.Timeline.At(leave.Value.AddMinutes(-15), $"{Title}: debrief note", async () =>
                await Note(ctx, Pools.Fill(rng.Pick(advancing ? Pools.InterviewPositiveNotes : Pools.InterviewNegativeNotes), rng, skill), hm));
        }
    }

    private void ScheduleOffer(SeedContext ctx, DateTime entered)
    {
        var rng = ctx.Rng;
        var job = Job.Definition;
        var span = ((EndAt ?? ctx.Latest) - entered).TotalDays;
        DateTime At(double fraction) => ctx.Clamp(entered.AddDays(span * fraction));
        var recruiter = Job.RecruiterAt(entered);
        var admin = ctx.AdminKey;
        var amount = OfferAmount(rng, job);
        var startDate = Outcome.IsActive() || EndAt == null || EndAt.Value.AddDays(28) > DateTime.UtcNow
            ? ctx.FutureBusinessSlot(18, 45).Date
            : EndAt.Value.AddDays(rng.Next(21, 35)).Date;
        Guid offerId = Guid.Empty;
        string? token = null;

        (string Action, double Fraction)[] stages = Outcome switch
        {
            Outcome.OfferDraft => [("create", 0.35)],
            Outcome.OfferPendingApproval => [("create", 0.15), ("submit", 0.4)],
            Outcome.OfferApproved => [("create", 0.1), ("submit", 0.25), ("approve", 0.6)],
            Outcome.OfferExtended => [("create", 0.05), ("submit", 0.12), ("approve", 0.3), ("extend", 0.4)],
            Outcome.OfferRevised => [("create", 0.05), ("submit", 0.12), ("reject", 0.35), ("recreate", 0.6)],
            Outcome.Hired => [("create", 0.05), ("submit", 0.12), ("approve", 0.3), ("extend", 0.4), ("accept", 0.85)],
            Outcome.OfferDeclined => [("create", 0.05), ("submit", 0.12), ("approve", 0.3), ("extend", 0.4), ("decline", 0.85)],
            Outcome.OfferRescinded => [("create", 0.05), ("submit", 0.12), ("approve", 0.3), ("extend", 0.4), ("rescind", 0.75)],
            _ => [],
        };

        var previous = entered;
        foreach (var (action, fraction) in stages)
        {
            var at = action is "accept" or "decline" ? At(fraction) : Staff(ctx, At(fraction), previous);
            // Strictly after the previous offer step: business-hour snapping can otherwise push e.g.
            // "approve" over a weekend and past "extend".
            if (at <= previous) at = previous.AddMinutes(20 + rng.Next(0, 40));
            at = ctx.Clamp(at);
            previous = at;
            _lastOfferStepAt = at;
            ctx.Timeline.At(at, $"{Title}: offer {action}", async () =>
            {
                switch (action)
                {
                    case "create" or "recreate":
                        ctx.As(recruiter);
                        offerId = (await ctx.Offer.Create(_ticketId, new SaveOfferModel
                        {
                            CompensationAmount = action == "recreate" ? amount - Step(job) : amount,
                            CompensationCurrency = "USD",
                            StartDate = DateTime.SpecifyKind(startDate, DateTimeKind.Utc),
                            OfferLetterTemplateId = ctx.OfferLetterTemplateId,
                        })).Id;
                        ctx.Stats.Offers++;
                        break;
                    case "submit":
                        ctx.As(recruiter);
                        await ctx.Offer.SubmitForApproval(_ticketId, new SubmitForApprovalOfferModel { OfferId = offerId });
                        break;
                    case "approve":
                        ctx.As(admin);
                        await ctx.Offer.Approve(_ticketId, new ApproveOfferModel { OfferId = offerId });
                        break;
                    case "reject":
                        ctx.As(admin);
                        await ctx.Offer.Reject(_ticketId, new RejectOfferModel { OfferId = offerId, RejectionReason = "Above the approved band for this level - please revise." });
                        break;
                    case "extend":
                        ctx.As(recruiter);
                        token = (await ctx.Offer.Extend(_ticketId, new ExtendOfferModel { OfferId = offerId })).Token;
                        break;
                    case "accept":
                        ctx.AsAnonymous($"203.0.113.{rng.Next(2, 250)}");
                        await ctx.Offer.Accept(token!, new AcceptOfferModel { SignedByName = Person.FullName });
                        break;
                    case "decline":
                        ctx.AsAnonymous($"203.0.113.{rng.Next(2, 250)}");
                        await ctx.Offer.Decline(token!, new DeclineOfferModel
                        {
                            OfferDeclineReasonId = ctx.OfferDeclineReasons[rng.Pick(new[] { "Accepted a competing offer", "Compensation", "Counter-offer from current employer", "Relocation" })],
                        });
                        break;
                    case "rescind":
                        ctx.As(recruiter);
                        await ctx.Offer.Rescind(_ticketId, new RescindOfferModel { OfferId = offerId, RescindedReason = "Role re-scoped after a team reorganisation." });
                        break;
                }
            });
        }
    }

    private void ScheduleEnding(SeedContext ctx, string skill)
    {
        var rng = ctx.Rng;
        if (EndAt is not { } end) return;
        // Never close the story before its own last offer step (candidate reply etc.).
        if (_lastOfferStepAt is { } lastOffer && lastOffer >= end) end = lastOffer.AddMinutes(30 + rng.Next(0, 90));
        var last = Moves[^1].Role;
        var recruiter = Job.RecruiterAt(end);

        switch (Outcome)
        {
            case Outcome.Hired:
                ctx.Timeline.At(end, $"{Title}: hired", async () =>
                {
                    ctx.As(recruiter);
                    await ctx.Ticket.MoveStage(_ticketId, new MoveTicketStageModel
                    {
                        StageId = Job.Pipeline[StageRole.Hired],
                        OpeningId = Job.TakeOpening(),
                        Note = "Offer signed - welcome aboard!",
                    });
                    ctx.Stats.Hires++;
                });
                SendEmail(ctx, end.AddMinutes(30), "welcome");
                break;

            case Outcome.OfferDeclined:
                ctx.Timeline.At(end, $"{Title}: declined offer", async () =>
                {
                    ctx.As(recruiter);
                    await Note(ctx, "Candidate declined our offer - went with a competing offer. Parting on good terms; keep warm for future roles.", recruiter);
                    await ctx.Ticket.MoveStage(_ticketId, new MoveTicketStageModel { StageId = Job.Pipeline[StageRole.Withdrawn], OutcomeReasonId = ctx.WithdrawReasons["other-offer"] });
                    await ctx.Candidate.AddTag(Person.CandidateId, new AddCandidateTagModel { Tag = "Silver medalist" });
                });
                break;

            case Outcome.OfferRescinded:
                Reject(ctx, end, "rescinded", recruiter, email: null);
                break;

            case Outcome.Withdrew:
                ctx.Timeline.At(end, $"{Title}: withdrew", async () =>
                {
                    ctx.As(recruiter);
                    var reason = rng.PickWeighted<string>([("personal", 3), ("comp", 2), ("unresponsive", 3), ("other-offer", 3)]);
                    await Note(ctx, reason == "unresponsive"
                        ? "Three follow-ups over two weeks with no reply - closing out."
                        : "Candidate emailed to withdraw from the process. Thanked them for their time.", recruiter);
                    await ctx.Ticket.MoveStage(_ticketId, new MoveTicketStageModel { StageId = Job.Pipeline[StageRole.Withdrawn], OutcomeReasonId = ctx.WithdrawReasons[reason] });
                });
                break;

            case Outcome.ClosedOut:
                Reject(ctx, end, "closed", recruiter, rng.Chance(0.9) ? "closed" : null);
                break;

            default: // Rejected*
                {
                    var reason = last switch
                    {
                        StageRole.Applied => rng.PickWeighted<string>([("experience", 5), ("skills", 4), ("location", 2), ("comp", 1)]),
                        StageRole.Screen => rng.PickWeighted<string>([("comp", 3), ("skills", 3), ("experience", 3), ("location", 1)]),
                        StageRole.Assessment => rng.Chance(0.7) ? "bar" : "skills",
                        _ => rng.Chance(0.6) ? "bar" : "other-candidate",
                    };
                    var actor = last is StageRole.Interview or StageRole.Assessment ? Job.Definition.HiringManagerKey : recruiter;
                    // ~20% never get told - they surface on the "guaranteed outcome notification" list.
                    var template = rng.Chance(0.8) ? (last is StageRole.Applied or StageRole.Screen ? "reject-early" : "reject-late") : null;
                    Reject(ctx, end, reason, actor, template);
                    break;
                }
        }
    }

    private void Reject(SeedContext ctx, DateTime at, string reasonKey, string actor, string? email)
    {
        ctx.Timeline.At(at, $"{Title}: rejected ({reasonKey})", async () =>
        {
            ctx.As(actor);
            await ctx.Ticket.MoveStage(_ticketId, new MoveTicketStageModel
            {
                StageId = Job.Pipeline[StageRole.Rejected],
                OutcomeReasonId = ctx.RejectReasons[reasonKey],
            });
        });
        if (email != null) SendEmail(ctx, ctx.Business(at.AddHours(1 + ctx.Rng.Next(0, 30))), email);
    }

    // ------------------------------------------------------------------ helpers

    private void SendEmail(SeedContext ctx, DateTime at, string templateKey, StageRole? onlyIfStillAt = null)
    {
        at = ctx.Clamp(at);
        ctx.Timeline.At(at, $"{Title}: e-mail '{templateKey}'", async () =>
        {
            var sender = Job.RecruiterAt(at);
            ctx.As(sender);
            if (onlyIfStillAt != null)
            {
                var current = await ctx.TenantContext.Ticket.AsNoTracking().Where(x => x.Id == _ticketId).Select(x => x.CurrentStageId).SingleAsync();
                if (current != Job.Pipeline[onlyIfStillAt.Value]) return;
            }
            await ctx.TicketEmail.Send(_ticketId, new SendTicketEmailModel { EmailTemplateId = ctx.EmailTemplates[templateKey] });
            ctx.Stats.Emails++;
        });
    }

    private async Task Note(SeedContext ctx, string body, string authorKey)
    {
        ctx.As(authorKey);
        await ctx.Candidate.AddNote(Person.CandidateId, new AddCandidateNoteModel { Body = body });
        ctx.Stats.Notes++;
    }

    private async Task<InterviewPanelModel> CreatePanel(SeedContext ctx, DateTime start, IReadOnlyList<string> participants)
    {
        var onsite = Job.Pipeline.Has(StageRole.Assessment) || ctx.Rng.Chance(0.4);
        var panel = await ctx.Interview.Create(_ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = start,
            ScheduledEnd = start.AddMinutes(onsite ? 120 : 60),
            Location = onsite ? "HQ - Room 4B / Zoom for remote panelists" : "Zoom (link in calendar invite)",
            Notes = onsite ? "Onsite loop: technical deep-dive, then values conversation with the hiring manager." : "Video interview with the hiring team.",
            ParticipantUserIds = participants.Select(x => ctx.Users[x]).ToList(),
        });
        ctx.Stats.InterviewPanels++;
        return panel;
    }

    private async Task<Guid> CreateKit(SeedContext ctx, Guid panelId, string skill)
    {
        var focus = ctx.Rng.Sample(Job.ScorecardAttributeIds, Math.Min(Job.ScorecardAttributeIds.Count, ctx.Rng.Next(3, 6)));
        var kit = await ctx.InterviewKit.Create(panelId, new SaveInterviewKitModel
        {
            Name = $"{Job.Definition.Title} - interview kit",
            FocusAttributeIds = focus,
            CustomQuestions =
            [
                new SaveCustomQuestionModel { Text = $"Tell us about a project where you relied heavily on {skill}. What would you do differently?", ScorecardAttributeId = focus.FirstOrDefault() },
                new SaveCustomQuestionModel { Text = "What are you looking for in your next team?" },
            ],
        });
        return kit.Id;
    }

    private static ScorecardRatingConstants Rating(Rng rng, bool positive) => positive
        ? rng.PickWeighted<ScorecardRatingConstants>([(ScorecardRatingConstants.StrongYes, 3), (ScorecardRatingConstants.Yes, 6), (ScorecardRatingConstants.No, 1)])
        : rng.PickWeighted<ScorecardRatingConstants>([(ScorecardRatingConstants.StrongNo, 2), (ScorecardRatingConstants.No, 6), (ScorecardRatingConstants.Yes, 2)]);

    private decimal SalaryExpectation(Rng rng)
    {
        var d = Job.Definition;
        var value = d.CompensationMin + (d.CompensationMax - d.CompensationMin) * (decimal)(0.2 + rng.NextDouble() * 1.0);
        return RoundPay(value, d.CompensationPeriod);
    }

    // Hourly pay rounds to the dollar, daily and weekly rates to the nearest 50, salaries to the nearest 1,000.
    private static decimal RoundPay(decimal value, CompensationPeriodConstants period) => period switch
    {
        CompensationPeriodConstants.Hourly => Math.Round(value, 0),
        CompensationPeriodConstants.Daily or CompensationPeriodConstants.Weekly => Math.Round(value / 50m) * 50m,
        _ => Math.Round(value / 1000m) * 1000m,
    };

    private static decimal OfferAmount(Rng rng, DemoJob d)
    {
        var value = d.CompensationMin + (d.CompensationMax - d.CompensationMin) * (decimal)(0.3 + rng.NextDouble() * 0.6);
        return d.CompensationPeriod == CompensationPeriodConstants.Hourly ? Math.Round(value * 2, 0) / 2 : RoundPay(value, d.CompensationPeriod);
    }

    private static decimal Step(DemoJob d) => d.CompensationPeriod switch
    {
        CompensationPeriodConstants.Hourly => 1m,
        CompensationPeriodConstants.Daily => 50m,
        CompensationPeriodConstants.Weekly => 100m,
        _ => 5000m,
    };

    private static RecordFunnelEventsAnonymousApplicationModel Funnel(Guid session, ApplicationFunnelEventTypeConstants type)
        => new() { Events = [new FunnelEventModel { SessionId = session, EventType = type }] };

    public static Guid NewGuid(Rng rng)
    {
        var bytes = new byte[16];
        for (var i = 0; i < 16; i += 4) BitConverter.GetBytes(rng.NextUInt()).CopyTo(bytes, i);
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    private async Task UploadResume(SeedContext ctx)
    {
        if (string.IsNullOrWhiteSpace(ctx.Options.ResumeStoragePath)) return;
        var d = Job.Definition;
        var pdf = ResumePdf.Build(Person, d, ctx.Rng);
        await ctx.Candidate.UploadResume(Person.CandidateId, new UploadCandidateResumeModel
        {
            FileBytes = pdf,
            FileExtension = ".pdf",
            FileName = $"{Person.FirstName}_{Person.LastName}_Resume.pdf".Replace(" ", "_"),
        });
    }
}
