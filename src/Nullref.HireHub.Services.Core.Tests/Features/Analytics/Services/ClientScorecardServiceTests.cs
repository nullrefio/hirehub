using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 65a: <c>GetClientScorecard</c> / <c>GetClientScorecards</c> and the Team tab's speed to submit, end to end on the in-memory database. Every timestamp is written relative to <see cref="Day0"/> (2026-03-01 UTC) and the range is the 28 days from
/// <see cref="From"/>, so nothing depends on the wall clock (the extension rate and the live heads read today and are left empty here).
/// </summary>
public class ClientScorecardServiceTests : BoardSignalsTestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly From = DateOnly.FromDateTime(Day0);
    private static readonly DateOnly To = From.AddDays(27);
    private static DateTime At(double day) => Day0.AddDays(day).AddHours(12);

    private AnalyticsService BuildAnalytics() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private void SignIn(bool rates = true, bool confidential = true)
    {
        var permissions = new List<PermissionConstants> { PermissionConstants.ViewAnalytics };
        if (rates)
            permissions.Add(PermissionConstants.ViewRates);
        if (confidential)
            permissions.Add(PermissionConstants.ViewConfidentialJobs);
        SignInAsUserWithPermissions(permissions.ToArray());
    }

    private sealed record Pipe(Guid PipelineId, Guid Applied, Guid Submitted, Guid Interview, Guid Hired, Guid CandidateId);

    private Pipe SeedPipe()
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        TenantEntity.PipelineStage Stage(string name, int ordinal, StageKindConstants kind, StageMilestoneConstants milestone)
        {
            var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = name, Ordinal = ordinal, Kind = kind, Milestone = milestone };
            context.PipelineStage.Add(stage);
            return stage;
        }

        var applied = Stage("Applied", 0, StageKindConstants.Active, StageMilestoneConstants.Applied);
        var submitted = Stage("Submitted", 1, StageKindConstants.Active, StageMilestoneConstants.ClientSubmitted);
        var interview = Stage("Interview", 2, StageKindConstants.Active, StageMilestoneConstants.Interview);
        var hired = Stage("Hired", 3, StageKindConstants.Hired, StageMilestoneConstants.Hired);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return new Pipe(pipeline.Id, applied.Id, submitted.Id, interview.Id, hired.Id, candidate.Id);
    }

    private Guid SeedJobAt(Pipe pipe, Guid? facilityId, bool confidential = false, Guid? recruiter = null)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipe.PipelineId, IsConfidential = confidential, FacilityId = facilityId, RecruiterUserId = recruiter };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private Guid SeedOpening(Guid jobId, double openedDay, double? closedDay = null, bool filled = false)
    {
        using var context = OpenTenantContext();
        var opening = new TenantEntity.Opening
        {
            JobId = jobId, OpeningCode = $"OPN-{Guid.NewGuid():N}"[..20], ApprovalStatus = OpeningApprovalStatusConstants.Approved, OpenedAt = At(openedDay),
            ClosedAt = closedDay is { } c ? At(c) : null, FilledByTicketId = filled ? Guid.NewGuid() : null,
        };
        context.Opening.Add(opening);
        context.SaveChanges();
        return opening.Id;
    }

    /// <summary>A ticket with a submittal sent on <paramref name="sentDay"/> (answered <paramref name="answeredAfter"/> days later with <paramref name="status"/>), moved Applied, Submitted, then optionally Interview and Hired.</summary>
    private Guid SeedSubmitted(Pipe pipe, Guid jobId, double sentDay, double? answeredAfter, SubmittalStatusConstants status, double? interviewDay = null, double? hiredDay = null, bool withTransitions = true)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = SeedCandidateRow(context), JobId = jobId, CurrentStageId = pipe.Submitted, CurrentStageEnteredAt = At(sentDay),
        };
        context.Ticket.Add(ticket);
        context.Submittal.Add(new TenantEntity.Submittal
        {
            TicketId = ticket.Id, SubmittedAt = At(sentDay), SubmittedByUserId = Guid.NewGuid(), Status = status, ClientRespondedAt = answeredAfter is { } a ? At(sentDay + a) : null,
        });
        if (withTransitions)
        {
            void Move(Guid? from, Guid to, double day) => context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = from, ToStageId = to, OccurredAt = At(day) });
            Move(null, pipe.Applied, sentDay - 5);
            Move(pipe.Applied, pipe.Submitted, sentDay);
            if (interviewDay is { } i)
                Move(pipe.Submitted, pipe.Interview, i);
            if (hiredDay is { } h)
                Move(pipe.Interview, pipe.Hired, h);
        }

        context.SaveChanges();
        return ticket.Id;
    }

    private static Guid SeedCandidateRow(Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext context)
    {
        var candidate = new TenantEntity.Candidate { FirstName = "Nurse", LastName = Guid.NewGuid().ToString("N")[..6] };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    private void SeedRated(Guid ticketId, Guid facilityId, decimal pay = 50m, decimal bill = 70m, int startDay = 0, int endDay = 27)
    {
        var id = SeedAssignment(ticketId, From.AddDays(startDay), From.AddDays(endDay));
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == id);
        row.FacilityId = facilityId;
        row.PayRate = pay;
        row.BillRate = bill;
        row.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        row.GuaranteedHoursPerWeek = 36m;
        context.SaveChanges();
    }

    private static ClientScorecardFigureModel Figure(ClientScorecardModel row, ClientScorecardFigureConstants figure) => row.Figures.Single(x => x.Figure == figure);

    // ---- validation and 404

    [Fact]
    public async Task AnUnknownClient_Is404_AndTheRangeIsValidated()
    {
        SignIn();
        var (clientId, _) = SeedClientWithFacility();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildAnalytics().GetClientScorecard(Guid.NewGuid(), From, To));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetClientScorecard(clientId, To, From));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetClientScorecard(clientId, From, From.AddDays(366)));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetClientScorecards(From, From.AddDays(366)));
        Assert.NotNull(await BuildAnalytics().GetClientScorecard(clientId, From, From.AddDays(365)));
    }

    // ---- the figures end to end

    [Fact]
    public async Task OneClient_GetsItsFigures_WithTheAgencyBesideThem_AndThirteenTrendPoints()
    {
        SignIn();
        var pipe = SeedPipe();
        var (clientId, facilityId) = SeedClientWithFacility("Cedar Grove", "Riverside");
        var job = SeedJobAt(pipe, facilityId);
        for (var i = 0; i < 5; i++)
            SeedOpening(job, openedDay: 0, closedDay: 20, filled: i < 3);

        // Five submittals sent on days 1 to 5, each answered two days later: tickets 0 to 2 interviewed (and answered with an interview request), ticket 3 by the client's answer alone, ticket 4 only acknowledged. Tickets 0 and 1 started.
        var tickets = new[]
        {
            SeedSubmitted(pipe, job, 1, 2, SubmittalStatusConstants.InterviewRequested, interviewDay: 3, hiredDay: 6),
            SeedSubmitted(pipe, job, 2, 2, SubmittalStatusConstants.InterviewRequested, interviewDay: 4, hiredDay: 7),
            SeedSubmitted(pipe, job, 3, 2, SubmittalStatusConstants.InterviewRequested, interviewDay: 5),
            SeedSubmitted(pipe, job, 4, 2, SubmittalStatusConstants.InterviewRequested),
            SeedSubmitted(pipe, job, 5, 2, SubmittalStatusConstants.ClientReviewing),
        };
        foreach (var ticket in tickets)
            SeedRated(ticket, facilityId);

        var report = await BuildAnalytics().GetClientScorecard(clientId, From, To);

        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
        Assert.True(report.CanViewRates);
        Assert.Equal(13, report.TrendWeekEnds.Count);
        Assert.Equal(To, report.TrendWeekEnds[12]);
        var client = report.Client;
        Assert.Equal("Cedar Grove", client.Name);
        Assert.Equal(10, client.Figures.Count);
        Assert.Equal(5, client.SubmittalCount);
        Assert.Equal(0, client.UnansweredCount);
        Assert.Equal(2, client.StartCount);
        Assert.Equal(0, client.StartsWithoutSubmittal);

        Assert.Equal(2m, Figure(client, ClientScorecardFigureConstants.ResponseDays).Value);
        Assert.Equal(0.8m, Figure(client, ClientScorecardFigureConstants.SubmitToInterview).Value);
        Assert.Equal(0.4m, Figure(client, ClientScorecardFigureConstants.SubmitToStart).Value);
        Assert.Equal(0.6m, Figure(client, ClientScorecardFigureConstants.FillRate).Value);
        Assert.Equal(2.5m, Figure(client, ClientScorecardFigureConstants.SubmittalsPerStart).Value);
        // The openings came up on day 0 at noon and the job's first submittal was on day 1 at noon: one day.
        Assert.Equal(1m, Figure(client, ClientScorecardFigureConstants.SpeedToSubmitDays).Value);
        Assert.Equal(5, Figure(client, ClientScorecardFigureConstants.SpeedToSubmitDays).SampleSize);
        Assert.Equal(14400m, Figure(client, ClientScorecardFigureConstants.TotalGp).Value); // 5 x 4 weeks x 720
        Assert.Equal(20m, Figure(client, ClientScorecardFigureConstants.GpPerHour).Value); // 70 bill - 50 pay
        Assert.True(Figure(client, ClientScorecardFigureConstants.GpPerStart).IsSuppressed); // two started assignments
        Assert.Equal(2, Figure(client, ClientScorecardFigureConstants.GpPerStart).SampleSize);

        // The only client is the whole agency, so the agency figure is the client's.
        Assert.Equal(2m, Figure(client, ClientScorecardFigureConstants.ResponseDays).AgencyValue);
        Assert.Equal(5, Figure(client, ClientScorecardFigureConstants.ResponseDays).AgencySampleSize);
        Assert.All(client.Figures.Where(x => x.Figure is ClientScorecardFigureConstants.ResponseDays or ClientScorecardFigureConstants.SubmitToInterview or ClientScorecardFigureConstants.SubmitToStart
            or ClientScorecardFigureConstants.FillRate or ClientScorecardFigureConstants.SpeedToSubmitDays or ClientScorecardFigureConstants.GpPerHour), x => Assert.Equal(13, x.Trend.Count));
        Assert.Empty(Figure(client, ClientScorecardFigureConstants.ExtensionRate).Trend);
        Assert.Equal(2m, Figure(client, ClientScorecardFigureConstants.ResponseDays).Trend[12]);
    }

    [Fact]
    public async Task WithoutViewRates_TheMoneyIsNull_NotA403_AndTheCountsAndOtherFiguresStay()
    {
        SignIn(rates: false);
        var pipe = SeedPipe();
        var (clientId, facilityId) = SeedClientWithFacility();
        var job = SeedJobAt(pipe, facilityId);
        for (var i = 0; i < 5; i++)
            SeedRated(SeedSubmitted(pipe, job, i + 1, 1, SubmittalStatusConstants.ClientReviewing), facilityId);

        var report = await BuildAnalytics().GetClientScorecard(clientId, From, To);

        Assert.False(report.CanViewRates);
        Assert.Equal(5, report.Client.SubmittalCount);
        Assert.Equal(1m, Figure(report.Client, ClientScorecardFigureConstants.ResponseDays).Value);
        foreach (var figure in report.Client.Figures.Where(x => x.IsMoney))
        {
            Assert.Null(figure.Value);
            Assert.Null(figure.AgencyValue);
            Assert.Equal(0, figure.SampleSize);
            Assert.Empty(figure.Trend);
        }

        var list = await BuildAnalytics().GetClientScorecards(From, To);
        Assert.False(list.CanViewRates);
        Assert.All(list.Clients.Append(list.Agency).SelectMany(x => x.Figures).Where(x => x.IsMoney), x => Assert.Null(x.Value));
    }

    [Fact]
    public async Task AStillSentSubmittal_IsUnanswered_AndNotInTheResponseTime()
    {
        SignIn();
        var pipe = SeedPipe();
        var (clientId, facilityId) = SeedClientWithFacility();
        var job = SeedJobAt(pipe, facilityId);
        for (var i = 0; i < 5; i++)
            SeedSubmitted(pipe, job, i + 1, 3, SubmittalStatusConstants.ClientReviewing);
        SeedSubmitted(pipe, job, 8, null, SubmittalStatusConstants.Sent);

        var client = (await BuildAnalytics().GetClientScorecard(clientId, From, To)).Client;

        Assert.Equal(6, client.SubmittalCount);
        Assert.Equal(1, client.UnansweredCount);
        Assert.Equal(3m, Figure(client, ClientScorecardFigureConstants.ResponseDays).Value);
        Assert.Equal(5, Figure(client, ClientScorecardFigureConstants.ResponseDays).SampleSize);
    }

    [Fact]
    public async Task AStartWithoutASubmittal_IsCountedApart_AndTheCohortUsesTheFirstEverSubmittal()
    {
        SignIn();
        var pipe = SeedPipe();
        var (clientId, facilityId) = SeedClientWithFacility();
        var job = SeedJobAt(pipe, facilityId);

        // A direct placement: Hired on day 5 with no submittal at all.
        using (var context = OpenTenantContext())
        {
            var ticket = new TenantEntity.Ticket { PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = SeedCandidateRow(context), JobId = job, CurrentStageId = pipe.Hired, CurrentStageEnteredAt = At(5) };
            context.Ticket.Add(ticket);
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, ToStageId = pipe.Hired, OccurredAt = At(5) });
            context.SaveChanges();
        }

        // A ticket first submitted BEFORE the range and submitted again inside it: not in the range's cohort.
        var resubmitted = SeedSubmitted(pipe, job, -4, 1, SubmittalStatusConstants.ClientReviewing, interviewDay: -2);
        using (var context = OpenTenantContext())
        {
            context.Submittal.Add(new TenantEntity.Submittal { TicketId = resubmitted, SubmittedAt = At(2), SubmittedByUserId = Guid.NewGuid(), Status = SubmittalStatusConstants.Sent });
            context.SaveChanges();
        }

        var client = (await BuildAnalytics().GetClientScorecard(clientId, From, To)).Client;

        Assert.Equal(1, client.StartCount);
        Assert.Equal(1, client.StartsWithoutSubmittal);
        Assert.Equal(1, client.SubmittalCount);
        Assert.Equal(0, Figure(client, ClientScorecardFigureConstants.SubmitToInterview).SampleSize);
        Assert.Null(Figure(client, ClientScorecardFigureConstants.SubmittalsPerStart).Value);
        Assert.False(Figure(client, ClientScorecardFigureConstants.SubmittalsPerStart).IsSuppressed);
    }

    // ---- visibility

    [Fact]
    public async Task ARecordOfAConfidentialJob_IsLeftOutWithoutAGrant_AndShownWithTenantWideOrAJobGrant()
    {
        var pipe = SeedPipe();
        var (clientId, facilityId) = SeedClientWithFacility();
        var open = SeedJobAt(pipe, facilityId);
        var secret = SeedJobAt(pipe, facilityId, confidential: true);
        for (var i = 0; i < 5; i++)
            SeedSubmitted(pipe, open, i + 1, 1, SubmittalStatusConstants.ClientReviewing);
        for (var i = 0; i < 3; i++)
            SeedSubmitted(pipe, secret, i + 1, 1, SubmittalStatusConstants.ClientReviewing);

        SignIn(confidential: false);
        var without = await BuildAnalytics().GetClientScorecard(clientId, From, To);
        Assert.Equal(5, without.Client.SubmittalCount);

        SignIn(confidential: true);
        var with = await BuildAnalytics().GetClientScorecard(clientId, From, To);
        Assert.Equal(8, with.Client.SubmittalCount);

        var user = SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        GrantJobRole(secret, user);
        var granted = await BuildAnalytics().GetClientScorecard(clientId, From, To);
        Assert.Equal(8, granted.Client.SubmittalCount);
    }

    // ---- the list

    [Fact]
    public async Task TheList_IsByName_ListsAnInactiveClientOnlyWithData_PutsNoClientLast_AndHasTheAgencyRow()
    {
        SignIn();
        var pipe = SeedPipe();
        var (_, facilityZed) = SeedClientWithFacility("Zed Health");
        SeedClientWithFacility("Beta Care");
        var (retiredId, retiredFacility) = SeedClientWithFacility("Alpha Retired");
        var (quietId, _) = SeedClientWithFacility("Alpha Quiet");
        using (var context = OpenTenantContext())
        {
            foreach (var id in new[] { retiredId, quietId })
                context.Client.Single(x => x.Id == id).IsActive = false;
            context.SaveChanges();
        }

        var zed = SeedJobAt(pipe, facilityZed);
        var retired = SeedJobAt(pipe, retiredFacility);
        var none = SeedJobAt(pipe, null);
        for (var i = 0; i < 2; i++)
        {
            SeedSubmitted(pipe, zed, i + 1, 1, SubmittalStatusConstants.ClientReviewing);
            SeedSubmitted(pipe, retired, i + 1, 1, SubmittalStatusConstants.ClientReviewing);
            SeedSubmitted(pipe, none, i + 1, 4, SubmittalStatusConstants.ClientReviewing);
        }

        var list = await BuildAnalytics().GetClientScorecards(From, To);

        Assert.Equal(["Alpha Retired", "Beta Care", "Zed Health", "No client"], list.Clients.Select(x => x.Name));
        Assert.True(list.Clients[^1].IsUnassigned);
        Assert.Null(list.Clients[^1].ClientId);
        Assert.Equal("Agency", list.Agency.Name);
        Assert.Equal(6, list.Agency.SubmittalCount); // the whole agency, the No-client row included
        Assert.Equal(2, list.Clients.Single(x => x.Name == "Zed Health").SubmittalCount);
        Assert.Equal(0, list.Clients.Single(x => x.Name == "Beta Care").SubmittalCount);
        Assert.All(list.Clients.SelectMany(x => x.Figures), x => Assert.Empty(x.Trend));
        Assert.All(list.Clients, row => Assert.Equal(6, Figure(row, ClientScorecardFigureConstants.ResponseDays).AgencySampleSize));
    }

    // ---- the Team tab

    [Fact]
    public async Task TeamTab_SpeedToSubmit_IsCreditedToTheRecruiterOnTheJobAtTheFirstSubmittal_AfterAHandOver()
    {
        SignIn();
        var pipe = SeedPipe();
        var first = SeedRecruiter("Fay");
        var second = SeedRecruiter("Sam");
        Guid job;
        using (var context = OpenTenantContext())
        {
            var row = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipe.PipelineId, RecruiterUserId = second };
            context.Job.Add(row);
            context.JobRecruiterHistory.Add(new TenantEntity.JobRecruiterHistory { JobId = row.Id, RecruiterUserId = first, ValidFrom = At(-60), ValidTo = At(5) });
            context.JobRecruiterHistory.Add(new TenantEntity.JobRecruiterHistory { JobId = row.Id, RecruiterUserId = second, ValidFrom = At(5), ValidTo = null });
            context.SaveChanges();
            job = row.Id;
        }

        // Five openings came up on day 0; the first submittals are on days 7 to 11, after the hand-over, so Sam gets the submittals and the speed (7 days: the first submittal of the job).
        for (var i = 0; i < 5; i++)
            SeedOpening(job, 0);
        for (var i = 0; i < 5; i++)
            SeedSubmitted(pipe, job, 7 + i, null, SubmittalStatusConstants.Sent);

        var report = await BuildAnalytics().GetRecruiterConversion(From, To);

        var sam = Assert.Single(report.Recruiters, x => x.Name.StartsWith("Sam", StringComparison.Ordinal));
        Assert.Equal(5, sam.SubmittalCount);
        Assert.Equal(5, sam.SpeedToSubmitCount);
        Assert.Equal(7m, sam.SpeedToSubmitDays);
        Assert.DoesNotContain(report.Recruiters, x => x.Name.StartsWith("Fay", StringComparison.Ordinal)); // samples never add a row
        Assert.Equal(7m, report.TeamSpeedToSubmitDays);
    }

    [Fact]
    public async Task TeamTab_ASuppressedRecruiter_KeepsTheSpeedCountOnly()
    {
        SignIn();
        var pipe = SeedPipe();
        var recruiter = SeedRecruiter("Kim");
        var job = SeedJobAt(pipe, null, recruiter: recruiter);
        using (var context = OpenTenantContext())
        {
            context.JobRecruiterHistory.Add(new TenantEntity.JobRecruiterHistory { JobId = job, RecruiterUserId = recruiter, ValidFrom = At(-60), ValidTo = null });
            context.SaveChanges();
        }

        SeedOpening(job, 0);
        SeedSubmitted(pipe, job, 2, null, SubmittalStatusConstants.Sent);

        var report = await BuildAnalytics().GetRecruiterConversion(From, To);

        var row = Assert.Single(report.Recruiters);
        Assert.True(row.IsSuppressed);
        Assert.Equal(1, row.SpeedToSubmitCount);
        Assert.Null(row.SpeedToSubmitDays);
        Assert.Null(report.TeamSpeedToSubmitDays);
    }

    private Guid SeedRecruiter(string first)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = first, LastName = "Recruiter", Email = $"{first}.{Guid.NewGuid():N}@acme.test".ToLowerInvariant(), IsActive = true };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }
}
