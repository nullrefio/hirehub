namespace Nullref.HireHub.MockData.Seeding;

/// <summary>The last things an established customer has configured, done once the history is in
/// place (so e.g. the workflow rules below don't retroactively block the seeded moves).</summary>
public static class Finishing
{
    public static async Task Run(SeedContext ctx)
    {
        var t = ctx.Latest.AddMinutes(-9);
        DateTime Next() => t = t.AddSeconds(30);
        var admin = ctx.AdminKey;
        var rng = ctx.Rng;
        var defaultPipeline = ctx.Pipelines["default"];

        // ---- Saved views ----
        foreach (var recruiter in ctx.Profile.Users.Where(x => x.IsActive && x.Role == DemoUserRole.Recruiter))
        {
            await TenantSetup.Step(ctx, Next(), async () =>
            {
                ctx.As(recruiter.Key);
                await ctx.SavedView.Create(new CreateSavedViewModel
                {
                    Name = "My active candidates",
                    ShareScope = SavedViewShareScopeConstants.Private,
                    Subject = SavedViewSubjectConstants.TicketBoard,
                    FilterAst = And(Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.Equals, ctx.Users[recruiter.Key].ToString()),
                        Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, "Active")),
                });
            });
        }
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var offerStages = ctx.Pipelines.Values.Select(x => x[StageRole.Offer].ToString());
            await ctx.SavedView.Create(new CreateSavedViewModel
            {
                Name = "Offers in flight",
                ShareScope = SavedViewShareScopeConstants.Tenant,
                Subject = SavedViewSubjectConstants.TicketBoard,
                FilterAst = Compare(FilterFieldConstants.CurrentStageId, FilterOperatorConstants.In, string.Join(",", offerStages)),
            });
            await ctx.SavedView.Create(new CreateSavedViewModel
            {
                Name = "Waiting more than a week",
                ShareScope = SavedViewShareScopeConstants.Tenant,
                Subject = SavedViewSubjectConstants.TicketBoard,
                FilterAst = And(Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, "Active"),
                    Compare(FilterFieldConstants.CurrentStageEnteredAt, FilterOperatorConstants.LessThan, ctx.Latest.AddDays(-7).ToString("yyyy-MM-dd"))),
            });
            await ctx.SavedView.Create(new CreateSavedViewModel
            {
                Name = "Unassigned applications",
                ShareScope = SavedViewShareScopeConstants.Tenant,
                Subject = SavedViewSubjectConstants.TicketBoard,
                FilterAst = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.AssignedToUserId, Operator = FilterOperatorConstants.IsNull },
            });
        });

        // ---- Workflow: every pipeline already carries its default transitions (PipelineService writes them with each stage:
        // Advance, Send back, Fast-track, Extend offer, Accept offer, Reject, Withdraw, Reopen). Here the tenant has tuned them: a
        // few domain-flavoured names and extra ways back into the process. Done after the history, like the rules below, but none
        // of it is needed by the stories: every move they make is already allowed by the defaults (see AGENTS.md). ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var def = ctx.Pipelines["default"];
            if (ctx.Profile.IsHealthcare)
            {
                await Transition(ctx, def, StageRole.Applied, StageRole.Interview, "Fast-track credentialed locum");
                await Transition(ctx, def, StageRole.Rejected, StageRole.Screen, "Re-open after credential lapse");
                await Transition(ctx, def, StageRole.Offer, StageRole.Screen, "Re-verify credentials");
                await Transition(ctx, def, StageRole.Withdrawn, StageRole.Screen, "Re-engage candidate");
            }
            else
            {
                await Transition(ctx, def, StageRole.Applied, StageRole.Interview, "Fast-track referral");
                await Transition(ctx, def, StageRole.Rejected, StageRole.Interview, "Revive silver medalist");
                await Transition(ctx, def, StageRole.Withdrawn, StageRole.Screen, "Re-engage candidate");
            }

            if (ctx.Pipelines.TryGetValue("engineering", out var engineering))
            {
                await Transition(ctx, engineering, StageRole.Applied, StageRole.Interview, "Fast-track referral to onsite");
                await Transition(ctx, engineering, StageRole.Screen, StageRole.Interview, "Skip take-home");
                await Transition(ctx, engineering, StageRole.Rejected, StageRole.Interview, "Re-run onsite loop");
                await Transition(ctx, engineering, StageRole.Withdrawn, StageRole.Screen, "Re-engage candidate");
            }
        });

        // ---- Workflow rules (engineering pipeline): an offer needs two submitted scorecards and must
        // be made by the hiring manager ----
        if (ctx.Pipelines.TryGetValue("engineering", out var eng))
        {
            await TenantSetup.Step(ctx, Next(), async () =>
            {
                ctx.As(admin);
                // The default Extend offer transition (Onsite loop -> Offer) already exists: name it and attach the rules to it.
                var transition = (await Transition(ctx, eng, StageRole.Interview, StageRole.Offer, "Extend offer (two scorecards, hiring manager)"))!;
                await ctx.Workflow.AddRule(transition.Id, new CreateTransitionRuleModel
                {
                    RuleKind = RuleKindConstants.MinScorecards,
                    Phase = RulePhaseConstants.Validator,
                    Ordinal = 0,
                    Config = new TransitionRuleConfigModel { MinCount = 2 },
                    ErrorMessage = "At least two submitted scorecards are needed before an offer.",
                });
                await ctx.Workflow.AddRule(transition.Id, new CreateTransitionRuleModel
                {
                    RuleKind = RuleKindConstants.ActorHasJobRole,
                    Phase = RulePhaseConstants.Validator,
                    Ordinal = 1,
                    Config = new TransitionRuleConfigModel { JobRole = JobRoleConstants.HiringManager },
                    ErrorMessage = "Only the hiring manager can move a candidate to Offer.",
                });
                await ctx.Workflow.AddEffect(transition.Id, new CreateTransitionEffectModel
                {
                    EffectKind = EffectKindConstants.AddNote,
                    Ordinal = 0,
                    Config = new TransitionEffectConfigModel { Value = "Moved to Offer - recruiter to draft the offer within 2 business days." },
                });
            });
        }

        // ---- Automations ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var nudge = await ctx.Automation.Create(new CreateAutomationRuleModel
            {
                Name = "Nudge on applications waiting 14+ days",
                TriggerKind = AutomationTriggerKindConstants.DaysInStageAtLeast,
                TriggerDays = 14,
                Condition = Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, "Active"),
                IsActive = true,
            });
            await ctx.Automation.AddAction(nudge.Id, new CreateAutomationActionModel
            {
                ActionKind = AutomationActionKindConstants.AddNote,
                Ordinal = 0,
                Config = new AutomationActionConfigModel { Value = "Automated reminder: this application has been in the same stage for 14+ days." },
            });
            var receipt = await ctx.Automation.Create(new CreateAutomationRuleModel
            {
                Name = "Send 'Application received' automatically",
                TriggerKind = AutomationTriggerKindConstants.TicketCreated,
                IsActive = false,
            });
            await ctx.Automation.AddAction(receipt.Id, new CreateAutomationActionModel
            {
                ActionKind = AutomationActionKindConstants.SendEmail,
                Ordinal = 0,
                Config = new AutomationActionConfigModel { EmailTemplateId = ctx.EmailTemplates["received"] },
            });
            if (ctx.Profile.IsHealthcare)
            {
                // Chunk 54c: the "what's next?" nudge. Off, like the other demo rules that would write to people's records, so switching it on is the admin's choice.
                var endingSoon = await ctx.Automation.Create(new CreateAutomationRuleModel
                {
                    Name = "Ask what's next 21 days before an assignment ends",
                    TriggerKind = AutomationTriggerKindConstants.AssignmentEndingInDays,
                    TriggerDays = 21,
                    IsActive = false,
                });
                await ctx.Automation.AddAction(endingSoon.Id, new CreateAutomationActionModel
                {
                    ActionKind = AutomationActionKindConstants.AddNote,
                    Ordinal = 0,
                    Config = new AutomationActionConfigModel { Value = "Automated reminder: this assignment ends in 21 days or fewer. Ask what is next and see Ending soon for open jobs that fit." },
                });

                // Chunk 58b: a submittal with no answer after the company's feedback window (48 hours). Off, like the rule above.
                var noReply = await ctx.Automation.Create(new CreateAutomationRuleModel
                {
                    Name = "Note when a client has not answered a submittal",
                    TriggerKind = AutomationTriggerKindConstants.SubmittalAwaitingFeedback,
                    IsActive = false,
                });
                await ctx.Automation.AddAction(noReply.Id, new CreateAutomationActionModel
                {
                    ActionKind = AutomationActionKindConstants.AddNote,
                    Ordinal = 0,
                    Config = new AutomationActionConfigModel { Value = "Automated reminder: the client has not answered this submittal. Call the contact, or withdraw it from the Submittals list." },
                });
            }
            var referrals = await ctx.Automation.Create(new CreateAutomationRuleModel
            {
                Name = "Tag new candidates as Inbound",
                TriggerKind = AutomationTriggerKindConstants.CandidateCreated,
                IsActive = false,
            });
            await ctx.Automation.AddAction(referrals.Id, new CreateAutomationActionModel
            {
                ActionKind = AutomationActionKindConstants.AddTag,
                Ordinal = 0,
                Config = new AutomationActionConfigModel { Value = "Inbound" },
            });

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
                AutomationsEnabled = true,
                RetentionPurgeEnabled = company.RetentionPurgeEnabled,
                IdentityVerificationEnabled = company.IdentityVerificationEnabled,
                FeedbackRemindersEnabled = company.FeedbackRemindersEnabled,
                FeedbackReminderAfterHours = company.FeedbackReminderAfterHours,
                BoardHideClosedAfterDays = company.BoardHideClosedAfterDays,
                BoardCardColorMode = company.BoardCardColorMode,
                BoardCardPills = company.BoardCardPills,
                BlockSubmitWhenCredentialsMissing = company.BlockSubmitWhenCredentialsMissing,
                LocalRadiusMiles = company.LocalRadiusMiles,
                SubmittalFeedbackHours = company.SubmittalFeedbackHours,
                SubmittalOwnershipDays = company.SubmittalOwnershipDays,
                BlockDuplicateSubmittals = company.BlockDuplicateSubmittals,
                WallboardShowsNames = company.WallboardShowsNames,
                ShowHcssMeasureIds = company.ShowHcssMeasureIds,
                LogoUrl = company.LogoUrl,
                PrimaryColorHex = company.PrimaryColorHex,
                Headline = company.Headline,
                CareerSiteDescription = company.CareerSiteDescription,
            });
        });

        // ---- Record keeping: a revised retention policy (shows policy history) and one legal hold ----
        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            await ctx.RecordKeeping.SetRetentionPolicy(new SetRetentionPolicyModel
            {
                RecordClass = RecordClassConstants.TicketApplicationRecord,
                DurationDays = 730,
                Basis = "Company policy: keep application records for 2 years",
                Jurisdiction = "US-WA",
            });
            var closedJob = ctx.Jobs.FirstOrDefault(x => x.Definition.Lifecycle == DemoJobLifecycle.Cancelled) ?? ctx.Jobs.FirstOrDefault(x => x.Definition.Lifecycle == DemoJobLifecycle.Filled);
            if (closedJob != null)
                await ctx.RecordKeeping.OpenHold(new OpenLegalHoldModel { Scope = LegalHoldScopeConstants.Job, ScopeId = closedJob.JobId, MatterRef = "Records request 2026-014" });
        });

        // ---- Team chat channels, job-board integration clients + API tokens, job ownership (last: client-owned jobs are read-only) ----
        // Chunk 68a: home locations for every candidate the history created (and the facility/candidate point read-back).
        await GeographyStory.Run(ctx, Next());
        // Chunk 68b: open orders at the travel client's out-of-state facilities (late, own steps, no shared Rng).
        await TravelDemandStory.Run(ctx, Next());
        // Chunk 68c: a few existing applicants re-homed just inside and outside the 50-mile Local line (late, deterministic, no shared Rng).
        await RadiusStory.Run(ctx, Next());
        await BoardStory.Run(ctx, Next());
        t = t.AddMinutes(1); // BoardStory.Run uses about 15 simulated seconds from its start
        await HotlistStory.Run(ctx, Next());
        t = t.AddMinutes(1); // HotlistStory.Run uses about 3 simulated seconds from its start
        await QueueStory.Run(ctx, Next());
        t = t.AddMinutes(1); // QueueStory.Run uses about 6 simulated seconds from its start
        await RecruiterTargetStory.Run(ctx, Next());
        t = t.AddMinutes(1); // RecruiterTargetStory.Run uses one simulated step
        await DigestStory.Run(ctx, Next());
        t = t.AddMinutes(1); // DigestStory.Run uses one simulated step
        await CalendarStory.Run(ctx, Next());
        t = t.AddMinutes(1); // CalendarStory.Run uses one simulated step
        await Integrations.Run(ctx, Next());
        // Chunk 68d: travel clinicians on assignment at the travel client's facilities, with home states. Last of all (deterministic, no shared Rng), so no story above picks one of them for its own purposes and no earlier read-back moves for that reason.
        await TravelPlacementStory.Run(ctx, Next());
        t = t.AddMinutes(1); // TravelPlacementStory.Run uses a few simulated seconds from its start
        // Chunk 69: monthly spend per source and the cost-per-start read-back. After everything else so no earlier story's timing or ordering shifts; it adds no candidates or tickets and uses no shared Rng.
        await SourceSpendStory.Run(ctx, Next());
        t = t.AddMinutes(1); // SourceSpendStory.Run uses one simulated step
        // Chunk 70: personnel-file completeness. Last of all: back-dated per diem placements, documents and requirements through the services (no shared Rng, positions by zz.* e-mails), then the report read-back.
        await FileCompletenessStory.Run(ctx, Next());
    }

    /// <summary>Names the transition between two stage roles, creating it when the defaults did not already provide it. Null when the
    /// pipeline has no stage for one of the roles.</summary>
    private static async Task<StageTransitionModel?> Transition(SeedContext ctx, PipelineMap map, StageRole from, StageRole to, string name)
    {
        if (!map.Has(from) || !map.Has(to))
            return null;

        var rows = (await ctx.Workflow.ListForPipeline(map.PipelineId)).Items;
        var existing = rows.FirstOrDefault(x => x.FromStageId == map[from] && x.ToStageId == map[to]);
        if (existing != null)
        {
            return await ctx.Workflow.Update(existing.Id, new UpdateStageTransitionModel
            {
                FromStageId = existing.FromStageId,
                ToStageId = existing.ToStageId,
                Name = name,
                IsActive = existing.IsActive,
            });
        }

        return await ctx.Workflow.Create(new CreateStageTransitionModel
        {
            PipelineId = map.PipelineId,
            FromStageId = map[from],
            ToStageId = map[to],
            Name = name,
            IsActive = true,
        });
    }

    private static FilterNodeModel Compare(FilterFieldConstants field, FilterOperatorConstants op, string value)
        => new() { NodeType = FilterNodeTypeConstants.Compare, Field = field, Operator = op, Value = value };

    private static FilterNodeModel And(params FilterNodeModel[] clauses)
        => new() { NodeType = FilterNodeTypeConstants.And, Clauses = clauses.ToList() };
}
