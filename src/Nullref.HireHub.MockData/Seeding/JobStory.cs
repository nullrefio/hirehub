namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Plans and schedules one requisition's lifecycle: created by its recruiter, hiring team granted,
/// scorecard and kickoff written and signed off, openings requested and approved, approved/opened
/// and (usually) posted to the career site, then - depending on <see cref="DemoJobLifecycle"/> -
/// handed to a new recruiter, put on hold, filled or cancelled.
/// </summary>
public static class JobStory
{
    public static JobState Plan(SeedContext ctx, DemoJob job, DateTime today)
    {
        var pipeline = job.UseEngineeringPipeline && ctx.Pipelines.TryGetValue("engineering", out var eng) ? eng : ctx.Pipelines["default"];
        var state = new JobState(job, pipeline);
        var rng = ctx.Rng;

        state.CreatedAt = ctx.Business(today.AddDays(-job.CreatedDaysAgo));
        state.OpenedAt = ctx.BusinessAfter(state.CreatedAt, rng.Next(2, 5));
        if (state.IsPosted) state.PostedAt = ctx.BusinessAfter(state.OpenedAt, rng.NextDouble() * 0.6);
        if (job.PreviousRecruiterKey != null) state.HandoffAt = ctx.BusinessAfter(state.CreatedAt, job.CreatedDaysAgo * 0.35);

        state.ClosedAt = job.ClosedDaysAgo is { } closedDaysAgo && job.Lifecycle is DemoJobLifecycle.OnHold or DemoJobLifecycle.Filled or DemoJobLifecycle.Cancelled
            ? ctx.Business(today.AddDays(-closedDaysAgo))
            : job.Lifecycle switch
            {
                DemoJobLifecycle.OnHold => ctx.Business(today.AddDays(-rng.Next(12, 19))),
                DemoJobLifecycle.Filled => ctx.Business(today.AddDays(-rng.Next(14, 24))),
                DemoJobLifecycle.Cancelled => ctx.Business(today.AddDays(-rng.Next(30, 40))),
                _ => null,
            };
        state.ApplicationWindowEnd = state.ClosedAt ?? ctx.Latest;

        // Screener questions are decided now (the custom fields exist after setup) so application
        // stories planned next can answer them; the "post" step attaches them to the job.
        if (state.IsPosted)
        {
            state.QuestionFieldIds.AddRange([ctx.CustomFields["workauth"], ctx.CustomFields["notice"], ctx.CustomFields["why"]]);
            if (job.Family is JobFamily.Engineering or JobFamily.Sales or JobFamily.Data)
                state.QuestionFieldIds.Add(ctx.CustomFields["salary"]);
        }
        return state;
    }

    public static void Schedule(SeedContext ctx, JobState state)
    {
        var job = state.Definition;
        var rng = ctx.Rng;
        var creator = job.PreviousRecruiterKey ?? job.RecruiterKey;
        var admin = ctx.AdminKey;
        var t = state.CreatedAt;

        ctx.Timeline.At(t, $"{job.Title}: create requisition", async () =>
        {
            ctx.As(creator);
            var created = await ctx.Job.Create(new CreateJobModel
            {
                Title = job.Title,
                PipelineId = state.Pipeline.PipelineId,
                IsConfidential = job.IsConfidential,
                Description = Description(job),
                Location = job.Location,
                CompensationMin = job.CompensationMin,
                CompensationMax = job.CompensationMax,
                CompensationCurrency = "USD",
                CompensationPeriod = job.CompensationPeriod,
                ExternalId = job.ExternalId,
                Specialty = job.Specialty,
                Facility = job.Facility,
                FacilityId = ctx.FacilityIdFor(job.Facility),
                Summary = job.Summary,
                EmploymentType = job.EmploymentType,
                StartDate = job.StartInDays is { } startInDays ? state.CreatedAt.Date.AddDays(startInDays) : null,
                DurationWeeks = job.DurationWeeks,
                Shift = job.Shift,
            });
            state.JobId = created.Id;
            await ctx.Job.SetRecruiter(state.JobId, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[creator] });

            // Hiring team. The creator is already Recruiter (JobService.Create grants it).
            await Grant(ctx, state, job.HiringManagerKey, JobRoleConstants.HiringManager);
            foreach (var interviewer in job.InterviewerKeys.Where(x => !string.Equals(x, job.HiringManagerKey, StringComparison.OrdinalIgnoreCase)))
                await Grant(ctx, state, interviewer, JobRoleConstants.Interviewer);
            if (job.CoordinatorKey != null) await Grant(ctx, state, job.CoordinatorKey, JobRoleConstants.Coordinator);
            await Grant(ctx, state, admin, JobRoleConstants.Approver);

            // Scorecard (interview kits pick their focus attributes from it).
            if (job.Scorecard.Count > 0)
            {
                var scorecard = await ctx.Scorecard.Create(state.JobId, new SaveScorecardModel { Name = $"{job.Title} scorecard" });
                var categoryOrder = 0;
                foreach (var (category, attributes) in job.Scorecard)
                {
                    var cat = await ctx.Scorecard.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = category, DisplayOrder = categoryOrder++ });
                    var attributeOrder = 0;
                    foreach (var attribute in attributes)
                        state.ScorecardAttributeIds.Add((await ctx.Scorecard.AddAttribute(cat.Id, new SaveScorecardAttributeModel { Name = attribute, DisplayOrder = attributeOrder++ })).Id);
                }
            }

            await ctx.Kickoff.Create(state.JobId, new SaveJobKickoffModel
            {
                Objectives = $"Hire {job.Openings} x {job.Title}. {job.Summary}",
                Qualifications = string.Join("\n", job.Requirements.Select(x => "- " + x)),
            });
        });

        // Kickoff sign-offs, one by one. A just-created requisition only has the recruiter's.
        t = ctx.BusinessAfter(t, 0.2 + rng.NextDouble() * 0.5);
        ctx.Timeline.At(t, $"{job.Title}: recruiter signs kickoff", async () => { ctx.As(creator); await ctx.Kickoff.SignAsRecruiter(state.JobId); });
        if (job.Lifecycle != DemoJobLifecycle.AwaitingApproval)
        {
            t = ctx.BusinessAfter(t, rng.NextDouble() * 1.2);
            ctx.Timeline.At(t, $"{job.Title}: hiring manager signs kickoff", async () => { ctx.As(job.HiringManagerKey); await ctx.Kickoff.SignAsHiringManager(state.JobId); });
            if (job.CoordinatorKey != null)
            {
                t = ctx.BusinessAfter(t, rng.NextDouble() * 0.8);
                ctx.Timeline.At(t, $"{job.Title}: coordinator signs kickoff", async () => { ctx.As(job.CoordinatorKey); await ctx.Kickoff.SignAsCoordinator(state.JobId); });
            }
        }

        // Openings: requested by the recruiter, approved by the admin/approver.
        var request = ctx.BusinessAfter(state.CreatedAt, 0.1);
        ctx.Timeline.At(request, $"{job.Title}: request {job.Openings} opening(s)", async () =>
        {
            ctx.As(creator);
            for (var i = 0; i < job.Openings; i++) await ctx.Job.CreateOpening(state.JobId, new CreateOpeningModel());
        });

        if (job.Lifecycle == DemoJobLifecycle.AwaitingApproval)
            return; // Opening(s) stay Pending; no Approved/Opened/Posted events yet.

        var approve = state.OpenedAt.AddHours(-2) > request ? state.OpenedAt.AddHours(-2) : request.AddMinutes(30);
        ctx.Timeline.At(approve, $"{job.Title}: approve openings + requisition", async () =>
        {
            ctx.As(admin);
            foreach (var opening in (await ctx.Job.ListOpenings(state.JobId)).Items)
            {
                await ctx.Job.ApproveOpening(state.JobId, new ApproveOpeningJobModel { OpeningId = opening.Id });
                state.ApprovedOpeningIds.Add(opening.Id);
            }
            await ctx.Job.RecordEvent(state.JobId, new RecordEventJobModel { EventType = JobEventTypeConstants.Approved, Note = "Budget approved in headcount review." });
        });

        ctx.Timeline.At(state.OpenedAt, $"{job.Title}: open requisition", async () =>
        {
            ctx.As(creator);
            await ctx.Job.RecordEvent(state.JobId, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
        });

        if (state.PostedAt is { } postedAt)
        {
            ctx.Timeline.At(postedAt, $"{job.Title}: post to career site", async () =>
            {
                ctx.As(creator);
                await ctx.Job.RecordEvent(state.JobId, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted, Note = "Posted to the career site and job boards." });
                // Screener questions candidates answer on the career site (chosen in Plan).
                foreach (var fieldId in state.QuestionFieldIds)
                    await ctx.JobQuestion.Add(state.JobId, new AddJobQuestionModel { CustomFieldId = fieldId, IsRequiredOverride = fieldId == ctx.CustomFields["workauth"] });
            });
        }

        // Recruiter handoff: the original recruiter leaves the company; their requisition and open
        // tickets move to the new recruiter (JobRecruiterHistory, deactivated login).
        if (state.HandoffAt is { } handoff && job.PreviousRecruiterKey != null)
        {
            ctx.Timeline.At(handoff, $"{job.Title}: recruiter handoff", async () =>
            {
                ctx.As(admin);
                await Grant(ctx, state, job.RecruiterKey, JobRoleConstants.Recruiter);
                await ctx.Job.SetRecruiter(state.JobId, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[job.RecruiterKey] });
                var previousId = ctx.Users[job.PreviousRecruiterKey];
                var actor = (await ctx.Job.ListActors(state.JobId)).Items.SingleOrDefault(x => x.UserId == previousId && x.JobRole == JobRoleConstants.Recruiter);
                if (actor != null) await ctx.Job.DeleteActor(state.JobId, new DeleteActorJobModel { ActorId = actor.Id });

                // Reassign the departing recruiter's open tickets on this job.
                var openTickets = await ctx.TenantContext.Ticket.AsNoTracking()
                    .Where(x => x.JobId == state.JobId && x.AssignedToUserId == previousId && x.CurrentStage!.Kind == StageKindConstants.Active)
                    .Select(x => new { x.Id, x.Title })
                    .ToListAsync();
                foreach (var ticket in openTickets)
                    await ctx.Ticket.Update(ticket.Id, new UpdateTicketModel { Title = ticket.Title, AssignedToUserId = ctx.Users[job.RecruiterKey] });

                var user = ctx.UserKey(job.PreviousRecruiterKey);
                if (!user.IsActive)
                {
                    var account = await ctx.UserAccounts.Get(previousId);
                    await ctx.UserAccounts.Update(previousId, new UpdateUserAccountModel
                    {
                        FirstName = account.FirstName,
                        LastName = account.LastName,
                        IsActive = false,
                        RoleList = account.RoleList,
                    });
                }
            });
        }

        if (state.ClosedAt is { } closedAt)
        {
            var (eventType, note, actorKey) = job.Lifecycle switch
            {
                DemoJobLifecycle.OnHold => (JobEventTypeConstants.OnHold, "Paused pending the Q-next budget review.", job.HiringManagerKey),
                DemoJobLifecycle.Filled => (JobEventTypeConstants.Filled, "All openings filled.", job.RecruiterKey),
                _ => (JobEventTypeConstants.Cancelled, "Requisition cancelled - moving to a flexible office lease.", job.HiringManagerKey),
            };
            ctx.Timeline.At(closedAt, $"{job.Title}: {eventType}", async () =>
            {
                ctx.As(actorKey);
                await ctx.Job.RecordEvent(state.JobId, new RecordEventJobModel { EventType = eventType, Note = note });
                if (job.Lifecycle == DemoJobLifecycle.Cancelled)
                {
                    foreach (var opening in (await ctx.Job.ListOpenings(state.JobId)).Items.Where(x => x.ClosedAt == null))
                        await ctx.Job.CloseOpening(state.JobId, new CloseOpeningModel { OpeningId = opening.Id, CloseReason = "Requisition cancelled" });
                }
            });
        }
    }

    private static async Task Grant(SeedContext ctx, JobState state, string userKey, JobRoleConstants role)
        => await ctx.Job.CreateActor(state.JobId, new CreateJobRoleActorModel { UserId = ctx.Users[userKey], JobRole = role });

    private static string Description(DemoJob job) =>
        $"{job.Summary}\n\nWhat you'll do\n{string.Join("\n", job.Responsibilities.Select(x => "- " + x))}"
        + $"\n\nWhat we're looking for\n{string.Join("\n", job.Requirements.Select(x => "- " + x))}";
}
