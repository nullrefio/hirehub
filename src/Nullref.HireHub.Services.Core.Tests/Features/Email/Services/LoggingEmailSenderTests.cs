using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

/// <summary>TIER0-CHUNK9-SPEC.md §0 Decision 8 — the local-outbox placeholder sender writes the
/// expected file content and fails fast when EmailOutboxPath is missing/empty, mirroring
/// LocalDiskResumeStorageServiceTests' shape exactly for the equivalent Chunk 7 placeholder.</summary>
public class LoggingEmailSenderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"hirehub-email-outbox-test-{Guid.NewGuid():N}");

    private LoggingEmailSender GetSender()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["EmailOutboxPath"] = _root })
            .Build();
        return new LoggingEmailSender(configuration, NullLogger<LoggingEmailSender>.Instance);
    }

    [Fact]
    public async Task Send_WritesOneTxtFile_WithTheExpectedContent()
    {
        var sender = GetSender();

        await sender.Send("ada@example.com", "About your application", "Sorry, not this time.");

        var files = Directory.GetFiles(_root, "*.txt");
        var file = Assert.Single(files);
        var content = await File.ReadAllTextAsync(file);

        Assert.Equal("To: ada@example.com\nSubject: About your application\n\nSorry, not this time.", content);
    }

    [Fact]
    public async Task Send_WritesADistinctFile_ForEachCall()
    {
        var sender = GetSender();

        await sender.Send("a@example.com", "s1", "b1");
        await sender.Send("b@example.com", "s2", "b2");

        Assert.Equal(2, Directory.GetFiles(_root, "*.txt").Length);
    }

    [Fact]
    public void Constructor_ThrowsFast_WhenEmailOutboxPathIsMissing()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() => new LoggingEmailSender(configuration, NullLogger<LoggingEmailSender>.Instance));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
