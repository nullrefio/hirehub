using Nullref.HireHub.Services.Core.Features.JobKickoff.Models;
using Nullref.HireHub.Services.Core.Features.JobKickoff.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.JobKickoff.Services;

public interface IJobKickoffService
{
    [QueryMethod]
    Task<JobKickoffModel> Get(Guid jobId);

    /// <summary>Rejects if jobId already has a JobKickoff (Decision 1).</summary>
    [CommandMethod]
    Task<JobKickoffModel> Create(Guid jobId, SaveJobKickoffModel model);

    /// <summary>Does not clear any existing signature (Decision 6, a stated Known Gap).</summary>
    [CommandMethod]
    Task<JobKickoffModel> Update(Guid jobId, SaveJobKickoffModel model);

    /// <summary>Rejects if the caller holds no JobRoleActor(JobId=jobId, JobRole=HiringManager)
    /// row, or if HiringManagerApprovedAt is already set (Decision 4).</summary>
    [CommandMethod]
    Task<JobKickoffModel> SignAsHiringManager(Guid jobId);

    /// <summary>Same shape as SignAsHiringManager, for JobRoleConstants.Recruiter/
    /// RecruiterApprovedAt/RecruiterApprovedByUserId.</summary>
    [CommandMethod]
    Task<JobKickoffModel> SignAsRecruiter(Guid jobId);

    /// <summary>Same shape as SignAsHiringManager, for JobRoleConstants.Coordinator/
    /// CoordinatorApprovedAt/CoordinatorApprovedByUserId.</summary>
    [CommandMethod]
    Task<JobKickoffModel> SignAsCoordinator(Guid jobId);
}

/// <summary>
/// CRUD-plus-sign-off for JobKickoff (TIER0-CHUNK19-SPEC.md §0 Decisions 1/4/6/7, §5/§6).
/// Create/Update carry no permission check here — that's the controller's plain, tenant-wide
/// [HasPermission(ManageJobs)] gate (Decision 7), the same split ScorecardService's own catalog
/// actions already use. Get/SignAs* likewise carry no permission check here — the controller's
/// job-scoped [HasJobPermission(ViewCandidates, Job)] is the coarse gate to reach the action at
/// all; each SignAs* method's REAL authorization is the JobRoleActor membership check below,
/// rejecting the caller by name when they don't hold that exact role on that exact job — the same
/// "real validation, not merely a permission check" convention InterviewParticipantValidator
/// (Chunk 10) and ScorecardSubmissionService.CreateOrUpdateMine (Chunk 11 Decision 8) already
/// established for this class of check, including its ArgumentException type.
/// </summary>
[ScopedLifetime]
public class JobKickoffService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IJobKickoffService
{
    public async Task<JobKickoffModel> Get(Guid jobId)
    {
        var entity = await TenantContext.JobKickoff
            .FirstOrDefaultAsync(x => x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<JobKickoffModel> Create(Guid jobId, SaveJobKickoffModel model)
    {
        model.Validate();

        var existing = await TenantContext.JobKickoff.AsNoTracking().AnyAsync(x => x.JobId == jobId);
        if (existing)
            throw new InvalidOperationException($"{nameof(Create)}: Job {jobId} already has a JobKickoff.");

        var entity = new TenantEntity.JobKickoff
        {
            JobId = jobId,
            Objectives = model.Objectives,
            Qualifications = model.Qualifications,
        };

        TenantContext.JobKickoff.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<JobKickoffModel> Update(Guid jobId, SaveJobKickoffModel model)
    {
        model.Validate();

        var entity = await TenantContext.JobKickoff
            .FirstOrDefaultAsync(x => x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(Update));

        // Decision 6: deliberately does not touch HiringManagerApprovedAt/RecruiterApprovedAt/
        // CoordinatorApprovedAt or their ...ByUserId pairs, even when one or more is already
        // set — a stated Known Gap, not an oversight.
        entity.Objectives = model.Objectives;
        entity.Qualifications = model.Qualifications;
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<JobKickoffModel> SignAsHiringManager(Guid jobId)
    {
        var userId = UserContextService.UserId;

        var isHiringManager = await TenantContext.JobRoleActor.AsNoTracking()
            .AnyAsync(x => x.JobId == jobId && x.JobRole == JobRoleConstants.HiringManager && x.UserId == userId);
        if (!isHiringManager)
            throw new ArgumentException($"{nameof(SignAsHiringManager)}: user {userId} does not hold HiringManager on job {jobId} and cannot sign this slot.");

        var entity = await TenantContext.JobKickoff
            .FirstOrDefaultAsync(x => x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(SignAsHiringManager));

        if (entity.HiringManagerApprovedAt.HasValue)
            throw new InvalidOperationException($"{nameof(SignAsHiringManager)}: JobKickoff for job {jobId} is already signed off by a HiringManager.");

        entity.HiringManagerApprovedAt = DateTime.UtcNow;
        entity.HiringManagerApprovedByUserId = userId;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<JobKickoffModel> SignAsRecruiter(Guid jobId)
    {
        var userId = UserContextService.UserId;

        var isRecruiter = await TenantContext.JobRoleActor.AsNoTracking()
            .AnyAsync(x => x.JobId == jobId && x.JobRole == JobRoleConstants.Recruiter && x.UserId == userId);
        if (!isRecruiter)
            throw new ArgumentException($"{nameof(SignAsRecruiter)}: user {userId} does not hold Recruiter on job {jobId} and cannot sign this slot.");

        var entity = await TenantContext.JobKickoff
            .FirstOrDefaultAsync(x => x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(SignAsRecruiter));

        if (entity.RecruiterApprovedAt.HasValue)
            throw new InvalidOperationException($"{nameof(SignAsRecruiter)}: JobKickoff for job {jobId} is already signed off by a Recruiter.");

        entity.RecruiterApprovedAt = DateTime.UtcNow;
        entity.RecruiterApprovedByUserId = userId;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<JobKickoffModel> SignAsCoordinator(Guid jobId)
    {
        var userId = UserContextService.UserId;

        var isCoordinator = await TenantContext.JobRoleActor.AsNoTracking()
            .AnyAsync(x => x.JobId == jobId && x.JobRole == JobRoleConstants.Coordinator && x.UserId == userId);
        if (!isCoordinator)
            throw new ArgumentException($"{nameof(SignAsCoordinator)}: user {userId} does not hold Coordinator on job {jobId} and cannot sign this slot.");

        var entity = await TenantContext.JobKickoff
            .FirstOrDefaultAsync(x => x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(SignAsCoordinator));

        if (entity.CoordinatorApprovedAt.HasValue)
            throw new InvalidOperationException($"{nameof(SignAsCoordinator)}: JobKickoff for job {jobId} is already signed off by a Coordinator.");

        entity.CoordinatorApprovedAt = DateTime.UtcNow;
        entity.CoordinatorApprovedByUserId = userId;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }
}
