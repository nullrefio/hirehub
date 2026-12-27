using System.Text;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Services.Core.Features.Application.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Application.Services;

/// <summary>
/// Covers ResumeParsingService (TIER0-CHUNK8-SPEC.md §0/§2/§6). This chunk's pre-flight test
/// (before any of this service's real body was written) confirmed
/// Nullref.Docuparse.Parsing.ResumeDocumentParser.Default restores, runs and returns a populated
/// ResumeStandardItem.PersonalData with no exception, no hang, and no network call, against both
/// a .txt and a .pdf sample — so this uses the REAL parser (via IResumeDocumentParser, the same
/// constructor-injected interface production code uses, not the static .Default singleton
/// directly), not a fake, for the happy-path case. The unsupported-extension and
/// malformed-file-doesn't-throw paths hold regardless of that finding (Decision 3).
/// </summary>
public class ResumeParsingServiceTests
{
    private static ResumeParsingService BuildService()
        => new(ResumeDocumentParser.Default, NullLogger<ResumeParsingService>.Instance);

    [Fact]
    public async Task Parse_ATextResumeWithAName_EmailAndPhone_ExtractsAllFour()
    {
        var service = BuildService();
        var bytes = Encoding.UTF8.GetBytes("John Smith\njohn.smith@example.com\n555-123-4567\n\nSummary\nExperienced software engineer.\n");

        var result = await service.Parse(bytes, "txt");

        Assert.NotNull(result);
        Assert.Equal("John", result!.FirstName);
        Assert.Equal("Smith", result.LastName);
        Assert.Equal("john.smith@example.com", result.Email);
        Assert.Equal("555-123-4567", result.Phone);
    }

    [Fact]
    public async Task Parse_AnUnsupportedExtension_ReturnsNull()
    {
        var service = BuildService();

        var result = await service.Parse(Encoding.UTF8.GetBytes("whatever"), "exe");

        Assert.Null(result);
    }

    [Fact]
    public async Task Parse_MalformedBytesForASupportedExtension_DoesNotThrowAndReturnsNull()
    {
        var service = BuildService();
        var garbage = new byte[] { 0x00, 0xFF, 0x13, 0x37, 0x01, 0x02 };

        // "pdf" is a supported extension (CanParse returns true), but this isn't a real PDF —
        // the underlying engine should fail internally, and ResumeParsingService must swallow
        // that and return null rather than let any exception propagate (Decision 3).
        var result = await service.Parse(garbage, "pdf");

        Assert.Null(result);
    }

    [Fact]
    public async Task Parse_EmptyBytes_DoesNotThrow()
    {
        var service = BuildService();

        var result = await service.Parse([], "txt");

        // Empty text has nothing to extract, but this must not throw either way.
        Assert.True(result == null || (result.FirstName == null && result.Email == null));
    }
}
