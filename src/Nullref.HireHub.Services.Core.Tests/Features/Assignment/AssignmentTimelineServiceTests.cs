using System.Text.Json;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>
/// Chunk 54b: the assignment timeline. Today is 2026-09-30 (the board-signals clock). A row per clinician, a bar per assignment that touches the window, credential markers from the 53b radar on live bars,
/// the job start on a Scheduled one, the extension tail, the caps and the visibility rules. Nothing in the model is money.
/// </summary>
public class AssignmentTimelineServiceTests : CredentialReadinessTestBase
{
    private sealed class FixedClockTimelineService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, ICredentialExpiryRadarService radar, DateOnly today)
        : AssignmentTimelineService(serviceConfiguration, jobAuthorizationService, radar)
    {
        protected override DateOnly Today() => today;
    }

    private AssignmentTimelineService Service()
        => GetService<FixedClockTimelineService>(GetJobAuthorizationService(), GetService<CredentialExpiryRadarService>(GetJobAuthorizationService()), Today);

    private Task<AssignmentTimelineModel> Timeline(DateOnly? from = null, DateOnly? to = null, Guid? recruiter = null, string? facility = null)
        => Service().Get(from ?? Today.AddDays(-30), to ?? Today.AddDays(200), recruiter, facility);

    /// <summary>A person (candidate with e-mail) with a Hired ticket on the world's job and an assignment with these dates; returns the assignment id.</summary>
    private (Guid CandidateId, Guid TicketId, Guid AssignmentId) Placed(World world, string first, string email, int startOffset, int endOffset, AssignmentStatusConstants? stored = null,
        Guid? jobId = null, string? facility = null)
    {
        var candidate = SeedCandidate(first, "Nurse");
        SetEmail(candidate, email);
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: candidate, jobId: jobId);
        var assignment = SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored);
        if (facility != null)
        {
            using var context = OpenTenantContext();
            context.Assignment.Single(x => x.Id == assignment).Facility = facility;
            context.SaveChanges();
        }

        return (candidate, ticket, assignment);
    }

    private void Extend(Guid assignmentId, DateOnly previous, DateOnly next)
    {
        using var context = OpenTenantContext();
        context.AssignmentExtension.Add(new TenantEntity.AssignmentExtension { AssignmentId = assignmentId, PreviousEndDate = previous, NewEndDate = next, CreatedByUserId = Guid.NewGuid() });
        context.Assignment.Single(x => x.Id == assignmentId).EndDate = next;
        context.SaveChanges();
    }

    // ---- rows and bars

    [Fact]
    public async Task AnEmptyTenant_ReturnsNoRows_AndTheDefaultWindowAroundToday()
    {
        SignInAsAdmin();

        var timeline = await Service().Get();

        Assert.Empty(timeline.Rows);
        Assert.Empty(timeline.Facilities);
        Assert.Equal(Today, timeline.Today);
        Assert.Equal(Today.AddMonths(-1), timeline.From);
        Assert.Equal(Today.AddMonths(-1).AddMonths(9), timeline.To);
        Assert.False(timeline.Truncated);
    }

    [Fact]
    public async Task OneRowPerClinician_WithABarPerAssignment_OldestStartFirst()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ada = SeedCandidate("Ada", "Nurse");
        SetEmail(ada, "ada@candidate.test");
        var first = SeedAssignment(SeedTicket(world, stageId: world.HiredStageId, candidateId: ada), Today.AddDays(-60), Today.AddDays(-10));
        var second = SeedAssignment(SeedTicket(world, stageId: world.HiredStageId, candidateId: ada, jobId: SeedJob(world, title: "Second job")), Today.AddDays(5), Today.AddDays(90));
        Placed(world, "Bea", "bea@candidate.test", -20, 20);

        var timeline = await Timeline();

        Assert.Equal(new[] {"Ada Nurse", "Bea Nurse"}, timeline.Rows.Select(x => x.Name).ToArray());
        var row = timeline.Rows[0];
        Assert.Equal(new[] {first, second}, row.Bars.Select(x => x.AssignmentId).ToArray());
        Assert.Equal(AssignmentStatusConstants.Completed, row.Bars[0].Status);
        Assert.Equal(AssignmentStatusConstants.Scheduled, row.Bars[1].Status);
        Assert.Equal("Second job", row.Bars[1].JobTitle);
        Assert.Equal(AssignmentStatusConstants.Active, timeline.Rows[1].Bars[0].Status);
    }

    [Fact]
    public async Task OnlyAssignmentsThatTouchTheWindowAreReturned_EdgesIncluded()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Edgein", "a@candidate.test", -40, -30);   // ends on the first day of the window
        Placed(world, "Edgeout", "b@candidate.test", -40, -31);  // ends the day before
        Placed(world, "Late", "c@candidate.test", 200, 260);     // starts on the last day
        Placed(world, "Later", "d@candidate.test", 201, 260);

        var timeline = await Timeline();

        Assert.Equal(new[] {"Edgein Nurse", "Late Nurse"}, timeline.Rows.Select(x => x.Name).ToArray());
    }

    [Fact]
    public async Task ACancelledAssignmentIsABar_WithoutMarkers_AnEndedEarlyOneKeepsItsPlannedEnd_AndNeitherCanBeExtended()
    {
        // Chunk 67a: a cancelled assignment is now drawn (hollow in the page) with who called it off and why; it never ran, so it carries no markers.
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, cancelled) = Placed(world, "Cancelled", "a@candidate.test", 10, 90, AssignmentStatusConstants.Cancelled);
        var (_, _, early) = Placed(world, "Early", "b@candidate.test", -40, 10, AssignmentStatusConstants.EndedEarly);
        using (var context = OpenTenantContext())
        {
            var reason = context.AssignmentCancellationReason.Single(x => x.Name == "Census low"); // a default every tenant is seeded with
            context.Assignment.Single(x => x.Id == early).PlannedEndDate = Today.AddDays(60);
            var row = context.Assignment.Single(x => x.Id == cancelled);
            row.CancelledAt = DateTime.UtcNow;
            row.CancelledBy = AssignmentCancelledByConstants.Facility;
            row.CancellationReasonId = reason.Id;
            context.SaveChanges();
        }

        var timeline = await Timeline();

        Assert.Equal(["Cancelled Nurse", "Early Nurse"], timeline.Rows.Select(x => x.Name).ToArray());
        var cancelledBar = Assert.Single(timeline.Rows[0].Bars);
        Assert.Equal(AssignmentStatusConstants.Cancelled, cancelledBar.Status);
        Assert.Equal(cancelled, cancelledBar.AssignmentId);
        Assert.Empty(cancelledBar.Markers);
        Assert.Equal(AssignmentCancelledByConstants.Facility, cancelledBar.CancelledBy);
        Assert.Equal("Census low", cancelledBar.CancellationReasonName);
        Assert.False(cancelledBar.CanExtend);
        Assert.Null(cancelledBar.MarginBand);

        var bar = Assert.Single(timeline.Rows[1].Bars);
        Assert.Equal(AssignmentStatusConstants.EndedEarly, bar.Status);
        Assert.Equal(Today.AddDays(60), bar.PlannedEndDate);
        Assert.False(bar.CanExtend);
        Assert.Null(bar.CancelledBy);
    }


    [Fact]
    public async Task AnExtendedAssignmentCarriesItsOriginalEnd_SoTheTailCanBeDrawn()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ext", "a@candidate.test", -30, 30);
        Extend(assignment, Today.AddDays(30), Today.AddDays(60));
        Extend(assignment, Today.AddDays(60), Today.AddDays(90));
        Placed(world, "Plain", "b@candidate.test", -30, 30);

        var timeline = await Timeline();

        var extended = timeline.Rows.Single(x => x.Name == "Ext Nurse").Bars.Single();
        Assert.Equal(Today.AddDays(90), extended.EndDate);
        Assert.Equal(Today.AddDays(30), extended.OriginalEndDate);
        Assert.Equal(2, extended.ExtensionCount);
        var plain = timeline.Rows.Single(x => x.Name == "Plain Nurse").Bars.Single();
        Assert.Null(plain.OriginalEndDate);
        Assert.Equal(0, plain.ExtensionCount);
    }

    // ---- markers

    private Guid Bls() => SeedType("BLS");

    [Fact]
    public async Task ACredentialThatExpiresInsideALiveBar_BecomesAMarker_WithTheDaysBeforeTheEnd()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Ada", AdaEmail, -10, 80);
        Give(AdaEmail, Bls(), expiresOn: Today.AddDays(38));

        var bar = Assert.Single(Assert.Single((await Timeline()).Rows).Bars);

        var marker = Assert.Single(bar.Markers);
        Assert.Equal(AssignmentMarkerKindConstants.CredentialExpiry, marker.Kind);
        Assert.Equal("BLS", marker.Label);
        Assert.Equal(Today.AddDays(38), marker.Date);
        Assert.Equal(42, marker.DaysBeforeEnd);
        Assert.False(marker.IsExpired);
        Assert.NotNull(marker.CredentialId);
    }

    [Theory]
    [InlineData(-10, 80, -11, false)]  // lapsed the day before the bar started
    [InlineData(-10, 80, -10, true)]   // first day of the bar
    [InlineData(-10, 80, 80, true)]    // last day of the bar
    [InlineData(-10, 80, 81, false)]   // the day after the bar
    public async Task MarkerPlacement_UsesInclusiveBarEdges(int startOffset, int endOffset, int expiresOffset, bool expected)
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Ada", AdaEmail, startOffset, endOffset);
        Give(AdaEmail, Bls(), expiresOn: Today.AddDays(expiresOffset));

        var bar = Assert.Single(Assert.Single((await Timeline()).Rows).Bars);

        Assert.Equal(expected, bar.Markers.Count == 1);
    }

    [Fact]
    public async Task ACredentialThatAlreadyLapsedInsideAnActiveBar_IsMarkedExpired()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Ada", AdaEmail, -20, 50);
        Give(AdaEmail, Bls(), expiresOn: Today.AddDays(-5));

        var marker = Assert.Single(Assert.Single(Assert.Single((await Timeline()).Rows).Bars).Markers);

        Assert.True(marker.IsExpired);
        Assert.Equal(55, marker.DaysBeforeEnd);
    }

    [Fact]
    public async Task AFinishedOrEndedEarlyBar_ShowsNoCredentialMarkers()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Done", "done@candidate.test", -30, -5);
        Placed(world, "Early", "early@candidate.test", -30, 5, AssignmentStatusConstants.EndedEarly);
        Give("done@candidate.test", Bls(), expiresOn: Today.AddDays(-10));
        Give("early@candidate.test", Bls(), expiresOn: Today.AddDays(2));

        var timeline = await Timeline();

        Assert.All(timeline.Rows.SelectMany(x => x.Bars), bar => Assert.Empty(bar.Markers));
    }

    [Fact]
    public async Task AMarkerIsFoundWhenTheAssignmentIsOnAnotherCandidateRowWithTheSameEmail()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        // The radar names the oldest candidate row of an e-mail; the assignment sits on a newer row of the same person.
        var older = SeedCandidate("Ada", "Nurse");
        SetEmail(older, AdaEmail);
        Placed(world, "Ada", AdaEmail, -10, 80);
        Give(AdaEmail, Bls(), expiresOn: Today.AddDays(20));

        var bar = Assert.Single(Assert.Single((await Timeline()).Rows).Bars);

        Assert.Single(bar.Markers);
    }

    [Fact]
    public async Task AScheduledBar_ShowsTheJobStartDate_AnActiveOneDoesNot()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetJobDates(world.JobId, Today.AddDays(10).ToDateTime(TimeOnly.MinValue), 13);
        Placed(world, "Soon", "soon@candidate.test", 10, 100);
        Placed(world, "Now", "now@candidate.test", -10, 80);

        var timeline = await Timeline();

        var scheduled = timeline.Rows.Single(x => x.Name == "Soon Nurse").Bars.Single();
        var jobStart = Assert.Single(scheduled.Markers);
        Assert.Equal(AssignmentMarkerKindConstants.JobStart, jobStart.Kind);
        Assert.Equal(Today.AddDays(10), jobStart.Date);
        Assert.Null(jobStart.DaysBeforeEnd);
        Assert.Empty(timeline.Rows.Single(x => x.Name == "Now Nurse").Bars.Single().Markers);
    }

    [Fact]
    public async Task MarkersStopAtTheRadarHorizon_WhichTheAnswerReports()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Ada", AdaEmail, -10, 400);
        Give(AdaEmail, Bls(), expiresOn: Today.AddDays(300));

        var timeline = await Timeline(to: Today.AddDays(400));

        Assert.Equal(Today.AddDays(181), timeline.MarkerHorizonEnd);
        Assert.Empty(timeline.Rows.Single().Bars.Single().Markers);
    }

    // ---- filters and lists

    [Fact]
    public async Task TheFacilityFilter_IsCaseInsensitive_AndTheListsShowEverythingInTheWindow()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "A", "a@candidate.test", -10, 50, facility: "Cedar Grove");
        Placed(world, "B", "b@candidate.test", -10, 50, facility: "Mercy General");

        var timeline = await Timeline(facility: "cedar grove");

        Assert.Equal(new[] {"A Nurse"}, timeline.Rows.Select(x => x.Name).ToArray());
        Assert.Equal(new[] {"Cedar Grove", "Mercy General"}, timeline.Facilities);
    }

    [Fact]
    public async Task TheRecruiterFilter_KeepsAssignmentsOfTheirJobsAndApplications()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var maya = SeedUser("Maya");
        var omar = SeedUser("Omar");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == world.JobId).RecruiterUserId = maya;
            context.SaveChanges();
        }

        Placed(world, "Mine", "a@candidate.test", -10, 50);
        var otherJob = SeedJob(world, title: "Other");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == otherJob).RecruiterUserId = omar;
            context.SaveChanges();
        }

        Placed(world, "Theirs", "b@candidate.test", -10, 50, jobId: otherJob);

        var timeline = await Timeline(recruiter: maya);

        var bar = Assert.Single(Assert.Single(timeline.Rows).Bars);
        Assert.Equal(maya, bar.RecruiterUserId);
        Assert.Equal("Maya User", bar.RecruiterName);
        Assert.Equal(new[] {"Maya User", "Omar User"}, timeline.Recruiters.Select(x => x.Name).ToArray());
    }

    // ---- caps

    [Fact]
    public async Task AWindowOverEighteenMonths_IsRefused_AndAReversedOneToo()
    {
        SignInAsAdmin();
        var from = new DateOnly(2026, 1, 1);

        var tooLarge = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Get(from, from.AddMonths(18).AddDays(1)));
        var reversed = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Get(from, from.AddDays(-1)));

        Assert.Equal("window_too_large", tooLarge.Code);
        Assert.Equal("invalid_window", reversed.Code);
        Assert.NotNull(await Service().Get(from, from.AddMonths(18)));
    }

    [Fact]
    public async Task MoreThanTheRowCap_IsCutAndSaysSo()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        using (var context = OpenTenantContext())
        {
            for (var i = 0; i < AssignmentTimelineRules.MaxRows + 5; i++)
            {
                var candidate = new TenantEntity.Candidate { FirstName = $"N{i:D3}", LastName = "Nurse" };
                context.Candidate.Add(candidate);
                var ticket = new TenantEntity.Ticket
                {
                    PortalToken = Guid.NewGuid().ToString("N"), Title = "card", CandidateId = candidate.Id, JobId = world.JobId, CurrentStageId = world.HiredStageId, CurrentStageEnteredAt = Now,
                };
                context.Ticket.Add(ticket);
                context.Assignment.Add(new TenantEntity.Assignment { TicketId = ticket.Id, CandidateId = candidate.Id, JobId = world.JobId, StartDate = Today.AddDays(-5), EndDate = Today.AddDays(30) });
            }

            context.SaveChanges();
        }

        var timeline = await Timeline();

        Assert.Equal(AssignmentTimelineRules.MaxRows, timeline.Rows.Count);
        Assert.True(timeline.Truncated);
        Assert.Equal("N000 Nurse", timeline.Rows[0].Name);
    }

    // ---- visibility and permissions

    [Fact]
    public async Task AConfidentialJobIsNotDrawn_OrMarked_ForSomeoneWhoCannotSeeIt()
    {
        var world = SeedWorld(confidentialJob: true);
        Placed(world, "Ada", AdaEmail, -10, 80);
        Give(AdaEmail, Bls(), expiresOn: Today.AddDays(20));
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

        Assert.Empty((await Timeline()).Rows);

        SignInAsAdmin();
        var bar = Assert.Single(Assert.Single((await Timeline()).Rows).Bars);
        Assert.Single(bar.Markers);
    }

    [Fact]
    public async Task ACallerWithoutAccessToTheJobsBoard_SeesOnlyJobsTheyAreGrantedOn()
    {
        var world = SeedWorld();
        var granted = SeedJob(world, title: "Granted job");
        Placed(world, "Visible", "a@candidate.test", -10, 50, jobId: granted);
        Placed(world, "Hidden", "b@candidate.test", -10, 50);
        var viewer = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        GrantJobRole(granted, viewer);

        var timeline = await Timeline();

        Assert.Equal(new[] {"Visible Nurse"}, timeline.Rows.Select(x => x.Name).ToArray());
    }

    [Fact]
    public async Task CanExtend_NeedsEditCandidates()
    {
        var world = SeedWorld();
        Placed(world, "Ada", AdaEmail, -10, 80);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        Assert.False((await Timeline()).Rows.Single().Bars.Single().CanExtend);

        SignInAsAdmin();
        Assert.True((await Timeline()).Rows.Single().Bars.Single().CanExtend);
    }

    [Fact]
    public async Task TheTimelineHasNoRateOrAmountFields_AndNoRateReachesTheWire()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail, -10, 80);
        using (var context = OpenTenantContext())
        {
            var entity = context.Assignment.Single(x => x.Id == assignment);
            entity.PayRate = 51.25m;
            entity.BillRate = 73.5m;
            entity.RatePeriod = AssignmentRatePeriodConstants.Hourly;
            entity.GuaranteedHoursPerWeek = 36m;
            context.SaveChanges();
        }

        var timeline = await Timeline();

        var types = new[] { typeof(AssignmentTimelineModel), typeof(AssignmentTimelineRowModel), typeof(AssignmentTimelineBarModel), typeof(AssignmentTimelineMarkerModel), typeof(AssignmentTimelineRecruiterModel) };
        var names = types.SelectMany(t => t.GetProperties().Select(p => p.Name)).ToList();
        // Chunk 62a: the one money-derived field is the margin band (a word); there is still no rate, pay, bill, hours or amount.
        Assert.DoesNotContain(names, n => n.Contains("Rate", StringComparison.OrdinalIgnoreCase) || (n.Contains("Margin", StringComparison.OrdinalIgnoreCase) && n != nameof(AssignmentTimelineBarModel.MarginBand))
            || n.Contains("Pay", StringComparison.OrdinalIgnoreCase) || n.Contains("Bill", StringComparison.OrdinalIgnoreCase) || n.Contains("Hours", StringComparison.OrdinalIgnoreCase));
        var json = JsonSerializer.Serialize(timeline);
        Assert.DoesNotContain("51.25", json);
        Assert.DoesNotContain("73.5", json);
    }

    // ---- Chunk 62a: the margin band

    private void Rate(Guid assignmentId, decimal pay, decimal bill)
    {
        using var context = OpenTenantContext();
        var entity = context.Assignment.Single(x => x.Id == assignmentId);
        entity.PayRate = pay;
        entity.BillRate = bill;
        entity.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        entity.GuaranteedHoursPerWeek = 36m;
        context.SaveChanges();
    }

    [Fact]
    public async Task MarginBand_IsThinHealthyOrStrong_FromTheShareOfTheBillRate_AndNullWithoutRates()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var thin = Placed(world, "Thin", "thin@candidate.test", -10, 20).AssignmentId;
        var healthy = Placed(world, "Healthy", "healthy@candidate.test", -10, 20).AssignmentId;
        var strong = Placed(world, "Strong", "strong@candidate.test", -10, 20).AssignmentId;
        Placed(world, "Unrated", "unrated@candidate.test", -10, 20);
        Rate(thin, 62m, 70m);      // 11%
        Rate(healthy, 56m, 70m);   // 20%
        Rate(strong, 50m, 70m);    // 29%

        var bars = (await Timeline()).Rows.SelectMany(r => r.Bars).ToDictionary(b => b.AssignmentId);

        Assert.Equal(MarginBandConstants.Thin, bars[thin].MarginBand);
        Assert.Equal(MarginBandConstants.Healthy, bars[healthy].MarginBand);
        Assert.Equal(MarginBandConstants.Strong, bars[strong].MarginBand);
        Assert.Single(bars.Values, b => b.MarginBand == null);
    }

    [Fact]
    public async Task MarginBand_UsesTheRatesInForceTodayAfterARateChangeAtAnExtension()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var assignment = Placed(world, "Raised", "raised@candidate.test", -10, 20).AssignmentId;
        Rate(assignment, 62m, 90m);   // now strong (31%)
        using (var context = OpenTenantContext())
        {
            // The old end was 10 days from now, so today is still on the old rates (thin: 62 of 70 is 11%).
            context.AssignmentExtension.Add(new TenantEntity.AssignmentExtension
            {
                AssignmentId = assignment, PreviousEndDate = Today.AddDays(10), NewEndDate = Today.AddDays(20), CreatedByUserId = Guid.NewGuid(),
                PreviousPayRate = 62m, PreviousBillRate = 70m, NewPayRate = 62m, NewBillRate = 90m,
            });
            context.SaveChanges();
        }

        var bar = (await Timeline()).Rows.Single().Bars.Single();

        Assert.Equal(MarginBandConstants.Thin, bar.MarginBand);
    }

    [Fact]
    public async Task MarginBand_IsNullForACallerWithoutViewRates_AndNoRateReachesTheWire()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var assignment = Placed(world, "Ada", AdaEmail, -10, 20).AssignmentId;
        Rate(assignment, 51.25m, 73.5m);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

        var timeline = await Timeline();

        Assert.Null(timeline.Rows.Single().Bars.Single().MarginBand);
        var json = JsonSerializer.Serialize(timeline);
        Assert.DoesNotContain("51.25", json);
        Assert.DoesNotContain("73.5", json);
    }

    // ---- Chunk 57b: client filter

    [Fact]
    public async Task ClientId_KeepsTheAssignmentsAtAnyFacilityOfThatClient()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientA, facilityA) = SeedClientWithFacility("Client A");
        var (_, facilityB) = SeedClientWithFacility("Client B");
        var atA = Placed(world, "AtA", "a@candidate.test", -10, 20).AssignmentId;
        var atB = Placed(world, "AtB", "b@candidate.test", -10, 20).AssignmentId;
        Placed(world, "TextOnly", "t@candidate.test", -10, 20, facility: "Client A General");
        using (var context = OpenTenantContext())
        {
            context.Assignment.Single(x => x.Id == atA).FacilityId = facilityA;
            context.Assignment.Single(x => x.Id == atB).FacilityId = facilityB;
            context.SaveChanges();
        }

        var model = await Service().Get(Today.AddDays(-30), Today.AddDays(200), null, null, clientA);
        var everyone = await Timeline();

        Assert.Equal(atA, Assert.Single(Assert.Single(model.Rows).Bars).AssignmentId);
        Assert.Equal(3, everyone.Rows.Count);
    }

}
