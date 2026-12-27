using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 62a: enough rated placements for the gross-profit roll-up to have something to show (the report withholds any client, facility or recruiter with fewer than five assignments, and the seed had only five assignments
/// in all). Four short travel requisitions are created for the healthcare demo tenant, each with a few nurses hired straight into the Hired stage (so the real <c>CreateAssignment</c> effect records the assignment from the job's dates),
/// and the administrator, the only seeded role with ViewRates, then enters the rates. The mix is on purpose: strong, healthy and thin margins, an hourly and a weekly rate, a placement that got a rate increase when it was
/// extended and one whose extension raised only the bill rate, and a completed one. Chunk 64a adds three more requisitions so the booked-GP forecast has ~15 live assignments ending across the next 13 weeks and enough ended ones (five or more in the last 12 months, three extended) for the expected-extension line to draw without being suppressed. Jobs start in the past so the placements are running now; <c>Starts</c> on My Desk gain these hires, which is why they happen late in the history. Uses no random
/// numbers, so it never shifts the seed. Other tenants have no assignments.
/// </summary>
public static class SpreadStory
{
    private sealed record Extension(decimal? Pay, decimal? Bill);

    private sealed record Hire(string First, string Last, decimal Pay, decimal Bill, AssignmentRatePeriodConstants Period, decimal Hours, Extension? Extend = null);

    private sealed record Spec(string Title, string Facility, string Location, string Specialty, string RecruiterKey, string Shift, int StartedDaysAgo, Hire[] Hires);

    private const AssignmentRatePeriodConstants Hourly = AssignmentRatePeriodConstants.Hourly;
    private const AssignmentRatePeriodConstants Weekly = AssignmentRatePeriodConstants.Weekly;

    private static readonly Spec[] Specs =
    [
        new("Registered Nurse - Telemetry (13-week contract)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Telemetry", "luis", "Days 3x12", 35,
        [
            new("Hannah", "Brandt", 50m, 76m, Hourly, 36m),
            new("Tomas", "Alvarado", 55m, 72m, Hourly, 36m),
            new("Grace", "Whitfield", 58m, 66m, Hourly, 36m),
            new("Naveen", "Pillai", 52m, 68m, Hourly, 40m),
        ]),
        new("Registered Nurse - Emergency Department (13-week contract)", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Emergency Department", "mara", "Nights 3x12", 84,
        [
            new("Sofia", "Marchetti", 56m, 84m, Hourly, 36m, new Extension(58m, 88m)),
            new("Daniel", "Osei", 60m, 70m, Hourly, 36m, new Extension(null, 74m)),
            new("Yuki", "Tanaka", 2100m, 2700m, Weekly, 36m),
        ]),
        new("Travel Physical Therapist - Acute Care (13-week contract)", "Cedar Grove Rehabilitation Centre", "Portland, OR", "Acute Care", "devon", "Days 5x8", 112,
        [
            new("Brianna", "Cole", 62m, 91m, Hourly, 40m, new Extension(null, 95m)),
            new("Marcus", "Delgado", 70m, 80m, Hourly, 40m),
        ]),
        new("Registered Nurse - Clinic (13-week contract)", "Cedar Grove Vancouver Clinic", "Vancouver, WA", "Ambulatory Care", "luis", "Days 5x8", 21,
        [
            new("Amara", "Nwosu", 47m, 66m, Hourly, 36m),
            new("Ethan", "Kowalski", 52m, 62m, Hourly, 36m),
            new("Lena", "Fischer", 44m, 65m, Hourly, 40m),
        ]),
        new("Respiratory Therapist - Critical Care (13-week contract)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Respiratory Therapy", "devon", "Days 3x12", 70,
        [
            new("Priya", "Raman", 54m, 78m, Hourly, 36m),
            new("Callum", "Brewer", 57m, 74m, Hourly, 36m),
        ]),
        new("Registered Nurse - Med/Surg (13-week contract)", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Med/Surg", "mara", "Days 3x12", 50,
        [
            new("Isabel", "Ortega", 51m, 73m, Hourly, 36m, new Extension(null, 70m)),
            new("Jonah", "Whitaker", 53m, 69m, Hourly, 36m),
        ]),
        new("Registered Nurse - PACU (13-week contract)", "Cedar Grove Riverside Medical Center", "Portland, OR", "PACU", "luis", "Days 4x10", 200,
        [
            new("Camille", "Duret", 55m, 79m, Hourly, 40m, new Extension(null, 82m)),
            new("Rashid", "Haddad", 58m, 77m, Hourly, 40m, new Extension(60m, 81m)),
            new("Mei", "Lindgren", 52m, 71m, Hourly, 40m, new Extension(null, 75m)),
            new("Oscar", "Bellamy", 56m, 68m, Hourly, 40m),
        ]),
    ];

    public static void Schedule(SeedContext ctx)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        // After the assignment story (which uses ctx.Latest - 11 minutes) and before Finishing (9 minutes before): one step per requisition, seconds apart.
        var at = ctx.Latest.AddMinutes(-10);
        foreach (var spec in Specs)
        {
            ctx.Timeline.At(at, $"{spec.Title}: record rated placements", () => Record(ctx, spec));
            at = at.AddSeconds(20);
        }
    }

    private static async Task Record(SeedContext ctx, Spec spec)
    {
        var assignments = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var admin = ctx.AdminKey;
        var today = AssignmentRules.TodayUtc();
        var start = today.AddDays(-spec.StartedDaysAgo).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);   // Utc: Npgsql refuses an Unspecified DateTime for timestamptz

        ctx.As(spec.RecruiterKey);
        var job = await ctx.Job.Create(new CreateJobModel
        {
            Title = spec.Title,
            PipelineId = ctx.Pipelines["default"].PipelineId,
            Description = "A 13-week travel assignment that is already running; the rates are on the placements.",
            Location = spec.Location,
            Specialty = spec.Specialty,
            Facility = spec.Facility,
            FacilityId = ctx.FacilityIdFor(spec.Facility),
            Summary = "Thirteen weeks, already started.",
            EmploymentType = "Contract",
            StartDate = start,
            DurationWeeks = 13,
            Shift = spec.Shift,
        });
        await ctx.Job.SetRecruiter(job.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[spec.RecruiterKey] });
        for (var i = 0; i < spec.Hires.Length; i++)
            await ctx.Job.CreateOpening(job.Id, new CreateOpeningModel());

        ctx.As(admin);
        foreach (var opening in (await ctx.Job.ListOpenings(job.Id)).Items)
            await ctx.Job.ApproveOpening(job.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });

        ctx.As(spec.RecruiterKey);
        await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        var openings = (await ctx.Job.ListOpenings(job.Id)).Items.Where(x => x.FilledByTicketId == null).Select(x => x.Id).ToList();
        for (var i = 0; i < spec.Hires.Length; i++)
        {
            var hire = spec.Hires[i];
            ctx.As(spec.RecruiterKey);
            var email = $"{hire.First}.{hire.Last}.spread@example.com".ToLowerInvariant();
            var candidate = await ctx.Candidate.Create(new CreateCandidateModel { FirstName = hire.First, LastName = hire.Last, Email = email, Source = "Agency database" });
            var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = $"{hire.First} {hire.Last}", CandidateId = candidate.Id, JobId = job.Id, AssignedToUserId = ctx.Users[spec.RecruiterKey] });
            var pipeline = ctx.Pipelines["default"];
            // The workflow only allows the pipeline's own steps: Interview and Offer, then Hired (the Hired move takes the opening).
            foreach (var role in new[] { StageRole.Interview, StageRole.Offer })
                await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[role] });
            await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[StageRole.Hired], OpeningId = openings[i], Note = "Placed." });

            // The hire effect may have recorded the assignment from the job's dates already; if not, record it the same way by hand. The administrator then adds the hours and rates.
            ctx.As(admin);
            var current = (await assignments.GetForTicket(ticket.Id)).Assignment
                ?? await assignments.Create(ticket.Id, new CreateAssignmentModel
                {
                    Facility = spec.Facility, FacilityId = ctx.FacilityIdFor(spec.Facility), Shift = spec.Shift,
                    StartDate = DateOnly.FromDateTime(start), EndDate = AssignmentRules.EndFromWeeks(DateOnly.FromDateTime(start), 13),
                });

            await assignments.Update(ticket.Id, new UpdateAssignmentModel
            {
                Facility = current.Facility, FacilityId = current.FacilityId, Shift = current.Shift, StartDate = current.StartDate,
                GuaranteedHoursPerWeek = hire.Hours, PayRate = hire.Pay, BillRate = hire.Bill, RatePeriod = hire.Period,
            });

            // A rate change at extension (travel nursing renews at new rates): four more weeks from the old end date.
            if (hire.Extend is { } extend)
            {
                await assignments.Extend(ticket.Id, new ExtendAssignmentModel
                {
                    NewEndDate = current.EndDate.AddDays(28), Note = "Unit renewed for four weeks at new rates", NewPayRate = extend.Pay, NewBillRate = extend.Bill,
                });
            }
        }
    }
}
