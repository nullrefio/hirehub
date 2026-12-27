namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Tenant-wide configuration a real customer would do in their first days: staff accounts and
/// custom roles, company profile and policy switches, pipelines with SLA targets, e-mail templates,
/// outcome and decline reasons, the offer letter, custom fields and screener questions. Everything
/// goes through the feature services exactly as the admin screens would.
/// </summary>
public static class TenantSetup
{
    public const string EngineeringPipelineName = "Engineering pipeline";

    public static async Task Run(SeedContext ctx, DateTime start)
    {
        var t = start;
        DateTime Next(double minutes) => t = t.AddMinutes(minutes);
        var admin = ctx.AdminKey;

        // Tenant provisioning created the admin; it's the first user.
        await Step(ctx, Next(1), async () =>
        {
            var users = (await ctx.UserAccounts.List()).Items;
            ctx.Users[admin] = users.Single(x => x.Email == ctx.Email(admin)).UserId;
        });

        // ---- Custom roles on top of the three built-in ones ----
        Guid hiringManagerRole = Guid.Empty, interviewerRole = Guid.Empty, offerManagerRole = Guid.Empty;
        Guid adminRole = Guid.Empty, recruiterRole = Guid.Empty, managerRole = Guid.Empty;
        await Step(ctx, Next(3), async () =>
        {
            ctx.As(admin);
            var roles = (await ctx.Roles.List()).Items;
            adminRole = roles.Single(x => x.Name == "Admin").Id;
            recruiterRole = roles.Single(x => x.Name == "Recruiter").Id;
            managerRole = roles.Single(x => x.Name == "Manager").Id;
            hiringManagerRole = (await ctx.Roles.Create(new CreateRoleModel
            {
                Name = "Hiring Manager",
                Permissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage,
                    PermissionConstants.AssignTickets, PermissionConstants.ViewScorecards, PermissionConstants.SubmitScorecard,
                    PermissionConstants.ViewCompensation, PermissionConstants.ApproveOpenings, PermissionConstants.ViewAnalytics],
            })).Id;
            interviewerRole = (await ctx.Roles.Create(new CreateRoleModel
            {
                Name = "Interviewer",
                Permissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.SubmitScorecard],
            })).Id;
            offerManagerRole = (await ctx.Roles.Create(new CreateRoleModel
            {
                Name = "Offer Management",
                Permissions = [PermissionConstants.ViewCompensation, PermissionConstants.ExtendOffer, PermissionConstants.ViewScorecards,
                    PermissionConstants.ViewAnalytics, PermissionConstants.ManageOutcomeReasons],
            })).Id;
        });

        // ---- Staff accounts ----
        foreach (var user in ctx.Profile.Users.Where(x => x.Role != DemoUserRole.Admin))
        {
            await Step(ctx, Next(2), async () =>
            {
                ctx.As(admin);
                List<Guid> roleList = user.Role switch
                {
                    DemoUserRole.Recruiter => [recruiterRole, offerManagerRole],
                    DemoUserRole.Manager when user.IsHiringManager => [managerRole, hiringManagerRole],
                    DemoUserRole.Manager => [managerRole, interviewerRole],
                    _ => [adminRole],
                };
                var created = await ctx.UserAccounts.Create(new CreateUserAccountModel
                {
                    Email = ctx.Email(user.Key),
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Password = ctx.Options.Password,
                    RoleList = roleList,
                });
                ctx.Users[user.Key] = created.UserId;
            });
        }

        // ---- Company profile + policy switches (Update overwrites every field) ----
        await Step(ctx, Next(5), async () =>
        {
            ctx.As(admin);
            await ctx.Company.Update(new UpdateCompanyModel
            {
                Name = ctx.Profile.CompanyName,
                Website = ctx.Profile.Website,
                Address = ctx.Profile.Address,
                RequireOpeningsForJobs = false,
                RequireOpeningsForHires = false,
                RequireCompensationRangeForPosting = true,
                GuaranteedOutcomeNotificationEnabled = true,
                ShowOutcomeReasonToCandidates = false,
                SlaAlertingEnabled = true,
                AutomationsEnabled = false, // switched on at the very end - see Finishing
                RetentionPurgeEnabled = false,
                IdentityVerificationEnabled = false,
                LocalRadiusMiles = ctx.Profile.IsHealthcare ? 50 : null, // Chunk 68a: the "Local" flag is on for the staffing tenant (50 mi), off for the tech tenant
                LogoUrl = null,
                PrimaryColorHex = ctx.Profile.PrimaryColorHex,
                Headline = ctx.Profile.Headline,
                CareerSiteDescription = ctx.Profile.CareerSiteDescription,
            });
        });

        // ---- Pipelines: SLA targets on the default one (TargetDays drive "stalled" and the
        // analytics maturity window), a Withdrawn stage, and an engineering pipeline ----
        await Step(ctx, Next(6), async () =>
        {
            ctx.As(admin);
            var pipeline = await ctx.Pipeline.GetDefault();
            var targets = new Dictionary<StageMilestoneConstants, int>
            {
                [StageMilestoneConstants.Applied] = 3,
                [StageMilestoneConstants.Screen] = 5,
                [StageMilestoneConstants.Interview] = 10,
                [StageMilestoneConstants.Offer] = 5,
            };
            foreach (var stage in pipeline.Stages.Where(x => x.Kind == StageKindConstants.Active && targets.ContainsKey(x.Milestone)))
            {
                await ctx.Pipeline.UpdateStage(stage.Id, new UpdatePipelineStageModel
                {
                    Name = stage.Name,
                    CandidateFacingName = stage.CandidateFacingName,
                    Kind = stage.Kind,
                    Milestone = stage.Milestone,
                    IsSelectionProcedure = stage.IsSelectionProcedure,
                    TargetDays = targets[stage.Milestone],
                });
            }
            await ctx.Pipeline.AddStage(pipeline.Id, new CreatePipelineStageModel
            {
                Name = "Withdrawn",
                CandidateFacingName = "Application withdrawn",
                Kind = StageKindConstants.Withdrawn,
                Milestone = StageMilestoneConstants.Archived,
                IsSelectionProcedure = false,
            });

            // Chunk 58a: the healthcare agency sends nurses to its clients, so its pipeline has a "Submitted to client" stage before the interview. AddStage appends, so the stages are put
            // in order afterwards (the workflow's transitions follow: Screening -> Submit to client, Submit to client -> Interview, and a move back records no second submittal).
            if (ctx.Profile.IsHealthcare)
            {
                var withWithdrawn = await ctx.Pipeline.GetDefault();
                var submitted = await ctx.Pipeline.AddStage(pipeline.Id, new CreatePipelineStageModel
                {
                    Name = "Submitted to client",
                    CandidateFacingName = "Presented to the facility",
                    Kind = StageKindConstants.Active,
                    Milestone = StageMilestoneConstants.ClientSubmitted,
                    IsSelectionProcedure = true,
                    TargetDays = 2,
                });
                var ordered = withWithdrawn.Stages.OrderBy(x => x.Ordinal).Select(x => x.Id).ToList();
                var interviewAt = ordered.FindIndex(id => withWithdrawn.Stages.Single(s => s.Id == id).Milestone == StageMilestoneConstants.Interview);
                ordered.Insert(interviewAt < 0 ? ordered.Count : interviewAt, submitted.Id);
                await ctx.Pipeline.ReorderStages(pipeline.Id, new ReorderPipelineStagesModel { OrderedStageIds = ordered });
            }

            ctx.Pipelines["default"] = PipelineMap.From(await ctx.Pipeline.GetDefault());
        });

        if (ctx.Profile.HasEngineeringPipeline)
        {
            await Step(ctx, Next(4), async () =>
            {
                ctx.As(admin);
                var pipeline = await ctx.Pipeline.Create(new CreatePipelineModel
                {
                    Name = EngineeringPipelineName,
                    Description = "Adds a take-home technical assessment and an onsite loop. Used by engineering and data roles.",
                });
                (string Name, string Facing, StageKindConstants Kind, StageMilestoneConstants Milestone, bool Selection, int? Target)[] stages =
                [
                    ("Applied", "Application received", StageKindConstants.Active, StageMilestoneConstants.Applied, false, 3),
                    ("Recruiter screen", "Intro call", StageKindConstants.Active, StageMilestoneConstants.Screen, true, 4),
                    ("Technical assessment", "Technical exercise", StageKindConstants.Active, StageMilestoneConstants.Assessment, true, 7),
                    ("Onsite loop", "Interviews", StageKindConstants.Active, StageMilestoneConstants.Onsite, true, 10),
                    ("Offer", "Offer", StageKindConstants.Active, StageMilestoneConstants.Offer, true, 5),
                    ("Hired", "Hired", StageKindConstants.Hired, StageMilestoneConstants.Hired, false, null),
                    ("Rejected", "Not moving forward", StageKindConstants.Rejected, StageMilestoneConstants.Archived, false, null),
                    ("Withdrawn", "Application withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, false, null),
                ];
                foreach (var s in stages)
                {
                    await ctx.Pipeline.AddStage(pipeline.Id, new CreatePipelineStageModel
                    {
                        Name = s.Name,
                        CandidateFacingName = s.Facing,
                        Kind = s.Kind,
                        Milestone = s.Milestone,
                        IsSelectionProcedure = s.Selection,
                        TargetDays = s.Target,
                    });
                }
                ctx.Pipelines["engineering"] = PipelineMap.From(await ctx.Pipeline.Get(pipeline.Id));
            });
        }

        // ---- E-mail templates (only the four whitelisted tokens are allowed) ----
        (string Key, string Name, string Subject, string Body)[] templates =
        [
            ("received", "Application received", "We received your application for {{job.title}}",
                "Hi {{candidate.first_name}},\n\nThanks for applying for the {{job.title}} role at {{company.name}}. Our team reviews every application and we'll be in touch within a week.\n\nThe {{company.name}} recruiting team"),
            ("invite", "Interview invitation", "Next steps for {{job.title}} at {{company.name}}",
                "Hi {{candidate.first_name}},\n\nWe enjoyed learning about your background and would love to set up interviews for the {{job.title}} role. You'll receive a scheduling link shortly.\n\nBest,\n{{company.name}} recruiting"),
            ("reject-early", "Rejection - application review", "Your application for {{job.title}}",
                "Hi {{candidate.first_name}},\n\nThank you for your interest in {{company.name}}. After careful review we've decided not to move forward with your application for {{job.title}}. We'll keep your details on file for future roles.\n\nKind regards,\n{{company.name}} recruiting"),
            ("reject-late", "Rejection - after interviews", "Update on the {{job.title}} role",
                "Hi {{candidate.first_name}},\n\nThank you for the time you spent interviewing with us. It was a close decision, but we've decided to move forward with another candidate for {{job.title}}. We genuinely appreciated getting to know you.\n\nWarmly,\n{{company.name}}"),
            ("closed", "Position closed", "The {{job.title}} role at {{company.name}}",
                "Hi {{candidate.first_name}},\n\nWe wanted to let you know that the {{job.title}} position has been closed, so we won't be progressing applications for it. Thank you for your interest in {{company.name}}.\n\n{{company.name}} recruiting"),
            ("welcome", "Welcome aboard", "Welcome to {{company.name}}, {{candidate.first_name}}!",
                "Hi {{candidate.first_name}},\n\nWe're thrilled you've accepted our offer for {{job.title}}. Your onboarding coordinator will reach out with next steps before your first day.\n\nSee you soon,\nEveryone at {{company.name}}"),
        ];
        foreach (var tpl in templates)
        {
            await Step(ctx, Next(2), async () =>
            {
                ctx.As(admin);
                ctx.EmailTemplates[tpl.Key] = (await ctx.EmailTemplate.Create(new SaveEmailTemplateModel { Name = tpl.Name, Subject = tpl.Subject, Body = tpl.Body })).Id;
            });
        }

        // ---- Outcome reasons (none are seeded by provisioning; moving to Rejected requires one) ----
        await Step(ctx, Next(4), async () =>
        {
            ctx.As(admin);
            (string Key, string Name, string? Template)[] rejected =
            [
                ("experience", "Not enough relevant experience", "reject-early"),
                ("skills", "Skills did not match the role", "reject-early"),
                ("comp", "Compensation expectations too far apart", "reject-early"),
                ("location", "Location / work authorization", "reject-early"),
                ("bar", "Did not meet the interview bar", "reject-late"),
                ("other-candidate", "Moved forward with another candidate", "reject-late"),
                ("closed", "Position closed or filled", "closed"),
                ("rescinded", "Offer rescinded", null),
            ];
            foreach (var r in rejected)
            {
                ctx.RejectReasons[r.Key] = (await ctx.OutcomeReason.Create(new SaveOutcomeReasonModel
                {
                    Name = r.Name,
                    StageKind = StageKindConstants.Rejected,
                    DefaultEmailTemplateId = r.Template == null ? null : ctx.EmailTemplates[r.Template],
                })).Id;
            }
            (string Key, string Name)[] withdrawn =
            [
                ("other-offer", "Accepted another offer"), ("personal", "Personal circumstances"),
                ("comp", "Compensation"), ("unresponsive", "Stopped responding"),
            ];
            foreach (var r in withdrawn)
                ctx.WithdrawReasons[r.Key] = (await ctx.OutcomeReason.Create(new SaveOutcomeReasonModel { Name = r.Name, StageKind = StageKindConstants.Withdrawn })).Id;

            foreach (var name in new[] { "Accepted a competing offer", "Compensation", "Counter-offer from current employer", "Relocation", "Role scope or level" })
                ctx.OfferDeclineReasons[name] = (await ctx.OfferDeclineReason.Create(new SaveOfferDeclineReasonModel { Name = name })).Id;

            ctx.OfferLetterTemplateId = (await ctx.OfferLetterTemplate.Create(new SaveOfferLetterTemplateModel
            {
                Name = "Standard offer letter",
                Subject = "Your offer to join {{company.name}}",
                Body = "Dear {{candidate.first_name}} {{candidate.last_name}},\n\nWe are delighted to offer you the position of {{job.title}} at {{company.name}}.\n\n"
                    + "Compensation: {{offer.compensation}}\nStart date: {{offer.start_date}}\n\n"
                    + "This offer is contingent on the successful completion of our standard background check. Please sign below to accept.\n\nSincerely,\n{{company.name}}",
            })).Id;
        });

        // ---- Custom fields (ticket-level; three double as career-site screener questions) ----
        await Step(ctx, Next(5), async () =>
        {
            ctx.As(admin);
            (string Key, string Name, CustomFieldTypeConstants Type, bool Required, bool Confidential, string? GhostText)[] fields =
            [
                ("workauth", "Work authorization", CustomFieldTypeConstants.Text, true, false, "e.g. US citizen, needs visa sponsorship"),
                ("notice", "Notice period", CustomFieldTypeConstants.Text, false, false, "e.g. 2 weeks"),
                ("salary", "Desired compensation", CustomFieldTypeConstants.Numeric, false, true, "Annual amount, e.g. 90000"),
                ("start", "Earliest start date", CustomFieldTypeConstants.Date, false, false, null),
                ("why", "Why are you interested in this role?", CustomFieldTypeConstants.Multiline, false, false, "Tell us in a few sentences"),
            ];
            var order = 0;
            foreach (var f in fields)
            {
                ctx.CustomFields[f.Key] = (await ctx.CustomField.Create(new CreateCustomFieldModel
                {
                    Name = f.Name,
                    Type = f.Type,
                    IsRequired = f.Required,
                    DisplayOrder = order++,
                    IsConfidential = f.Confidential,
                    GhostText = f.GhostText,
                })).Id;
            }
        });

        // ---- Application-integrity blocklist ----
        await Step(ctx, Next(3), async () =>
        {
            ctx.As(admin);
            await ctx.Integrity.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.EmailDomain, Value = "spam-applications.example", Notes = "Bulk fake applications, see ticket SUP-212" });
            await ctx.Integrity.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.IpAddress, Value = "198.51.100.66", Notes = "Automated submissions" });
        });
    }

    /// <summary>Setup runs before the timeline starts, as individual steps at explicit instants.</summary>
    public static async Task Step(SeedContext ctx, DateTime at, Func<Task> action)
    {
        ctx.Clock.Enter(at);
        try { await action(); }
        finally
        {
            ctx.Clock.Exit();
            ctx.TenantContext.ChangeTracker.Clear();
        }
    }
}
