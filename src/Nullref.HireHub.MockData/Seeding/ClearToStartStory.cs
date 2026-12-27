using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 64b: starts that are not clear and a licence that lapses mid-assignment, so "clear to start" (the Assignments endpoint, the "Not clear to start" queue, the My Desk tile) and the expiry radar's "GP at risk" have something to show.
/// Healthcare demo tenant only, no random numbers (so it shifts no draw of the shared Rng), everything through the real services, the same mechanism as <see cref="SpreadStory"/> (it runs right after it on the timeline).
/// <list type="number">
/// <item>"Registered Nurse - Telemetry (starts soon)" at Cedar Grove Riverside Medical Center, starting in 5 days for 13 weeks. It needs BLS and a state licence. One clinician is hired with rates. Her wallet has a verified Oregon licence and the
/// client's and the facility's own documents, but no BLS, so the start is not clear (missing BLS).</item>
/// <item>"Registered Nurse - Step-down (starts soon)" at Cedar Grove Gresham Medical Center, starting in 12 days, the same requirements, one clinician hired (no rates). The licence is verified; the BLS card is uploaded but still waiting for review
/// (Unverified), so the start is not clear either.</item>
/// <item>The <see cref="SpreadStory"/> Telemetry job now requires the state licence. Its four nurses carry a verified Oregon licence valid past the end of the assignment, except Hannah Brandt whose licence lapses 14 days before her end date
/// (Oregon is not a compact state, so nothing covers her): the expiry radar shows about two weeks of her margin as GP at risk.</item>
/// </list>
/// The wallet uploads are the candidate's (<see cref="SeedContext.AsCandidate"/>), the verification is the administrator's. Push-only notification choices keep the expiry reminder job from ever e-mailing a fictitious address. Both new
/// starts are assigned to Luis Ferreira (the job's recruiter), so My Desk shows the count to him and the queue and endpoint to anyone who may see candidates.
/// </summary>
public static class ClearToStartStory
{
    private const string StateLicence = "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)";
    private const string Bls = "BLS";
    private const string Consent = "Background check consent";
    private const string Orientation = "Hospital orientation completion";
    private const string FacilityTb = "Facility TB screening form";

    private const string TelemetryTitle = "Registered Nurse - Telemetry (13-week contract)";   // the SpreadStory requisition

    private sealed record Start(
        string Title, string Facility, string Location, string Specialty, string Shift, int StartsInDays,
        string First, string Last, int Digits, string[] ClientDocs, bool HasBls, decimal? Pay, decimal? Bill);

    private static readonly Start[] Starts =
    [
        new("Registered Nurse - Telemetry (starts soon)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Telemetry", "Days 3x12", 5,
            "Odalys", "Weatherby", 4100, [Consent, Orientation, FacilityTb], false, 54m, 78m),
        new("Registered Nurse - Step-down (starts soon)", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Step-down", "Nights 3x12", 12,
            "Kendrick", "Alderidge", 4200, [Consent], true, null, null),
    ];

    /// <summary>The SpreadStory Telemetry nurses; the first one's licence lapses 14 days before her end, the others' run past theirs.</summary>
    private static readonly (string First, string Last, int Digits)[] TelemetryNurses =
    [
        ("Hannah", "Brandt", 4301), ("Tomas", "Alvarado", 4302), ("Grace", "Whitfield", 4303), ("Naveen", "Pillai", 4304),
    ];

    public static void Schedule(SeedContext ctx)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        // SpreadStory's steps end about 7 minutes 40 seconds before "now"; the evaluation story starts 6 minutes before. One step per requisition, seconds apart.
        var kit = CredentialStory.CreateKit(ctx);
        var at = ctx.Latest.AddMinutes(-7);
        foreach (var start in Starts)
        {
            ctx.Timeline.At(at, $"{start.Title}: hire, rates and wallet", () => Record(ctx, kit, start));
            at = at.AddSeconds(20);
        }

        ctx.Timeline.At(at, "Telemetry nurses: state licences and the requirement", () => TelemetryLicences(ctx, kit));
    }

    private static async Task LoadTypes(CredentialStory.Kit kit)
    {
        if (kit.Types.Count > 0)
            return;

        foreach (var type in (await kit.TypeService.List(true)).Items)
            kit.Types[type.Name] = type;
    }

    private static Person PersonOf(string first, string last, string email) => new()
    {
        FirstName = first, LastName = last, Email = email, Phone = string.Empty, CurrentCompany = string.Empty, CurrentTitle = string.Empty, YearsExperience = 0,
    };

    private static async Task SetRequirements(SeedContext ctx, CredentialStory.Kit kit, Guid jobId, string recruiterKey)
    {
        ctx.As(recruiterKey);
        await kit.Requirements.Replace(jobId, new SetJobCredentialRequirementsModel
        {
            Items =
            [
                new JobCredentialRequirementInputModel { CredentialTypeId = kit.TypeOf(Bls).Id, IsRequired = true },
                new JobCredentialRequirementInputModel { CredentialTypeId = kit.TypeOf(StateLicence).Id, IsRequired = true },
            ],
        });
    }

    /// <summary>The candidate uploads one document and the administrator verifies it (or leaves it waiting).</summary>
    private static async Task Upload(SeedContext ctx, CredentialStory.Kit kit, Person person, Guid candidateId, string typeName, DateOnly? expiresOn, int digits, bool verify)
    {
        var type = kit.TypeOf(typeName);
        var doc = new CredentialStory.DocPlan
        {
            TypeName = typeName, Fate = verify ? CredentialStory.Fate.Verified : CredentialStory.Fate.Submitted, Class = CredentialStory.ExpiryClass.Valid, State = "OR",
            Digits = digits, ExpiresOn = expiresOn, IssuedOn = DateOnly.FromDateTime(ctx.Latest).AddDays(-400),
        };
        var details = CredentialStory.Details(type, doc);
        ctx.AsCandidate(person.Email);
        var created = await kit.Wallet.Create(new CreateCandidateCredentialModel
        {
            CredentialTypeId = type.Id,
            Details = details,
            File = CredentialStory.BuildFile(person, type, doc, details, replacement: false),
            UploadedVia = CredentialUploadSourceConstants.Mobile,
        });
        if (!verify)
            return;

        ctx.As(ctx.AdminKey);
        await kit.Staff.Verify(candidateId, created.Id);
    }

    /// <summary>Push only: the daily expiry reminder job must never e-mail a fictitious address.</summary>
    private static async Task PushOnly(SeedContext ctx, CredentialStory.Kit kit, string email)
    {
        ctx.AsCandidate(email);
        await kit.Notifications.UpdatePreferences(new UpdateNotificationPreferencesModel
        {
            Preferences = [new NotificationPreferenceModel { Type = NotificationTypeConstants.DocumentExpiring, PushEnabled = true, EmailEnabled = false }],
        });
    }

    private static async Task Record(SeedContext ctx, CredentialStory.Kit kit, Start spec)
    {
        await LoadTypes(kit);
        var assignments = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var admin = ctx.AdminKey;
        const string recruiter = "luis";
        var today = AssignmentRules.TodayUtc();
        var startDate = today.AddDays(spec.StartsInDays);

        ctx.As(recruiter);
        var job = await ctx.Job.Create(new CreateJobModel
        {
            Title = spec.Title,
            PipelineId = ctx.Pipelines["default"].PipelineId,
            Description = "A 13-week travel assignment that starts within days; the clinician's documents are still being cleared.",
            Location = spec.Location,
            Specialty = spec.Specialty,
            Facility = spec.Facility,
            FacilityId = ctx.FacilityIdFor(spec.Facility),
            Summary = "Thirteen weeks, starting soon.",
            EmploymentType = "Contract",
            StartDate = startDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),   // Utc: Npgsql refuses an Unspecified DateTime for timestamptz
            DurationWeeks = 13,
            Shift = spec.Shift,
        });
        await ctx.Job.SetRecruiter(job.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[recruiter] });
        await ctx.Job.CreateOpening(job.Id, new CreateOpeningModel());

        ctx.As(admin);
        foreach (var opening in (await ctx.Job.ListOpenings(job.Id)).Items)
            await ctx.Job.ApproveOpening(job.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });

        ctx.As(recruiter);
        await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
        await SetRequirements(ctx, kit, job.Id, recruiter);

        var openingId = (await ctx.Job.ListOpenings(job.Id)).Items.First(x => x.FilledByTicketId == null).Id;
        // "zz." sorts after every other e-mail: GeographyStory and RadiusStory pick candidates by position in the e-mail order, so a new candidate anywhere else would shift every later one's home.
        var email = $"zz.{spec.First}.{spec.Last}@example.com".ToLowerInvariant();
        var candidate = await ctx.Candidate.Create(new CreateCandidateModel { FirstName = spec.First, LastName = spec.Last, Email = email, Source = "Agency database" });
        var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = $"{spec.First} {spec.Last}", CandidateId = candidate.Id, JobId = job.Id, AssignedToUserId = ctx.Users[recruiter] });
        var pipeline = ctx.Pipelines["default"];
        foreach (var role in new[] { StageRole.Interview, StageRole.Offer })
            await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[role] });
        await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[StageRole.Hired], OpeningId = openingId, Note = "Placed." });

        // The hire effect records the assignment from the job's dates; if not, record it the same way by hand.
        ctx.As(admin);
        var current = (await assignments.GetForTicket(ticket.Id)).Assignment
            ?? await assignments.Create(ticket.Id, new CreateAssignmentModel
            {
                Facility = spec.Facility, FacilityId = ctx.FacilityIdFor(spec.Facility), Shift = spec.Shift,
                StartDate = startDate, EndDate = AssignmentRules.EndFromWeeks(startDate, 13),
            });
        if (spec.Pay is { } pay && spec.Bill is { } bill)
        {
            await assignments.Update(ticket.Id, new UpdateAssignmentModel
            {
                Facility = current.Facility, FacilityId = current.FacilityId, Shift = current.Shift, StartDate = current.StartDate,
                GuaranteedHoursPerWeek = 36m, PayRate = pay, BillRate = bill, RatePeriod = AssignmentRatePeriodConstants.Hourly,
            });
        }

        // The wallet: a verified Oregon licence valid long past the end, the client's and facility's own documents, and the BLS card only where the story says (uploaded, not verified).
        var person = PersonOf(spec.First, spec.Last, email);
        var licenceExpires = current.EndDate.AddDays(300);
        await PushOnly(ctx, kit, email);
        await Upload(ctx, kit, person, candidate.Id, StateLicence, licenceExpires, spec.Digits, verify: true);
        var extra = 1;
        foreach (var name in spec.ClientDocs)
            await Upload(ctx, kit, person, candidate.Id, name, name == FacilityTb ? current.EndDate.AddDays(200) : null, spec.Digits + extra++, verify: true);
        if (spec.HasBls)
            await Upload(ctx, kit, person, candidate.Id, Bls, current.EndDate.AddDays(400), spec.Digits + extra, verify: false);
    }

    private static async Task TelemetryLicences(SeedContext ctx, CredentialStory.Kit kit)
    {
        await LoadTypes(kit);
        var job = await ctx.TenantContext.Job.AsNoTracking().Where(x => x.Title == TelemetryTitle).Select(x => new { x.Id, x.RecruiterUserId }).SingleAsync();
        var recruiter = ctx.Users.Single(x => x.Value == job.RecruiterUserId).Key;
        await SetRequirements(ctx, kit, job.Id, recruiter);

        foreach (var (first, last, digits) in TelemetryNurses)
        {
            var email = $"{first}.{last}.spread@example.com".ToLowerInvariant();
            var candidateId = await ctx.TenantContext.Candidate.AsNoTracking().Where(x => x.Email == email).Select(x => x.Id).SingleAsync();
            var end = await ctx.TenantContext.Assignment.AsNoTracking().Where(x => x.CandidateId == candidateId && x.JobId == job.Id).Select(x => x.EndDate).SingleAsync();
            // Hannah's licence runs out two weeks before her last day; the others' run well past theirs.
            var expires = first == "Hannah" ? end.AddDays(-14) : end.AddDays(120);
            await PushOnly(ctx, kit, email);
            await Upload(ctx, kit, PersonOf(first, last, email), candidateId, StateLicence, expires, digits, verify: true);
        }
    }
}
