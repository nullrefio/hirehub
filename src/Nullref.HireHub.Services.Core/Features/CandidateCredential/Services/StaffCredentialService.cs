using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface IStaffCredentialService
{
    /// <summary>The candidate's wallet (credentials are the person's, so every application of the same email shows the same list), newest first. Empty when the person has no wallet.</summary>
    [QueryMethod]
    Task<ListItemsModel<CandidateCredentialModel>> List(Guid candidateId);

    /// <summary>One credential of the candidate. Audited as a View.</summary>
    [QueryMethod]
    Task<CandidateCredentialModel> Get(Guid candidateId, Guid credentialId);

    /// <summary>The credential's file. Audited as a View: opening a clinician's licence is recorded in the hash-chained audit log.</summary>
    [QueryMethod]
    Task<CredentialFileModel> GetFile(Guid candidateId, Guid credentialId);

    /// <summary>Marks the credential Verified (reviewer and time recorded, audited) and tells the candidate. Verifying a verified credential changes nothing and tells nobody.</summary>
    [CommandMethod]
    Task<CandidateCredentialModel> Verify(Guid candidateId, Guid credentialId);

    /// <summary>Marks the credential Rejected with the reason the candidate will read (audited) and tells the candidate with a DocumentReviewed notification carrying the reason.</summary>
    [CommandMethod]
    Task<CandidateCredentialModel> Reject(Guid candidateId, Guid credentialId, RejectCredentialModel model);
}

/// <summary>
/// The staff side of the credential wallet. The credential is reached through a candidate id on purpose: the credential's owner (party email) must equal that candidate's email, so a credential id
/// cannot be fished out under the wrong person. Permissions (ViewCandidates to read, EditCandidates to verify or reject) are the controller's.
/// </summary>
[ScopedLifetime]
public class StaffCredentialService(
    IServiceConfiguration serviceConfiguration,
    IDocumentStorageService documents,
    IAuditService auditService,
    INotificationEvents notificationEvents)
    : ServiceBase(serviceConfiguration), IStaffCredentialService
{
    public async Task<ListItemsModel<CandidateCredentialModel>> List(Guid candidateId)
    {
        var partyId = await FindParty(candidateId, nameof(List));
        if (partyId == null)
            return new ListItemsModel<CandidateCredentialModel> { Items = [] };

        var today = CredentialMapping.TodayUtc();
        var rows = await TenantContext.CandidateCredential.AsNoTracking()
            .Include(x => x.CredentialType)
            .Where(x => x.PartyId == partyId)
            .OrderByDescending(x => x.CreatedTimestamp)
            .ToListAsync();
        var names = await ReviewerNames(rows);
        return new ListItemsModel<CandidateCredentialModel>
        {
            Items = rows.Select(x => x.ToModel(today, true, x.ReviewedByUserId == null ? null : names.GetValueOrDefault(x.ReviewedByUserId.Value))).ToList(),
        };
    }

    public async Task<CandidateCredentialModel> Get(Guid candidateId, Guid credentialId)
    {
        var credential = await Find(candidateId, credentialId, tracking: false, nameof(Get));
        await auditService.Log(AuditSubjectTypeConstants.CandidateCredential, credential.Id, AuditActionConstants.View, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        return await Model(credential);
    }

    public async Task<CredentialFileModel> GetFile(Guid candidateId, Guid credentialId)
    {
        var credential = await Find(candidateId, credentialId, tracking: false, nameof(GetFile));
        var content = await documents.Get(credential.DocumentId) ?? throw new EntityNotFoundException(nameof(GetFile));
        await auditService.Log(AuditSubjectTypeConstants.CandidateCredential, credential.Id, AuditActionConstants.View, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        return new CredentialFileModel { FileName = credential.FileName, ContentType = credential.ContentType, Bytes = content.Bytes };
    }

    public async Task<CandidateCredentialModel> Verify(Guid candidateId, Guid credentialId)
    {
        var credential = await Find(candidateId, credentialId, tracking: true, nameof(Verify));
        if (credential.Status == CandidateCredentialStatusConstants.Verified)
            return await Model(credential);

        credential.Status = CandidateCredentialStatusConstants.Verified;
        credential.ReviewedByUserId = UserContextService.UserId;
        credential.ReviewedAt = DateTime.UtcNow;
        credential.RejectionReason = null;
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.CandidateCredential, credential.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await notificationEvents.CredentialReviewed(credential.Id);
        return await Model(credential);
    }

    public async Task<CandidateCredentialModel> Reject(Guid candidateId, Guid credentialId, RejectCredentialModel model)
    {
        model.Validate();
        var credential = await Find(candidateId, credentialId, tracking: true, nameof(Reject));

        credential.Status = CandidateCredentialStatusConstants.Rejected;
        credential.ReviewedByUserId = UserContextService.UserId;
        credential.ReviewedAt = DateTime.UtcNow;
        credential.RejectionReason = model.Reason.Trim();
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.CandidateCredential, credential.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await notificationEvents.CredentialReviewed(credential.Id);
        return await Model(credential);
    }

    private async Task<Guid?> FindParty(Guid candidateId, string methodName)
    {
        var email = await TenantContext.Candidate.AsNoTracking().Where(x => x.Id == candidateId).Select(x => x.Email).FirstOrDefaultAsync();
        if (email == null && !await TenantContext.Candidate.AsNoTracking().AnyAsync(x => x.Id == candidateId))
            throw new EntityNotFoundException(methodName);
        if (string.IsNullOrWhiteSpace(email))
            return null;

        return await MobileSessionEngine.FindCandidatePartyId(TenantContext, email.Trim().ToLowerInvariant());
    }

    private async Task<TenantEntity.CandidateCredential> Find(Guid candidateId, Guid credentialId, bool tracking, string methodName)
    {
        var partyId = await FindParty(candidateId, methodName) ?? throw new EntityNotFoundException(methodName);
        var query = tracking ? TenantContext.CandidateCredential.AsQueryable() : TenantContext.CandidateCredential.AsNoTracking();
        return await query.Include(x => x.CredentialType).FirstOrDefaultAsync(x => x.Id == credentialId && x.PartyId == partyId)
            ?? throw new EntityNotFoundException(methodName);
    }

    private async Task<CandidateCredentialModel> Model(TenantEntity.CandidateCredential credential)
    {
        var names = await ReviewerNames([credential]);
        return credential.ToModel(CredentialMapping.TodayUtc(), true, credential.ReviewedByUserId == null ? null : names.GetValueOrDefault(credential.ReviewedByUserId.Value));
    }

    private async Task<Dictionary<Guid, string>> ReviewerNames(IEnumerable<TenantEntity.CandidateCredential> rows)
    {
        var ids = rows.Where(x => x.ReviewedByUserId != null).Select(x => x.ReviewedByUserId!.Value).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        return (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => ids.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());
    }
}
