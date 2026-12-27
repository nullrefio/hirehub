using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

/// <summary>The ranking rules as a pure function: what drops a job, what only moves it, and what a job with no data for a rule does.</summary>
public class JobMatchRulesTests
{
    private static readonly DateOnly Today = new(2027, 1, 15);

    private static TenantEntity.CandidateAvailability Availability(Action<TenantEntity.CandidateAvailability>? configure = null)
    {
        var row = new TenantEntity.CandidateAvailability();
        configure?.Invoke(row);
        return row;
    }

    private static TenantEntity.Job Job(Action<TenantEntity.Job>? configure = null)
    {
        var job = new TenantEntity.Job { Title = "RN" };
        configure?.Invoke(job);
        return job;
    }

    [Fact]
    public void AnEmptyAvailability_FitsEverything_WithNoReasons()
    {
        var fit = JobMatchRules.Evaluate(Availability(), Job(x => { x.Specialty = "ICU"; x.Location = "Austin, TX"; }), Today);

        Assert.NotNull(fit);
        Assert.Empty(fit!.Reasons);
        Assert.Equal(0, fit.Score);
    }

    [Theory]
    [InlineData("ICU", "ICU", true)]
    [InlineData("icu", "ICU Registered Nurse", true)]
    [InlineData("Registered Nurse - ICU", "ICU", true)]
    [InlineData("ER", "ICU", false)]
    public void Specialty_MustMatchOneOfTheirs_WhenBothSidesSayOne(string candidate, string job, bool expected)
    {
        var fit = JobMatchRules.Evaluate(Availability(x => x.Specialties = [candidate]), Job(x => x.Specialty = job), Today);

        Assert.Equal(expected, fit != null);
        if (expected)
            Assert.Contains(fit!.Reasons, r => r.StartsWith("Your specialty"));
    }

    [Fact]
    public void ASpecialty_IsNeverAReasonToDrop_WhenTheJobDoesNotSayOne_OrTheCandidateHasNone()
    {
        Assert.NotNull(JobMatchRules.Evaluate(Availability(x => x.Specialties = ["ICU"]), Job(x => x.Specialty = null), Today));
        Assert.NotNull(JobMatchRules.Evaluate(Availability(), Job(x => x.Specialty = "ER"), Today));
    }

    [Theory]
    [InlineData("Austin, TX", "TX", true)]
    [InlineData("Dallas, Texas", "tx", true)]
    [InlineData("Tulsa, OK 74101", "OK", true)]
    [InlineData("Tulsa, OK 74101", "Texas", false)]
    [InlineData("Remote", "TX", true)]
    [InlineData("Portland, ME", "OR", false)]
    public void PreferredStates_DropAJobInAnotherState_ButNeverOneWithoutAState(string location, string preferred, bool expected)
        => Assert.Equal(expected, JobMatchRules.Evaluate(Availability(x => x.PreferredStates = [preferred]), Job(x => x.Location = location), Today) != null);

    [Fact]
    public void AJob_MustOverlapAWindow_AndAnEndedJobIsDropped()
    {
        var windows = Availability(x => x.Windows = [new TenantEntity.AvailabilityWindow { From = new DateOnly(2027, 2, 1), To = new DateOnly(2027, 4, 30) }]);

        Assert.NotNull(JobMatchRules.Evaluate(windows, Job(x => { x.StartDate = new DateTime(2027, 3, 1); x.DurationWeeks = 13; }), Today));
        Assert.NotNull(JobMatchRules.Evaluate(windows, Job(x => { x.StartDate = new DateTime(2027, 1, 20); x.DurationWeeks = 13; }), Today));   // starts earlier, runs into the window
        Assert.Null(JobMatchRules.Evaluate(windows, Job(x => { x.StartDate = new DateTime(2027, 6, 1); x.DurationWeeks = 13; }), Today));
        Assert.Null(JobMatchRules.Evaluate(windows, Job(x => { x.StartDate = new DateTime(2026, 6, 1); x.DurationWeeks = 13; }), Today));        // ended already
        Assert.NotNull(JobMatchRules.Evaluate(windows, Job(x => x.StartDate = null), Today));                                                       // flexible start
        var fit = JobMatchRules.Evaluate(windows, Job(x => { x.StartDate = new DateTime(2027, 3, 1); x.DurationWeeks = 13; }), Today);
        Assert.Contains(fit!.Reasons, r => r.StartsWith("Fits your dates"));
    }

    [Fact]
    public void AJobThatEnded_IsDropped_EvenForACandidateWithNoWindows()
        => Assert.Null(JobMatchRules.Evaluate(Availability(), Job(x => { x.StartDate = new DateTime(2026, 6, 1); x.DurationWeeks = 4; }), Today));

    [Theory]
    [InlineData(2100, CompensationPeriodConstants.Weekly, 2300, CompensationPeriodConstants.Weekly, true)]
    [InlineData(2100, CompensationPeriodConstants.Weekly, 1500, CompensationPeriodConstants.Weekly, false)]
    [InlineData(2100, CompensationPeriodConstants.Weekly, 2000, CompensationPeriodConstants.Weekly, true)]      // inside the 10% margin
    [InlineData(2100, CompensationPeriodConstants.Weekly, 60, CompensationPeriodConstants.Hourly, true)]        // 60 x 40 = 2400
    [InlineData(2100, CompensationPeriodConstants.Weekly, 40, CompensationPeriodConstants.Hourly, false)]       // 1600
    [InlineData(60, CompensationPeriodConstants.Hourly, 130000, CompensationPeriodConstants.Annual, true)]      // 62.5
    [InlineData(60, CompensationPeriodConstants.Hourly, 90000, CompensationPeriodConstants.Annual, false)]      // 43
    public void MinimumPay_DropsAJobThatPaysClearlyLess_AcrossPeriods(double wanted, CompensationPeriodConstants wantedPeriod, double offered, CompensationPeriodConstants offeredPeriod, bool expected)
    {
        var fit = JobMatchRules.Evaluate(
            Availability(x => { x.MinRate = (decimal)wanted; x.RatePeriod = wantedPeriod; }),
            Job(x => { x.CompensationMax = (decimal)offered; x.CompensationPeriod = offeredPeriod; }),
            Today);

        Assert.Equal(expected, fit != null);
    }

    [Fact]
    public void AJobWithoutPay_IsNotDroppedByTheMinimum()
        => Assert.NotNull(JobMatchRules.Evaluate(Availability(x => { x.MinRate = 100; x.RatePeriod = CompensationPeriodConstants.Hourly; }), Job(), Today));

    [Fact]
    public void ShiftAndTravel_OnlyRank_NeverDrop()
    {
        var night = Availability(x => x.Shift = CandidateShiftPreferenceConstants.Night);
        var match = JobMatchRules.Evaluate(night, Job(x => x.Shift = "Nights 7p-7a"), Today);
        var mismatch = JobMatchRules.Evaluate(night, Job(x => x.Shift = "Days"), Today);
        var unclear = JobMatchRules.Evaluate(night, Job(x => x.Shift = "7p-7a"), Today);

        Assert.True(match!.Score > unclear!.Score);
        Assert.True(unclear.Score > mismatch!.Score);
        Assert.Contains("Night shift", match.Reasons);

        var local = JobMatchRules.Evaluate(Availability(x => x.TravelPreference = CandidateTravelPreferenceConstants.Local), Job(x => x.EmploymentType = "Travel"), Today);
        var both = JobMatchRules.Evaluate(Availability(x => x.TravelPreference = CandidateTravelPreferenceConstants.Both), Job(x => x.EmploymentType = "Travel"), Today);
        Assert.NotNull(local);
        Assert.True(both!.Score > local!.Score);
        Assert.Contains("Travel assignment", both.Reasons);
    }

    [Fact]
    public void AssignmentLength_InTheirRange_AddsAReason()
    {
        var fit = JobMatchRules.Evaluate(Availability(x => { x.MinWeeks = 8; x.MaxWeeks = 13; }), Job(x => x.DurationWeeks = 13), Today);
        var longer = JobMatchRules.Evaluate(Availability(x => { x.MinWeeks = 8; x.MaxWeeks = 13; }), Job(x => x.DurationWeeks = 26), Today);

        Assert.Contains(fit!.Reasons, r => r.Contains("13-week"));
        Assert.NotNull(longer);
        Assert.Empty(longer!.Reasons);
    }
}
