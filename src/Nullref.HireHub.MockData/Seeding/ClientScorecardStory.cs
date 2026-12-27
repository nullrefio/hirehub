using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 65a: three clearly different client scorecards for the healthcare demo tenant, built from requisitions that run through the real services at simulated moments over the last 85 days (no random numbers, so the existing seed does not shift).
/// <list type="bullet">
/// <item><b>Cedar Grove Health: fast and converting.</b> Three requisitions of three openings, submitted 1 to 2 days after they open, answered in half a day to a day and a bit, 12 of 18 submittals reach an interview, six start (two extended). Healthy rates.</item>
/// <item><b>Columbia Gorge Health Partners: slow and ignoring.</b> Two requisitions of four openings, first submittal 5 to 6 days after the order, answers 4 to 7 days late and ten submittals never answered, 4 of 26 reach an interview, three start, most openings close unfilled. Thin rates.</item>
/// <item><b>Cedar Grove Rehabilitation Centre: high gross profit, low volume.</b> Two requisitions of five openings in all, six submittals, five starts (two extended) at strong physical-therapy rates.</item>
/// </list>
/// Every contract is short and already over (the booked-GP forecast of Chunk 64a counts live assignments, so nothing here may add to it), which is also what gives the extension rate its ended and extended counts. The seed already holds submittals for the same
/// clients (ApplicationStory), so the volumes here are sized to outweigh them: a median does not move until the new records are the majority. Names come from a fixed list; the email carries "scorecard" so it never collides with another story.
/// </summary>
public static class ClientScorecardStory
{
    private enum Fate { Sent, Reviewing, Declined, Interview, Hired }

    /// <summary>One submittal: days before now that it is sent, days the client takes to answer (ignored for <see cref="Fate.Sent"/>), what comes of it, and for a hire the days the contract is extended by (0 = not).</summary>
    private sealed record Cand(double SentDaysAgo, double AnswerDays, Fate Fate, int ExtendDays = 0);

    private sealed record Req(string Title, string Facility, string Location, string Specialty, string Recruiter, string Shift, double OpenedDaysAgo, int Openings, int StartDaysAgo, int Weeks,
        decimal Pay, decimal Bill, decimal Hours, Cand[] Cands, int CloseUnfilled = 0, double CloseDaysAgo = 0);

    private static readonly Req[] Reqs =
    [
        // ---- Cedar Grove Health: fast and converting ----
        new("Registered Nurse - Step-Down (4-week contract)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Step-Down", "mara", "Days 3x12", 84, 3, 74, 4, 56m, 78m, 36m,
        [
            new(82.8, 0.5, Fate.Hired), new(82.6, 0.8, Fate.Hired, 14), new(82.2, 1.0, Fate.Interview), new(81.8, 0.6, Fate.Interview), new(81.4, 1.2, Fate.Reviewing), new(81.0, 0.9, Fate.Declined),
        ]),
        new("Registered Nurse - Oncology (4-week contract)", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Oncology", "devon", "Days 3x12", 68, 3, 58, 4, 58m, 80m, 36m,
        [
            new(66.5, 0.6, Fate.Hired, 14), new(66.2, 0.9, Fate.Hired), new(65.8, 1.1, Fate.Interview), new(65.3, 0.7, Fate.Interview), new(64.9, 1.0, Fate.Reviewing), new(64.5, 0.8, Fate.Declined),
        ]),
        new("Registered Nurse - Labor and Delivery (4-week contract)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Labor and Delivery", "mara", "Nights 3x12", 54, 3, 46, 4, 54m, 74m, 36m,
        [
            new(52.0, 0.5, Fate.Hired), new(51.7, 0.7, Fate.Hired), new(51.2, 1.2, Fate.Interview), new(50.8, 0.9, Fate.Interview), new(50.4, 0.6, Fate.Reviewing), new(50.0, 1.0, Fate.Declined),
        ]),

        // ---- Columbia Gorge Health Partners: slow and ignoring ----
        new("Registered Nurse - Urgent Care (4-week contract)", "Cedar Grove Vancouver Clinic", "Vancouver, WA", "Urgent Care", "luis", "Days 5x8", 84, 4, 66, 4, 56m, 64m, 36m,
        [
            new(79.0, 5.0, Fate.Hired), new(77.5, 6.0, Fate.Hired), new(75.0, 4.5, Fate.Reviewing), new(72.0, 5.5, Fate.Declined), new(70.0, 6.5, Fate.Reviewing), new(67.0, 4.0, Fate.Declined),
            new(64.0, 7.0, Fate.Reviewing), new(61.0, 5.0, Fate.Declined),
            new(20, 0, Fate.Sent), new(17, 0, Fate.Sent), new(14, 0, Fate.Sent), new(11, 0, Fate.Sent), new(8, 0, Fate.Sent),
        ], CloseUnfilled: 2, CloseDaysAgo: 12),
        new("Registered Nurse - Primary Care (4-week contract)", "Cedar Grove Hood River Clinic", "Hood River, OR", "Primary Care", "luis", "Days 5x8", 66, 4, 46, 4, 56m, 64m, 36m,
        [
            new(60.0, 5.0, Fate.Hired), new(57.0, 6.0, Fate.Interview), new(54.0, 4.5, Fate.Reviewing), new(51.0, 5.5, Fate.Declined), new(47.0, 7.0, Fate.Reviewing), new(43.0, 4.0, Fate.Declined),
            new(39.0, 6.5, Fate.Reviewing), new(35.0, 5.0, Fate.Declined),
            new(19, 0, Fate.Sent), new(16, 0, Fate.Sent), new(13, 0, Fate.Sent), new(10, 0, Fate.Sent), new(7, 0, Fate.Sent),
        ], CloseUnfilled: 3, CloseDaysAgo: 9),

        // ---- Cedar Grove Rehabilitation Centre: high GP, low volume ----
        new("Travel Physical Therapist - Outpatient Orthopedics (8-week contract)", "Cedar Grove Rehabilitation Centre", "Portland, OR", "Outpatient Orthopedics", "devon", "Days 5x8", 85, 3, 76, 8, 62m, 98m, 40m,
        [
            new(82.6, 1.2, Fate.Hired, 14), new(82.3, 1.5, Fate.Hired), new(82.0, 1.8, Fate.Hired), new(81.5, 1.0, Fate.Reviewing),
        ]),
        new("Travel Physical Therapist - Sports Medicine (8-week contract)", "Cedar Grove Rehabilitation Centre", "Portland, OR", "Sports Medicine", "devon", "Days 4x10", 78, 2, 68, 8, 62m, 98m, 40m,
        [
            new(75.4, 1.4, Fate.Hired, 7), new(75.0, 1.7, Fate.Hired),
        ]),
    ];

    private static readonly string[] FirstNames =
    [
        "Odalys", "Bastien", "Corinne", "Dashiell", "Elowen", "Fenwick", "Galina", "Hollis", "Ingrid", "Jarek", "Kalani", "Linnea", "Matteo",
        "Noor", "Orla", "Pascal", "Quinta", "Rafferty", "Saoirse", "Teodor", "Ursula", "Valentin", "Wrenna", "Xavi", "Yara", "Zephyr",
    ];

    private static readonly string[] LastNames =
    [
        "Abernathy", "Brightwater", "Castellan", "Dunmore", "Eastwick", "Fairbairn", "Garrity", "Halloran", "Ironside", "Jessup", "Kestrel", "Lockridge", "Marlowe",
        "Northcott", "Oakhurst", "Pemberton", "Quillfeather", "Radcliffe", "Stonebridge", "Thackeray", "Underhill", "Vanterpool", "Whitcombe", "Yarrow", "Ziegler", "Ashdown",
    ];

    private sealed class State
    {
        public Guid JobId;
        public readonly Dictionary<Cand, (Guid TicketId, Guid CandidateId)> Tickets = [];
    }

    public static void Schedule(SeedContext ctx)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        var index = 0;
        foreach (var req in Reqs)
        {
            var state = new State();
            DateTime At(double daysAgo) => Earlier(ctx.Latest.AddDays(-daysAgo), ctx.Latest.AddMinutes(-12));

            ctx.Timeline.At(At(req.OpenedDaysAgo), $"{req.Title}: requisition comes in", () => Open(ctx, req, state));
            foreach (var cand in req.Cands)
            {
                var name = (FirstNames[index % FirstNames.Length], LastNames[(index * 3 + index / FirstNames.Length) % LastNames.Length]);
                index++;
                ctx.Timeline.At(At(cand.SentDaysAgo), $"{name.Item1} {name.Item2}: submitted ({req.Title})", () => Submit(ctx, req, state, cand, name.Item1, name.Item2));
                if (cand.Fate == Fate.Sent)
                    continue;

                var answered = cand.SentDaysAgo - cand.AnswerDays;
                var status = cand.Fate switch
                {
                    Fate.Reviewing => SubmittalStatusConstants.ClientReviewing,
                    Fate.Declined => SubmittalStatusConstants.Declined,
                    _ => SubmittalStatusConstants.InterviewRequested,
                };
                ctx.Timeline.At(At(answered), $"{name.Item1} {name.Item2}: client answers {status}", () => Respond(ctx, req, state, cand, status));
                if (cand.Fate is not (Fate.Interview or Fate.Hired))
                    continue;

                var interviewAt = answered - 0.2;
                ctx.Timeline.At(At(interviewAt), $"{name.Item1} {name.Item2}: interview", () => Move(ctx, req, state, cand, StageRole.Interview, null));
                if (cand.Fate != Fate.Hired)
                    continue;

                var offerAt = interviewAt - 1.0;
                var hireAt = offerAt - 0.5;
                ctx.Timeline.At(At(offerAt), $"{name.Item1} {name.Item2}: offer", () => Move(ctx, req, state, cand, StageRole.Offer, null));
                ctx.Timeline.At(At(offerAt), $"{name.Item1} {name.Item2}: client accepts", () => Respond(ctx, req, state, cand, SubmittalStatusConstants.Accepted));
                ctx.Timeline.At(At(hireAt), $"{name.Item1} {name.Item2}: hired", () => Hire(ctx, req, state, cand));
                if (cand.ExtendDays > 0)
                {
                    var endDaysAgo = req.StartDaysAgo - (7 * req.Weeks - 1);
                    ctx.Timeline.At(At(endDaysAgo + 7), $"{name.Item1} {name.Item2}: extended", () => Extend(ctx, state, cand));
                }
            }

            if (req.CloseUnfilled > 0)
                ctx.Timeline.At(At(req.CloseDaysAgo), $"{req.Title}: unfilled openings closed", () => CloseUnfilled(ctx, req, state));
        }
    }

    private static DateTime Earlier(DateTime a, DateTime b) => DateTime.SpecifyKind(a < b ? a : b, DateTimeKind.Utc);

    private static async Task Open(SeedContext ctx, Req req, State state)
    {
        var start = DateTime.SpecifyKind(ctx.Latest.Date.AddDays(-req.StartDaysAgo), DateTimeKind.Utc);
        ctx.As(req.Recruiter);
        var job = await ctx.Job.Create(new CreateJobModel
        {
            Title = req.Title,
            PipelineId = ctx.Pipelines["default"].PipelineId,
            Description = "A short travel assignment, ordered by the client and filled (or not) through the agency.",
            Location = req.Location,
            Specialty = req.Specialty,
            Facility = req.Facility,
            FacilityId = ctx.FacilityIdFor(req.Facility),
            Summary = $"{req.Weeks} weeks at {req.Facility}.",
            EmploymentType = "Contract",
            StartDate = start,
            DurationWeeks = req.Weeks,
            Shift = req.Shift,
        });
        state.JobId = job.Id;
        await ctx.Job.SetRecruiter(job.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[req.Recruiter] });
        for (var i = 0; i < req.Openings; i++)
            await ctx.Job.CreateOpening(job.Id, new CreateOpeningModel());

        ctx.As(ctx.AdminKey);
        foreach (var opening in (await ctx.Job.ListOpenings(job.Id)).Items)
            await ctx.Job.ApproveOpening(job.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });

        ctx.As(req.Recruiter);
        await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
    }

    private static async Task Submit(SeedContext ctx, Req req, State state, Cand cand, string first, string last)
    {
        ctx.As(req.Recruiter);
        var candidate = await ctx.Candidate.Create(new CreateCandidateModel { FirstName = first, LastName = last, Email = $"{first}.{last}.scorecard@example.com".ToLowerInvariant(), Source = "Agency database" });
        var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = $"{first} {last}", CandidateId = candidate.Id, JobId = state.JobId, AssignedToUserId = ctx.Users[req.Recruiter] });
        state.Tickets[cand] = (ticket.Id, candidate.Id);

        var details = new SubmittalDetailsModel { Note = "Licensed in the facility's state, credentials verified, available to start on the unit's date." };
        if (ctx.FacilityIdFor(req.Facility) is { } facilityId && ctx.SubmittalContactIds.TryGetValue(facilityId, out var contacts) && contacts.Count > 0)
            details.ClientContactId = contacts[0];
        // The workflow only lets a new application go to Screening first.
        await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = ctx.Pipelines["default"][StageRole.Screen] });
        await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = ctx.Pipelines["default"][StageRole.Submitted], Submittal = details });
    }

    private static async Task Respond(SeedContext ctx, Req req, State state, Cand cand, SubmittalStatusConstants status)
    {
        ctx.As(req.Recruiter);
        var ticketId = state.Tickets[cand].TicketId;
        var latest = (await ctx.Submittals.ListForTicket(ticketId)).Items.FirstOrDefault();
        if (latest == null)
            return;

        await ctx.Submittals.UpdateStatus(ticketId, latest.Id, new UpdateSubmittalStatusModel
        {
            Status = status,
            ResponseNote = status switch
            {
                SubmittalStatusConstants.Declined => "The unit chose a candidate who can start sooner.",
                SubmittalStatusConstants.ClientReviewing => "Acknowledged by the coordinator",
                SubmittalStatusConstants.Accepted => "Facility accepted the candidate for the assignment",
                _ => "Manager would like to interview",
            },
        });
    }

    private static async Task Move(SeedContext ctx, Req req, State state, Cand cand, StageRole role, Guid? openingId)
    {
        ctx.As(req.Recruiter);
        await ctx.Ticket.MoveStage(state.Tickets[cand].TicketId, new MoveTicketStageModel { StageId = ctx.Pipelines["default"][role], OpeningId = openingId });
    }

    private static async Task Hire(SeedContext ctx, Req req, State state, Cand cand)
    {
        var ticketId = state.Tickets[cand].TicketId;
        ctx.As(req.Recruiter);
        var opening = (await ctx.Job.ListOpenings(state.JobId)).Items.First(x => x.FilledByTicketId == null && x.ClosedAt == null);
        await ctx.Ticket.MoveStage(ticketId, new MoveTicketStageModel { StageId = ctx.Pipelines["default"][StageRole.Hired], OpeningId = opening.Id, Note = "Placed." });

        // The hire effect may have recorded the assignment from the job's dates already; if not, record it the same way by hand. The administrator, the only role with ViewRates, then adds the hours and rates.
        ctx.As(ctx.AdminKey);
        var assignments = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var start = DateOnly.FromDateTime(ctx.Latest.Date).AddDays(-req.StartDaysAgo);
        var current = (await assignments.GetForTicket(ticketId)).Assignment
            ?? await assignments.Create(ticketId, new CreateAssignmentModel
            {
                Facility = req.Facility, FacilityId = ctx.FacilityIdFor(req.Facility), Shift = req.Shift, StartDate = start, EndDate = AssignmentRules.EndFromWeeks(start, req.Weeks),
            });
        await assignments.Update(ticketId, new UpdateAssignmentModel
        {
            Facility = current.Facility, FacilityId = current.FacilityId, Shift = current.Shift, StartDate = current.StartDate,
            GuaranteedHoursPerWeek = req.Hours, PayRate = req.Pay, BillRate = req.Bill, RatePeriod = AssignmentRatePeriodConstants.Hourly,
        });
    }

    private static async Task Extend(SeedContext ctx, State state, Cand cand)
    {
        ctx.As(ctx.AdminKey);
        var assignments = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var ticketId = state.Tickets[cand].TicketId;
        var current = (await assignments.GetForTicket(ticketId)).Assignment;
        if (current == null)
            return;

        await assignments.Extend(ticketId, new ExtendAssignmentModel { NewEndDate = current.EndDate.AddDays(cand.ExtendDays), Note = "Unit asked to keep the clinician on" });
    }

    private static async Task CloseUnfilled(SeedContext ctx, Req req, State state)
    {
        ctx.As(req.Recruiter);
        var open = (await ctx.Job.ListOpenings(state.JobId)).Items.Where(x => x.FilledByTicketId == null && x.ClosedAt == null).Take(req.CloseUnfilled).ToList();
        foreach (var opening in open)
            await ctx.Job.CloseOpening(state.JobId, new CloseOpeningModel { OpeningId = opening.Id, CloseReason = "Order cancelled by the client" });
    }
}
