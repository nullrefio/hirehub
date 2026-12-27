using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface IJobCredentialRequirementService
{
    /// <summary>The credential types the job asks for, required ones first, then nice-to-have, in the wallet's picker order. An unknown job is a 404.</summary>
    [QueryMethod]
    Task<ListItemsModel<JobCredentialRequirementModel>> List(Guid jobId);

    /// <summary>Replaces the job's requirements with the set given: types left out are removed, new ones added, a changed <c>IsRequired</c> updated, so calling it twice with the same set changes nothing.
    /// At most <see cref="JobCredentialRequirementService.MaxPerJob"/> types, each once; a type must exist, and a type that is retired (inactive) can only be kept, not newly added. Returns the new set.</summary>
    [CommandMethod]
    Task<ListItemsModel<JobCredentialRequirementModel>> Replace(Guid jobId, SetJobCredentialRequirementsModel model);
}

/// <summary>Which credential types a job asks for (MOBILE-APP-PLAN.md section 6.3 "Requirements per job"). Staff configure it (ManageJobs, at the controller); candidates and recruiters see it only as the
/// checklist built by <c>CredentialChecklists</c>. Write only here.</summary>
[ScopedLifetime]
public class JobCredentialRequirementService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IJobCredentialRequirementService
{
    public const int MaxPerJob = 30;

    public async Task<ListItemsModel<JobCredentialRequirementModel>> List(Guid jobId)
    {
        await EnsureJob(jobId, nameof(List));
        return await Load(jobId);
    }

    public async Task<ListItemsModel<JobCredentialRequirementModel>> Replace(Guid jobId, SetJobCredentialRequirementsModel model)
    {
        model.Validate();
        await EnsureJob(jobId, nameof(Replace));

        if (model.Items.Count > MaxPerJob)
            throw new CodedUnprocessableException("too_many_requirements", $"A job can ask for at most {MaxPerJob} document types.");
        if (model.Items.Select(x => x.CredentialTypeId).Distinct().Count() != model.Items.Count)
            throw new CodedUnprocessableException("duplicate_requirement", "Each document type can be listed once.");

        var wanted = model.Items.ToDictionary(x => x.CredentialTypeId, x => x.IsRequired);
        var existing = await TenantContext.JobCredentialRequirement.Where(x => x.JobId == jobId).ToListAsync();
        var kept = existing.ToDictionary(x => x.CredentialTypeId);

        var typeIds = wanted.Keys.ToList();
        var types = await TenantContext.CredentialType.AsNoTracking().Where(x => typeIds.Contains(x.Id)).Select(x => new { x.Id, x.IsActive }).ToListAsync();
        if (types.Count != typeIds.Count)
            throw new CodedUnprocessableException("credential_type_invalid", "One of the document types does not exist.");
        if (types.Any(x => !x.IsActive && !kept.ContainsKey(x.Id)))
            throw new CodedUnprocessableException("credential_type_inactive", "A retired document type cannot be added to a job.");

        TenantContext.JobCredentialRequirement.RemoveRange(existing.Where(x => !wanted.ContainsKey(x.CredentialTypeId)));
        foreach (var row in existing.Where(x => wanted.ContainsKey(x.CredentialTypeId)))
            row.IsRequired = wanted[row.CredentialTypeId];
        foreach (var (typeId, isRequired) in wanted.Where(x => !kept.ContainsKey(x.Key)))
            TenantContext.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = jobId, CredentialTypeId = typeId, IsRequired = isRequired });

        await TenantContext.SaveChangesAsync();
        TenantContext.ChangeTracker.Clear();
        return await Load(jobId);
    }

    private async Task EnsureJob(Guid jobId, string methodName)
    {
        if (!await TenantContext.Job.AsNoTracking().AnyAsync(x => x.Id == jobId))
            throw new EntityNotFoundException(methodName);
    }

    private async Task<ListItemsModel<JobCredentialRequirementModel>> Load(Guid jobId)
    {
        var rows = await TenantContext.JobCredentialRequirement.AsNoTracking()
            .Include(x => x.CredentialType)
            .Where(x => x.JobId == jobId)
            .ToListAsync();
        return new ListItemsModel<JobCredentialRequirementModel>
        {
            Items = rows
                .OrderByDescending(x => x.IsRequired)
                .ThenBy(x => x.CredentialType?.SortOrder ?? int.MaxValue)
                .ThenBy(x => x.CredentialType?.Name)
                .Select(x => new JobCredentialRequirementModel
                {
                    CredentialTypeId = x.CredentialTypeId,
                    TypeName = x.CredentialType?.Name ?? string.Empty,
                    Category = x.CredentialType?.Category ?? CredentialCategoryConstants.Other,
                    IsRequired = x.IsRequired,
                })
                .ToList(),
        };
    }
}
