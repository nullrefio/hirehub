using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 68d: travel clinicians on assignment at the Summit Travel Health Network facilities (the 68a travel client), so the live placement map has heads, ending bands, gross profit and talent-flow arcs outside the Pacific Northwest.
/// A late post-pass (runs from <see cref="Finishing"/> right after <see cref="RadiusStory"/>) with no random numbers, so it shifts no draw of the shared Rng. It uses the same mechanism as <see cref="SpreadStory"/>: per start date the recruiter
/// creates a back-dated travel requisition at the facility (an opening per clinician), the administrator approves the openings, each clinician is moved Interview, Offer, Hired (the real <c>CreateAssignment</c> effect records the assignment from
/// the job's dates) and the administrator, the only seeded role with ViewRates, enters the hours and rates. Each clinician's home city, state and ZIP is set through the real <see cref="CandidateService.SetHomeLocation"/> (the ZIP centre is derived there).
/// The open orders of <see cref="TravelDemandStory"/> are untouched (these requisitions have all their openings filled), so the demand and supply-vs-demand read-backs do not move.
/// <list type="bullet">
/// <item>Phoenix AZ 7 heads (five from Texas: the TX to AZ arc), Sacramento CA 6 (five from Florida: FL to CA), Austin TX 6 (five from North Carolina: NC to TX; the sixth is on a confidential requisition, so a caller without
/// ViewConfidentialJobs and the kiosk see 5), Seattle WA 3 and Boise ID 2 (fewer than five assignments: gross profit withheld, and their home-state pairs stay under the arc minimum), and the Mobile Clinic Unit (no ZIP, so no point) 2 for the unmapped list.</item>
/// <item>Ends: Phoenix, Seattle ending within 14 days, Sacramento and the Mobile Clinic Unit within 30, Austin and Boise later (the soonest assignment decides a facility's band).</item>
/// </list>
/// Every clinician starts within the last 13 weeks (after July), so the retention cohorts December to July keep their size. Cedar Grove only (the tenant that has the client).
/// </summary>
public static class TravelPlacementStory
{
    private sealed record Home(string City, string State, string Zip);

    private sealed record Hire(string First, string Last, Home Home);

    private sealed record Spec(string Title, string Facility, string Location, string Specialty, string RecruiterKey, string Shift, int StartedDaysAgo, bool Confidential, Hire[] Hires);

    private static readonly Home Austin = new("Austin", "TX", "78701");
    private static readonly Home Houston = new("Houston", "TX", "77002");
    private static readonly Home Dallas = new("Dallas", "TX", "75201");
    private static readonly Home Tampa = new("Tampa", "FL", "33602");
    private static readonly Home Orlando = new("Orlando", "FL", "32801");
    private static readonly Home Miami = new("Miami", "FL", "33101");
    private static readonly Home Charlotte = new("Charlotte", "NC", "28202");
    private static readonly Home Raleigh = new("Raleigh", "NC", "27601");
    private static readonly Home NewYork = new("New York", "NY", "10001");
    private static readonly Home Atlanta = new("Atlanta", "GA", "30303");
    private static readonly Home Denver = new("Denver", "CO", "80202");
    private static readonly Home LasVegas = new("Las Vegas", "NV", "89101");
    private static readonly Home Chicago = new("Chicago", "IL", "60601");

    private static readonly Spec[] Specs =
    [
        new("Travel RN - ICU (13-week contract)", "Saguaro Flats Hospital", "Phoenix, AZ", "Critical Care (ICU)", "luis", "Nights 3x12", 80, false,
        [
            new("Marisol", "Vega", Austin), new("Dwayne", "Pruitt", Houston), new("Colette", "Abernathy", Dallas),
        ]),
        new("Travel RN - Emergency Department (13-week contract)", "Saguaro Flats Hospital", "Phoenix, AZ", "Emergency Department", "mara", "Days 3x12", 45, false,
        [
            new("Tobias", "Lindqvist", Austin), new("Renata", "Okafor", Houston),
        ]),
        new("Travel RN - Med/Surg (13-week contract)", "Saguaro Flats Hospital", "Phoenix, AZ", "Med/Surg", "luis", "Nights 3x12", 20, false,
        [
            new("Gideon", "Harlow", Atlanta), new("Simone", "Castellano", Denver),
        ]),
        new("Travel RN - Telemetry (13-week contract)", "Delta Oaks Medical Center", "Sacramento, CA", "Telemetry", "luis", "Days 3x12", 66, false,
        [
            new("Priscilla", "Montoya", Tampa), new("Andre", "Bellweather", Orlando), new("Noelle", "Strand", Miami),
        ]),
        new("Travel RN - PACU (13-week contract)", "Delta Oaks Medical Center", "Sacramento, CA", "PACU", "devon", "Days 4x10", 35, false,
        [
            new("Fernando", "Quiroz", Tampa), new("Imani", "Whitcomb", Orlando), new("Leif", "Anders", NewYork),
        ]),
        new("Travel RN - Med/Surg (13-week contract)", "Barton Bluff Medical Center", "Austin, TX", "Med/Surg", "mara", "Nights 3x12", 55, false,
        [
            new("Harper", "Delacroix", Charlotte), new("Jamal", "Okonkwo", Raleigh), new("Estelle", "Brandvold", Charlotte),
        ]),
        new("Travel RN - Telemetry (13-week contract)", "Barton Bluff Medical Center", "Austin, TX", "Telemetry", "devon", "Days 3x12", 15, false,
        [
            new("Rowan", "Ashby", Raleigh), new("Delphine", "Marchand", Charlotte),
        ]),
        new("Travel RN - Confidential Requisition (13-week contract)", "Barton Bluff Medical Center", "Austin, TX", "Critical Care (ICU)", "luis", "Nights 3x12", 40, true,
        [
            new("Cassius", "Wren", NewYork),
        ]),
        new("Travel PT - Outpatient Orthopedics (13-week contract)", "Cascade Sound Medical Center", "Seattle, WA", "Outpatient Orthopedics", "mara", "Days 5x8", 78, false,
        [
            new("Wilhelmina", "Park", NewYork), new("Anselm", "Rutherford", NewYork), new("Odalys", "Fenwick", Raleigh),
        ]),
        new("Travel RN - Med/Surg (13-week contract)", "Owyhee Ridge Regional Hospital", "Boise, ID", "Med/Surg", "mara", "Nights 3x12", 12, false,
        [
            new("Barnaby", "Teague", Atlanta), new("Ximena", "Halvorsen", Denver),
        ]),
        new("Travel RN - Community Health (13-week contract)", "Summit Mobile Clinic Unit", "Mobile unit (western states)", "Community Health", "devon", "Days 4x10", 70, false,
        [
            new("Lorenzo", "Kettering", LasVegas), new("Philippa", "Dunmore", Chicago),
        ]),
    ];

    public static async Task Run(SeedContext ctx, DateTime at)
    {
        var specs = Specs.Where(x => ctx.FacilityIdFor(x.Facility) != null && ctx.Users.ContainsKey(x.RecruiterKey)).ToList();
        if (!ctx.Profile.IsHealthcare || specs.Count == 0)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(at), async () =>
        {
            var assignments = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
            var admin = ctx.AdminKey;
            var today = AssignmentRules.TodayUtc();
            var pipeline = ctx.Pipelines["default"];
            var index = 0;
            var placed = 0;

            foreach (var spec in specs)
            {
                var actor = spec.Confidential ? admin : spec.RecruiterKey;   // a confidential requisition is the administrator's own (the only seeded role with ViewConfidentialJobs)
                var facilityId = ctx.FacilityIdFor(spec.Facility);
                var start = today.AddDays(-spec.StartedDaysAgo).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);   // Utc: Npgsql refuses an Unspecified DateTime for timestamptz

                ctx.As(actor);
                var job = await ctx.Job.Create(new CreateJobModel
                {
                    Title = spec.Title,
                    PipelineId = pipeline.PipelineId,
                    IsConfidential = spec.Confidential,
                    Description = $"A 13-week travel assignment at {spec.Facility} that is already running; the rates are on the placements.",
                    Location = spec.Location,
                    Specialty = spec.Specialty,
                    Facility = spec.Facility,
                    FacilityId = facilityId,
                    Summary = "Thirteen weeks, already started.",
                    EmploymentType = "Travel Contract",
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

                ctx.As(actor);
                await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
                var openings = (await ctx.Job.ListOpenings(job.Id)).Items.Where(x => x.FilledByTicketId == null).Select(x => x.Id).ToList();

                for (var i = 0; i < spec.Hires.Length; i++, index++)
                {
                    var hire = spec.Hires[i];
                    ctx.As(actor);
                    var email = $"{hire.First}.{hire.Last}.travel68d@example.com".ToLowerInvariant();
                    var candidate = await ctx.Candidate.Create(new CreateCandidateModel { FirstName = hire.First, LastName = hire.Last, Email = email, Source = "Agency database" });
                    var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = $"{hire.First} {hire.Last}", CandidateId = candidate.Id, JobId = job.Id, AssignedToUserId = ctx.Users[spec.RecruiterKey] });
                    foreach (var role in new[] { StageRole.Interview, StageRole.Offer })
                        await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[role] });
                    await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[StageRole.Hired], OpeningId = openings[i], Note = "Placed." });

                    ctx.As(admin);
                    await ctx.Candidate.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomeCity = hire.Home.City, HomeState = hire.Home.State, HomePostalCode = hire.Home.Zip });

                    var current = (await assignments.GetForTicket(ticket.Id)).Assignment
                        ?? await assignments.Create(ticket.Id, new CreateAssignmentModel
                        {
                            Facility = spec.Facility, FacilityId = facilityId, Shift = spec.Shift,
                            StartDate = DateOnly.FromDateTime(start), EndDate = AssignmentRules.EndFromWeeks(DateOnly.FromDateTime(start), 13),
                        });

                    // Rates by position, no random numbers: pay 44 to 62 an hour, a margin of 4 (every ninth: thin) or 12 to 24 an hour; every seventh clinician is on a weekly rate (36 hours).
                    var pay = 44m + index * 7 % 19;
                    var bill = pay + (index % 9 == 8 ? 4m : 12m + index * 5 % 13);
                    var weekly = index % 7 == 6;
                    await assignments.Update(ticket.Id, new UpdateAssignmentModel
                    {
                        Facility = current.Facility, FacilityId = current.FacilityId, Shift = current.Shift, StartDate = current.StartDate,
                        GuaranteedHoursPerWeek = 36m,
                        PayRate = weekly ? pay * 36m : pay, BillRate = weekly ? bill * 36m : bill,
                        RatePeriod = weekly ? AssignmentRatePeriodConstants.Weekly : AssignmentRatePeriodConstants.Hourly,
                    });
                    placed++;
                }
            }

            ctx.Logger.LogInformation("Travel placements: {Placed} clinicians placed on {Jobs} requisitions at the Summit Travel Health Network facilities (1 confidential), home states set.", placed, specs.Count);
        });
    }
}
