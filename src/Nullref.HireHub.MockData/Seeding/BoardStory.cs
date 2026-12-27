using System.Globalization;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// The data behind the board features of Chunks 52c-52e, so the demo board is not plain: blocked cards (with a reason and a "blocked N days
/// ago" that is really that old), stage min/max limits (one stage over its limit, one below its minimum, one comfortably inside), job
/// colours, the company's "colour cards by" mode and pill layout, company colour rules, and a few more shared board saved views for the
/// quick-filter chips. Everything goes through the real services (TicketService.Block, PipelineService.UpdateStage, JobService.Update,
/// CompanyService.Update, BoardColorRuleService, SavedViewService).
///
/// Two entry points, because the two halves have different timing rules (the audit hash chain needs time-ordered writes):
/// <see cref="Schedule"/> registers the blocks on the timeline BEFORE the history runs (a block made "4 days ago" must be written at that
/// simulated instant, between the stories' own steps, and the ticket is looked up only when the step runs), like <see cref="MessageStory"/>;
/// <see cref="Run"/> is Finishing-time configuration, called after <see cref="Finishing.Run"/>'s own steps and BEFORE
/// <see cref="Integrations.Run"/> (an integration-owned job is read-only for staff once that has run, and a job update replaces every field).
/// Uses its own RNG, so it never shifts the draw order of the rest of the seed.
/// </summary>
public static class BoardStory
{
    private static readonly string[] GeneralReasons =
    [
        "Waiting on background check results",
        "Candidate on vacation until {date}",
        "Hiring manager out of office until {date}",
        "Waiting on reference checks",
        "Candidate weighing a competing offer, following up {date}",
        "Awaiting budget sign-off from finance",
    ];

    private static readonly string[] HealthcareReasons =
    [
        "Awaiting credential verification",
        "Waiting on state license verification",
        "Candidate on vacation until {date}",
        "Awaiting malpractice insurance paperwork",
        "Medical director out of office until {date}",
    ];

    // ------------------------------------------------------------------ timeline half

    /// <summary>Blocks a handful of still-active tickets, 1-9 days ago, by the ticket's own recruiter. The oldest block is the first slot
    /// (about 9 days, or the oldest the stories allow), so at least one card looks properly stalled. Only a ticket that was already in its
    /// current stage and assigned at that instant is eligible, so the block never precedes the ticket's own history.</summary>
    public static void Schedule(SeedContext ctx, IReadOnlyList<ApplicationStory> stories)
    {
        var rng = NewRng(ctx, 0xB10Cu);
        var slotDays = ctx.Profile.Jobs.Count >= 10 ? new[] { 9, 6, 4, 2, 1 } : new[] { 8, 3, 1 };
        var reasons = ctx.Profile.IsHealthcare ? HealthcareReasons : GeneralReasons;
        var reasonOffset = rng.Next(0, reasons.Length);

        var pool = stories
            .Where(x => x.Outcome.IsActive() && !x.Job.Definition.IsConfidential && x.AssignedFrom != null && x.Moves.Count > 0)
            .ToList();
        var used = new HashSet<ApplicationStory>();
        var perAssignee = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var slot = 0; slot < slotDays.Length; slot++)
        {
            ApplicationStory? story = null;
            var at = default(DateTime);
            // The wanted age first; if no ticket was in place that long ago, a little younger.
            for (var days = slotDays[slot]; days >= 1 && story == null; days--)
            {
                at = BlockInstant(ctx, rng, days);
                var eligible = pool.Where(x => !used.Contains(x) && at >= EarliestBlock(x)).ToList();
                if (eligible.Count == 0) continue;
                // Spread the blocks over the recruiters: prefer the one with the fewest so far.
                var fewest = eligible.Min(x => perAssignee.GetValueOrDefault(x.AssigneeAt(at)));
                story = rng.Pick(eligible.Where(x => perAssignee.GetValueOrDefault(x.AssigneeAt(at)) == fewest).ToList());
            }
            if (story == null) continue;

            used.Add(story);
            var assignee = story.AssigneeAt(at);
            perAssignee[assignee] = perAssignee.GetValueOrDefault(assignee) + 1;
            var actor = ctx.Profile.Users.FirstOrDefault(x => string.Equals(x.Key, assignee, StringComparison.OrdinalIgnoreCase)) is { IsActive: true }
                ? assignee
                : story.Job.Definition.RecruiterKey;
            // Slot 0 is the stalled one: a reason that has no end date.
            var reason = (slot == 0 ? reasons[0] : reasons[(slot + reasonOffset) % reasons.Length])
                .Replace("{date}", ctx.Latest.AddDays(3 + rng.Next(0, 8)).ToString("MMM d", CultureInfo.InvariantCulture));

            var target = story;
            ctx.Timeline.At(at, $"{target.Person.FullName}: blocked ({target.Job.Definition.Title})", async () =>
            {
                ctx.As(actor);
                await ctx.Ticket.Block(target.TicketId, new BlockTicketModel { Reason = reason });
            });
        }
    }

    /// <summary>The ticket must exist, be assigned and be in the stage it sits in today before it can be blocked there.</summary>
    private static DateTime EarliestBlock(ApplicationStory story)
        => new[] { story.AssignedFrom!.Value, story.Moves[^1].At, story.AppliedAt }.Max().AddHours(1);

    /// <summary>A weekday business-hours instant <paramref name="daysAgo"/> days before "now" (own RNG; SeedContext.Business would draw
    /// from the shared one). Always before <see cref="SeedContext.Latest"/>.</summary>
    private static DateTime BlockInstant(SeedContext ctx, Rng rng, int daysAgo)
    {
        var day = ctx.Latest.Date.AddDays(-daysAgo);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            day = day.AddDays(-1);
        return DateTime.SpecifyKind(day.AddHours(16 + rng.Next(0, 7)).AddMinutes(rng.Next(0, 60)), DateTimeKind.Utc);
    }

    // ------------------------------------------------------------------ finishing half

    /// <summary>Everything that is configuration rather than history: shared board views, colour rules, stage limits, job colours and the
    /// company's board settings. Call after <see cref="Finishing"/>'s own steps (it needs its three shared views and its last company
    /// update) and before <see cref="Integrations.Run"/>. Uses steps at <paramref name="start"/>, then every 3 seconds, never after
    /// <see cref="SeedContext.Latest"/>.</summary>
    public static async Task Run(SeedContext ctx, DateTime start)
    {
        var t = start;
        DateTime Next()
        {
            var at = ctx.Clamp(t);
            t = t.AddSeconds(3);
            return at;
        }

        var admin = ctx.AdminKey;
        var rng = NewRng(ctx, 0xC0102u);
        var healthcare = ctx.Profile.IsHealthcare;
        var screenViewName = healthcare ? "Credential screening queue" : "Screening queue";

        // ---- More shared board views, for the quick-filter chips (Finishing already made three). Only what the filter AST can express:
        // stage ids, stage kind, assignee, jobs, dates. ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var existing = (await ctx.SavedView.List(SavedViewSubjectConstants.TicketBoard)).Items
                .Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var interviewIds = StageIds(ctx, StageRole.Interview);
            var screenIds = StageIds(ctx, StageRole.Screen);
            var staleDate = ctx.Latest.AddDays(-5).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var views = new List<(string Name, FilterNodeModel Ast)>();
            if (interviewIds.Count > 0)
            {
                views.Add(("Interviewing now", Compare(FilterFieldConstants.CurrentStageId, FilterOperatorConstants.In, string.Join(",", interviewIds))));
                views.Add(("Needs a decision", And(
                    Compare(FilterFieldConstants.CurrentStageId, FilterOperatorConstants.In, string.Join(",", interviewIds)),
                    Compare(FilterFieldConstants.CurrentStageEnteredAt, FilterOperatorConstants.LessThan, staleDate))));
            }
            if (screenIds.Count > 0)
                views.Add((screenViewName, Compare(FilterFieldConstants.CurrentStageId, FilterOperatorConstants.In, string.Join(",", screenIds))));

            // Chunk 57b: "all of Cedar Grove Health" is a saved view, one per client (the ClientId filter field reads the ticket's job's facility's client).
            if (ctx.Profile.Clients.Count > 0)
            {
                var clientIds = await ctx.TenantContext.Client.AsNoTracking().ToDictionaryAsync(x => x.Name, x => x.Id);
                foreach (var client in ctx.Profile.Clients.Where(x => clientIds.ContainsKey(x.Name)))
                    views.Add(($"All of {client.Name}", Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.Equals, clientIds[client.Name].ToString())));
            }

            // Chunk 68c: "Lives within 50 mi" (candidate's home ZIP centre to the job facility's ZIP centre) for a tenant whose company radius is on.
            if (ctx.Profile.IsHealthcare)
                views.Add(("Lives within 50 mi", Compare(FilterFieldConstants.WithinMilesOf, FilterOperatorConstants.LessThanOrEqual, "50")));

            foreach (var (name, ast) in views.Where(x => !existing.Contains(x.Name)))
            {
                await ctx.SavedView.Create(new CreateSavedViewModel
                {
                    Name = name,
                    ShareScope = SavedViewShareScopeConstants.Tenant,
                    Subject = SavedViewSubjectConstants.TicketBoard,
                    FilterAst = ast,
                });
            }

            // Chunk 59a: the pipeline grid shows these views with the columns that suit them (the owner stores them on the view; the default columns otherwise).
            var created = (await ctx.SavedView.List(SavedViewSubjectConstants.TicketBoard)).Items
                .Where(x => x.OwnerUserId == ctx.Users[admin])
                .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First().Id, StringComparer.OrdinalIgnoreCase);
            if (created.TryGetValue(screenViewName, out var screenViewId))
            {
                await ctx.SavedView.SaveGridState(screenViewId, new SaveSavedViewGridStateModel
                {
                    Columns = [TicketGridColumns.Candidate, TicketGridColumns.Job, TicketGridColumns.Facility, TicketGridColumns.Stage, TicketGridColumns.DaysInStage, TicketGridColumns.Due,
                        TicketGridColumns.Readiness, TicketGridColumns.LicenceStates, TicketGridColumns.Availability, TicketGridColumns.Assignee],
                    Sort = TicketGridColumns.DueFirstOrder, // Chunk 60a: the screening queue is worked "Due first"
                });
            }
            if (created.TryGetValue("Interviewing now", out var interviewingViewId))
            {
                await ctx.SavedView.SaveGridState(interviewingViewId, new SaveSavedViewGridStateModel
                {
                    Columns = [TicketGridColumns.Candidate, TicketGridColumns.Job, TicketGridColumns.Client, TicketGridColumns.Facility, TicketGridColumns.DaysInStage,
                        TicketGridColumns.Submittal, TicketGridColumns.Assignee, TicketGridColumns.LastActivity],
                    Sort = "lastActivity:desc",
                });
            }
        });

        // Chunk 60a: how the SLA clock reads on the seeded board (a stage with a target and an Active kind has a due time), so a missing mix is visible in the seed log.
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            var clocks = await ctx.TenantContext.Ticket.AsNoTracking()
                .Select(x => new { x.CurrentStageEnteredAt, Kind = x.CurrentStage!.Kind, x.CurrentStage.TargetDays })
                .ToListAsync();
            var now = DateTime.UtcNow;
            var states = clocks
                .Select(x => SlaClock.StageDueAt(x.Kind, x.TargetDays, x.CurrentStageEnteredAt))
                .Where(x => x != null)
                .Select(x => SlaClock.State(x!.Value, now))
                .ToList();
            ctx.Logger.LogInformation("SLA clock: {Late} late, {Soon} due within 24 hours, {OnTrack} on track ({NoClock} tickets have no clock)",
                states.Count(x => x == BoardDueStateConstants.Late), states.Count(x => x == BoardDueStateConstants.DueSoon), states.Count(x => x == BoardDueStateConstants.OnTrack), clocks.Count - states.Count);
        });

        // ---- Company colour rules (first match wins), over tenant-shared views only ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var rules = new BoardColorRuleService(ctx.ServiceConfig);
            if ((await rules.List()).Items.Count > 0)
                return;

            var shared = (await ctx.SavedView.List(SavedViewSubjectConstants.TicketBoard)).Items
                .Where(x => x.ShareScope == SavedViewShareScopeConstants.Tenant)
                .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First().Id, StringComparer.OrdinalIgnoreCase);

            (string View, string Color)[] wanted =
            [
                ("Waiting more than a week", "amber"),
                ("Unassigned applications", "rose"),
                ("Offers in flight", "green"),
                (healthcare ? screenViewName : "Interviewing now", healthcare ? "teal" : "blue"),
            ];
            foreach (var (view, color) in wanted)
            {
                if (shared.TryGetValue(view, out var viewId))
                    await rules.Create(new SaveBoardColorRuleModel { SavedViewId = viewId, ColorKey = color });
            }
        });

        // ---- Stage limits: one stage over its maximum, one below its minimum, one inside. The counts exist only now, so the numbers are
        // derived from them. A limit is soft (a header hint), never a block. ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var counts = await ctx.TenantContext.Ticket.AsNoTracking()
                .Where(x => !x.IsDeleted)
                .GroupBy(x => x.CurrentStageId)
                .Select(g => new { StageId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.StageId, x => x.Count);
            int Count(Guid stageId) => counts.GetValueOrDefault(stageId);

            foreach (var map in ctx.Pipelines.Values)
            {
                var pipeline = await ctx.Pipeline.Get(map.PipelineId);
                var wanted = new Dictionary<StageRole, (int? Min, int? Max)>();

                if (map.Has(StageRole.Applied))
                    wanted[StageRole.Applied] = (null, Count(map[StageRole.Applied]) + 8); // comfortably inside

                StageRole? crowded = null;
                foreach (var role in new[] { StageRole.Assessment, StageRole.Screen })
                {
                    if (crowded == null && map.Has(role) && Count(map[role]) >= 2)
                        crowded = role;
                }
                if (crowded is { } over)
                {
                    var c = Count(map[over]);
                    wanted[over] = (null, c - Math.Max(1, c / 5)); // over its maximum
                }

                if (map.Has(StageRole.Offer))
                    wanted[StageRole.Offer] = (Count(map[StageRole.Offer]) + 2, null); // below its minimum

                foreach (var (role, limits) in wanted)
                {
                    var stage = pipeline.Stages.First(x => x.Id == map[role]);
                    await ctx.Pipeline.UpdateStage(stage.Id, new UpdatePipelineStageModel
                    {
                        Name = stage.Name,
                        CandidateFacingName = stage.CandidateFacingName,
                        Kind = stage.Kind,
                        Milestone = stage.Milestone,
                        IsSelectionProcedure = stage.IsSelectionProcedure,
                        TargetDays = stage.TargetDays,
                        MinTickets = limits.Min,
                        MaxTickets = limits.Max,
                    });
                }
            }
        });

        // ---- Job colours. JobService.Update replaces every field, so each one is copied from the job as it is. Jobs a client will own
        // (Integrations.Run, after this) are still editable now; afterwards their colour could not be set. ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var jobs = ctx.Jobs
                .Where(x => !x.Definition.IsConfidential && x.Definition.Lifecycle != DemoJobLifecycle.Cancelled)
                .ToList();
            var palette = rng.Shuffle(BoardColorPalette.Keys);
            var families = jobs.Select(x => x.Definition.Family).Distinct().ToList();
            var byFamily = families.Count >= 4; // a tenant with one or two families gets a colour per job instead

            for (var i = 0; i < jobs.Count; i++)
            {
                if (i % 5 == 4) continue; // a few jobs stay uncoloured, as most real boards have
                var job = await ctx.Job.Get(jobs[i].JobId);
                if (job.IntegrationClientId != null || !string.IsNullOrEmpty(job.Color)) continue;

                var color = palette[(byFamily ? families.IndexOf(jobs[i].Definition.Family) : i) % palette.Count];
                await ctx.Job.Update(job.Id, new UpdateJobModel
                {
                    Title = job.Title,
                    Description = job.Description,
                    Location = job.Location,
                    CompensationMin = job.CompensationMin,
                    CompensationMax = job.CompensationMax,
                    CompensationCurrency = job.CompensationCurrency,
                    CompensationPeriod = job.CompensationPeriod,
                    Color = color,
                });
            }
        });

        // ---- Company board settings: read-modify-write (PUT /company replaces every field). Healthcare shows Rules mode, the rest the
        // job colours (Specialty mode uses Job.Color when set). Blocked is always the first pill. ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var company = await ctx.Company.Get();
            await ctx.Company.Update(new UpdateCompanyModel
            {
                Name = company.Name,
                Website = company.Website,
                Address = company.Address,
                RequireOpeningsForJobs = company.RequireOpeningsForJobs,
                RequireOpeningsForHires = company.RequireOpeningsForHires,
                RequireCompensationRangeForPosting = company.RequireCompensationRangeForPosting,
                GuaranteedOutcomeNotificationEnabled = company.GuaranteedOutcomeNotificationEnabled,
                ShowOutcomeReasonToCandidates = company.ShowOutcomeReasonToCandidates,
                SlaAlertingEnabled = company.SlaAlertingEnabled,
                AutomationsEnabled = company.AutomationsEnabled,
                RetentionPurgeEnabled = company.RetentionPurgeEnabled,
                IdentityVerificationEnabled = company.IdentityVerificationEnabled,
                FeedbackRemindersEnabled = company.FeedbackRemindersEnabled,
                FeedbackReminderAfterHours = company.FeedbackReminderAfterHours,
                BoardHideClosedAfterDays = company.BoardHideClosedAfterDays,
                BlockSubmitWhenCredentialsMissing = company.BlockSubmitWhenCredentialsMissing,
                LocalRadiusMiles = company.LocalRadiusMiles,
                SubmittalFeedbackHours = company.SubmittalFeedbackHours,
                SubmittalOwnershipDays = company.SubmittalOwnershipDays,
                BlockDuplicateSubmittals = company.BlockDuplicateSubmittals,
                WallboardShowsNames = company.WallboardShowsNames,
                ShowHcssMeasureIds = company.ShowHcssMeasureIds,
                BoardCardColorMode = healthcare ? BoardCardColorModeConstants.Rules : BoardCardColorModeConstants.Specialty,
                BoardCardPills = healthcare
                    ? [BoardCardPillConstants.Blocked, BoardCardPillConstants.Readiness, BoardCardPillConstants.Offer]
                    : [BoardCardPillConstants.Blocked, BoardCardPillConstants.FeedbackOverdue, BoardCardPillConstants.Interview],
                LogoUrl = company.LogoUrl,
                PrimaryColorHex = company.PrimaryColorHex,
                Headline = company.Headline,
                CareerSiteDescription = company.CareerSiteDescription,
            });
        });
    }

    // ------------------------------------------------------------------ helpers

    private static Rng NewRng(SeedContext ctx, uint salt)
        => new(ctx.Options.RandomSeed ^ salt ^ (uint)ctx.Profile.TenantName.Sum(c => (int)c));

    /// <summary>The stage ids that play <paramref name="role"/> in any of the tenant's pipelines.</summary>
    private static List<Guid> StageIds(SeedContext ctx, StageRole role)
        => ctx.Pipelines.Values.Where(x => x.Has(role)).Select(x => x[role]).ToList();

    private static FilterNodeModel Compare(FilterFieldConstants field, FilterOperatorConstants op, string value)
        => new() { NodeType = FilterNodeTypeConstants.Compare, Field = field, Operator = op, Value = value };

    private static FilterNodeModel And(params FilterNodeModel[] clauses)
        => new() { NodeType = FilterNodeTypeConstants.And, Clauses = clauses.ToList() };
}
