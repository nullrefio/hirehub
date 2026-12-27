using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterJobService
{
    /// <summary>My open jobs (I am the job's RecruiterUserId or hold any JobRoleActor row on it) with the number of candidates in each stage of the pipeline.</summary>
    [QueryMethod]
    Task<ListItemsModel<RecruiterJobModel>> List();

    /// <summary>The board of one job: the stage tabs with counts and one page (25) of the cards of <paramref name="stageId"/> (default: the first Active stage).
    /// A job the caller may not see (confidential) or a stage of another pipeline is a 404.</summary>
    [QueryMethod]
    Task<RecruiterJobBoardModel> GetBoard(Guid jobId, Guid? stageId, int page);

    /// <summary>The same with the clock passed in, so the stage times are testable.</summary>
    Task<RecruiterJobBoardModel> GetBoardAt(DateTime nowUtc, Guid jobId, Guid? stageId, int page);
}

/// <summary>
/// The pipeline half of the recruiter app (MOBILE-APP-PLAN.md sections 5.2 and 7.5). Which tickets show follows the web board exactly
/// (<see cref="TicketVisibility"/>: job scoping by ViewKanbanBoard, confidential jobs, closed cards auto-hidden after Company.BoardHideClosedAfterDays), so
/// the app never shows a card the board would not. Queries: the permissions once, the jobs, the pipelines' stages, one grouped count of tickets per
/// (job, stage), the actor roles; the board adds one page of cards.
/// </summary>
[ScopedLifetime]
public class RecruiterJobService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IUserAccountService userAccountService)
    : ServiceBase(serviceConfiguration), IRecruiterJobService
{
    public const int PageSize = 25;

    public async Task<ListItemsModel<RecruiterJobModel>> List()
    {
        var nowUtc = DateTime.UtcNow;
        var userId = UserContextService.UserId;
        var permissions = await userAccountService.GetEffectivePermissions(userId);

        var roles = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.JobId, x.JobRole })
            .ToListAsync();
        var grantedJobIds = roles.Select(x => x.JobId).Distinct().ToList();

        var seesAllConfidential = permissions.Contains(PermissionConstants.ViewConfidentialJobs);
        var jobs = await TenantContext.Job.AsNoTracking()
            .Where(j => j.IsOpen && (j.RecruiterUserId == userId || grantedJobIds.Contains(j.Id))
                && (seesAllConfidential || !j.IsConfidential || grantedJobIds.Contains(j.Id)))
            .OrderBy(j => j.Title)
            .Select(j => new { j.Id, j.Title, j.Location, j.Facility, j.FacilityId, ClientId = j.ClientFacility != null ? (Guid?)j.ClientFacility.ClientId : null, j.Specialty, j.IsConfidential, j.PipelineId, IsOwner = j.RecruiterUserId == userId })
            .ToListAsync();
        if (jobs.Count == 0)
            return new ListItemsModel<RecruiterJobModel> { Items = [] };

        var jobIds = jobs.Select(x => x.Id).ToList();
        var pipelineIds = jobs.Select(x => x.PipelineId).Distinct().ToList();
        var stages = (await TenantContext.PipelineStage.AsNoTracking()
                .Where(s => pipelineIds.Contains(s.PipelineId))
                .OrderBy(s => s.Ordinal)
                .ToListAsync())
            .ToLookup(s => s.PipelineId);

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var hideAfterDays = await TicketVisibility.LoadHideClosedAfterDays(TenantContext);
        var counts = (await TicketVisibility.ApplyAutoHide(visibility.Apply(TenantContext.Ticket.AsNoTracking()), hideAfterDays, nowUtc)
                .Where(t => jobIds.Contains(t.JobId))
                .GroupBy(t => new { t.JobId, t.CurrentStageId })
                .Select(g => new { g.Key.JobId, g.Key.CurrentStageId, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => (x.JobId, x.CurrentStageId), x => x.Count);

        var items = jobs.Select(job =>
        {
            var model = new RecruiterJobModel
            {
                JobId = job.Id,
                Title = job.Title,
                Location = job.Location,
                Facility = job.Facility,
                FacilityId = job.FacilityId,
                ClientId = job.ClientId,
                Specialty = job.Specialty,
                IsConfidential = job.IsConfidential,
                IsOwner = job.IsOwner,
                MyRoles = roles.Where(r => r.JobId == job.Id).Select(r => r.JobRole).Distinct().Order().ToList(),
                Stages = stages[job.PipelineId].Select(s => new RecruiterStageCountModel
                {
                    StageId = s.Id,
                    Name = s.Name,
                    Ordinal = s.Ordinal,
                    Kind = s.Kind,
                    TargetDays = s.TargetDays,
                    Count = counts.GetValueOrDefault((job.Id, s.Id)),
                }).ToList(),
            };
            model.ActiveCount = model.Stages.Where(s => s.Kind == StageKindConstants.Active).Sum(s => s.Count);
            return model;
        }).ToList();

        return new ListItemsModel<RecruiterJobModel> { Items = items };
    }

    public Task<RecruiterJobBoardModel> GetBoard(Guid jobId, Guid? stageId, int page) => GetBoardAt(DateTime.UtcNow, jobId, stageId, page);

    public async Task<RecruiterJobBoardModel> GetBoardAt(DateTime nowUtc, Guid jobId, Guid? stageId, int page)
    {
        page = Math.Max(1, page);
        var userId = UserContextService.UserId;

        var job = await TenantContext.Job.AsNoTracking()
            .Where(j => j.Id == jobId)
            .Select(j => new { j.Id, j.Title, j.PipelineId, j.IsConfidential })
            .FirstOrDefaultAsync();
        job.ThrowIfNotFound(nameof(GetBoard));
        if (job!.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(userId, jobId))
            throw new EntityNotFoundException(nameof(GetBoard));

        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(s => s.PipelineId == job.PipelineId)
            .OrderBy(s => s.Ordinal)
            .ToListAsync();
        var selected = stageId == null
            ? stages.FirstOrDefault(s => s.Kind == StageKindConstants.Active) ?? stages.FirstOrDefault()
            : stages.FirstOrDefault(s => s.Id == stageId.Value);
        selected.ThrowIfNotFound(nameof(GetBoard));

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var hideAfterDays = await TicketVisibility.LoadHideClosedAfterDays(TenantContext);
        var tickets = TicketVisibility.ApplyAutoHide(visibility.Apply(TenantContext.Ticket.AsNoTracking()), hideAfterDays, nowUtc)
            .Where(t => t.JobId == jobId);

        var counts = (await tickets
                .GroupBy(t => t.CurrentStageId)
                .Select(g => new { StageId = g.Key, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => x.StageId, x => x.Count);

        var inStage = tickets.Where(t => t.CurrentStageId == selected!.Id);
        var ordered = selected!.Kind is StageKindConstants.Active or StageKindConstants.OnHold
            ? inStage.OrderBy(t => t.CurrentStageEnteredAt).ThenBy(t => t.Id)
            : inStage.OrderByDescending(t => t.CurrentStageEnteredAt).ThenBy(t => t.Id);
        var rows = await RecruiterTicketCards.Project(ordered.Skip((page - 1) * PageSize).Take(PageSize + 1)).ToListAsync();

        var reasons = await TenantContext.OutcomeReason.AsNoTracking()
            .Where(r => r.StageKind == StageKindConstants.Rejected)
            .OrderBy(r => r.Name)
            .Select(r => new RecruiterRejectReasonModel { Id = r.Id, Name = r.Name })
            .ToListAsync();

        return new RecruiterJobBoardModel
        {
            JobId = job.Id,
            JobTitle = job.Title,
            SelectedStageId = selected.Id,
            Stages = stages.Select(s => new RecruiterStageCountModel
            {
                StageId = s.Id,
                Name = s.Name,
                Ordinal = s.Ordinal,
                Kind = s.Kind,
                TargetDays = s.TargetDays,
                Count = counts.GetValueOrDefault(s.Id),
            }).ToList(),
            Cards = RecruiterTicketCards.Finish(rows.Take(PageSize).ToList(), nowUtc),
            Page = page,
            PageSize = PageSize,
            HasMore = rows.Count > PageSize,
            RejectReasons = reasons,
        };
    }
}
