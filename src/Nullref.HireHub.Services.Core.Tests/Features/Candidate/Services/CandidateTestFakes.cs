using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>In-memory IResumeStorageService fake for CandidateService tests — avoids touching
/// disk (LocalDiskResumeStorageService is a stated placeholder, TIER0-CHUNK7-SPEC.md §0 Decision
/// 7) and needs no ResumeStoragePath configuration.</summary>
public class FakeResumeStorageService : IResumeStorageService
{
    private readonly Dictionary<string, (byte[] Bytes, string ContentType)> _store = new();

    public Task<string> Store(byte[] fileBytes, string contentType)
    {
        var key = Guid.NewGuid().ToString("N");
        _store[key] = (fileBytes, contentType);
        return Task.FromResult(key);
    }

    public Task<(byte[] Bytes, string ContentType)?> Read(string storageKey)
        => Task.FromResult(_store.TryGetValue(storageKey, out var value) ? value : ((byte[], string)?)null);
}

/// <summary>IResumeParsingService fake that returns a fixed, configurable result — lets a test
/// assert UploadResume both surfaces a successful parse and tolerates a null one (Decision 3),
/// without going through the real Docuparse SDK.</summary>
public class FakeResumeParsingService(ParsedResumeFieldsModel? result) : IResumeParsingService
{
    public Task<ParsedResumeFieldsModel?> Parse(byte[] fileBytes, string fileExtension) => Task.FromResult(result);
}
