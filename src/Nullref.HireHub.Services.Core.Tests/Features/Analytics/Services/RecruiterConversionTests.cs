using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 55b: the recruiter conversion leaderboard (<c>GetRecruiterConversion</c>). Every timestamp is written relative to <see cref="Day0"/> (2026-03-01 UTC), so nothing depends on the wall clock. One pipeline per <see cref="Seed"/>, in board
/// order: Applied, Screen, Assessment, Interview, Offer, Hired, then Rejected. A job's recruiter history is written explicitly, because that is what the report reads.
/// </summary>
public class RecruiterConversionTests : TestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static DateOnly D(int offset) => DateOnly.FromDateTime(Day0.AddDays(offset));
    private static DateTime At(int day, int hour = 12) => Day0.AddDays(day).AddHours(hour);

    private AnalyticsService BuildService() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private enum St { Applied, Screen, Assessment, Interview, Offer, Hired, Rejected, Submitted }

    private sealed record World(Guid PipelineId, Guid CandidateId, Dictionary<St, Guid> Stages);

    private World Seed(bool withSubmitted = false)
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);

        var stages = new Dictionary<St, Guid>();
        void Stage(St key, int ordinal, StageKindConstants kind, StageMilestoneConstants milestone)
        {
            var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = key.ToString(), Ordinal = ordinal, Kind = kind, Milestone = milestone };
            context.PipelineStage.Add(stage);
            stages[key] = stage.Id;
        }

        Stage(St.Applied, 0, StageKindConstants.Active, StageMilestoneConstants.Applied);
        Stage(St.Screen, 1, StageKindConstants.Active, StageMilestoneConstants.Screen);
        Stage(St.Assessment, 2, StageKindConstants.Active, StageMilestoneConstants.Assessment);
        Stage(St.Interview, 3, StageKindConstants.Active, StageMilestoneConstants.Interview);
        Stage(St.Offer, 4, StageKindConstants.Active, StageMilestoneConstants.Offer);
        Stage(St.Hired, 5, StageKindConstants.Hired, StageMilestoneConstants.Hired);
        Stage(St.Rejected, 6, StageKindConstants.Rejected, StageMilestoneConstants.Archived);
        if (withSubmitted)
            Stage(St.Submitted, 7, StageKindConstants.Active, StageMilestoneConstants.ClientSubmitted);

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();

        return new World(pipeline.Id, candidate.Id, stages);
    }

    private Guid SeedUser(string first)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = first, LastName = "Recruiter", Email = $"{first}.{Guid.NewGuid():N}@acme.test".ToLowerInvariant(), IsActive = true };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    /// <summary>A job whose recruiter history is the given spans (user, first day, last day or null for open). <paramref name="currentRecruiter"/> is the cache column; without history rows it is the only record.</summary>
    private Guid SeedJob(World world, (Guid? User, int From, int? To)[] history, Guid? currentRecruiter = null, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = world.PipelineId, IsConfidential = confidential, RecruiterUserId = currentRecruiter };
        context.Job.Add(job);
        foreach (var span in history)
        {
            context.JobRecruiterHistory.Add(new TenantEntity.JobRecruiterHistory
            {
                JobId = job.Id, RecruiterUserId = span.User, ValidFrom = At(span.From, 0), ValidTo = span.To is { } to ? At(to, 0) : null,
            });
        }

        context.SaveChanges();
        return job.Id;
    }

    private Guid SeedJobFor(World world, Guid recruiter, bool confidential = false) => SeedJob(world, [(recruiter, -60, null)], recruiter, confidential);

    /// <summary>A ticket that went through <paramref name="steps"/> (stage and day); the last one is its current stage. The first step is the initial transition.</summary>
    private Guid SeedTicket(World world, Guid jobId, (St Stage, int Day)[] steps, Guid? assignee = null, (St Stage, int Day)[]? skipped = null)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"),
            Title = "t",
            CandidateId = world.CandidateId,
            JobId = jobId,
            CurrentStageId = world.Stages[steps[^1].Stage],
            CurrentStageEnteredAt = At(steps[^1].Day),
            AssignedToUserId = assignee,
        };
        context.Ticket.Add(ticket);
        Guid? previous = null;
        foreach (var (stage, day) in steps)
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id, FromStageId = previous, ToStageId = world.Stages[stage], OccurredAt = At(day),
            });
            previous = world.Stages[stage];
        }

        foreach (var (stage, day) in skipped ?? [])
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id, FromStageId = world.Stages[St.Applied], ToStageId = world.Stages[stage], OccurredAt = At(day), WasSkipped = true,
            });
        }

        context.SaveChanges();
        return ticket.Id;
    }

    private enum Reach { Submitted, Interviewed, Offered, Started }

    /// <summary>Applied on day 1; submitted day 2; interviewed day 3; offer day 4; hired day 5 (as far as <paramref name="reach"/>).</summary>
    private void SeedJourneys(World world, Guid jobId, int count, Reach reach, Guid? assignee = null)
    {
        (St, int)[] path = reach switch
        {
            Reach.Submitted => [(St.Applied, 1), (St.Assessment, 2)],
            Reach.Interviewed => [(St.Applied, 1), (St.Assessment, 2), (St.Interview, 3)],
            Reach.Offered => [(St.Applied, 1), (St.Assessment, 2), (St.Interview, 3), (St.Offer, 4)],
            _ => [(St.Applied, 1), (St.Assessment, 2), (St.Interview, 3), (St.Offer, 4), (St.Hired, 5)],
        };

        for (var i = 0; i < count; i++)
        {
            SeedTicket(world, jobId, path, assignee);
        }
    }

    private void SignIn(bool confidential = true)
    {
        if (confidential)
            SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        else
            SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
    }

    private static RecruiterConversionRowModel Row(RecruiterConversionReportModel report, string first) => report.Recruiters.Single(x => x.Name == $"{first} Recruiter");

    private Task<RecruiterConversionReportModel> Report(int from = 0, int to = 20) => BuildService().GetRecruiterConversion(D(from), D(to));

    // ------------------------------------------------------------------------------------ attribution at the time of the transition

    [Fact]
    public async Task ARecruiterChangedMidTicket_CreditsEachStepToTheRecruiterOnTheJobAtThatMoment()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        // Ann holds the job until day 5, Ben from day 5.
        var job = SeedJob(world, [(ann, -60, 5), (ben, 5, null)], currentRecruiter: ben);
        SeedJourneys(world, job, 5, Reach.Submitted); // submitted day 2: Ann's (5)
        SeedTicket(world, job, [(St.Applied, 1), (St.Assessment, 2), (St.Interview, 6)]); // submitted under Ann, interviewed after the hand-over: Ben's interview
        for (var i = 0; i < 5; i++)
        {
            SeedTicket(world, job, [(St.Applied, 6), (St.Assessment, 7)]); // submitted day 7: Ben's (5)
        }

        SignIn();
        var report = await Report();

        var annRow = Row(report, "Ann");
        Assert.Equal(6, annRow.SubmittalCount);
        Assert.Equal(new[] { 6, 0, 0, 0 }, annRow.StepCounts);
        Assert.Equal(0m, annRow.SubmitToInterviewRatio);

        var benRow = Row(report, "Ben");
        Assert.Equal(5, benRow.SubmittalCount);
        Assert.Equal(new[] { 5, 1, 0, 0 }, benRow.StepCounts);
        Assert.Equal(0.2m, benRow.SubmitToInterviewRatio);
    }

    // ------------------------------------------------------------------------------------ Chunk 58a: the Submitted-to-client stage

    [Fact]
    public async Task InAPipelineWithASubmittedStage_SubmittalsAreTheSendsToTheClient_NotTheCredentialCheck()
    {
        var world = Seed(withSubmitted: true);
        var ann = SeedUser("Ann");
        var job = SeedJobFor(world, ann);
        for (var i = 0; i < 5; i++)
        {
            SeedTicket(world, job, [(St.Applied, 1), (St.Assessment, 2), (St.Submitted, 3), (St.Interview, 4)]);
        }

        for (var i = 0; i < 4; i++)
        {
            SeedTicket(world, job, [(St.Applied, 1), (St.Assessment, 2)]); // cleared the credential check, never sent: not a submittal here
        }

        SignIn();
        var report = await Report();

        var row = Row(report, "Ann");
        Assert.Equal(5, row.SubmittalCount);
        Assert.Equal(new[] { 5, 5, 0, 0 }, row.StepCounts);
        Assert.Equal(1m, row.SubmitToInterviewRatio);
    }

    [Fact]
    public async Task APipelineWithoutASubmittedStage_KeepsTheOldApproximation()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var job = SeedJobFor(world, ann);
        SeedJourneys(world, job, 5, Reach.Submitted);

        SignIn();
        var report = await Report();

        Assert.Equal(5, Row(report, "Ann").SubmittalCount);
    }

    [Fact]
    public async Task ATransitionExactlyWhenTheRecruiterChanges_BelongsToTheNewRecruiter()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        var job = SeedJob(world, [(ann, -60, 5), (ben, 5, null)], currentRecruiter: ben);
        for (var i = 0; i < 5; i++)
        {
            // Submitted at exactly midnight of day 5, the moment Ann's span ends and Ben's begins.
            SeedTicket(world, job, [(St.Applied, 1), (St.Assessment, 5)]);
        }

        using (var context = OpenTenantContext())
        {
            foreach (var transition in context.TicketStageTransition.Where(x => x.ToStageId == world.Stages[St.Assessment]).ToList())
            {
                transition.OccurredAt = At(5, 0);
            }

            context.SaveChanges();
        }

        SignIn();
        var report = await Report();

        Assert.Equal("Ben Recruiter", Assert.Single(report.Recruiters).Name);
        Assert.Equal(5, report.Recruiters[0].SubmittalCount);
    }

    [Fact]
    public async Task WhenTheHistoryHasNoCoveringRecruiter_TheTicketAssigneeIsUsed_ThenTheJobsCurrentRecruiter_ThenUnassigned()
    {
        var world = Seed();
        var assignee = SeedUser("Cy");
        var jobRecruiter = SeedUser("Dee");

        // No history rows at all, but a ticket assignee: the assignee.
        var noHistory = SeedJob(world, [], currentRecruiter: jobRecruiter);
        SeedJourneys(world, noHistory, 5, Reach.Submitted, assignee);
        // No history and no assignee: the job's current recruiter.
        SeedJourneys(world, noHistory, 5, Reach.Submitted);
        // History whose covering row has no recruiter, and no assignee, no current recruiter: nobody.
        var gap = SeedJob(world, [(null, -60, null)]);
        SeedJourneys(world, gap, 5, Reach.Interviewed);

        SignIn();
        var report = await Report();

        Assert.Equal(5, Row(report, "Cy").SubmittalCount);
        Assert.Equal(5, Row(report, "Dee").SubmittalCount);
        var unassigned = report.Recruiters[^1];
        Assert.True(unassigned.IsUnassigned);
        Assert.Null(unassigned.RecruiterUserId);
        Assert.Equal("Unassigned", unassigned.Name);
        Assert.Equal(new[] { 5, 5, 0, 0 }, unassigned.StepCounts);
    }

    [Fact]
    public async Task ARecruitersSpanThatEndedBeforeTheTransition_DoesNotCredit_TheNextOneDoes()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        // Ann held the job until day 2; Ben from day 2.
        var job = SeedJob(world, [(ann, -60, 2), (ben, 2, null)], currentRecruiter: ben);
        SeedJourneys(world, job, 5, Reach.Interviewed); // submitted day 2 (Ben), interviewed day 3 (Ben)

        SignIn();
        var report = await Report();

        Assert.Equal("Ben Recruiter", Assert.Single(report.Recruiters).Name);
        Assert.Equal(new[] { 5, 5, 0, 0 }, report.Recruiters[0].StepCounts);
    }

    // ------------------------------------------------------------------------------------ first entry only

    [Fact]
    public async Task OnlyTheFirstEntryIntoAStepCounts_AcrossBackAndForthMoves()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var job = SeedJobFor(world, ann);
        SeedJourneys(world, job, 4, Reach.Submitted);
        // Interview on day 3, back to Screen, forward to Interview on day 5 and again Assessment: one submittal, one interview.
        SeedTicket(world, job, [(St.Applied, 1), (St.Interview, 3), (St.Screen, 4), (St.Interview, 5), (St.Assessment, 6), (St.Interview, 7)]);

        SignIn();
        var report = await Report();

        Assert.Equal(new[] { 5, 1, 0, 0 }, Row(report, "Ann").StepCounts);
    }

    [Fact]
    public async Task AFirstEntryBeforeTheRange_IsNotACountInTheRange_EvenIfTheApplicationReturnsToTheStep()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var job = SeedJobFor(world, ann);
        SeedJourneys(world, job, 5, Reach.Submitted);
        // Submitted and interviewed long before the range, then interviewed again inside it: not new.
        SeedTicket(world, job, [(St.Applied, -40), (St.Interview, -30), (St.Screen, -20), (St.Interview, 4)]);

        SignIn();
        var report = await Report();

        Assert.Equal(new[] { 5, 0, 0, 0 }, Row(report, "Ann").StepCounts);
    }

    [Fact]
    public async Task SkippedRows_AreIgnored_SoAJumpOverInterviewIsNotAnInterview()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var job = SeedJobFor(world, ann);
        SeedJourneys(world, job, 4, Reach.Submitted);
        // Moved straight from Applied to Offer; the synthetic row for Interview must not count.
        SeedTicket(world, job, [(St.Applied, 1), (St.Offer, 3)], skipped: [(St.Interview, 3)]);

        SignIn();
        var report = await Report();

        Assert.Equal(new[] { 5, 0, 1, 0 }, Row(report, "Ann").StepCounts);
    }

    [Fact]
    public async Task EachStepCountsItsOwnMilestones_SubmittalsIncludeEverythingPastScreening()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var job = SeedJobFor(world, ann);
        SeedJourneys(world, job, 2, Reach.Submitted);
        SeedJourneys(world, job, 1, Reach.Interviewed);
        SeedJourneys(world, job, 1, Reach.Offered);
        SeedJourneys(world, job, 1, Reach.Started);
        // A rejection is not a step.
        SeedTicket(world, job, [(St.Applied, 1), (St.Screen, 2), (St.Rejected, 3)]);

        SignIn();
        var report = await Report();

        var row = Row(report, "Ann");
        Assert.Equal(new[] { 5, 3, 2, 1 }, row.StepCounts);
        Assert.Equal(1, row.PlacementCount);
        Assert.Equal(0.6m, row.SubmitToInterviewRatio);
        Assert.Equal(new[] { 5, 3, 2, 1 }, report.TeamStepCounts);
        Assert.Equal(0.6m, report.TeamSubmitToInterviewRatio);
        Assert.Equal(new[] { "Submittals", "Interviews", "Offers", "Starts" }, report.Steps.Select(x => x.Name));
        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
    }

    // ------------------------------------------------------------------------------------ small N

    [Fact]
    public async Task ARecruiterBelowTheMinimumSubmittals_ShowsNOnly_ButStillCountsInTheTeamTotals()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        SeedJourneys(world, SeedJobFor(world, ann), 5, Reach.Interviewed);
        SeedJourneys(world, SeedJobFor(world, ben), 4, Reach.Started);

        SignIn();
        var report = await Report();

        var benRow = Row(report, "Ben");
        Assert.True(benRow.IsSuppressed);
        Assert.Equal(4, benRow.SubmittalCount);
        Assert.Empty(benRow.StepCounts);
        Assert.Null(benRow.PlacementCount);
        Assert.Null(benRow.SubmitToInterviewRatio);

        var annRow = Row(report, "Ann");
        Assert.False(annRow.IsSuppressed);
        Assert.Equal(1m, annRow.SubmitToInterviewRatio);

        Assert.Equal(new[] { 9, 9, 4, 4 }, report.TeamStepCounts);
        Assert.Equal(1m, report.TeamSubmitToInterviewRatio);
        Assert.Equal(AnalyticsSuppressionHelper.MinimumSampleSize, report.MinimumSampleSize);
    }

    [Fact]
    public async Task ExactlyTheMinimumSubmittals_IsNotSuppressed()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        SeedJourneys(world, SeedJobFor(world, ann), AnalyticsSuppressionHelper.MinimumSampleSize, Reach.Interviewed);

        SignIn();
        var report = await Report();

        Assert.False(Row(report, "Ann").IsSuppressed);
    }

    [Fact]
    public async Task ATeamBelowTheMinimum_HasNoTeamRatio()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        SeedJourneys(world, SeedJobFor(world, ann), 3, Reach.Interviewed);

        SignIn();
        var report = await Report();

        Assert.Null(report.TeamSubmitToInterviewRatio);
        Assert.Equal(new[] { 3, 3, 0, 0 }, report.TeamStepCounts);
    }

    [Fact]
    public async Task AnEmptyTenant_ReturnsFourStepsAndNoRows()
    {
        SignIn();
        var report = await Report();

        Assert.Equal(4, report.Steps.Count);
        Assert.Empty(report.Recruiters);
        Assert.Equal(new[] { 0, 0, 0, 0 }, report.TeamStepCounts);
        Assert.Null(report.TeamSubmitToInterviewRatio);
    }

    // ------------------------------------------------------------------------------------ date range

    [Fact]
    public async Task OnlyEntriesInsideTheRangeCount_BothEndsInclusiveByUtcDay()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var job = SeedJobFor(world, ann);
        // Submitted at 12:00 on: the day before the range, its first day, its last day (three of them), the day after.
        SeedTicket(world, job, [(St.Applied, 0), (St.Assessment, 1)]); // day 1 12:00, before a range starting day 2
        SeedTicket(world, job, [(St.Applied, 0), (St.Assessment, 2)]);
        SeedTicket(world, job, [(St.Applied, 0), (St.Assessment, 10)]);
        SeedTicket(world, job, [(St.Applied, 0), (St.Assessment, 10)]);
        SeedTicket(world, job, [(St.Applied, 0), (St.Assessment, 10)]);
        SeedTicket(world, job, [(St.Applied, 0), (St.Assessment, 11)]); // day 11 12:00, after

        SignIn();
        var report = await Report(from: 2, to: 10);

        Assert.Equal(D(2), report.From);
        Assert.Equal(D(10), report.To);
        Assert.Equal(4, Row(report, "Ann").SubmittalCount);
    }

    [Fact]
    public async Task AFromAfterTo_OrARangeOverAYear_IsAValidationError()
    {
        SignIn();
        var service = BuildService();

        await Assert.ThrowsAsync<RequestValidationException>(() => service.GetRecruiterConversion(D(5), D(4)));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.GetRecruiterConversion(D(0), D(RecruiterConversionRules.MaxRangeDays)));
        await service.GetRecruiterConversion(D(0), D(RecruiterConversionRules.MaxRangeDays - 1));
    }

    // ------------------------------------------------------------------------------------ sort order

    [Fact]
    public async Task Recruiters_AreSortedByPlacements_ThenOffers_SuppressedRowsAfter_UnassignedLast()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        var cy = SeedUser("Cy");
        var dee = SeedUser("Dee");
        var annJob = SeedJobFor(world, ann);
        var benJob = SeedJobFor(world, ben);
        var cyJob = SeedJobFor(world, cy);

        SeedJourneys(world, annJob, 1, Reach.Started); // 1 start
        SeedJourneys(world, annJob, 4, Reach.Submitted);
        SeedJourneys(world, benJob, 2, Reach.Started); // 2 starts, 2 offers
        SeedJourneys(world, benJob, 3, Reach.Submitted);
        SeedJourneys(world, cyJob, 2, Reach.Started); // 2 starts, 3 offers
        SeedJourneys(world, cyJob, 1, Reach.Offered);
        SeedJourneys(world, cyJob, 2, Reach.Submitted);
        SeedJourneys(world, SeedJobFor(world, dee), 3, Reach.Started); // suppressed, however many starts
        SeedJourneys(world, SeedJob(world, []), 9, Reach.Started); // nobody on record

        SignIn();
        var report = await Report();

        Assert.Equal(new[] { "Cy Recruiter", "Ben Recruiter", "Ann Recruiter", "Dee Recruiter", "Unassigned" }, report.Recruiters.Select(x => x.Name));
    }

    // ------------------------------------------------------------------------------------ visibility

    [Fact]
    public async Task ConfidentialJobTickets_AreLeftOut_ForACallerWhoMayNotSeeTheJob()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        SeedJourneys(world, SeedJobFor(world, ann), 5, Reach.Submitted);
        SeedJourneys(world, SeedJobFor(world, ben, confidential: true), 5, Reach.Submitted);

        SignIn(confidential: false);
        var report = await Report();

        Assert.Equal("Ann Recruiter", Assert.Single(report.Recruiters).Name);
        Assert.Equal(5, report.TeamStepCounts[0]);
    }

    [Fact]
    public async Task ConfidentialJobTickets_AreIncluded_WithViewConfidentialJobs_OrARoleOnTheJob()
    {
        var world = Seed();
        var ben = SeedUser("Ben");
        var secret = SeedJobFor(world, ben, confidential: true);
        SeedJourneys(world, secret, 5, Reach.Submitted);

        SignIn(confidential: true);
        Assert.Equal(5, Row(await Report(), "Ben").SubmittalCount);

        var granted = SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = secret, UserId = granted, JobRole = JobRoleConstants.Interviewer });
            context.SaveChanges();
        }

        Assert.Equal(5, Row(await Report(), "Ben").SubmittalCount);
    }

    // ------------------------------------------------------------------------------------ Chunk 62b: weekly targets

    private void AddTarget(Guid? userId, RecruiterTargetMetricConstants metric, decimal perWeek, DateOnly from)
    {
        using var context = OpenTenantContext();
        context.RecruiterTarget.Add(new TenantEntity.RecruiterTarget { UserId = userId, Metric = metric, PerWeek = perWeek, EffectiveFrom = from });
        context.SaveChanges();
    }

    [Fact]
    public async Task WithoutTargets_TheReportIsUnchanged_NoFlagAndNoProgress()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        SeedJourneys(world, SeedJobFor(world, ann), 6, Reach.Interviewed);

        SignIn();
        var report = await Report();

        Assert.False(report.HasTargets);
        Assert.All(report.Recruiters, r => Assert.Empty(r.Targets));
    }

    [Fact]
    public async Task TargetsAreScaledToTheRange_PersonalOverridesTheDefault_AndPercentIsActualOverTarget()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        SeedJourneys(world, SeedJobFor(world, ann), 6, Reach.Interviewed);   // 6 submittals, 6 interviews
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 14, D(-100));       // 21 days = 3 weeks: 42
        AddTarget(null, RecruiterTargetMetricConstants.Interviews, 7, D(-100));
        AddTarget(ann, RecruiterTargetMetricConstants.Interviews, 14, D(-100));        // Ann's own: 42

        SignIn();
        var report = await Report();

        Assert.True(report.HasTargets);
        var progress = Row(report, "Ann").Targets;
        Assert.Equal([DeskMetricConstants.Submittals, DeskMetricConstants.Interviews], progress.Select(x => x.Metric));

        var submittals = progress[0];
        Assert.Equal(14m, submittals.PerWeek);
        Assert.Equal(42m, submittals.Target);
        Assert.False(submittals.IsPersonal);
        Assert.Equal(6, submittals.Actual);
        Assert.Equal(14m, submittals.PercentOfTarget);

        var interviews = progress[1];
        Assert.Equal(14m, interviews.PerWeek);
        Assert.Equal(42m, interviews.Target);
        Assert.True(interviews.IsPersonal);
        Assert.Equal(14m, interviews.PercentOfTarget);
    }

    [Fact]
    public async Task ATargetThatStartsMidRange_OnlyCountsFromItsFirstDay_AndOneThatStartsAfterItIsLeftOut()
    {
        var world = Seed();
        var ann = SeedUser("Ann");
        SeedJourneys(world, SeedJobFor(world, ann), 5, Reach.Submitted);
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 7, D(14));          // days 14..20 = 7 days at 1 a day
        AddTarget(null, RecruiterTargetMetricConstants.Offers, 7, D(21));              // starts the day after the range

        SignIn();
        var progress = Row(await Report(), "Ann").Targets;

        var only = Assert.Single(progress);
        Assert.Equal(DeskMetricConstants.Submittals, only.Metric);
        Assert.Equal(7m, only.Target);
        Assert.Equal(71m, only.PercentOfTarget);       // 5 / 7
    }

    [Fact]
    public async Task ASuppressedRow_KeepsItsTarget_ButNeitherItsResultNorItsPercent()
    {
        var world = Seed();
        var ben = SeedUser("Ben");
        SeedJourneys(world, SeedJobFor(world, ben), 3, Reach.Submitted);     // under the minimum sample
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 7, D(-100));

        SignIn();
        var report = await Report();

        var row = Row(report, "Ben");
        Assert.True(row.IsSuppressed);
        var progress = Assert.Single(row.Targets);
        Assert.Equal(21m, progress.Target);
        Assert.Null(progress.Actual);
        Assert.Null(progress.PercentOfTarget);
        Assert.True(report.HasTargets);
    }

    [Fact]
    public async Task TheUnassignedRow_HasNoTarget_AndASpreadTargetNeverAppearsHere()
    {
        var world = Seed();
        var job = SeedJob(world, [], currentRecruiter: null);
        SeedJourneys(world, job, 6, Reach.Submitted);                       // nobody on record: Unassigned
        AddTarget(null, RecruiterTargetMetricConstants.Spread, 3000, D(-100));

        SignIn();
        var report = await Report();

        Assert.True(report.Recruiters.Single().IsUnassigned);
        Assert.Empty(report.Recruiters.Single().Targets);
        Assert.False(report.HasTargets);
    }
}
