using System.Text;
using Microsoft.Extensions.Configuration;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Services.Core.Features.Application.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Application.Services;

/// <summary>The capture parser over the real, offline Docuparse engine: the four basic fields come through, the rest is best effort, and nothing ever throws.</summary>
public class ResumeCaptureParserTests
{
    private static ResumeCaptureParser Build(bool? ocr = null)
        => new(ResumeDocumentParser.Default,
            new ConfigurationBuilder().AddInMemoryCollection(ocr == null ? [] : new Dictionary<string, string?> { ["Docuparse:AllowPdfOcr"] = ocr.ToString() }).Build(),
            NullLogger<ResumeCaptureParser>.Instance);

    [Fact]
    public async Task ATextResume_GivesTheBasicFields_AndAnythingElseIsOptional()
    {
        var bytes = Encoding.UTF8.GetBytes("Maya Okafor\nmaya.okafor@example.com\n555-123-4567\n\nSummary\nCritical care nurse.\n");

        var result = await Build().Parse(bytes, "txt");

        Assert.NotNull(result);
        Assert.Equal("Maya", result!.FirstName);
        Assert.Equal("Okafor", result.LastName);
        Assert.Equal("maya.okafor@example.com", result.Email);
        Assert.Equal("555-123-4567", result.Phone);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GarbageForASupportedExtension_NeverThrows_WhateverTheOcrSetting(bool? ocr)
        => Assert.Null(await Build(ocr).Parse([0x00, 0xFF, 0x13, 0x37], "pdf"));

    [Fact]
    public async Task AnUnsupportedExtension_IsNull()
        => Assert.Null(await Build().Parse("x"u8.ToArray(), "exe"));
}
