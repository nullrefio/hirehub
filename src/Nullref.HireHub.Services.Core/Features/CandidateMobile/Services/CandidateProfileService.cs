using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateMobile.Services;

public interface ICandidateProfileService
{
    [QueryMethod]
    Task<CandidateProfileModel> Get();

    /// <summary>Changes the phone on every Candidate row of the candidate's email (they are one person; Candidate.Email is not unique). The email, the identity, is not editable.</summary>
    [CommandMethod]
    Task<CandidateProfileModel> UpdatePhone(UpdateCandidatePhoneModel model);

    /// <summary>Chunk 68a: changes the home city, state and ZIP on every Candidate row of the candidate's email (one person), deriving the ZIP-centre point; a blank field clears it; no street address exists. 422 for a malformed ZIP or unknown state. Each row that actually changed is audited.</summary>
    [CommandMethod]
    Task<CandidateProfileModel> UpdateHomeLocation(SetCandidateHomeLocationModel model);

    /// <summary>Records the candidate's request to have their data deleted (Apple 5.1.1(v)). Nothing is deleted here: staff action it. Asking again while a request is
    /// still pending returns that request instead of adding another.</summary>
    [CommandMethod]
    Task<CandidateDataDeletionRequestModel> RequestDataDeletion(RequestDataDeletionModel model);
}

/// <summary>The candidate app's Profile screen (MOBILE-APP-PLAN.md sections 6.2 and 8). The candidate is identified only by the session (<see cref="CandidateOwnership"/>).</summary>
[ScopedLifetime]
public class CandidateProfileService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext,
    IAuditService auditService)
    : ServiceBase(serviceConfiguration), ICandidateProfileService
{
    public async Task<CandidateProfileModel> Get()
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        return await Build(email, nameof(Get));
    }

    public async Task<CandidateProfileModel> UpdatePhone(UpdateCandidatePhoneModel model)
    {
        model.Validate();

        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        var rows = await TenantContext.Candidate
            .Where(x => x.Email != null && x.Email.ToLower() == email)
            .ToListAsync();
        if (rows.Count == 0)
            throw new EntityNotFoundException(nameof(UpdatePhone));

        var phone = model.Phone.Trim();
        foreach (var row in rows)
            row.Phone = phone;
        await TenantContext.SaveChangesAsync();

        foreach (var row in rows)
            await auditService.Log(AuditSubjectTypeConstants.Candidate, row.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return await Build(email, nameof(UpdatePhone));
    }


    public async Task<CandidateProfileModel> UpdateHomeLocation(SetCandidateHomeLocationModel model)
    {
        model.Validate();

        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        var rows = await TenantContext.Candidate
            .Where(x => x.Email != null && x.Email.ToLower() == email)
            .ToListAsync();
        if (rows.Count == 0)
            throw new EntityNotFoundException(nameof(UpdateHomeLocation));

        var changedRows = rows.Where(row => CandidateHomeLocation.Apply(row, model.HomeCity, model.HomeState, model.HomePostalCode, ZipCentroids.Shared)).ToList();
        if (changedRows.Count > 0)
            await TenantContext.SaveChangesAsync();

        foreach (var row in changedRows)
            await auditService.Log(AuditSubjectTypeConstants.Candidate, row.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return await Build(email, nameof(UpdateHomeLocation));
    }

    public async Task<CandidateDataDeletionRequestModel> RequestDataDeletion(RequestDataDeletionModel model)

    {
        model.Validate();

        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        if (!await TenantContext.Candidate.AsNoTracking().AnyAsync(x => x.Email != null && x.Email.ToLower() == email))
            throw new EntityNotFoundException(nameof(RequestDataDeletion));

        var pending = await TenantContext.CandidateDataDeletionRequest
            .FirstOrDefaultAsync(x => x.EmailNormalized == email && x.Status == CandidateDataDeletionStatusConstants.Pending);
        if (pending == null)
        {
            pending = new TenantEntity.CandidateDataDeletionRequest
            {
                EmailNormalized = email,
                Status = CandidateDataDeletionStatusConstants.Pending,
                Reason = string.IsNullOrWhiteSpace(model.Reason) ? null : model.Reason.Trim(),
                RequestedAt = DateTime.UtcNow,
            };
            TenantContext.CandidateDataDeletionRequest.Add(pending);
            await TenantContext.SaveChangesAsync();
        }

        return new CandidateDataDeletionRequestModel { Id = pending.Id, Status = pending.Status, RequestedAt = pending.RequestedAt, ProcessedAt = pending.ProcessedAt };
    }

    private async Task<CandidateProfileModel> Build(string? email, string methodName)
    {
        var newest = email == null
            ? null
            : await TenantContext.Candidate.AsNoTracking()
                .Where(x => x.Email != null && x.Email.ToLower() == email)
                .OrderByDescending(x => x.CreatedTimestamp)
                .FirstOrDefaultAsync();
        newest.ThrowIfNotFound(methodName);

        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        return new CandidateProfileModel
        {
            FirstName = newest!.FirstName,
            LastName = newest.LastName,
            Email = email!,
            Phone = newest.Phone,
            HomeCity = newest.HomeCity,
            HomeState = newest.HomeState,
            HomePostalCode = newest.HomePostalCode,
            CompanyName = company?.Name ?? string.Empty,
            CompanyLogoUrl = company?.LogoUrl,
            TenantSlug = candidateContext.Slug ?? string.Empty,
        };
    }
}
