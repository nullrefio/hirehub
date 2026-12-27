using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 70: personnel-file completeness (the shape of the Joint Commission measures HCSS-6 per diem and HCSS-7 travel) for the healthcare demo tenant (Cedar Grove Health), so Analytics, Owner has a meaningful card:
/// a per diem rate and a travel rate that differ, a 12-month trend that moves, a per diem stratum under five placements shown as withheld in the older months, the four "Permanent" placements as the unclassified footnote, and a work list of
/// incomplete files with every gap kind (missing, expired, lapsed during the month, not verified in time).
/// A late post-pass (runs LAST in <see cref="Finishing"/>, after <see cref="SourceSpendStory"/>) with no random numbers and no shared Rng, so no earlier story's draws, positions or read-backs move for that reason. The report judges a file by when each
/// document was uploaded and reviewed, and a requirement applies from the day its row was created, so the story cannot simply upload "now": every step is entered at a simulated instant in the past (<see cref="TenantSetup.Step"/> accepts any instant; the
/// <see cref="SimulatedTimeInterceptor"/> stamps what the services write), through the same services a real request uses: the candidate uploads (<see cref="SeedContext.AsCandidate"/>), the administrator verifies (<c>StaffCredentialService</c>) and
/// replaces the job requirements. All steps run in time order within each phase.
/// <list type="number">
/// <item>Per diem: five short "Per diem" requisitions at Cedar Grove Riverside and Gresham with 10 clinicians hired into the Hired stage (the real hire effect records each assignment from the job's dates), all back-dated to 16, 10 and 4 days before each start and
/// all finished by now (so the live placement map, the booked-GP forecast and the clear-to-start list do not gain heads). New candidates use e-mails <c>zz.first.last@example.com</c>, which sort after every other candidate, so a story that picks by e-mail order is unaffected.</item>
/// <item>Baseline requirement: a job whose requirements (job, facility and client merged) were empty in a month a clinician worked gets a back-dated job-level BLS requirement, so "job lists no required credentials" is not the only thing the demo shows.</item>
/// <item>Documents: for every placement of the last 13 months, the candidate gets a skills checklist and a background check (the two role types provisioned with the tenant) and every non-licence required document, uploaded six days and verified four days before
/// the day it first applies. Licences are not given (a licence changes the licence map and the supply-vs-demand read-backs). Deliberate gaps on top, in a fixed pattern by position: more of them in the older months (the agency tightened up), fewer lately.
/// Documents expire at least 100 days after today, so the expiry radar does not move.</item>
/// <item>Mid-month requirement: on 14 September the administrator adds "Fit test (N95)" (through <c>ClientCredentialRequirementService</c>) to the Cascade Sound Medical Center facility (Seattle, the travel client), which nobody there holds: its three travel physical therapists show "missing" from that day.</item>
/// </list>
/// Finally the report is read back as the administrator and the story throws when last month's strata do not both have at least five placements with a rate between 0.75 and 0.95.
/// Known side effects (logged, and reported by the caller): the 10 per diem hires are new candidates, tickets and assignments (fall-off, retention and heads-on-billing cohorts gain them); the documents move the credential readiness of tickets of the placed clinicians.
/// </summary>
public static class FileCompletenessStory
{
    private const string Bls = "BLS";
    private const string FitTest = "Fit test (N95)";
    private const string FitTestFacility = "Cascade Sound Medical Center";

    private enum Defect { None, BgMissing, CompetencyLate, CompetencyLapses, UnverifiedLate, UnverifiedNever, CompetencyExpired, RequiredMissing }

    private sealed record Hire(string First, string Last, Defect Defect = Defect.None);

    private sealed record Block(string Title, string Facility, string Location, string Specialty, string RecruiterKey, string Shift, int StartedDaysAgo, int Weeks, Hire[] Hires);

    /// <summary>Per diem blocks, oldest first. September has 8 placements (the last month: 7 complete), August 4 (withheld), October 6, the older months 2 or none (withheld).</summary>
    private static readonly Block[] Blocks =
    [
        new("Registered Nurse - Med/Surg (Per diem)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Med/Surg", "luis", "Days 3x12", 190, 6,
            [new("Nadia", "Okoye"), new("Callum", "Reyes")]),
        new("Registered Nurse - Emergency Department (Per diem)", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Emergency Department", "mara", "Nights 3x12", 112, 8,
            [new("Imogen", "Thackeray"), new("Tariq", "Mansour", Defect.CompetencyLate)]),
        new("Registered Nurse - Telemetry (Per diem)", "Cedar Grove Riverside Medical Center", "Portland, OR", "Telemetry", "luis", "Days 3x12", 66, 6,
            [new("Rosalind", "Achterberg", Defect.BgMissing), new("Dmitri", "Valenti")]),
        new("Registered Nurse - Med/Surg (Per diem)", "Cedar Grove Gresham Medical Center", "Gresham, OR", "Med/Surg", "devon", "Days 3x12", 52, 6,
            [new("Soledad", "Brightwell", Defect.CompetencyLate), new("Kofi", "Lindgren")]),
        new("Registered Nurse - PACU (Per diem)", "Cedar Grove Riverside Medical Center", "Portland, OR", "PACU", "mara", "Days 4x10", 38, 4,
            [new("Ingrid", "Castellanos"), new("Jarrett", "Oyelaran")]),
    ];

    /// <summary>Deliberate gaps for single-placement candidates, by the month they started (position among that month's candidates in e-mail order, and the gap). The older months get the persistent kinds (a missing background check, an expired
    /// competency record, a required document never uploaded or never verified), so the trend climbs from about 70% to about 90% as the agency tightens up; the recent months get the kinds that only hit the first month (late upload, late verification).
    /// Fixed numbers, no random draws.</summary>
    private static readonly Dictionary<string, (int Position, Defect Defect)[]> MonthPlan = new()
    {
        ["2025-11"] = [(0, Defect.BgMissing)],
        ["2025-12"] = [(0, Defect.CompetencyExpired)],
        ["2026-01"] = [(1, Defect.RequiredMissing)],
        ["2026-02"] = [(2, Defect.CompetencyLapses)],
        ["2026-03"] = [(2, Defect.CompetencyLate)],
        ["2026-04"] = [(1, Defect.UnverifiedLate), (3, Defect.CompetencyLapses)],
        ["2026-05"] = [(2, Defect.CompetencyLate)],
        ["2026-06"] = [(1, Defect.UnverifiedLate)],
        ["2026-07"] = [(2, Defect.UnverifiedLate)],
        ["2026-08"] = [(4, Defect.CompetencyLapses), (14, Defect.UnverifiedNever), (23, Defect.BgMissing)],
        ["2026-09"] = [(12, Defect.CompetencyLapses)],
        ["2026-10"] = [(5, Defect.UnverifiedLate)],
    };

    private sealed record Window(DateOnly Month, DateOnly From, DateOnly To);

    private sealed class Placement
    {
        public required Guid AssignmentId { get; init; }
        public required Guid CandidateId { get; init; }
        public required string First { get; init; }
        public required string Last { get; init; }
        public required string Email { get; init; }
        public required Guid JobId { get; init; }
        public required DateOnly Start { get; init; }
        public required DateOnly End { get; init; }
        public List<Window> Windows { get; } = [];
    }

    private sealed class Planned
    {
        public required Guid TypeId { get; init; }
        public required string Name { get; init; }
        public required bool Expires { get; init; }
        public required bool NeedsNumber { get; init; }
        public required bool NeedsState { get; init; }
        public DateTime UploadAt { get; set; }
        public DateTime? VerifyAt { get; set; }
        public DateOnly? ExpiresOn { get; set; }
        public bool Skip { get; set; }
    }

    private sealed class TimedStep(DateTime at, string description, Func<Task> run)
    {
        public DateTime At { get; } = at;
        public string Description { get; } = description;
        public Func<Task> Run { get; } = run;
    }

    public static async Task Run(SeedContext ctx, DateTime start)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        var today = AssignmentRules.TodayUtc();
        var thisMonth = SourceSpendRules.FirstOfMonth(today);
        var firstMonth = thisMonth.AddMonths(-(FileCompletenessRules.TrendMonths));   // 13 months: the trend of last month starts one month earlier than this month's
        var spanEnd = SourceSpendRules.LastOfMonth(thisMonth);
        var admin = ctx.AdminKey;
        var kit = CredentialStory.CreateKit(ctx);
        var typesByName = new Dictionary<string, CredentialTypeModel>(StringComparer.OrdinalIgnoreCase);
        var perDiemEmails = new Dictionary<string, Defect>(StringComparer.OrdinalIgnoreCase);

        await TenantSetup.Step(ctx, ctx.Clamp(start), async () =>
        {
            ctx.As(admin);
            foreach (var type in (await kit.TypeService.List(true)).Items)
                typesByName[type.Name] = type;
        });
        var typesById = typesByName.Values.ToDictionary(x => x.Id);
        var competency = typesByName.Values.Where(x => x.Role == CredentialTypeRoleConstants.Competency).OrderBy(x => x.Name, StringComparer.Ordinal).FirstOrDefault();
        var background = typesByName.Values.Where(x => x.Role == CredentialTypeRoleConstants.BackgroundCheck).OrderBy(x => x.Name, StringComparer.Ordinal).FirstOrDefault();
        if (competency == null || background == null)
        {
            ctx.Logger.LogWarning("File completeness: the tenant has no competency / background check type (CredentialTypeCatalog changed?); skipped.");
            return;
        }

        // ---- 1. Per diem requisitions with hired clinicians, back-dated ----
        var perDiemJobs = await SeedPerDiem(ctx, today, perDiemEmails);

        // ---- 2. Baseline job requirement where a worked month had no requirement ----
        var placements = await LoadPlacements(ctx, firstMonth, spanEnd, today);
        var baselined = await AddBaselineRequirements(ctx, kit, typesByName, placements, spanEnd);

        // ---- 3. Documents ----
        placements = await LoadPlacements(ctx, firstMonth, spanEnd, today);
        var documents = await GiveDocuments(ctx, kit, typesById, competency, background, placements, perDiemEmails, spanEnd, today);

        // ---- 4. A requirement added mid-month with no document ----
        var added = await AddMidMonthRequirement(ctx, kit, typesByName, today);

        // ---- 5. Read the report back as the administrator ----
        await TenantSetup.Step(ctx, ctx.Clamp(ctx.Latest), async () =>
        {
            ctx.As(admin);
            var analytics = new AnalyticsService(ctx.ServiceConfig, ctx.JobAuth);
            var lastComplete = SourceSpendRules.FirstOfMonth(today).AddMonths(-1);
            var report = await analytics.GetFileCompleteness(lastComplete.ToString("yyyy-MM"));
            var current = await analytics.GetFileCompleteness(thisMonth.ToString("yyyy-MM"));

            ctx.Logger.LogInformation("File completeness: {PerDiemJobs} per diem requisitions, {Baselined} jobs got a baseline BLS requirement, {Documents} documents uploaded, {Added} mid-month requirement(s) added.", perDiemJobs, baselined, documents, added);
            foreach (var month in report.Trend)
                ctx.Logger.LogInformation("  {Month:yyyy-MM} per diem {PerDiem}, travel {Travel}", month.Month, Describe(month.Strata, FileCompletenessAssignmentTypeConstants.PerDiem), Describe(month.Strata, FileCompletenessAssignmentTypeConstants.Travel));
            ctx.Logger.LogInformation("  {Month:yyyy-MM} (so far) per diem {PerDiem}, travel {Travel}", current.Month, Describe(current.Strata, FileCompletenessAssignmentTypeConstants.PerDiem), Describe(current.Strata, FileCompletenessAssignmentTypeConstants.Travel));
            ctx.Logger.LogInformation("  {Month:yyyy-MM}: {Incomplete} incomplete files ({Kinds}); unclassified {Unclassified} ({Types})", report.Month, report.IncompleteFiles.Count,
                string.Join(", ", report.IncompleteFiles.SelectMany(x => x.Gaps).GroupBy(x => $"{x.Name} {FileCompletenessRules.GapText(x.Gap)}").OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} x{x.Count()}")),
                report.Unclassified.Count, string.Join("; ", report.Unclassified.EmploymentTypes));
            ctx.Logger.LogInformation("  {Month:yyyy-MM}: {Incomplete} incomplete files ({Kinds})", current.Month, current.IncompleteFiles.Count,
                string.Join(", ", current.IncompleteFiles.SelectMany(x => x.Gaps).GroupBy(x => $"{x.Name} {FileCompletenessRules.GapText(x.Gap)}").OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} x{x.Count()}")));

            foreach (var type in new[] { FileCompletenessAssignmentTypeConstants.PerDiem, FileCompletenessAssignmentTypeConstants.Travel })
            {
                var stratum = report.Strata.First(x => x.AssignmentType == type);
                if (stratum.Denominator < 5 || stratum.Rate is not { } rate || rate < 0.75m || rate > 0.95m)
                    throw new InvalidOperationException($"File completeness story broke: {type} in {report.Month:yyyy-MM} is {Describe(report.Strata, type)}; it must have at least 5 placements and a rate between 0.75 and 0.95. Re-tune MonthPlan.");
            }
        });
    }

    private static string Describe(IEnumerable<FileCompletenessStratumModel> strata, FileCompletenessAssignmentTypeConstants type)
    {
        var s = strata.First(x => x.AssignmentType == type);
        return s.Rate is { } rate ? $"{s.Numerator} of {s.Denominator} ({rate:P0})" : s.Denominator == 0 ? "none" : $"{s.Denominator} placements (withheld)";
    }

    private static DateTime At(DateOnly day, int hour = 17, int minute = 30) => day.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Utc);

    // ------------------------------------------------------------------ 1. per diem

    private static async Task<int> SeedPerDiem(SeedContext ctx, DateOnly today, Dictionary<string, Defect> emails)
    {
        var blocks = Blocks.Where(x => ctx.FacilityIdFor(x.Facility) != null && ctx.Users.ContainsKey(x.RecruiterKey)).ToList();
        if (blocks.Count == 0)
            return 0;

        var assignments = new AssignmentService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
        var admin = ctx.AdminKey;
        var pipeline = ctx.Pipelines["default"];
        var hired = 0;

        foreach (var block in blocks)
        {
            var actor = block.RecruiterKey;
            var facilityId = ctx.FacilityIdFor(block.Facility);
            var startDay = today.AddDays(-block.StartedDaysAgo);
            var startUtc = At(startDay, 0, 0);
            var endDay = AssignmentRules.EndFromWeeks(startDay, block.Weeks);
            Guid jobId = Guid.Empty;
            List<Guid> openings = [];

            await TenantSetup.Step(ctx, ctx.Clamp(At(startDay.AddDays(-16), 17, 10)), async () =>
            {
                ctx.As(actor);
                var job = await ctx.Job.Create(new CreateJobModel
                {
                    Title = block.Title,
                    PipelineId = pipeline.PipelineId,
                    Description = $"Per diem shifts at {block.Facility}, booked a few weeks at a time; the clinician is hired for the block.",
                    Location = block.Location,
                    Specialty = block.Specialty,
                    Facility = block.Facility,
                    FacilityId = facilityId,
                    Summary = "Per diem block, 3 to 4 shifts a week.",
                    EmploymentType = "Per diem",
                    StartDate = startUtc,
                    DurationWeeks = block.Weeks,
                    Shift = block.Shift,
                });
                jobId = job.Id;
                await ctx.Job.SetRecruiter(job.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[actor] });
                foreach (var _ in block.Hires)
                    await ctx.Job.CreateOpening(job.Id, new CreateOpeningModel());

                ctx.As(admin);
                foreach (var opening in (await ctx.Job.ListOpenings(job.Id)).Items)
                    await ctx.Job.ApproveOpening(job.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });

                ctx.As(actor);
                await ctx.Job.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
                openings = (await ctx.Job.ListOpenings(job.Id)).Items.Where(x => x.FilledByTicketId == null).Select(x => x.Id).ToList();
            });

            var tickets = new List<Guid>();
            for (var i = 0; i < block.Hires.Length; i++)
            {
                var hire = block.Hires[i];
                var email = $"zz.{hire.First}.{hire.Last}@example.com".ToLowerInvariant();
                emails[email] = hire.Defect;
                await TenantSetup.Step(ctx, ctx.Clamp(At(startDay.AddDays(-10), 17, 10 + i * 7)), async () =>
                {
                    ctx.As(actor);
                    var candidate = await ctx.Candidate.Create(new CreateCandidateModel { FirstName = hire.First, LastName = hire.Last, Email = email, Source = "Agency database" });
                    var ticket = await ctx.Ticket.Create(new CreateTicketModel { Title = $"{hire.First} {hire.Last}", CandidateId = candidate.Id, JobId = jobId, AssignedToUserId = ctx.Users[actor] });
                    foreach (var role in new[] { StageRole.Interview, StageRole.Offer })
                        await ctx.Ticket.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = pipeline[role] });
                    tickets.Add(ticket.Id);
                });
            }

            for (var i = 0; i < block.Hires.Length; i++)
            {
                var ticketId = tickets[i];
                var opening = openings[i];
                await TenantSetup.Step(ctx, ctx.Clamp(At(startDay.AddDays(-4), 17, 10 + i * 7)), async () =>
                {
                    ctx.As(actor);
                    await ctx.Ticket.MoveStage(ticketId, new MoveTicketStageModel { StageId = pipeline[StageRole.Hired], OpeningId = opening, Note = "Placed." });
                    var current = (await assignments.GetForTicket(ticketId)).Assignment;
                    if (current == null)
                    {
                        ctx.As(admin);
                        await assignments.Create(ticketId, new CreateAssignmentModel { Facility = block.Facility, FacilityId = facilityId, Shift = block.Shift, StartDate = startDay, EndDate = endDay });
                    }
                });
                hired++;
            }
        }

        ctx.Logger.LogInformation("File completeness: {Hired} per diem clinicians hired on {Jobs} requisitions.", hired, blocks.Count);
        return blocks.Count;
    }

    // ------------------------------------------------------------------ shared: placements and windows

    private static async Task<List<Placement>> LoadPlacements(SeedContext ctx, DateOnly firstMonth, DateOnly spanEnd, DateOnly today)
    {
        var rows = await ctx.TenantContext.Assignment.AsNoTracking()
            .Where(a => a.Status != AssignmentStatusConstants.Cancelled && a.StartDate <= spanEnd && a.EndDate >= firstMonth)
            .Select(a => new { a.Id, a.CandidateId, a.JobId, a.StartDate, a.EndDate, EmploymentType = a.Job!.EmploymentType, a.Candidate!.FirstName, a.Candidate.LastName, a.Candidate.Email })
            .ToListAsync();

        var result = new List<Placement>();
        foreach (var row in rows.OrderBy(x => x.StartDate).ThenBy(x => x.Email, StringComparer.OrdinalIgnoreCase))
        {
            if (FileCompletenessRules.AssignmentTypeOf(row.EmploymentType) == FileCompletenessAssignmentTypeConstants.Unclassified || CredentialReadinessEngine.NormalizeEmail(row.Email) is not { } email)
                continue;

            var placement = new Placement { AssignmentId = row.Id, CandidateId = row.CandidateId, First = row.FirstName, Last = row.LastName, Email = email, JobId = row.JobId, Start = row.StartDate, End = row.EndDate };
            for (var month = firstMonth; month <= spanEnd; month = month.AddMonths(1))
            {
                if (FileCompletenessRules.Window(row.StartDate, row.EndDate, month, today) is { } window)
                    placement.Windows.Add(new Window(month, window.From, window.To));
            }

            if (placement.Windows.Count > 0)
                result.Add(placement);
        }

        return result;
    }

    /// <summary>The job's required rows as the report sees them for one window (created on or before the window end, merged job over facility over client).</summary>
    private static List<CredentialReadinessEngine.RequirementRow> Required(ILookup<Guid, CredentialReadinessEngine.RequirementRow> rows, Guid jobId, DateOnly windowEnd)
        => CredentialReadinessEngine.MergeByJob(rows[jobId].Where(x => DateOnly.FromDateTime(x.CreatedTimestamp) <= windowEnd)).Where(x => x.IsRequired).ToList();

    // ------------------------------------------------------------------ 2. baseline requirement

    private static async Task<int> AddBaselineRequirements(SeedContext ctx, CredentialStory.Kit kit, Dictionary<string, CredentialTypeModel> types, List<Placement> placements, DateOnly spanEnd)
    {
        if (!types.TryGetValue(Bls, out var bls))
            return 0;

        var jobIds = placements.Select(x => x.JobId).Distinct().ToList();
        var rows = (await CredentialReadinessEngine.LoadRequirementRows(ctx.TenantContext, jobIds)).Where(x => DateOnly.FromDateTime(x.CreatedTimestamp) <= spanEnd).ToLookup(x => x.JobId);

        var needy = new List<(Guid JobId, DateOnly Day)>();
        foreach (var group in placements.GroupBy(x => x.JobId))
        {
            var windows = group.SelectMany(p => p.Windows).ToList();
            if (!windows.Any(w => Required(rows, group.Key, w.To).Count == 0) || rows[group.Key].Any(x => x.TypeId == bls.Id && x.Source == CredentialRequirementSourceConstants.Job))
                continue;

            needy.Add((group.Key, windows.Min(w => w.From).AddDays(-20)));
        }

        foreach (var (jobId, day) in needy.OrderBy(x => x.Day).ThenBy(x => x.JobId))
        {
            await TenantSetup.Step(ctx, ctx.Clamp(At(day, 16, 20)), async () =>
            {
                ctx.As(ctx.AdminKey);
                var items = (await kit.Requirements.List(jobId)).Items.Select(x => new JobCredentialRequirementInputModel { CredentialTypeId = x.CredentialTypeId, IsRequired = x.IsRequired }).ToList();
                items.Add(new JobCredentialRequirementInputModel { CredentialTypeId = bls.Id, IsRequired = true });
                await kit.Requirements.Replace(jobId, new SetJobCredentialRequirementsModel { Items = items });
            });
        }

        return needy.Count;
    }

    // ------------------------------------------------------------------ 3. documents

    private static async Task<int> GiveDocuments(SeedContext ctx, CredentialStory.Kit kit, Dictionary<Guid, CredentialTypeModel> typesById, CredentialTypeModel competency, CredentialTypeModel background,
        List<Placement> placements, Dictionary<string, Defect> perDiemEmails, DateOnly spanEnd, DateOnly today)
    {
        var jobIds = placements.Select(x => x.JobId).Distinct().ToList();
        var rows = (await CredentialReadinessEngine.LoadRequirementRows(ctx.TenantContext, jobIds)).Where(x => DateOnly.FromDateTime(x.CreatedTimestamp) <= spanEnd).ToLookup(x => x.JobId);
        var emails = placements.Select(x => x.Email).Distinct().ToList();
        var allTypeIds = rows.SelectMany(x => x).Select(x => x.TypeId).Concat([competency.Id, background.Id]).Distinct().ToList();
        var existing = (await CredentialReadinessEngine.LoadWallet(ctx.TenantContext, emails, allTypeIds)).Select(x => (x.Email, x.TypeId)).ToHashSet();

        var radarFloor = today.AddDays(100);
        var groups = placements.GroupBy(x => x.Email, StringComparer.OrdinalIgnoreCase).OrderBy(x => x.Min(p => p.Windows[0].From)).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
        var monthCounts = new Dictionary<string, int>();
        var actions = new List<TimedStep>();
        var holders = new Dictionary<(string Email, Guid TypeId), Guid>();
        var defects = new Dictionary<Defect, int>();

        foreach (var group in groups)
        {
            var list = group.ToList();
            var first = list.Min(p => p.Windows[0].From);
            var last = list.Max(p => p.Windows[^1].To);

            // What the file needs, and from which day: required non-licence documents (a licence would move the licence map), a competency record and a background check.
            var needs = new Dictionary<Guid, DateOnly>();
            foreach (var placement in list)
            {
                foreach (var window in placement.Windows)
                {
                    foreach (var row in Required(rows, placement.JobId, window.To))
                    {
                        if (!typesById.TryGetValue(row.TypeId, out var type) || type.Category == CredentialCategoryConstants.License || type.RequiresIssuingState)
                            continue;

                        var from = DateOnly.FromDateTime(row.CreatedTimestamp) > window.From ? DateOnly.FromDateTime(row.CreatedTimestamp) : window.From;
                        needs[row.TypeId] = needs.TryGetValue(row.TypeId, out var known) && known <= from ? known : from;
                    }
                }
            }

            var items = needs.OrderBy(x => x.Value).ThenBy(x => typesById[x.Key].Name, StringComparer.Ordinal)
                .Select(x => Plan(typesById[x.Key], x.Value, last, radarFloor)).ToList();
            var comp = Plan(competency, first, last, radarFloor);
            var bg = Plan(background, first, last, radarFloor);

            // A deliberate gap: the named per diem hires, and every Nth single-placement candidate by era.
            var defect = perDiemEmails.TryGetValue(group.Key, out var named) ? named : Defect.None;
            if (defect == Defect.None && list.Count == 1 && !perDiemEmails.ContainsKey(group.Key))
            {
                var month = first.ToString("yyyy-MM");
                var position = monthCounts.GetValueOrDefault(month);
                monthCounts[month] = position + 1;
                if (MonthPlan.TryGetValue(month, out var plan) && plan.FirstOrDefault(x => x.Position == position) is { Defect: not Defect.None } hit)
                    defect = hit.Defect;
            }

            if (defect != Defect.None)
            {
                defect = ApplyDefect(defect, list[0], items, comp, bg, existing, group.Key);
                defects[defect] = defects.GetValueOrDefault(defect) + 1;
                ctx.Logger.LogInformation("  gap: {Email} starting {Start:yyyy-MM-dd}: {Defect}", group.Key, first, defect);
            }

            var person = new Person { FirstName = list[0].First, LastName = list[0].Last, Email = group.Key, Phone = string.Empty, CurrentCompany = string.Empty, CurrentTitle = string.Empty, YearsExperience = 0 };
            var digits = 810000 + groups.IndexOf(group) * 37;
            foreach (var item in items.Append(comp).Append(bg).Where(x => !x.Skip))
            {
                var capture = item;
                var key = (group.Key, capture.TypeId);
                var candidateId = list[0].CandidateId;
                var type = typesById[capture.TypeId];
                actions.Add(new TimedStep(capture.UploadAt, $"{person.FullName}: uploads {capture.Name}", async () =>
                {
                    var uploadDay = DateOnly.FromDateTime(capture.UploadAt);
                    var details = new CredentialDetailsModel
                    {
                        Number = capture.NeedsNumber ? $"DOC-{digits}" : null,
                        IssuingState = capture.NeedsState ? "OR" : null,
                        IssuedOn = capture.ExpiresOn?.AddDays(-365) is { } issued && issued < uploadDay ? issued : uploadDay.AddDays(-30),
                        ExpiresOn = capture.Expires ? capture.ExpiresOn : null,
                    };
                    ctx.AsCandidate(person.Email);
                    var created = await kit.Wallet.Create(new CreateCandidateCredentialModel
                    {
                        CredentialTypeId = capture.TypeId,
                        Details = details,
                        File = CredentialStory.BuildFile(person, type, new CredentialStory.DocPlan { TypeName = capture.Name, Fate = CredentialStory.Fate.Verified, Class = CredentialStory.ExpiryClass.Valid, State = "OR", Digits = digits }, details, replacement: false),
                        UploadedVia = CredentialUploadSourceConstants.Web,
                    });
                    holders[key] = created.Id;
                }));

                if (capture.VerifyAt is { } verifyAt)
                {
                    actions.Add(new TimedStep(verifyAt, $"{person.FullName}: {capture.Name} verified", async () =>
                    {
                        ctx.As(ctx.AdminKey);
                        await kit.Staff.Verify(candidateId, holders[key]);
                    }));
                }
            }
        }

        ctx.Logger.LogInformation("File completeness: single-placement candidates by start month: {Counts}", string.Join(", ", monthCounts.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {x.Value}")));
        var ordered = actions.Select((x, i) => (Action: x, Index: i)).OrderBy(x => x.Action.At).ThenBy(x => x.Index).Select(x => x.Action).ToList();
        foreach (var action in ordered)
        {
            try
            {
                await TenantSetup.Step(ctx, ctx.Clamp(action.At), action.Run);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"File completeness step failed at {action.At:O}: {action.Description}", ex);
            }
        }

        ctx.Logger.LogInformation("File completeness: {Candidates} candidates, {Documents} documents ({Uploads} uploads, {Verifies} verifications); deliberate gaps {Defects}.",
            groups.Count, ordered.Count, ordered.Count(x => x.Description.Contains("uploads", StringComparison.Ordinal)), ordered.Count(x => x.Description.Contains("verified", StringComparison.Ordinal)),
            string.Join(", ", defects.OrderBy(x => x.Key).Select(x => $"{x.Key} x{x.Value}")));
        return ordered.Count(x => x.Description.Contains("uploads", StringComparison.Ordinal));
    }

    /// <summary>A document held from six days before the day it first applies, verified four days before, valid until at least 100 days from today (so the expiry radar does not move).</summary>
    private static Planned Plan(CredentialTypeModel type, DateOnly appliesFrom, DateOnly lastDay, DateOnly radarFloor)
    {
        var upload = appliesFrom.AddDays(-6);
        var expiry = new[] { upload.AddDays(365), lastDay.AddDays(30), radarFloor }.Max();
        return new Planned
        {
            TypeId = type.Id,
            Name = type.Name,
            Expires = type.RequiresExpiry,
            NeedsNumber = type.RequiresNumber,
            NeedsState = type.RequiresIssuingState,
            UploadAt = At(upload, 17, 30),
            VerifyAt = At(appliesFrom.AddDays(-4), 18, 15),
            ExpiresOn = expiry,
        };
    }

    /// <summary>Bends a complete file into one with a deliberate gap. Returns the defect actually applied (a fallback to a missing background check when the shape does not fit).</summary>
    private static Defect ApplyDefect(Defect defect, Placement placement, List<Planned> required, Planned comp, Planned bg, HashSet<(string Email, Guid TypeId)> existing, string email)
    {
        var window = placement.Windows[0];
        var monthEnd = SourceSpendRules.LastOfMonth(window.From);
        switch (defect)
        {
            case Defect.CompetencyLate:
            {
                // Uploaded two days after the placement started and verified the next day, still inside the first month: missing in the first month only.
                var upload = Min(window.From.AddDays(2), monthEnd.AddDays(-1));
                comp.UploadAt = At(upload, 17, 30);
                comp.VerifyAt = At(Min(upload.AddDays(1), monthEnd), 18, 15);
                return defect;
            }
            case Defect.CompetencyLapses when window.To.DayNumber - window.From.DayNumber >= 4:
                // The annual competency record ran out in the middle of the first month worked: "lapsed during the month", then "expired" in the months after.
                comp.ExpiresOn = window.From.AddDays((window.To.DayNumber - window.From.DayNumber) / 2);
                return defect;
            case Defect.CompetencyExpired:
                comp.ExpiresOn = window.From.AddDays(-25);
                return defect;
            case Defect.UnverifiedLate:
            {
                var target = required.FirstOrDefault(x => !x.Skip);
                var item = target ?? comp;
                var verify = Min(window.From.AddDays(8), monthEnd);
                if (verify > window.From)
                {
                    item.VerifyAt = At(verify, 18, 15);
                    return defect;
                }

                break;
            }
            case Defect.UnverifiedNever:
            {
                var item = required.FirstOrDefault(x => !x.Skip) ?? comp;
                item.VerifyAt = null;
                return defect;
            }
            case Defect.RequiredMissing:
            {
                var target = required.FirstOrDefault(x => !x.Skip && !existing.Contains((email, x.TypeId)));
                if (target != null)
                {
                    target.Skip = true;
                    return defect;
                }

                break;
            }
        }

        bg.Skip = true;
        return Defect.BgMissing;
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    // ------------------------------------------------------------------ 4. mid-month requirement

    private static async Task<int> AddMidMonthRequirement(SeedContext ctx, CredentialStory.Kit kit, Dictionary<string, CredentialTypeModel> types, DateOnly today)
    {
        if (!types.TryGetValue(FitTest, out var fit))
            return 0;

        var thisMonth = SourceSpendRules.FirstOfMonth(today);
        var day = thisMonth.AddMonths(-1).AddDays(13);   // the 14th of last month
        var facility = await ctx.TenantContext.Facility.AsNoTracking().Where(x => x.Name == FitTestFacility).Select(x => new { x.Id, x.ClientId }).FirstOrDefaultAsync();
        if (facility == null)
            return 0;

        await TenantSetup.Step(ctx, ctx.Clamp(At(day, 17, 45)), async () =>
        {
            ctx.As(ctx.AdminKey);
            var items = (await kit.ClientRequirements.List(facility.ClientId)).Items.Where(x => x.FacilityId == facility.Id)
                .Select(x => new ClientCredentialRequirementInputModel { CredentialTypeId = x.CredentialTypeId, IsRequired = x.IsRequired }).ToList();
            items.Add(new ClientCredentialRequirementInputModel { CredentialTypeId = fit.Id, IsRequired = true });
            await kit.ClientRequirements.Replace(facility.ClientId, new SetClientCredentialRequirementsModel { FacilityId = facility.Id, Items = items });
        });
        return 1;
    }
}
