using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Scorecard.Services;

public interface IScorecardService
{
    [QueryMethod]
    Task<ScorecardModel> Get(Guid jobId);

    /// <summary>Rejects if <paramref name="jobId"/> already has a Scorecard
    /// (TIER0-CHUNK11-SPEC.md §0 Decision 1) — at most one per Job, schema-enforced too via a
    /// unique index, this is the friendly service-level rejection.</summary>
    [CommandMethod]
    Task<ScorecardModel> Create(Guid jobId, SaveScorecardModel model);

    [CommandMethod]
    Task<ScorecardModel> Update(Guid jobId, SaveScorecardModel model);

    /// <summary>Rejects a 5th category (TIER0-CHUNK11-SPEC.md §0 Decision 4).</summary>
    [CommandMethod]
    Task<ScorecardCategoryModel> AddCategory(Guid scorecardId, SaveScorecardCategoryModel model);

    [CommandMethod]
    Task<ScorecardCategoryModel> UpdateCategory(Guid categoryId, SaveScorecardCategoryModel model);

    /// <summary>Rejects if any attribute under this category is referenced by any
    /// ScorecardSubmissionRating (Restrict-aware, TIER0-CHUNK11-SPEC.md §4).</summary>
    [CommandMethod]
    Task DeleteCategory(Guid categoryId);

    /// <summary>Rejects a 7th attribute in one category (TIER0-CHUNK11-SPEC.md §0 Decision 4).</summary>
    [CommandMethod]
    Task<ScorecardAttributeModel> AddAttribute(Guid categoryId, SaveScorecardAttributeModel model);

    [CommandMethod]
    Task<ScorecardAttributeModel> UpdateAttribute(Guid attributeId, SaveScorecardAttributeModel model);

    /// <summary>Rejects if referenced by any ScorecardSubmissionRating — a real, Restrict-backed
    /// check (TIER0-CHUNK11-SPEC.md §4), same shape OutcomeReasonService.Delete already
    /// established for its own Restrict FK.</summary>
    [CommandMethod]
    Task DeleteAttribute(Guid attributeId);
}

/// <summary>
/// Catalog CRUD for Scorecard/ScorecardCategory/ScorecardAttribute (TIER0-CHUNK11-SPEC.md §0
/// Decisions 1/4, §5/§6) — ManageJobs-gated at the controller (Decision 9: building the catalog
/// itself is job configuration, the same class of action ManageJobs already gates). Caps (4
/// categories per Scorecard, 6 attributes per category) are enforced here, not by the schema.
/// </summary>
[ScopedLifetime]
public class ScorecardService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IScorecardService
{
    public const int MaxCategories = 4;
    public const int MaxAttributesPerCategory = 6;

    public async Task<ScorecardModel> Get(Guid jobId)
    {
        var entity = await LoadByJobId(jobId).ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<ScorecardModel> Create(Guid jobId, SaveScorecardModel model)
    {
        model.Validate();

        var existing = await TenantContext.Scorecard.AsNoTracking().AnyAsync(x => x.JobId == jobId);
        if (existing)
            throw new InvalidOperationException($"{nameof(Create)}: Job {jobId} already has a Scorecard.");

        var entity = new TenantEntity.Scorecard
        {
            JobId = jobId,
            Name = model.Name,
        };

        TenantContext.Scorecard.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<ScorecardModel> Update(Guid jobId, SaveScorecardModel model)
    {
        model.Validate();

        var entity = await LoadByJobId(jobId).ThrowIfNotFoundAsync(nameof(Update));

        entity.Name = model.Name;
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<ScorecardCategoryModel> AddCategory(Guid scorecardId, SaveScorecardCategoryModel model)
    {
        model.Validate();

        await TenantContext.Scorecard
            .FirstOrDefaultAsync(x => x.Id == scorecardId)
            .ThrowIfNotFoundAsync(nameof(AddCategory));

        var categoryCount = await TenantContext.ScorecardCategory.AsNoTracking()
            .CountAsync(x => x.ScorecardId == scorecardId);
        if (categoryCount >= MaxCategories)
            throw new InvalidOperationException($"{nameof(AddCategory)}: Scorecard {scorecardId} already has the maximum of {MaxCategories} categories.");

        var entity = new TenantEntity.ScorecardCategory
        {
            ScorecardId = scorecardId,
            Name = model.Name,
            DisplayOrder = model.DisplayOrder,
        };

        TenantContext.ScorecardCategory.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<ScorecardCategoryModel> UpdateCategory(Guid categoryId, SaveScorecardCategoryModel model)
    {
        model.Validate();

        var entity = await TenantContext.ScorecardCategory
            .FirstOrDefaultAsync(x => x.Id == categoryId)
            .ThrowIfNotFoundAsync(nameof(UpdateCategory));

        entity.Name = model.Name;
        entity.DisplayOrder = model.DisplayOrder;
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task DeleteCategory(Guid categoryId)
    {
        var entity = await TenantContext.ScorecardCategory
            .Include(x => x.Attributes)
            .FirstOrDefaultAsync(x => x.Id == categoryId)
            .ThrowIfNotFoundAsync(nameof(DeleteCategory));

        var attributeIds = entity.Attributes.Select(x => x.Id).ToList();
        var isReferenced = attributeIds.Count > 0 && await TenantContext.ScorecardSubmissionRating.AsNoTracking()
            .AnyAsync(x => attributeIds.Contains(x.ScorecardAttributeId));

        if (isReferenced)
            throw new InvalidOperationException(
                $"{nameof(DeleteCategory)}: ScorecardCategory {categoryId} has an attribute referenced by real submission ratings and cannot be deleted.");

        foreach (var attribute in entity.Attributes.ToList())
            TenantContext.ScorecardAttribute.Remove(attribute);

        TenantContext.ScorecardCategory.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    public async Task<ScorecardAttributeModel> AddAttribute(Guid categoryId, SaveScorecardAttributeModel model)
    {
        model.Validate();

        await TenantContext.ScorecardCategory
            .FirstOrDefaultAsync(x => x.Id == categoryId)
            .ThrowIfNotFoundAsync(nameof(AddAttribute));

        var attributeCount = await TenantContext.ScorecardAttribute.AsNoTracking()
            .CountAsync(x => x.ScorecardCategoryId == categoryId);
        if (attributeCount >= MaxAttributesPerCategory)
            throw new InvalidOperationException($"{nameof(AddAttribute)}: ScorecardCategory {categoryId} already has the maximum of {MaxAttributesPerCategory} attributes.");

        var entity = new TenantEntity.ScorecardAttribute
        {
            ScorecardCategoryId = categoryId,
            Name = model.Name,
            DisplayOrder = model.DisplayOrder,
        };

        TenantContext.ScorecardAttribute.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<ScorecardAttributeModel> UpdateAttribute(Guid attributeId, SaveScorecardAttributeModel model)
    {
        model.Validate();

        var entity = await TenantContext.ScorecardAttribute
            .FirstOrDefaultAsync(x => x.Id == attributeId)
            .ThrowIfNotFoundAsync(nameof(UpdateAttribute));

        entity.Name = model.Name;
        entity.DisplayOrder = model.DisplayOrder;
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task DeleteAttribute(Guid attributeId)
    {
        var entity = await TenantContext.ScorecardAttribute
            .FirstOrDefaultAsync(x => x.Id == attributeId)
            .ThrowIfNotFoundAsync(nameof(DeleteAttribute));

        var isReferenced = await TenantContext.ScorecardSubmissionRating.AsNoTracking()
            .AnyAsync(x => x.ScorecardAttributeId == attributeId);

        if (isReferenced)
            throw new InvalidOperationException(
                $"{nameof(DeleteAttribute)}: ScorecardAttribute {attributeId} is referenced by real submission ratings and cannot be deleted.");

        TenantContext.ScorecardAttribute.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    private async Task<TenantEntity.Scorecard?> LoadByJobId(Guid jobId)
        => await TenantContext.Scorecard
            .Include(x => x.Categories).ThenInclude(x => x.Attributes)
            .FirstOrDefaultAsync(x => x.JobId == jobId);
}
