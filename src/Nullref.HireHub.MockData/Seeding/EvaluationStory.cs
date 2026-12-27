using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 67b-1: facility evaluations of placements and Do Not Return, for the healthcare demo tenant. About 22 evaluations are recorded on the Active and Completed placements through the real <see cref="AssignmentEvaluationService"/> (the ratings, would-rehire answers
/// and notes by the placement's own recruiter; the two Do Not Returns by the administrator, the only seeded role with ManageDoNotReturn): ratings 2 to 5, mostly 4 and 5, spread so that "Facilities by average clinician rating" has three facilities with five or more
/// ratings (Riverside, Rehabilitation Centre, Gresham) and two below five that show "&lt;5" (Vancouver Clinic, Hood River Clinic). Exactly two Do Not Returns: a <b>Facility</b> one at Riverside for the clinician whose placement there ended early ("Did not follow unit protocol"),
/// and a <b>Client</b> one for Columbia Gorge Health Partners for a clinician placed at its Vancouver Clinic.
/// <para>
/// Then the demo moment: the Riverside clinician gets a <b>new</b> ticket on a new open requisition at Riverside, left in an early stage, so the board shows the "DNR at Cedar Grove Riverside Medical Center" pill; the story then tries to submit her and to move her to Submitted-to-client,
/// and both are refused (422 <c>do_not_return</c> and 422 <c>transition_rule_failed</c>). The refusals are caught and written to the seed log, never thrown.
/// </para>
/// Placements are looked up from the tables when the step runs (ordered by start date and e-mail, so the pick is the same every run), after the assignment, spread and fall-off stories. Uses no random numbers, so it never shifts the seed. Other tenants have no assignments.
/// </summary>
public static class EvaluationStory
{
    private const string RiversideFacility = "Cedar Grove Riverside Medical Center";
    private const string VancouverFacility = "Cedar Grove Vancouver Clinic";
    private const string FacilityDnrEmail = "calista.moreau.falloff@example.com";
    private const string RetentionEmailSuffix = ".retention@example.com";

    /// <summary>One evaluation to record: rating, would-the-facility-take-them-back (null = not asked) and an optional note.</summary>
    private sealed record Eval(int? Rating, bool? Rehire, string? Note = null);

    /// <summary>Per facility, in order of the placements' start dates. Riverside has a slot for the Do Not Return clinician (the first entry, rated 2); the rest are taken from the placements in order.</summary>
    private static readonly (string Facility, Eval[] Evals)[] Plan =
    [
        (RiversideFacility,
        [
            new(5, true, "Ran the unit like a regular. Would take her again."), new(4, true), new(5, true), new(4, null), new(5, true), new(4, true),
        ]),
        ("Cedar Grove Rehabilitation Centre",
        [
            new(5, true), new(4, true), new(4, null, "Good with patients, a little slow on charting at first."), new(3, false, "Needed reminders on the documentation standard."), new(5, true), new(4, true),
        ]),
        ("Cedar Grove Gresham Medical Center",
        [
            new(4, true), new(5, true, "Great on nights; the charge nurse asked for her again."), new(3, null), new(4, true), new(2, false, "Late twice in the first month."),
        ]),
        (VancouverFacility,
        [
            new(4, true), new(5, true),
        ]),
        ("Cedar Grove Hood River Clinic",
        [
            new(5, true),
        ]),
    ];

    private sealed record Placement(Guid TicketId, Guid CandidateId, string Facility, string? Client, string? Email, AssignmentStatusConstants Status, Guid? RecruiterUserId, DateOnly Start);

    public static void Schedule(SeedContext ctx)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        // After the assignment (Latest - 11 minutes), spread (-10 to about -8) and fall-off stories (the Fall-offs read-back at Latest comes after these steps), so every placement and ended-early record exists.
        var at = ctx.Latest.AddMinutes(-6);
        ctx.Timeline.At(at, "Evaluations: record facility ratings and the two Do Not Returns", () => Record(ctx));
        ctx.Timeline.At(at.AddMinutes(1), "Evaluations: the Do Not Return clinician gets a ticket at the same facility", () => Demo(ctx));
    }

    private static EvaluationAs Service(SeedContext ctx) => new(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);

    private sealed class EvaluationAs(ServiceConfiguration config, JobAuthorizationService jobAuth, AuditService audit) : AssignmentEvaluationService(config, jobAuth, audit);

    private static async Task<List<Placement>> Placements(SeedContext ctx)
    {
        var rows = await ctx.TenantContext.Assignment.AsNoTracking()
            .Where(x => x.FacilityId != null)
            .Select(x => new
            {
                x.TicketId, x.CandidateId, Facility = x.ClientFacility!.Name, Client = x.ClientFacility.Client != null ? x.ClientFacility.Client.Name : null,
                x.Candidate!.Email, x.StartDate, x.EndDate, x.Status, RecruiterUserId = x.Job!.RecruiterUserId,
            })
            .ToListAsync();
        var today = AssignmentRules.TodayUtc();
        return rows
            .Select(x => new Placement(x.TicketId, x.CandidateId, x.Facility, x.Client, x.Email, AssignmentRules.Derive(x.StartDate, x.EndDate, x.Status, today), x.RecruiterUserId, x.StartDate))
            .OrderBy(x => x.Start).ThenBy(x => x.Email, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.TicketId)
            .ToList();
    }

    private static string RecruiterKeyFor(SeedContext ctx, Placement placement)
        => placement.RecruiterUserId is { } id && ctx.Users.FirstOrDefault(x => x.Value == id).Key is { } key ? key : ctx.AdminKey;

    private static async Task Record(SeedContext ctx)
    {
        var service = Service(ctx);
        var all = await Placements(ctx);
        var running = all.Where(x => x.Status is AssignmentStatusConstants.Active or AssignmentStatusConstants.Completed).ToList();

        // The two Do Not Return clinicians first, so the ordinary ratings never take their placements.
        var facilityDnr = all.FirstOrDefault(x => string.Equals(x.Email, FacilityDnrEmail, StringComparison.OrdinalIgnoreCase) && x.Status == AssignmentStatusConstants.EndedEarly)
            ?? all.FirstOrDefault(x => x.Facility == RiversideFacility && x.Status == AssignmentStatusConstants.EndedEarly);
        var clientDnr = running.FirstOrDefault(x => x.Facility == VancouverFacility && x.Email?.EndsWith(RetentionEmailSuffix, StringComparison.OrdinalIgnoreCase) != true);   // not one of the repeat-business clinicians (RetentionStory): the Do Not Return clinician is a one-off placement
        var used = new HashSet<Guid>();

        var recorded = 0;
        if (facilityDnr != null)
        {
            ctx.As(ctx.AdminKey);
            await service.Save(facilityDnr.TicketId, new SaveAssignmentEvaluationModel
            {
                Rating = 2, WouldRehire = false, DoNotReturn = true, DoNotReturnScope = DoNotReturnScopeConstants.Facility, Note = "Did not follow unit protocol",
            });
            used.Add(facilityDnr.TicketId);
            recorded++;
            ctx.Logger.LogInformation("Evaluations: Do Not Return (Facility) at {Facility} for {Email}.", facilityDnr.Facility, facilityDnr.Email);
        }

        if (clientDnr != null)
        {
            ctx.As(ctx.AdminKey);
            await service.Save(clientDnr.TicketId, new SaveAssignmentEvaluationModel
            {
                Rating = 2, WouldRehire = false, DoNotReturn = true, DoNotReturnScope = DoNotReturnScopeConstants.Client, Note = "Left the unit short-staffed on a shift change; the client asked us not to send them to any of their sites.",
            });
            used.Add(clientDnr.TicketId);
            recorded++;
            ctx.Logger.LogInformation("Evaluations: Do Not Return (Client: {Client}) for {Email}.", clientDnr.Client, clientDnr.Email);
        }

        foreach (var (facility, evals) in Plan)
        {
            var candidates = running.Where(x => x.Facility == facility && !used.Contains(x.TicketId)).ToList();
            // The Do Not Return rows are extra ratings at Riverside and Vancouver on top of these.
            for (var i = 0; i < Math.Min(evals.Length, candidates.Count); i++)
            {
                var placement = candidates[i];
                var eval = evals[i];
                ctx.As(RecruiterKeyFor(ctx, placement));
                await service.Save(placement.TicketId, new SaveAssignmentEvaluationModel { Rating = eval.Rating, WouldRehire = eval.Rehire, DoNotReturn = false, Note = eval.Note });
                used.Add(placement.TicketId);
                recorded++;
            }
        }

        ctx.Logger.LogInformation("Evaluations: {Count} staff evaluations recorded (two of them Do Not Return).", recorded);
    }

    private static async Task Demo(SeedContext ctx)
    {
        var all = await Placements(ctx);
        var dnr = all.FirstOrDefault(x => string.Equals(x.Email, FacilityDnrEmail, StringComparison.OrdinalIgnoreCase) && x.Status == AssignmentStatusConstants.EndedEarly)
            ?? all.FirstOrDefault(x => x.Facility == RiversideFacility && x.Status == AssignmentStatusConstants.EndedEarly);
        if (dnr == null)
        {
            ctx.Logger.LogInformation("Evaluations: no ended-early placement at {Facility}, so the Do Not Return demo ticket was skipped.", RiversideFacility);
            return;
        }

        var pipeline = ctx.Pipelines["default"];
        var recruiter = RecruiterKeyFor(ctx, dnr);
        var start = DateTime.SpecifyKind(AssignmentRules.TodayUtc().AddDays(21).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);   // Utc: Npgsql refuses an Unspecified DateTime for timestamptz

        // A new open requisition at the same facility, created like any other (recruiter creates, administrator approves the opening, recruiter opens it).
        ctx.As(recruiter);
        var job = await ctx.Job.Create(new CreateJobModel
        {
            Title = "Registered Nurse - PACU Weekend Cover (13-week contract)",
            PipelineId = pipeline.PipelineId,
            Description = "A 13-week travel assignment at the same facility the nurse was placed at before; open now.",
            Location = "Portland, OR",
            Specialty = "PACU",
            Facility = RiversideFacility,
            FacilityId = ctx.FacilityIdFor(RiversideFacility),
            Summary = "Thirteen weeks.",
            EmploymentType = "Contract",
            StartDate = start,
            DurationWeeks = 13,
            Shift = "Days 4x10",
        });
        await ctx.Job.SetRecruiter(job.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[recruiter] });
        await ctx.Job.CreateOpening(job.Id, new CreateOpeningModel());
        ctx.As(ctx.AdminKey);
        foreach (var opening in (await ctx.Job.ListOpenings(job.Id)).Items)
            await ctx.Job.ApproveOpening(job.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });
        ctx.As(recruiter);
        await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        // The clinician applies again: a NEW ticket, moved on one stage so it sits in an early Active stage (the board shows the pill there).
        var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = "Calista Moreau (returning)", CandidateId = dnr.CandidateId, JobId = job.Id, AssignedToUserId = ctx.Users[recruiter] });
        if (pipeline.Has(StageRole.Screen))
            await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[StageRole.Screen] });

        // The staged attempts. Both are refused by the Do Not Return rule; the refusals are the point, so they are logged and swallowed.
        try
        {
            await ctx.Submittals.Create(ticket.Id, new SubmittalDetailsModel { Note = "Strong PACU background; would like to submit." });
            ctx.Logger.LogWarning("Evaluations: the submit of the Do Not Return clinician was NOT refused (unexpected).");
        }
        catch (CodedUnprocessableException ex)
        {
            ctx.Logger.LogInformation("Evaluations: submit refused as expected ({Code}): {Message}", ex.Code, ex.Message);
        }

        if (pipeline.Has(StageRole.Submitted))
        {
            try
            {
                await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[StageRole.Submitted] });
                ctx.Logger.LogWarning("Evaluations: the move to Submitted-to-client of the Do Not Return clinician was NOT refused (unexpected).");
            }
            catch (CodedUnprocessableException ex)
            {
                ctx.Logger.LogInformation("Evaluations: move to Submitted-to-client refused as expected ({Code}): {Message}", ex.Code, ex.Message);
            }
        }
    }
}
