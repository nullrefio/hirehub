using Nullref.HireHub.MockData.Simulation;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 67a: placements that fall off, so the fall-off report (Analytics, Placement outcomes) has all three parties, a rate, a monthly trend and group rows to show. Six back-dated requisitions are created for the healthcare demo tenant (the same
/// mechanism as <see cref="SpreadStory"/> and <see cref="ClientScorecardStory"/>: the recruiter creates the job, the administrator approves the opening, the recruiter opens it, the nurse is moved Interview, Offer, Hired and the assignment is recorded from the job's dates),
/// each hired about two weeks before its start. Four are then cancelled before they start and two are ended early, each a few days or weeks later, through the real <see cref="AssignmentService"/> with a party and a reason from the seven seeded defaults (looked up
/// by name). With the one placement <see cref="AssignmentStory"/> already ends early (Facility, Census low) that makes seven fall-offs: Clinician 3 (found another job, did not show, personal or family), Facility 3 (facility cancelled the need, census low,
/// terminated for cause) and Agency 1 (failed compliance), spread over three recruiters, three clients and several specialties.
/// <para>
/// <b>Why back-dated.</b> The report counts a cancelled placement in the month of its planned start and only once that start is past ("due to start"), but the service only lets a placement be cancelled before it starts and ended early while it runs. So the steps run at their own
/// simulated moments, and <see cref="SimulatedAssignmentService"/> reads "today" from the simulation clock; the cancel is recorded a few days before the planned start (and <c>CancelledAt</c> is stamped by the clock like every other timestamp). The planned starts fall in July,
/// August, September and October, which lifts July and October to five placements due to start (the report withholds a month under five) next to the busy August and September. Group rows: by recruiter every group is above five, by client Columbia Gorge has one fall-off in nine,
/// and by specialty most rows stay under five and show "&lt;5".
/// </para>
/// Cancelled placements drop out of heads on billing and booked GP (the Chunk 67a rule); the two ended early stop at their last day worked, both in the past, so they add two ended assignments (no extensions) to the 12-month extension rate. They carry no rates. Uses no random
/// numbers, so it never shifts the seed. Other tenants have no assignments.
/// </summary>
public static class FallOffStory
{
    private sealed record Spec(
        string Title, string Facility, string Location, string Specialty, string Recruiter, string Shift,
        string First, string Last, int StartedDaysAgo, int Weeks, int HiredDaysBeforeStart,
        AssignmentCancelledByConstants By, string ReasonName, string Note,
        // Cancel: the cancel is recorded this many days before the start. EndEarly: the last day worked is this many days after the start (the end is recorded the next day).
        bool EndsEarly, int Days);

    private static readonly Spec[] Specs =
    [
        new("Registered Nurse - Telemetry Backfill (13-week contract)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Telemetry", "luis", "Days 3x12",
            "Rowan", "Ellery", 101, 13, 13, AssignmentCancelledByConstants.Clinician, "Found another job", "Took a longer contract closer to home before the start date", false, 6),
        new("Registered Nurse - Med/Surg Float (13-week contract)", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Med/Surg", "mara", "Nights 3x12",
            "Tamsin", "Okonkwo", 94, 13, 12, AssignmentCancelledByConstants.Facility, "Facility cancelled the need", "The unit closed the requisition after a budget freeze", false, 4),
        new("Registered Nurse - Med/Surg Clinic Cover (13-week contract)", "Cedar Grove Vancouver Clinic", "Vancouver, WA", "Med/Surg", "luis", "Days 5x8",
            "Isidore", "Vance", 91, 13, 14, AssignmentCancelledByConstants.Clinician, "Did not show", "Did not report on the confirmed start day and stopped returning calls", false, 1),
        new("Registered Nurse - PACU Cover (13-week contract)", "Cedar Grove Riverside Medical Center", "Portland, OR", "PACU", "mara", "Days 4x10",
            "Calista", "Moreau", 87, 13, 13, AssignmentCancelledByConstants.Facility, "Terminated for cause", "Sent home after a medication-handling incident in the second week", true, 33),
        new("Travel Physical Therapist - Outpatient Orthopedics Cover (13-week contract)", "Cedar Grove Rehabilitation Centre", "Portland, OR", "Outpatient Orthopedics", "devon", "Days 5x8",
            "Ansel", "Rydell", 52, 13, 14, AssignmentCancelledByConstants.Clinician, "Personal or family", "Family emergency out of state; left after three weeks", true, 20),
        new("Travel Physical Therapist - Acute Care Cover (13-week contract)", "Cedar Grove Rehabilitation Centre", "Portland, OR", "Acute Care", "devon", "Days 5x8",
            "Linnea", "Strand", 17, 13, 12, AssignmentCancelledByConstants.Agency, "Failed compliance", "Licence verification came back unmatched; we could not clear her to start", false, 3),
    ];

    /// <summary>The assignment service with "today" read from the simulation clock, so a back-dated step sees a placement as Scheduled or Active the way it really was on that day.</summary>
    private sealed class SimulatedAssignmentService(ServiceConfiguration config, JobAuthorizationService jobAuth, AuditService audit, SimulationClock clock) : AssignmentService(config, jobAuth, audit)
    {
        protected override DateOnly Today() => DateOnly.FromDateTime(clock.Now);
    }

    private sealed class State
    {
        public Guid TicketId;
    }

    public static void Schedule(SeedContext ctx)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        // The tenant did not exist before its simulated signup: never hire earlier than two days after it.
        var earliest = DateTime.SpecifyKind(ctx.Latest.Date.AddDays(-ctx.Profile.TenantAgeDays + 2), DateTimeKind.Utc).AddHours(9);
        var today = ctx.Latest.Date;
        foreach (var spec in Specs)
        {
            var state = new State();
            var start = today.AddDays(-spec.StartedDaysAgo);
            var hireAt = start.AddDays(-spec.HiredDaysBeforeStart).AddHours(15);
            if (hireAt < earliest)
                hireAt = earliest;

            var fateAt = spec.EndsEarly ? start.AddDays(spec.Days + 1).AddHours(10) : start.AddDays(-spec.Days).AddHours(10);
            ctx.Timeline.At(hireAt, $"{spec.First} {spec.Last}: hired for {spec.Title}", () => Hire(ctx, spec, state, start));
            ctx.Timeline.At(fateAt, spec.EndsEarly ? $"{spec.First} {spec.Last}: placement ended early" : $"{spec.First} {spec.Last}: placement cancelled before the start",
                () => Fall(ctx, spec, state, start));
        }

        // The very last step of the timeline (ties run in scheduling order, after the other late stories): say what the assignment table holds.
        ctx.Timeline.At(ctx.Latest, "Fall-offs: read back the assignment table", () => LogSummary(ctx));
    }

    private static SimulatedAssignmentService Assignments(SeedContext ctx) => new(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit, ctx.Clock);

    private static async Task Hire(SeedContext ctx, Spec spec, State state, DateTime startDate)
    {
        var assignments = Assignments(ctx);
        var start = DateOnly.FromDateTime(startDate);
        var pipeline = ctx.Pipelines["default"];

        ctx.As(spec.Recruiter);
        var job = await ctx.Job.Create(new CreateJobModel
        {
            Title = spec.Title,
            PipelineId = pipeline.PipelineId,
            Description = "A 13-week travel assignment that was ordered, filled and then called off before or during the contract.",
            Location = spec.Location,
            Specialty = spec.Specialty,
            Facility = spec.Facility,
            FacilityId = ctx.FacilityIdFor(spec.Facility),
            Summary = "Thirteen weeks.",
            EmploymentType = "Contract",
            StartDate = DateTime.SpecifyKind(startDate, DateTimeKind.Utc),   // Utc: Npgsql refuses an Unspecified DateTime for timestamptz
            DurationWeeks = spec.Weeks,
            Shift = spec.Shift,
        });
        await ctx.Job.SetRecruiter(job.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[spec.Recruiter] });
        await ctx.Job.CreateOpening(job.Id, new CreateOpeningModel());

        ctx.As(ctx.AdminKey);
        foreach (var opening in (await ctx.Job.ListOpenings(job.Id)).Items)
            await ctx.Job.ApproveOpening(job.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });

        ctx.As(spec.Recruiter);
        await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        var openingId = (await ctx.Job.ListOpenings(job.Id)).Items.First(x => x.FilledByTicketId == null).Id;
        var email = $"{spec.First}.{spec.Last}.falloff@example.com".ToLowerInvariant();
        var candidate = await ctx.Candidate.Create(new CreateCandidateModel { FirstName = spec.First, LastName = spec.Last, Email = email, Source = "Agency database" });
        var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = $"{spec.First} {spec.Last}", CandidateId = candidate.Id, JobId = job.Id, AssignedToUserId = ctx.Users[spec.Recruiter] });
        state.TicketId = ticket.Id;

        // The workflow only allows the pipeline's own steps: Interview and Offer, then Hired (the Hired move takes the opening).
        foreach (var role in new[] { StageRole.Interview, StageRole.Offer })
            await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[role] });
        await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[StageRole.Hired], OpeningId = openingId, Note = "Placed." });

        // The hire effect is configured in Finishing (later), so record the assignment from the job's dates by hand, like the other placement stories.
        ctx.As(spec.Recruiter);
        if ((await assignments.GetForTicket(ticket.Id)).Assignment == null)
        {
            await assignments.Create(ticket.Id, new CreateAssignmentModel
            {
                Facility = spec.Facility, FacilityId = ctx.FacilityIdFor(spec.Facility), Shift = spec.Shift,
                StartDate = start, EndDate = AssignmentRules.EndFromWeeks(start, spec.Weeks), GuaranteedHoursPerWeek = 36m,
            });
        }
    }

    private static async Task Fall(SeedContext ctx, Spec spec, State state, DateTime startDate)
    {
        var assignments = Assignments(ctx);
        ctx.As(spec.Recruiter);

        // Who called it off and why come from the seeded catalog, by name (the service installs the defaults on first list).
        var reasons = await new AssignmentCancellationReasonService(ctx.ServiceConfig, ctx.Audit).List(false);
        var reason = reasons.Items.Single(x => x.Name == spec.ReasonName);

        if (spec.EndsEarly)
        {
            await assignments.EndEarly(state.TicketId, new EndAssignmentEarlyModel
            {
                LastDay = DateOnly.FromDateTime(startDate).AddDays(spec.Days), Reason = spec.Note, CancelledBy = spec.By, CancellationReasonId = reason.Id,
            });
            return;
        }

        await assignments.Cancel(state.TicketId, new CancelAssignmentModel { Reason = spec.Note, CancelledBy = spec.By, CancellationReasonId = reason.Id });
    }

    private static async Task LogSummary(SeedContext ctx)
    {
        var today = AssignmentRules.TodayUtc();
        var rows = await ctx.TenantContext.Assignment.AsNoTracking().Select(x => new { x.StartDate, x.Status, x.CancelledBy }).ToListAsync();
        var due = rows.Where(x => x.StartDate <= today).ToList();
        var fell = due.Where(x => AssignmentRules.IsFallOff(x.Status)).ToList();
        ctx.Logger.LogInformation(
            "Fall-offs: {Fell} of {Due} placements due to start fell off ({Before} cancelled before the start, {After} ended early); by party Clinician {Clinician}, Facility {Facility}, Agency {Agency}, not recorded {Unknown}.",
            fell.Count, due.Count, fell.Count(x => AssignmentRules.FellOffBeforeStart(x.Status)), fell.Count(x => !AssignmentRules.FellOffBeforeStart(x.Status)),
            fell.Count(x => x.CancelledBy == AssignmentCancelledByConstants.Clinician), fell.Count(x => x.CancelledBy == AssignmentCancelledByConstants.Facility),
            fell.Count(x => x.CancelledBy == AssignmentCancelledByConstants.Agency), fell.Count(x => x.CancelledBy == null));
    }
}
