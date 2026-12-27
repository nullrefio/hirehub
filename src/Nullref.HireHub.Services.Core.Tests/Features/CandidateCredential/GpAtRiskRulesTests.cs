using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 64b: the pure rules of "GP at risk" on the credential expiry radar: licence cover, the first day at risk, the reasons that count and the once-per-assignment total.</summary>
public class GpAtRiskRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 29);
    private static readonly DateOnly End = Today.AddDays(60);

    private static LicenceStateModel State(string state, DateOnly? expiresOn, LicenceStatusConstants status = LicenceStatusConstants.Valid)
        => new() { State = state, Status = status, ExpiresOn = expiresOn, Kind = LicenceKindConstants.Single, CredentialType = "State licence" };

    [Fact]
    public void ALicence_IsCoveredWhenTheStateIsValidThroughTheEnd()
    {
        Assert.True(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, "TX", [State("TX", End)], End));
        Assert.True(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, "tx", [State("TX", null)], End));
    }

    [Fact]
    public void ALicence_IsNotCovered_WhenTheStateEndsBeforeTheEnd_IsExpired_OrIsNotOnTheMap()
    {
        Assert.False(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, "TX", [State("TX", End.AddDays(-1))], End));
        Assert.False(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, "TX", [State("TX", End, LicenceStatusConstants.Expired)], End));
        Assert.False(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, "TX", [State("OR", null)], End));
        Assert.False(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, "TX", [], End));
    }

    [Fact]
    public void AnUnknownState_IsNeverCovered()
    {
        Assert.False(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, null, [State("TX", null)], End));
        Assert.False(GpAtRiskRules.IsCoveredElsewhere(CredentialCategoryConstants.License, "  ", [State("TX", null)], End));
    }

    [Theory]
    [InlineData(CredentialCategoryConstants.Certification)]
    [InlineData(CredentialCategoryConstants.Health)]
    [InlineData(CredentialCategoryConstants.Identity)]
    [InlineData(CredentialCategoryConstants.Other)]
    public void OnlyALicenceCanBeCovered(CredentialCategoryConstants category)
        => Assert.False(GpAtRiskRules.IsCoveredElsewhere(category, "TX", [State("TX", null)], End));

    [Theory]
    [InlineData(10, 11)]   // a coming expiry: the day after
    [InlineData(0, 1)]
    [InlineData(-1, 0)]    // expired yesterday: today
    [InlineData(-30, 0)]
    public void RiskFrom_IsTheDayAfterTheExpiry_OrTodayWhenThatHasPassed(int expiresOffset, int expectedOffset)
        => Assert.Equal(Today.AddDays(expectedOffset), GpAtRiskRules.RiskFrom(Today.AddDays(expiresOffset), Today));

    [Theory]
    [InlineData(CredentialReadinessReasonConstants.ExpiresBeforeEnd, true)]
    [InlineData(CredentialReadinessReasonConstants.Expired, true)]
    [InlineData(CredentialReadinessReasonConstants.Unverified, false)]
    [InlineData(CredentialReadinessReasonConstants.Missing, false)]
    [InlineData(null, false)]
    public void OnlyAnExpiryReasonCounts(CredentialReadinessReasonConstants? reason, bool expected)
        => Assert.Equal(expected, GpAtRiskRules.IsRiskReason(reason));

    [Fact]
    public void TheTotal_CountsEachAssignmentOnce_FromItsEarliestRisk()
    {
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();

        var total = GpAtRiskRules.TotalOncePerAssignment(
        [
            (one, Today.AddDays(30), 100m),
            (one, Today.AddDays(10), 300m),
            (one, Today.AddDays(20), 200m),
            (two, Today.AddDays(5), 50m),
        ]);

        Assert.Equal(350m, total);
        Assert.Equal(0m, GpAtRiskRules.TotalOncePerAssignment([]));
    }
}
