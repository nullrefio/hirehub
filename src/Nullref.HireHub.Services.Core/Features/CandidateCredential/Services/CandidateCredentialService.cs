using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface ICandidateCredentialService
{
    /// <summary>The types the wallet accepts (active ones, in picker order).</summary>
    [QueryMethod]
    Task<ListItemsModel<CredentialTypeModel>> ListTypes();

    /// <summary>The signed-in candidate's wallet, newest first.</summary>
    [QueryMethod]
    Task<ListItemsModel<CandidateCredentialModel>> List();

    /// <summary>One credential of the signed-in candidate. Someone else's is a 404.</summary>
    [QueryMethod]
    Task<CandidateCredentialModel> Get(Guid id);

    /// <summary>Adds a document to the wallet: the type must be active, the details must satisfy the type's Requires* flags and the file must pass
    /// <see cref="CredentialFileRules"/>. The file goes to the document store under a server-generated id; the credential starts as Submitted.</summary>
    [CommandMethod]
    Task<CandidateCredentialModel> Create(CreateCandidateCredentialModel model);

    /// <summary>Changes the details and optionally replaces the file. Any real change sends the credential back to Submitted (staff look at it again) and restarts its expiry reminders.</summary>
    [CommandMethod]
    Task<CandidateCredentialModel> Update(Guid id, UpdateCandidateCredentialModel model);

    /// <summary>Removes the credential and its file.</summary>
    [CommandMethod]
    Task Delete(Guid id);

    /// <summary>The credential's file, for its owner only.</summary>
    [QueryMethod]
    Task<CredentialFileModel> GetFile(Guid id);
}

/// <summary>
/// The candidate side of the credential wallet (MOBILE-APP-PLAN.md section 6.3, phase 2). The wallet belongs to the candidate's <c>Party</c> (decision D4), found only from the session
/// (<see cref="CandidateOwnership"/>): never from the request. A credential of someone else, of no one, or in another tenant is indistinguishable from a missing one (404). The file is stored through
/// <see cref="IDocumentStorageService"/> (S3, or the FakeAws fake) and is only ever returned through <see cref="GetFile"/>, which re-checks ownership on every call. Hand-off to staff is the Submitted
/// status; <see cref="IStaffCredentialService"/> verifies or rejects.
/// </summary>
[ScopedLifetime]
public class CandidateCredentialService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext,
    IDocumentStorageService documents,
    ICredentialTypeService credentialTypes)
    : ServiceBase(serviceConfiguration), ICandidateCredentialService
{
    /// <summary>The most credentials one candidate can keep: a bound on storage a single account can use.</summary>
    public const int MaxPerCandidate = 100;

    public Task<ListItemsModel<CredentialTypeModel>> ListTypes() => credentialTypes.List(false);

    public async Task<ListItemsModel<CandidateCredentialModel>> List()
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        var partyId = email == null ? null : await MobileSessionEngine.FindCandidatePartyId(TenantContext, email);
        if (partyId == null)
            return new ListItemsModel<CandidateCredentialModel> { Items = [] };

        var today = CredentialMapping.TodayUtc();
        var rows = await TenantContext.CandidateCredential.AsNoTracking()
            .Include(x => x.CredentialType)
            .Where(x => x.PartyId == partyId)
            .OrderByDescending(x => x.CreatedTimestamp)
            .ToListAsync();
        return new ListItemsModel<CandidateCredentialModel> { Items = rows.Select(x => x.ToModel(today)).ToList() };
    }

    public async Task<CandidateCredentialModel> Get(Guid id)
    {
        var credential = await FindOwned(id, tracking: false, nameof(Get));
        return credential.ToModel(CredentialMapping.TodayUtc());
    }

    public async Task<CandidateCredentialModel> Create(CreateCandidateCredentialModel model)
    {
        model.Validate();
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();

        var type = await TenantContext.CredentialType.FirstOrDefaultAsync(x => x.Id == model.CredentialTypeId && x.IsActive)
            ?? throw new CodedUnprocessableException("credential_type_invalid", "Pick one of the document types from the list.");
        var today = CredentialMapping.TodayUtc();
        var details = CredentialMapping.CheckDetails(model.Details, type, today);
        var file = CredentialMapping.CheckFile(model.File);

        var partyId = await MobileSessionEngine.GetOrCreateCandidatePartyId(TenantContext, email);
        if (await TenantContext.CandidateCredential.AsNoTracking().CountAsync(x => x.PartyId == partyId) >= MaxPerCandidate)
            throw new CodedUnprocessableException("wallet_full", $"A wallet holds at most {MaxPerCandidate} documents. Remove one first.");

        var stored = await Store(file);
        var entity = new TenantEntity.CandidateCredential
        {
            PartyId = partyId,
            CredentialTypeId = type.Id,
            Number = details.Number,
            IssuingState = details.IssuingState,
            IssuedOn = details.IssuedOn,
            ExpiresOn = details.ExpiresOn,
            Status = CandidateCredentialStatusConstants.Submitted,
            DocumentId = stored.DocumentId,
            FileName = file.FileName,
            ContentType = file.ContentType,
            SizeBytes = stored.SizeBytes,
            UploadedVia = model.UploadedVia,
        };
        TenantContext.CandidateCredential.Add(entity);
        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch
        {
            await DeleteQuietly(stored.DocumentId);
            throw;
        }

        entity.CredentialType = type;
        var result = entity.ToModel(today);
        TenantContext.Entry(entity).State = EntityState.Detached;
        TenantContext.Entry(type).State = EntityState.Detached;
        return result;
    }

    public async Task<CandidateCredentialModel> Update(Guid id, UpdateCandidateCredentialModel model)
    {
        model.Validate();
        var entity = await FindOwned(id, tracking: true, nameof(Update));
        var today = CredentialMapping.TodayUtc();
        var type = entity.CredentialType ?? throw new EntityNotFoundException(nameof(Update));
        var details = CredentialMapping.CheckDetails(model.Details, type, today);
        var file = model.File == null ? null : CredentialMapping.CheckFile(model.File);

        var changed = details.Number != entity.Number
            || details.IssuingState != entity.IssuingState
            || details.IssuedOn != entity.IssuedOn
            || details.ExpiresOn != entity.ExpiresOn
            || file != null;
        if (!changed)
            return entity.ToModel(today);

        var oldDocumentId = entity.DocumentId;
        StoredDocumentModel? stored = file == null ? null : await Store(file);

        if (details.ExpiresOn != entity.ExpiresOn || stored != null)
        {
            entity.LastReminderDays = null;
            entity.LastReminderAt = null;
        }

        entity.Number = details.Number;
        entity.IssuingState = details.IssuingState;
        entity.IssuedOn = details.IssuedOn;
        entity.ExpiresOn = details.ExpiresOn;
        if (stored != null)
        {
            entity.DocumentId = stored.DocumentId;
            entity.FileName = file!.FileName;
            entity.ContentType = file.ContentType;
            entity.SizeBytes = stored.SizeBytes;
        }

        // The details staff verified are not the details on file any more.
        entity.Status = CandidateCredentialStatusConstants.Submitted;
        entity.ReviewedAt = null;
        entity.ReviewedByUserId = null;
        entity.RejectionReason = null;

        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch
        {
            if (stored != null)
                await DeleteQuietly(stored.DocumentId);
            throw;
        }

        if (stored != null)
            await DeleteQuietly(oldDocumentId);

        return entity.ToModel(today);
    }

    public async Task Delete(Guid id)
    {
        var entity = await FindOwned(id, tracking: true, nameof(Delete));
        TenantContext.CandidateCredential.Remove(entity);
        await TenantContext.SaveChangesAsync();
        await DeleteQuietly(entity.DocumentId);
    }

    public async Task<CredentialFileModel> GetFile(Guid id)
    {
        var entity = await FindOwned(id, tracking: false, nameof(GetFile));
        var content = await documents.Get(entity.DocumentId) ?? throw new EntityNotFoundException(nameof(GetFile));
        return new CredentialFileModel { FileName = entity.FileName, ContentType = entity.ContentType, Bytes = content.Bytes };
    }

    private async Task<TenantEntity.CandidateCredential> FindOwned(Guid id, bool tracking, string methodName)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        var partyId = email == null ? null : await MobileSessionEngine.FindCandidatePartyId(TenantContext, email);
        if (partyId == null)
            throw new EntityNotFoundException(methodName);

        var query = tracking ? TenantContext.CandidateCredential.AsQueryable() : TenantContext.CandidateCredential.AsNoTracking();
        return await query.Include(x => x.CredentialType).FirstOrDefaultAsync(x => x.Id == id && x.PartyId == partyId)
            ?? throw new EntityNotFoundException(methodName);
    }

    private Task<StoredDocumentModel> Store(CredentialFileUploadModel file)
        => documents.Save(new DocumentUploadModel { FileName = file.FileName, ContentType = file.ContentType, Content = file.Content });

    private async Task DeleteQuietly(Guid documentId)
    {
        try
        {
            await documents.Delete(documentId);
        }
        catch (Exception ex)
        {
            // The row is already consistent; an orphaned object is only wasted space, so the caller's request still succeeds.
            _logger.LogWarning(ex, "A credential file {DocumentId} could not be deleted from the document store.", documentId);
        }
    }
}
