using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 67c: about a year of repeat business, so the retention triangle, the redeploy rate and the "Top clinicians by lifetime GP" table have something to show. Thirty-seven clinicians for the healthcare demo tenant, each with a first start in a calendar month
/// counted back from the run month (so the cohorts keep their size whatever day the seed runs): December to March and May and June get five new clinicians each, November two, April one, July three and October one (the placements already seeded for April, July, August, September and October
/// make those cohorts five or more). Ten of them work two to four back-to-back 13-week assignments at different facilities, clients and recruiters (a gap of 0 to 20 days between them, so each ended one is redeployed within 30 days), three come back after a gap of
/// two months or more (not a redeploy within 30 days) and the other twenty-four are one-and-done. That is 57 assignments, almost all of them ended or running now.
/// <para>
/// The same mechanism as <see cref="SpreadStory"/> and <see cref="FallOffStory"/>: per assignment the recruiter creates a back-dated travel requisition (one per facility and start date, with an opening for each clinician starting then), the administrator approves the openings,
/// the recruiter opens it, and each nurse is moved Interview, Offer, Hired; the assignment is recorded from the job's dates (by the hire effect, or by hand when that is not configured yet). The hiring steps run about twelve days before the start, but never earlier than two days after the
/// tenant's simulated signup (they are spread a couple of hours apart from there, so the oldest hires do not all land in the same minute). The administrator, the only seeded role with ViewRates, enters the rates after the assignment is recorded. Every clinician has one rate
/// sheet that moves a little with each assignment; the exceptions are one clinician with no rates at all and one whose last assignment has none, so the lifetime GP table can show "includes unrated assignments".
/// </para>
/// Runs before <see cref="FallOffStory"/> and <see cref="EvaluationStory"/>. The candidate e-mails end in <c>.retention@example.com</c>. Uses no random numbers, so it never shifts the seed. Other tenants have no assignments.
/// </summary>
public static class RetentionStory
{
    /// <summary>A requisition template: where, what and who. The pay and bill rates are the starting point of the rate sheet.</summary>
    private sealed record Template(string Title, string Facility, string Location, string Specialty, string Recruiter, string Shift, decimal Hours, decimal Pay, decimal Bill);

    private static readonly Template[] Templates =
    [
        new("Registered Nurse - Telemetry", "Cedar Grove Riverside Medical Center", "Portland, OR", "Telemetry", "luis", "Days 3x12", 36m, 52m, 74m),             // 0
        new("Registered Nurse - Emergency Department", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Emergency Department", "mara", "Nights 3x12", 36m, 58m, 82m),   // 1
        new("Travel Physical Therapist - Acute Care", "Cedar Grove Rehabilitation Centre", "Portland, OR", "Acute Care", "devon", "Days 5x8", 40m, 64m, 88m),           // 2
        new("Registered Nurse - Ambulatory Care", "Cedar Grove Vancouver Clinic", "Vancouver, WA", "Ambulatory Care", "mara", "Days 5x8", 36m, 46m, 64m),               // 3
        new("Registered Nurse - Critical Care", "Cedar Grove Riverside Medical Center", "Portland, OR", "Critical Care", "devon", "Nights 3x12", 36m, 60m, 86m),         // 4
        new("Registered Nurse - Med/Surg", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Med/Surg", "luis", "Days 3x12", 36m, 50m, 70m),                        // 5
        new("Registered Nurse - Urgent Care", "Cedar Grove Hood River Clinic", "Hood River, OR", "Urgent Care", "mara", "Days 4x10", 40m, 48m, 66m),                    // 6
        new("Registered Nurse - PACU", "Cedar Grove Riverside Medical Center", "Portland, OR", "PACU", "luis", "Days 4x10", 40m, 55m, 76m),                             // 7
    ];

    /// <summary>
    /// One clinician. <c>MonthsAgo</c> and <c>Day</c> give the first start (the day of the month, 1 to 29, in the month that many months before the run month). <c>Templates</c> is the requisition of each assignment; <c>Gaps[i]</c> is the number of days between the end
    /// of assignment i and the start of the next (0 starts the next day). <c>Unrated</c>: 0 = all rated, 1 = no rates at all, 2 = the last assignment has no rates.
    /// </summary>
    private sealed record Clinician(string First, string Last, int MonthsAgo, int Day, int[] Templates, int[] Gaps, int Unrated = 0);

    private static readonly Clinician[] Clinicians =
    [
        // November: 2
        new("Corinne", "Aldous", 11, 3, [0, 3, 7, 1], [5, 0, 12]),
        new("Mateo", "Quintero", 11, 17, [5], []),
        // December: 5
        new("Beatrix", "Hallam", 10, 2, [4, 1, 2, 0], [10, 3, 18]),
        new("Joaquin", "Ferrer", 10, 8, [6], []),
        new("Odalys", "Brennan", 10, 15, [3, 5], [75]),
        new("Tobias", "Lindqvist", 10, 22, [7], []),
        new("Nadine", "Okafor", 10, 29, [2], []),
        // January: 5
        new("Priscilla", "Vane", 9, 5, [1, 4, 7], [7, 0], 2),
        new("Hamza", "Rahimi", 9, 12, [0], []),
        new("Elodie", "Marchand", 9, 19, [3], []),
        new("Dmitri", "Sokolov", 9, 26, [5], []),
        new("Wendeline", "Ashby", 9, 28, [6], []),
        // February: 5
        new("Ignatius", "Pruitt", 8, 2, [7, 2, 5], [4, 19]),
        new("Saanvi", "Deshmukh", 8, 9, [1], []),
        new("Lorcan", "Maddox", 8, 16, [4, 0], [95]),
        new("Thalia", "Voss", 8, 23, [2], []),
        new("Everett", "Nakamura", 8, 24, [3], []),
        // March: 5
        new("Marisol", "Teague", 7, 2, [5, 0, 4], [2, 9]),
        new("Casimir", "Holloway", 7, 9, [6, 1], [0]),
        new("Adaeze", "Obi", 7, 16, [7], []),
        new("Fenwick", "Dray", 7, 23, [2], [], 1),
        new("Liesel", "Brandt", 7, 29, [4], []),
        // April: 1 (four more already started in April)
        new("Ramon", "Castellanos", 6, 6, [2, 6], [16]),
        // May: 5
        new("Philippa", "Wren", 5, 4, [3, 7], [6]),
        new("Anselm", "Okoro", 5, 11, [0], []),
        new("Yara", "Haddad", 5, 18, [1, 5], [62]),
        new("Gideon", "Frost", 5, 25, [4], []),
        new("Marguerite", "Sato", 5, 27, [6], []),
        // June: 5
        new("Leopold", "Achterberg", 4, 1, [5, 2], [11]),
        new("Imani", "Kessler", 4, 8, [7, 3], [20]),
        new("Torsten", "Bligh", 4, 15, [0], []),
        new("Ottoline", "Prasad", 4, 22, [1], []),
        new("Kasimir", "Roche", 4, 29, [4], []),
        // July: 3 (two more already started in July)
        new("Rosalind", "Greaves", 3, 6, [3], []),
        new("Anders", "Mbeki", 3, 13, [7], []),
        new("Perpetua", "Lang", 3, 20, [0], []),
        // October: 1 (four more already started in October)
        new("Cassian", "Oyelaran", 0, 12, [6], []),
    ];

    /// <summary>One assignment to record: who, which requisition template, and the start date.</summary>
    private sealed record Booking(int ClinicianIndex, int Number, Template Template, DateOnly Start);

    private sealed class State
    {
        public Dictionary<int, Guid> CandidateIds { get; } = [];
    }

    public static void Schedule(SeedContext ctx)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        var today = DateOnly.FromDateTime(ctx.Latest);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var bookings = new List<Booking>();
        for (var i = 0; i < Clinicians.Length; i++)
        {
            var clinician = Clinicians[i];
            var start = monthStart.AddMonths(-clinician.MonthsAgo).AddDays(clinician.Day - 1);
            for (var k = 0; k < clinician.Templates.Length; k++)
            {
                if (start > today)
                    break;   // a run date that pushes a later assignment into the future simply drops it

                bookings.Add(new Booking(i, k, Templates[clinician.Templates[k]], start));
                if (k < clinician.Gaps.Length)
                    start = AssignmentRules.EndFromWeeks(start, 13).AddDays(1 + clinician.Gaps[k]);
            }
        }

        // The tenant did not exist before its simulated signup: never hire earlier than two days after it.
        var earliest = DateTime.SpecifyKind(ctx.Latest.Date.AddDays(-ctx.Profile.TenantAgeDays + 2), DateTimeKind.Utc).AddHours(9);
        var state = new State();
        var jobs = bookings.GroupBy(x => (x.Start, x.Template)).OrderBy(x => x.Key.Start).ThenBy(x => Array.IndexOf(Templates, x.Key.Template)).ToList();
        for (var j = 0; j < jobs.Count; j++)
        {
            var group = jobs[j].ToList();
            var start = group[0].Start;
            var hireAt = start.AddDays(-12).ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc);
            var floor = earliest.AddHours(j * 2);
            if (hireAt < floor)
                hireAt = floor;

            ctx.Timeline.At(hireAt, $"{group[0].Template.Title} starting {start:yyyy-MM-dd}: retention placements", () => Record(ctx, group, state));
        }

        ctx.Timeline.At(ctx.Latest.AddMinutes(-12), "Retention: read back the assignment table", () => LogSummary(ctx));
    }

    private static async Task Record(SeedContext ctx, List<Booking> group, State state)
    {
        var assignments = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var template = group[0].Template;
        var start = group[0].Start;
        var pipeline = ctx.Pipelines["default"];
        var startUtc = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);   // Utc: Npgsql refuses an Unspecified DateTime for timestamptz

        ctx.As(template.Recruiter);
        var job = await ctx.Job.Create(new CreateJobModel
        {
            Title = $"{template.Title} (13-week contract, starts {start:MMM d})",
            PipelineId = pipeline.PipelineId,
            Description = "A 13-week travel assignment that has run its course or is running now; repeat business for the same clinicians.",
            Location = template.Location,
            Specialty = template.Specialty,
            Facility = template.Facility,
            FacilityId = ctx.FacilityIdFor(template.Facility),
            Summary = "Thirteen weeks.",
            EmploymentType = "Contract",
            StartDate = startUtc,
            DurationWeeks = 13,
            Shift = template.Shift,
        });
        await ctx.Job.SetRecruiter(job.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[template.Recruiter] });
        for (var i = 0; i < group.Count; i++)
            await ctx.Job.CreateOpening(job.Id, new CreateOpeningModel());

        ctx.As(ctx.AdminKey);
        foreach (var opening in (await ctx.Job.ListOpenings(job.Id)).Items)
            await ctx.Job.ApproveOpening(job.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });

        ctx.As(template.Recruiter);
        await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        var openings = (await ctx.Job.ListOpenings(job.Id)).Items.Where(x => x.FilledByTicketId == null).Select(x => x.Id).ToList();
        for (var i = 0; i < group.Count; i++)
        {
            var booking = group[i];
            var clinician = Clinicians[booking.ClinicianIndex];

            ctx.As(template.Recruiter);
            if (!state.CandidateIds.TryGetValue(booking.ClinicianIndex, out var candidateId))
            {
                var email = $"{clinician.First}.{clinician.Last}.retention@example.com".ToLowerInvariant();
                candidateId = (await ctx.Candidate.Create(new CreateCandidateModel { FirstName = clinician.First, LastName = clinician.Last, Email = email, Source = "Agency database" })).Id;
                state.CandidateIds[booking.ClinicianIndex] = candidateId;
            }

            var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = $"{clinician.First} {clinician.Last}", CandidateId = candidateId, JobId = job.Id, AssignedToUserId = ctx.Users[template.Recruiter] });
            // The workflow only allows the pipeline's own steps: Interview and Offer, then Hired (the Hired move takes the opening).
            foreach (var role in new[] { StageRole.Interview, StageRole.Offer })
                await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[role] });
            await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[StageRole.Hired], OpeningId = openings[i], Note = "Placed." });

            // The hire effect may have recorded the assignment from the job's dates already; if not, record it the same way by hand. The administrator, the only seeded role with ViewRates, then adds the hours and rates.
            var rated = clinician.Unrated switch { 1 => false, 2 => booking.Number < clinician.Templates.Length - 1, _ => true };
            var pay = template.Pay + ClinicianIndexStep(booking.ClinicianIndex, 4, 2m) + booking.Number;
            var bill = template.Bill + ClinicianIndexStep(booking.ClinicianIndex, 3, 2m) + booking.Number * 2m;
            ctx.As(ctx.AdminKey);
            var current = (await assignments.GetForTicket(ticket.Id)).Assignment
                ?? await assignments.Create(ticket.Id, new CreateAssignmentModel
                {
                    Facility = template.Facility, FacilityId = ctx.FacilityIdFor(template.Facility), Shift = template.Shift,
                    StartDate = start, EndDate = AssignmentRules.EndFromWeeks(start, 13),
                });

            await assignments.Update(ticket.Id, new UpdateAssignmentModel
            {
                Facility = current.Facility, FacilityId = current.FacilityId, Shift = current.Shift, StartDate = current.StartDate, GuaranteedHoursPerWeek = template.Hours,
                PayRate = rated ? pay : null, BillRate = rated ? bill : null, RatePeriod = rated ? AssignmentRatePeriodConstants.Hourly : null,
            });
        }
    }

    /// <summary>A small deterministic nudge so the clinicians do not all carry the template's exact rates.</summary>
    private static decimal ClinicianIndexStep(int index, int modulo, decimal step) => index % modulo * step;

    private static async Task LogSummary(SeedContext ctx)
    {
        var rows = await ctx.TenantContext.Assignment.AsNoTracking()
            .Select(x => new { x.CandidateId, x.Candidate!.Email, x.StartDate, x.PayRate }).ToListAsync();   // filtered in memory: the e-mail column's case-insensitive collation does not support LIKE
        rows = rows.Where(x => x.Email != null && x.Email.EndsWith(".retention@example.com", StringComparison.OrdinalIgnoreCase)).ToList();
        var perPerson = rows.GroupBy(x => x.CandidateId).ToList();
        ctx.Logger.LogInformation(
            "Retention: {Assignments} assignments for {People} clinicians ({Repeat} with two or more); {Unrated} assignments have no rates; earliest start {First:yyyy-MM-dd}.",
            rows.Count, perPerson.Count, perPerson.Count(x => x.Count() > 1), rows.Count(x => x.PayRate == null), rows.Min(x => x.StartDate));
    }
}
