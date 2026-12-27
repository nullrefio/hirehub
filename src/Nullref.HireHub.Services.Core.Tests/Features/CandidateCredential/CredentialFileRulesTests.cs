using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>The wallet's file rules: magic bytes decide the content type, never the client's word; and the Expiring / Expired / reminder arithmetic.</summary>
public class CredentialFileRulesTests
{
    [Fact]
    public void DetectContentType_RecognizesPdfJpegPngAndBothHeifFamilies()
    {
        Assert.Equal("application/pdf", CredentialFileRules.DetectContentType("%PDF-1.7 ..."u8));
        Assert.Equal("image/jpeg", CredentialFileRules.DetectContentType(new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 0 }));
        Assert.Equal("image/png", CredentialFileRules.DetectContentType(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }));
        Assert.Equal("image/heic", CredentialFileRules.DetectContentType(new byte[] { 0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x68, 0x65, 0x69, 0x63 }));
        Assert.Equal("image/heif", CredentialFileRules.DetectContentType(new byte[] { 0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x69, 0x66, 0x31 }));
    }

    [Theory]
    [InlineData("MZ\u0090\u0000\u0003")]
    [InlineData("<html><script>alert(1)</script>")]
    [InlineData("PK\u0003\u0004")]
    [InlineData("%PD")]
    [InlineData("")]
    public void DetectContentType_RefusesEverythingElse(string text)
        => Assert.Null(CredentialFileRules.DetectContentType(System.Text.Encoding.Latin1.GetBytes(text)));

    [Theory]
    [InlineData("image/jpg", "image/jpeg")]
    [InlineData("IMAGE/PJPEG", "image/jpeg")]
    [InlineData("application/pdf; charset=binary", "application/pdf")]
    [InlineData(" Image/PNG ", "image/png")]
    public void NormalizeDeclared_MapsAliasesAndDropsParameters(string declared, string expected)
        => Assert.Equal(expected, CredentialFileRules.NormalizeDeclared(declared));

    [Fact]
    public void ExpiryState_IsDerivedFromTheDate_AndNeverStored()
    {
        var today = new DateOnly(2026, 10, 1);

        Assert.Equal(CredentialExpiryStateConstants.NoExpiry, CredentialExpiry.StateOf(null, today));
        Assert.Equal(CredentialExpiryStateConstants.Valid, CredentialExpiry.StateOf(today.AddDays(31), today));
        Assert.Equal(CredentialExpiryStateConstants.Expiring, CredentialExpiry.StateOf(today.AddDays(30), today));
        Assert.Equal(CredentialExpiryStateConstants.Expiring, CredentialExpiry.StateOf(today, today));
        Assert.Equal(CredentialExpiryStateConstants.Expired, CredentialExpiry.StateOf(today.AddDays(-1), today));
        Assert.Equal(-1, CredentialExpiry.DaysUntil(today.AddDays(-1), today));
        Assert.Null(CredentialExpiry.DaysUntil(null, today));
    }

    [Theory]
    [InlineData(61, null)]
    [InlineData(60, 60)]
    [InlineData(45, 60)]
    [InlineData(30, 30)]
    [InlineData(29, 30)]
    [InlineData(8, 14)]
    [InlineData(7, 7)]
    [InlineData(1, 7)]
    [InlineData(0, 0)]
    [InlineData(-3, 0)]
    [InlineData(-7, 0)]
    [InlineData(-8, null)]
    public void DueThreshold_IsTheSmallestScheduledDayCountThatHasBeenReached(int daysLeft, int? expected)
        => Assert.Equal(expected, CredentialExpiry.DueThreshold([60, 30, 14, 7, 0], daysLeft));

    [Fact]
    public void DueThreshold_WithNoSchedule_IsNeverDue()
        => Assert.Null(CredentialExpiry.DueThreshold([], 5));
}
