using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 66b: the pure licence-reach rules: which of four buckets a person's entry for the job's state falls into, and the line that says why.</summary>
public class LicenceReachRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 29);

    private static LicenceStateModel Entry(LicenceKindConstants kind, LicenceStatusConstants status, DateOnly? expiresOn, string state = "OR", string? compactKey = null, string? warning = null)
        => new() { State = state, Kind = kind, Status = status, ExpiresOn = expiresOn, CredentialType = "x", CompactKey = compactKey, Warning = warning };

    [Fact]
    public void NoEntry_NeedsANewLicence()
        => Assert.Equal(LicenceReachBucketConstants.NeedsNewLicence, LicenceReachRules.Bucket(null));

    [Theory]
    [InlineData(LicenceKindConstants.Single, LicenceStatusConstants.Valid, LicenceReachBucketConstants.LicensedNow)]
    [InlineData(LicenceKindConstants.Compact, LicenceStatusConstants.Valid, LicenceReachBucketConstants.CompactPrivilege)]
    [InlineData(LicenceKindConstants.CompactPrivilege, LicenceStatusConstants.Valid, LicenceReachBucketConstants.CompactPrivilege)]
    [InlineData(LicenceKindConstants.Single, LicenceStatusConstants.Expired, LicenceReachBucketConstants.ExpiredRenewable)]
    [InlineData(LicenceKindConstants.Compact, LicenceStatusConstants.Expired, LicenceReachBucketConstants.ExpiredRenewable)]
    [InlineData(LicenceKindConstants.CompactPrivilege, LicenceStatusConstants.Expired, LicenceReachBucketConstants.ExpiredRenewable)]
    public void EachEntry_FallsInExactlyOneBucket(LicenceKindConstants kind, LicenceStatusConstants status, LicenceReachBucketConstants expected)
        => Assert.Equal(expected, LicenceReachRules.Bucket(Entry(kind, status, Today)));

    [Fact]
    public void TheReasons_SayWhatIsOnFile()
    {
        Assert.Equal("Oregon licence, valid until 3 Oct 2027", LicenceReachRules.Reason("OR", Entry(LicenceKindConstants.Single, LicenceStatusConstants.Valid, new DateOnly(2027, 10, 3)), Today));
        Assert.Equal("Oregon licence, does not expire", LicenceReachRules.Reason("OR", Entry(LicenceKindConstants.Single, LicenceStatusConstants.Valid, null), Today));
        Assert.Equal("PT Compact privilege for OR, valid until 3 Oct 2027",
            LicenceReachRules.Reason("OR", Entry(LicenceKindConstants.CompactPrivilege, LicenceStatusConstants.Valid, new DateOnly(2027, 10, 3), compactKey: "PT"), Today));
        Assert.Equal("Compact (NLC) licence covers TX, valid until 3 Oct 2027",
            LicenceReachRules.Reason("TX", Entry(LicenceKindConstants.Compact, LicenceStatusConstants.Valid, new DateOnly(2027, 10, 3), "TX", "NLC"), Today));
        Assert.Equal("Oregon licence expired 30 days ago", LicenceReachRules.Reason("OR", Entry(LicenceKindConstants.Single, LicenceStatusConstants.Expired, Today.AddDays(-30)), Today));
        Assert.Equal("Oregon licence expired 1 day ago", LicenceReachRules.Reason("OR", Entry(LicenceKindConstants.Single, LicenceStatusConstants.Expired, Today.AddDays(-1)), Today));
        Assert.Equal("No licence for OR on file", LicenceReachRules.Reason("OR", null, Today));
    }

    [Fact]
    public void AWarning_IsAppendedToTheReason()
    {
        var entry = Entry(LicenceKindConstants.CompactPrivilege, LicenceStatusConstants.Valid, null, "CA", "PT", "CA is not on the PT Compact list written 2026-10-29; check the privilege");

        Assert.EndsWith(". CA is not on the PT Compact list written 2026-10-29; check the privilege", LicenceReachRules.Reason("CA", entry, Today));
    }

    [Fact]
    public void TheSortKey_PutsTheLongestCoverFirst_AndNoExpiryBeforeAnyDate()
    {
        Assert.True(LicenceReachRules.SortExpiry(Entry(LicenceKindConstants.Single, LicenceStatusConstants.Valid, null)) > LicenceReachRules.SortExpiry(Entry(LicenceKindConstants.Single, LicenceStatusConstants.Valid, Today)));
        Assert.Equal(DateOnly.MaxValue, LicenceReachRules.SortExpiry(null));
    }
}
