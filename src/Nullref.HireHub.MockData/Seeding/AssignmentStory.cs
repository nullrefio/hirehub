using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// The assignment record (Chunk 54a) for the healthcare demo tenant, so the ticket drawer's assignment panel, the candidate profile's Assignments tab and the credential expiry radar's
/// "lapses on assignment" marker all have something to show. Everything goes through <see cref="AssignmentService"/> as a recruiter (and, for the pay and bill rates, as the administrator, the only
/// role seeded with ViewRates), never straight into the tables.
///
/// Travel and locum jobs that carry a start date and a duration already got their assignment from the real <c>CreateAssignment</c> transition effect when the candidate was hired (this story
/// does not touch those). On top of that, two hired nurses get hand-recorded placements dated from "today":
/// <list type="bullet">
/// <item>The ICU nights placement: 13 weeks that started two weeks ago (Active), extended once by four weeks, with pay and bill rates. When the credential story left a hired candidate
/// with an expiring credential, that person gets it, so the radar shows a credential lapsing inside a live assignment.</item>
/// <item>A second nurse whose 13 weeks end in about three weeks (the "ending soon" case). Chunk 54c: two open jobs in the same specialty start three and nine days after that last day, so the
/// ending-soon queue has two matches with reasons to show.</item>
/// <item>Chunk 54b, for the timeline: up to three more hired nurses (those with an expiring or valid wallet first, so a credential diamond lands inside their bar when the dates allow): two
/// placements that start on the very same day three weeks from now (Scheduled, 13 weeks) and one that started about six weeks ago and was ended early three days ago because the facility's census dropped.</item>
/// </list>
/// The pick is among Cedar Grove's hired applications, ICU first. If a tenant has none, nothing is added and the tenant simply shows no placements. Dates are relative to the real day the
/// seeder runs, because an assignment's status is derived from today's date. Other tenants (technology staffing) have no assignments. Uses no random numbers, so it never shifts the seed.
/// </summary>
public static class AssignmentStory
{
    private const string IcuTitle = "Registered Nurse - ICU";

    public static void Schedule(SeedContext ctx, IReadOnlyList<ApplicationStory> stories)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        var hired = stories
            .Where(x => x.Outcome == Outcome.Hired && !x.Job.Definition.IsConfidential)
            .Where(x => (x.EndAt ?? ctx.Latest) < ctx.Latest.AddMinutes(-12))   // a hire clamped to "now" (runs before 16:00 UTC) would only happen after this story's steps
            .OrderBy(x => Rank(x.Job.Definition.Title))
            .ThenByDescending(x => ctx.ExpiringWalletEmails.Contains(x.Person.Email))
            .ThenBy(x => x.Person.Email, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (hired.Count == 0)
        {
            ctx.Logger.LogInformation("Assignments: no hired application to place, so none were added.");
            return;
        }

        // The ICU placement goes to a hired candidate with an expiring credential when there is one (preferring ICU), else the first ICU hire.
        var icu = hired.FirstOrDefault(x => ctx.ExpiringWalletEmails.Contains(x.Person.Email) && Rank(x.Job.Definition.Title) == 0)
            ?? hired.FirstOrDefault(x => Rank(x.Job.Definition.Title) == 0)
            ?? hired.FirstOrDefault(x => ctx.ExpiringWalletEmails.Contains(x.Person.Email))
            ?? hired[0];
        var endingSoon = hired.FirstOrDefault(x => x != icu && Rank(x.Job.Definition.Title) <= 1)
            ?? hired.FirstOrDefault(x => x != icu);

        // After the whole history (stories end 12 minutes before "now", Finishing starts 9 minutes before), so the hire is already in.
        var at = ctx.Latest.AddMinutes(-11);
        ctx.Timeline.At(at, $"{icu.Person.FullName}: record the ICU nights placement", () => RecordIcu(ctx, icu));
        if (endingSoon != null)
            ctx.Timeline.At(at.AddMinutes(1), $"{endingSoon.Person.FullName}: record a placement ending soon", () => RecordEndingSoon(ctx, endingSoon));

        // Chunk 54b: variety for the timeline. Whoever is left, people with a credential in the wallet first (stable order, so the seed does not shift).
        var others = hired
            .Where(x => x != icu && x != endingSoon)
            .OrderByDescending(x => ctx.ExpiringWalletEmails.Contains(x.Person.Email))
            .ThenBy(x => Rank(x.Job.Definition.Title))
            .ThenBy(x => x.Person.Email, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToList();
        if (others.Count > 0)
            ctx.Timeline.At(at.AddMinutes(2), $"{others[0].Person.FullName}: record a placement that starts in three weeks", () => RecordScheduled(ctx, others[0]));
        if (others.Count > 1)
            ctx.Timeline.At(at.AddMinutes(3), $"{others[1].Person.FullName}: record a placement that starts the same day", () => RecordScheduled(ctx, others[1]));
        if (others.Count > 2)
            ctx.Timeline.At(at.AddMinutes(4), $"{others[2].Person.FullName}: record a placement that ended early", () => RecordEndedEarly(ctx, others[2]));

        // 2026-10-20: two more placements that end soon (about 9 and 17 days out) so the Ending soon page and the timeline have five rows, not three. Same step window as the ones above.
        if (others.Count > 3)
            ctx.Timeline.At(at.AddMinutes(4).AddSeconds(20), $"{others[3].Person.FullName}: record a placement ending in about nine days", () => RecordEndingIn(ctx, others[3], 9));
        if (others.Count > 4)
            ctx.Timeline.At(at.AddMinutes(4).AddSeconds(40), $"{others[4].Person.FullName}: record a placement ending in about 17 days", () => RecordEndingIn(ctx, others[4], 17));
    }

    /// <summary>0 = the ICU job, 1 = another nursing job, 2 = anything else.</summary>
    private static int Rank(string title)
        => string.Equals(title, IcuTitle, StringComparison.OrdinalIgnoreCase) ? 0
            : title.Contains("RN", StringComparison.Ordinal) || title.Contains("Nurse", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

    private static async Task RecordIcu(SeedContext ctx, ApplicationStory story)
    {
        var service = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var today = AssignmentRules.TodayUtc();
        var start = today.AddDays(-14);
        var end = AssignmentRules.EndFromWeeks(start, 13);
        var facility = story.Job.Definition.Facility;
        var shift = story.Job.Definition.Shift;

        ctx.As(story.Job.Definition.RecruiterKey);
        var current = (await service.GetForTicket(story.TicketId)).Assignment;
        if (current == null)
        {
            current = await service.Create(story.TicketId, new CreateAssignmentModel
            {
                Facility = facility, FacilityId = ctx.FacilityIdFor(facility), Shift = shift, StartDate = start, EndDate = end, GuaranteedHoursPerWeek = 36m,
            });
        }

        // Extended once: the unit asked for four more weeks. (Not again when the real hire effect already extended it, which it never does.)
        if (current.ExtensionCount == 0 && AssignmentRules.Derive(current.StartDate, current.EndDate, null, today) != AssignmentStatusConstants.Completed)
        {
            await service.Extend(story.TicketId, new ExtendAssignmentModel { NewEndDate = current.EndDate.AddDays(28), Note = "Unit asked for four more weeks" });
        }

        // Rates: only the administrator holds ViewRates, so the margin shows for them and nobody else.
        ctx.As(ctx.AdminKey);
        var withRates = (await service.GetForTicket(story.TicketId)).Assignment!;
        await service.Update(story.TicketId, new UpdateAssignmentModel
        {
            Facility = withRates.Facility, FacilityId = withRates.FacilityId, Shift = withRates.Shift, StartDate = withRates.StartDate, GuaranteedHoursPerWeek = withRates.GuaranteedHoursPerWeek ?? 36m,
            PayRate = 52m, BillRate = 78m, RatePeriod = AssignmentRatePeriodConstants.Hourly,
        });
    }

    private static async Task RecordEndingSoon(SeedContext ctx, ApplicationStory story)
    {
        var service = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var today = AssignmentRules.TodayUtc();
        var start = today.AddDays(-70);

        ctx.As(story.Job.Definition.RecruiterKey);
        var current = (await service.GetForTicket(story.TicketId)).Assignment;   // the hire effect may already have recorded one from the job's own dates
        current ??= await service.Create(story.TicketId, new CreateAssignmentModel
        {
            Facility = story.Job.Definition.Facility, FacilityId = ctx.FacilityIdFor(story.Job.Definition.Facility), Shift = story.Job.Definition.Shift,
            StartDate = start, EndDate = AssignmentRules.EndFromWeeks(start, 13), GuaranteedHoursPerWeek = 36m,
        });

        await OpenRedeploymentJobs(ctx, story, current.EndDate);
    }

    /// <summary>
    /// Chunk 54c: two open jobs in the same specialty that start a few days after the nurse's last day, so "Ending soon" has something to offer: one at the same shift three days after the end
    /// (the 21-day ranking term gives it the edge) and one a week and a half after. Created like any requisition: the recruiter creates it, the administrator approves its opening, the recruiter opens it.
    /// </summary>
    private static async Task OpenRedeploymentJobs(SeedContext ctx, ApplicationStory story, DateOnly endDate)
    {
        var def = story.Job.Definition;
        var jobs = new[]
        {
            (Title: "Registered Nurse - Step-Down (13-week contract)", Facility: "Cedar Grove Riverside Medical Center", Location: "Portland, OR", Shift: def.Shift, StartsAfterEnd: 3),
            (Title: "Registered Nurse - Float Pool (13-week contract)", Facility: "Cedar Grove Gresham Medical Center", Location: "Gresham, OR", Shift: def.Shift, StartsAfterEnd: 9),
        };

        foreach (var spec in jobs)
        {
            ctx.As(def.RecruiterKey);
            var created = await ctx.Job.Create(new CreateJobModel
            {
                Title = spec.Title,
                PipelineId = ctx.Pipelines["default"].PipelineId,
                Description = "A 13-week travel assignment for a nurse who is finishing a placement with us; the same specialty and shift, starting right after the last one ends.",
                Location = spec.Location,
                Specialty = def.Specialty,
                Facility = spec.Facility,
                FacilityId = ctx.FacilityIdFor(spec.Facility),
                Summary = "Thirteen weeks, starting just after your current assignment.",
                EmploymentType = "Contract",
                StartDate = endDate.AddDays(spec.StartsAfterEnd).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), // Utc: Npgsql refuses an Unspecified DateTime for timestamptz
                DurationWeeks = 13,
                Shift = spec.Shift,
            });
            await ctx.Job.CreateOpening(created.Id, new CreateOpeningModel());

            ctx.As(ctx.AdminKey);
            foreach (var opening in (await ctx.Job.ListOpenings(created.Id)).Items)
                await ctx.Job.ApproveOpening(created.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });

            ctx.As(def.RecruiterKey);
            await ctx.Job.RecordEvent(created.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
        }
    }

    /// <summary>A 13-week placement whose last day is about <paramref name="daysLeft"/> days from now (no redeployment jobs; the existing ending-soon story already opens those).</summary>
    private static async Task RecordEndingIn(SeedContext ctx, ApplicationStory story, int daysLeft)
    {
        var service = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var start = AssignmentRules.TodayUtc().AddDays(daysLeft - 90);

        ctx.As(story.Job.Definition.RecruiterKey);
        if ((await service.GetForTicket(story.TicketId)).Assignment != null)
            return;

        await service.Create(story.TicketId, new CreateAssignmentModel
        {
            Facility = story.Job.Definition.Facility, FacilityId = ctx.FacilityIdFor(story.Job.Definition.Facility), Shift = story.Job.Definition.Shift,
            StartDate = start, EndDate = AssignmentRules.EndFromWeeks(start, 13), GuaranteedHoursPerWeek = 36m,
        });
    }

    /// <summary>A placement that has not started: 13 weeks from three weeks from now. Two of these share the start day on purpose (the timeline's "two starts on the same day").</summary>
    private static async Task RecordScheduled(SeedContext ctx, ApplicationStory story)
    {
        var service = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var start = AssignmentRules.TodayUtc().AddDays(21);

        ctx.As(story.Job.Definition.RecruiterKey);
        if ((await service.GetForTicket(story.TicketId)).Assignment != null)
            return;

        await service.Create(story.TicketId, new CreateAssignmentModel
        {
            Facility = story.Job.Definition.Facility, FacilityId = ctx.FacilityIdFor(story.Job.Definition.Facility), Shift = story.Job.Definition.Shift,
            StartDate = start, EndDate = AssignmentRules.EndFromWeeks(start, 13), GuaranteedHoursPerWeek = 36m,
        });
    }

    /// <summary>A placement that started about six weeks ago for 13 weeks and was cut short three days ago (ended early, with a reason; the plan is kept for the timeline's outline).</summary>
    private static async Task RecordEndedEarly(SeedContext ctx, ApplicationStory story)
    {
        var service = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var today = AssignmentRules.TodayUtc();
        var start = today.AddDays(-42);

        ctx.As(story.Job.Definition.RecruiterKey);
        if ((await service.GetForTicket(story.TicketId)).Assignment != null)
            return;

        await service.Create(story.TicketId, new CreateAssignmentModel
        {
            Facility = story.Job.Definition.Facility, FacilityId = ctx.FacilityIdFor(story.Job.Definition.Facility), Shift = story.Job.Definition.Shift,
            StartDate = start, EndDate = AssignmentRules.EndFromWeeks(start, 13), GuaranteedHoursPerWeek = 36m,
        });

        // Chunk 67a: who called it off and why are required. The facility ended it: "Census low" from the catalog (the service installs the defaults on first list).
        var reasons = await new AssignmentCancellationReasonService(ctx.ServiceConfig, ctx.Audit).List(false);
        var censusLow = reasons.Items.Single(x => x.Name == "Census low");
        await service.EndEarly(story.TicketId, new EndAssignmentEarlyModel
        {
            LastDay = today.AddDays(-3), Reason = "Census dropped, the unit cancelled the rest of the contract",
            CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = censusLow.Id,
        });
    }
}
