using Nullref.HireHub.Services.Core.Features.Application.Models;

namespace Nullref.HireHub.Services.Core.Features.Application.Services;

public interface IJobQuestionService
{
    /// <summary>Every screener question configured on this Job, ordered. Authenticated,
    /// ManageJobs-gated — contrast with IAnonymousApplicationService.GetQuestions, the anonymous
    /// public-form equivalent, which additionally requires the Job to be publicly visible.</summary>
    [QueryMethod]
    Task<ListItemsModel<JobQuestionModel>> List(Guid jobId);

    /// <summary>Adds an existing tenant-wide CustomField as a screener question on this Job.
    /// Rejects a 26th question (TIER0-CHUNK7-SPEC.md §0 Decision 2). Idempotent on a duplicate
    /// (JobId, CustomFieldId) — returns the existing row rather than throwing, same idempotency
    /// shape JobService.CreateActor already established for a duplicate grant.</summary>
    [CommandMethod]
    Task<JobQuestionModel> Add(Guid jobId, AddJobQuestionModel model);

    [CommandMethod]
    Task Remove(Guid jobId, RemoveJobQuestionModel model);

    /// <summary>Rewrites every question's DisplayOrder to match the order given — must list
    /// every question on the Job. Copies PipelineService.ReorderStages's exact two-pass
    /// negative-offset technique against (JobId, DisplayOrder), which is uniquely indexed the
    /// same way (PipelineId, Ordinal) is.</summary>
    [CommandMethod]
    Task Reorder(Guid jobId, ReorderJobQuestionModel model);
}

/// <summary>Per-job screener-question configuration (TIER0-CHUNK7-SPEC.md §0 Decision 1/§6).
/// Authenticated, ManageJobs-gated at the controller — this service itself trusts its caller
/// like every other ServiceBase-derived service.</summary>
[ScopedLifetime]
public class JobQuestionService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IJobQuestionService
{
    /// <summary>FEATURES.md §4.2's own cited data: ≤25 questions ≈ 10.6% completion vs.
    /// 45+ questions ≈ 88.7% applicant loss. A 26th question is a rejected request, not a
    /// warning (TIER0-CHUNK7-SPEC.md §0 Decision 2).</summary>
    public const int MaxQuestionsPerJob = 25;

    public async Task<ListItemsModel<JobQuestionModel>> List(Guid jobId)
        => new ListItemsModel<JobQuestionModel>
        {
            Items = await Project(TenantContext.JobCustomField.AsNoTracking().Where(x => x.JobId == jobId))
            .OrderBy(x => x.DisplayOrder)
            .ToListAsync()
        };

    public async Task<JobQuestionModel> Add(Guid jobId, AddJobQuestionModel model)
    {
        await TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId)
            .ThrowIfNotFoundAsync(nameof(Add));

        await TenantContext.CustomField.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == model.CustomFieldId)
            .ThrowIfNotFoundAsync(nameof(Add));

        var existing = await TenantContext.JobCustomField
            .FirstOrDefaultAsync(x => x.JobId == jobId && x.CustomFieldId == model.CustomFieldId);
        if (existing != null)
            return await ProjectOne(existing.Id);

        var currentCount = await TenantContext.JobCustomField.CountAsync(x => x.JobId == jobId);
        if (currentCount >= MaxQuestionsPerJob)
        {
            throw new InvalidOperationException(
                $"{nameof(Add)}: Job {jobId} already has {MaxQuestionsPerJob} questions, the maximum allowed.");
        }

        var nextOrdinal = await TenantContext.JobCustomField
            .Where(x => x.JobId == jobId)
            .Select(x => (int?)x.DisplayOrder)
            .MaxAsync() ?? -1;

        var entity = new TenantDataContext.Entity.JobCustomField
        {
            JobId = jobId,
            CustomFieldId = model.CustomFieldId,
            DisplayOrder = nextOrdinal + 1,
            IsRequiredOverride = model.IsRequiredOverride,
        };

        TenantContext.JobCustomField.Add(entity);
        await TenantContext.SaveChangesAsync();

        return await ProjectOne(entity.Id);
    }

    public async Task Remove(Guid jobId, RemoveJobQuestionModel model)
    {
        var entity = await TenantContext.JobCustomField
            .FirstOrDefaultAsync(x => x.Id == model.JobCustomFieldId && x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(Remove));

        TenantContext.JobCustomField.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    public async Task Reorder(Guid jobId, ReorderJobQuestionModel model)
    {
        var questions = await TenantContext.JobCustomField.Where(x => x.JobId == jobId).ToListAsync();

        if (questions.Count == 0)
            throw new KeyNotFoundException($"{nameof(Reorder)}: job {jobId} has no questions.");

        var given = model.OrderedJobCustomFieldIds.Distinct().ToList();
        if (given.Count != questions.Count || questions.Any(x => !given.Contains(x.Id)))
        {
            throw new ArgumentException(
                $"{nameof(Reorder)}: expected every question of job {jobId} " +
                $"({questions.Count} questions), got {given.Count}.");
        }

        // Two passes with a negative offset in between: (JobId, DisplayOrder) is uniquely
        // indexed, so assigning final values directly would transiently collide with a question
        // that still holds the target ordinal — PipelineService.ReorderStages's exact technique.
        for (var i = 0; i < questions.Count; i++)
            questions[i].DisplayOrder = -(i + 1);

        await TenantContext.SaveChangesAsync();

        for (var i = 0; i < given.Count; i++)
            questions.Single(x => x.Id == given[i]).DisplayOrder = i;

        await TenantContext.SaveChangesAsync();
    }

    private async Task<JobQuestionModel> ProjectOne(Guid id)
        => await Project(TenantContext.JobCustomField.AsNoTracking().Where(x => x.Id == id)).SingleAsync();

    internal static IQueryable<JobQuestionModel> Project(IQueryable<TenantDataContext.Entity.JobCustomField> questions) =>
        questions.Select(x => new JobQuestionModel
        {
            Id = x.Id,
            CustomFieldId = x.CustomFieldId,
            Name = x.CustomField!.Name,
            Type = x.CustomField!.Type,
            DisplayOrder = x.DisplayOrder,
            IsRequired = x.IsRequiredOverride ?? x.CustomField!.IsRequired,
            GhostText = x.CustomField!.GhostText,
        });
}
