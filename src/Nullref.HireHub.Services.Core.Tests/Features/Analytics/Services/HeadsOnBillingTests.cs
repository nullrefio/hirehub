using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 64a: <c>GetHeadsOnBilling</c> end to end on the in-memory database (dates relative to today, which the service reads from the clock).</summary>
public class HeadsOnBillingTests : BoardSignalsTestBase
{
    private static DateOnly Today => AssignmentRules.TodayUtc();

    private AnalyticsService BuildAnalytics() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private void SignIn(bool confidential = true)
    {
        var permissions = new List<PermissionConstants> { PermissionConstants.ViewAnalytics };
        if (confidential)
            permissions.Add(PermissionConstants.ViewConfidentialJobs);
        SignInAsUserWithPermissions(permissions.ToArray());
    }

    private Guid Place(World world, int startDay, int endDay, Guid? jobId = null, AssignmentStatusConstants? stored = null, Guid? candidateId = null)
    {
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: candidateId ?? SeedCandidate("Nurse", Guid.NewGuid().ToString("N")[..6]), jobId: jobId);
        return SeedAssignment(ticket, Today.AddDays(startDay), Today.AddDays(endDay), stored);
    }

    private (DateOnly From, DateOnly To) Range() => HeadsOnBillingRules.Resolve(null, null, Today);

    [Fact]
    public async Task ARangeOverTheMaximum_AndAFromAfterTo_Are422()
    {
        SignIn();

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetHeadsOnBilling(Today, Today.AddDays(-7)));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetHeadsOnBilling(Today.AddDays(-400), Today));
    }

    [Fact]
    public async Task HeadsAreCountedPerWeek_WorkedAndBooked_WithoutNeedingViewRates()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            Place(world, -30, 60);
        Place(world, -30, 60, stored: AssignmentStatusConstants.Cancelled);   // never ran
        var (from, to) = Range();

        var report = await BuildAnalytics().GetHeadsOnBilling(from, to);

        Assert.Equal(39, report.Weeks.Count);
        Assert.Equal(5, report.CandidateCount);
        Assert.False(report.IsSuppressed);
        var current = report.Weeks.Single(x => x.IsCurrent);
        Assert.Equal(5, current.Heads);
        Assert.False(current.IsFuture);
        Assert.Equal(0, report.Weeks[0].Heads);
        Assert.Equal(0, report.Weeks[^1].Heads);
        Assert.True(report.Weeks[^1].IsFuture);
    }

    [Fact]
    public async Task OneCandidateWithTwoAssignments_CountsOnce()
    {
        SignIn();
        var world = SeedWorld();
        var person = SeedCandidate("Nurse", "same");
        for (var i = 0; i < 4; i++)
            Place(world, -30, 60);
        Place(world, -30, 60, candidateId: person);
        Place(world, -10, 90, candidateId: person);
        var (from, to) = Range();

        var report = await BuildAnalytics().GetHeadsOnBilling(from, to);

        Assert.Equal(5, report.CandidateCount);
        Assert.Equal(5, report.Weeks.Single(x => x.IsCurrent).Heads);
    }

    [Fact]
    public async Task AssignmentsOnAConfidentialJob_AreLeftOutForSomeoneWhoCannotSeeIt()
    {
        var world = SeedWorld();
        var secret = SeedWorld(confidentialJob: true, jobTitle: "Secret search");
        for (var i = 0; i < 5; i++)
            Place(world, -30, 60);
        for (var i = 0; i < 5; i++)
            Place(secret, -30, 60, jobId: secret.JobId);
        var (from, to) = Range();

        SignIn(confidential: false);
        var hidden = await BuildAnalytics().GetHeadsOnBilling(from, to);
        SignIn(confidential: true);
        var shown = await BuildAnalytics().GetHeadsOnBilling(from, to);

        Assert.Equal(5, hidden.CandidateCount);
        Assert.Equal(10, shown.CandidateCount);
    }
}
