using Microsoft.Extensions.Configuration;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>An in-memory <see cref="IDocumentStorageService"/> (the real one is covered by Nullref.HireHub.DocumentStorage.Tests): bytes by id, so a test can see what was stored and deleted.</summary>
public sealed class FakeDocumentStorageService : IDocumentStorageService
{
    public Dictionary<Guid, DocumentContentModel> Store { get; } = [];

    public Task<StoredDocumentModel> Save(DocumentUploadModel upload, CancellationToken cancellationToken = default)
    {
        var document = new StoredDocumentModel { DocumentId = Guid.NewGuid(), FileName = upload.FileName, ContentType = upload.ContentType, SizeBytes = upload.Content.LongLength, CreatedUtc = DateTime.UtcNow };
        Store[document.DocumentId] = new DocumentContentModel { Document = document, Bytes = upload.Content };
        return Task.FromResult(document);
    }

    public Task<DocumentContentModel?> Get(Guid documentId, CancellationToken cancellationToken = default) => Task.FromResult(Store.GetValueOrDefault(documentId));

    public Task<StoredDocumentModel?> GetInfo(Guid documentId, CancellationToken cancellationToken = default) => Task.FromResult(Store.GetValueOrDefault(documentId)?.Document);

    public Task<bool> Exists(Guid documentId, CancellationToken cancellationToken = default) => Task.FromResult(Store.ContainsKey(documentId));

    public Task<IReadOnlyList<Guid>> List(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Guid>>(Store.Keys.ToList());

    public Task Delete(Guid documentId, CancellationToken cancellationToken = default)
    {
        Store.Remove(documentId);
        return Task.CompletedTask;
    }

    public Task<int> DeleteAll(CancellationToken cancellationToken = default)
    {
        var count = Store.Count;
        Store.Clear();
        return Task.FromResult(count);
    }
}

/// <summary>Arrangement for the credential-wallet tests: the candidate-mobile base (tenant "acme", recruiter Jane, candidate nia@example.com signed in) plus a fake document store, the real services and file/upload helpers. The default
/// credential types are seeded by the tenant seed, like in a real tenant.</summary>
public abstract class CredentialTestBase : CandidateMobileTestBase
{
    protected readonly FakeDocumentStorageService Docs = new();
    protected readonly FakeEmailSender Emails = new();

    protected const string StateLicence = "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)";
    protected const string Bls = "BLS";
    protected const string Mmr = "MMR immunisation";

    protected static byte[] Pdf(int size = 200) => Fill([0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37], size);

    protected static byte[] Jpeg(int size = 200) => Fill([0xFF, 0xD8, 0xFF, 0xE0], size);

    protected static byte[] Png(int size = 200) => Fill([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], size);

    protected static byte[] Heic(string brand = "heic", int size = 200) => Fill([0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, .. System.Text.Encoding.ASCII.GetBytes(brand)], size);

    private static byte[] Fill(byte[] header, int size)
    {
        var bytes = new byte[Math.Max(size, header.Length)];
        header.CopyTo(bytes, 0);
        return bytes;
    }

    protected Guid TypeId(string name)
    {
        using var context = OpenTenantContext();
        return context.CredentialType.AsNoTracking().Single(x => x.Name == name).Id;
    }

    protected CandidateCredentialService BuildWallet() => GetService<CandidateCredentialService>(Session, Docs, GetService<CredentialTypeService>());

    protected CredentialTypeService BuildTypes() => GetService<CredentialTypeService>();

    protected StaffCredentialService BuildStaff() => GetService<StaffCredentialService>(Docs, GetService<AuditService>(), BuildEvents());

    protected CredentialExpiryService BuildExpiry(string? baseUrl = "https://careers.example.com")
        => GetService<CredentialExpiryService>(
            BuildEvents(),
            OpenAdminContext(),
            Emails,
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = baseUrl }).Build());

    protected static CreateCandidateCredentialModel NewCredential(Guid typeId, string? number = "RN-12345", string? state = "TX", DateOnly? expires = null, byte[]? bytes = null,
        string contentType = "application/pdf", string fileName = "licence.pdf", DateOnly? issued = null)
        => new()
        {
            CredentialTypeId = typeId,
            Details = new CredentialDetailsModel { Number = number, IssuingState = state, IssuedOn = issued, ExpiresOn = expires },
            File = new CredentialFileUploadModel { FileName = fileName, ContentType = contentType, Content = bytes ?? Pdf() },
        };

    protected static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    protected Task<CandidateCredentialModel> Upload(string typeName = StateLicence, DateOnly? expires = null, string? number = "RN-12345", string? state = "TX")
        => BuildWallet().Create(NewCredential(TypeId(typeName), number, state, expires ?? Today.AddDays(400)));

    protected TenantEntity.CandidateCredential Row(Guid id)
    {
        using var context = OpenTenantContext();
        return context.CandidateCredential.AsNoTracking().Single(x => x.Id == id);
    }

    protected Guid PartyOf(string email)
    {
        using var context = OpenTenantContext();
        return context.Party.AsNoTracking().Single(x => x.CandidateEmail == email).Id;
    }

    protected void GivePush(Guid partyId)
    {
        using var context = OpenTenantContext();
        context.DeviceRegistration.Add(new TenantEntity.DeviceRegistration
        {
            PartyId = partyId, DeviceId = "phone-1", Platform = MobilePlatformConstants.Android, PushToken = "fcm", AppVersion = "1.0.0", LastSeenAt = DateTime.UtcNow, IsActive = true,
        });
        context.SaveChanges();
    }

    protected void SetExpiry(Guid credentialId, DateOnly? expires, int? lastReminder = null)
    {
        using var context = OpenTenantContext();
        var row = context.CandidateCredential.Single(x => x.Id == credentialId);
        row.ExpiresOn = expires;
        row.LastReminderDays = lastReminder;
        context.SaveChanges();
    }
}
