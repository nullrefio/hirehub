using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Scorecard.Services;

public interface IInterviewKitService
{
    [QueryMethod]
    Task<InterviewKitModel> Get(Guid panelId);

    /// <summary>Rejects if the panel's job has no Scorecard yet, or the panel already has a kit
    /// (TIER0-CHUNK11-SPEC.md §0 Decision 3 — 1:1, schema-enforced too via a unique index).</summary>
    [CommandMethod]
    Task<InterviewKitModel> Create(Guid panelId, SaveInterviewKitModel model);

    /// <summary>Replaces focus attributes and custom questions wholesale, same "replace the
    /// small collection" style InterviewSchedulingService.Update already established.</summary>
    [CommandMethod]
    Task<InterviewKitModel> Update(Guid panelId, SaveInterviewKitModel model);

    /// <summary>TIER0-CHUNK11-SPEC.md §0 Decision 5's coverage-count read: for every attribute on
    /// the ticket's job's Scorecard, counts distinct InterviewKits (excluding
    /// <paramref name="excludeInterviewKitId"/>, so a kit doesn't count itself) across every
    /// InterviewPanel on this ticket whose FocusAttributes include it. Informational only, never
    /// a hard validation gate.</summary>
    [QueryMethod]
    Task<ListItemsModel<ScorecardAttributeCoverageModel>> GetAttributeCoverage(Guid ticketId, GetAttributeCoverageInterviewKitModel model);

    /// <summary>Resolves an InterviewPanel id to its TicketId, or null if the panel doesn't
    /// exist. RestApi's InterviewKitController uses this to manually apply the same job-scoped
    /// ViewCandidates read gate TicketController.GetHistory uses via [HasJobPermission] — that
    /// attribute's route-param resolution has no "Panel" JobResourceKind, so the controller
    /// resolves panelId -> ticketId here first, then calls
    /// IJobAuthorizationService.HasResourcePermission itself (TIER0-CHUNK11-SPEC.md §7).</summary>
    [QueryMethod]
    Task<Guid?> GetTicketIdForPanel(Guid panelId);
}

/// <summary>
/// CRUD for InterviewKit/InterviewKitFocusAttribute/CustomQuestion (TIER0-CHUNK11-SPEC.md §0
/// Decisions 3/4/5, §5/§6) — ManageJobs-gated at the controller. Caps (6 focus attributes per
/// kit) are enforced here (and by the model's own Validate() for the count itself); membership
/// (every focus attribute / question attribute link actually belongs to the panel's job's
/// Scorecard) is enforced here since it needs TenantContext access.
/// </summary>
[ScopedLifetime]
public class InterviewKitService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IInterviewKitService
{
    public async Task<InterviewKitModel> Get(Guid panelId)
    {
        var entity = await LoadByPanelId(panelId).ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<InterviewKitModel> Create(Guid panelId, SaveInterviewKitModel model)
    {
        model.Validate();

        var panel = await TenantContext.InterviewPanel.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == panelId)
            .ThrowIfNotFoundAsync(nameof(Create));

        var alreadyHasKit = await TenantContext.InterviewKit.AsNoTracking().AnyAsync(x => x.InterviewPanelId == panelId);
        if (alreadyHasKit)
            throw new InvalidOperationException($"{nameof(Create)}: InterviewPanel {panelId} already has an InterviewKit.");

        var scorecard = await LoadScorecardForPanel(panel.TicketId);
        if (scorecard == null)
            throw new InvalidOperationException($"{nameof(Create)}: InterviewPanel {panelId}'s job has no Scorecard yet.");

        var validAttributeIds = scorecard.Categories.SelectMany(x => x.Attributes).Select(x => x.Id).ToHashSet();
        ValidateAttributeMembership(model, validAttributeIds, nameof(Create));

        var entity = new TenantEntity.InterviewKit
        {
            InterviewPanelId = panelId,
            Name = model.Name,
        };

        foreach (var attributeId in model.FocusAttributeIds)
            entity.FocusAttributes.Add(new TenantEntity.InterviewKitFocusAttribute { ScorecardAttributeId = attributeId });

        foreach (var question in model.CustomQuestions)
            entity.CustomQuestions.Add(new TenantEntity.CustomQuestion { Text = question.Text, ScorecardAttributeId = question.ScorecardAttributeId });

        TenantContext.InterviewKit.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<InterviewKitModel> Update(Guid panelId, SaveInterviewKitModel model)
    {
        model.Validate();

        var entity = await TenantContext.InterviewKit
            .Include(x => x.FocusAttributes)
            .Include(x => x.CustomQuestions)
            .FirstOrDefaultAsync(x => x.InterviewPanelId == panelId)
            .ThrowIfNotFoundAsync(nameof(Update));

        var panel = await TenantContext.InterviewPanel.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == panelId)
            .ThrowIfNotFoundAsync(nameof(Update));

        var scorecard = await LoadScorecardForPanel(panel.TicketId);
        if (scorecard == null)
            throw new InvalidOperationException($"{nameof(Update)}: InterviewPanel {panelId}'s job has no Scorecard.");

        var validAttributeIds = scorecard.Categories.SelectMany(x => x.Attributes).Select(x => x.Id).ToHashSet();
        ValidateAttributeMembership(model, validAttributeIds, nameof(Update));

        entity.Name = model.Name;

        foreach (var focusAttribute in entity.FocusAttributes.ToList())
            TenantContext.InterviewKitFocusAttribute.Remove(focusAttribute);
        entity.FocusAttributes.Clear();

        foreach (var attributeId in model.FocusAttributeIds)
            entity.FocusAttributes.Add(new TenantEntity.InterviewKitFocusAttribute { ScorecardAttributeId = attributeId });

        foreach (var question in entity.CustomQuestions.ToList())
            TenantContext.CustomQuestion.Remove(question);
        entity.CustomQuestions.Clear();

        foreach (var question in model.CustomQuestions)
            entity.CustomQuestions.Add(new TenantEntity.CustomQuestion { Text = question.Text, ScorecardAttributeId = question.ScorecardAttributeId });

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<ListItemsModel<ScorecardAttributeCoverageModel>> GetAttributeCoverage(Guid ticketId, GetAttributeCoverageInterviewKitModel model)
    {
        var excludeInterviewKitId = model.ExcludeInterviewKitId;

        var jobId = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => (Guid?)x.JobId)
            .FirstOrDefaultAsync();

        if (jobId == null)
            return new ListItemsModel<ScorecardAttributeCoverageModel> { Items = [] };

        var scorecard = await TenantContext.Scorecard.AsNoTracking()
            .Include(x => x.Categories).ThenInclude(x => x.Attributes)
            .FirstOrDefaultAsync(x => x.JobId == jobId);

        if (scorecard == null)
            return new ListItemsModel<ScorecardAttributeCoverageModel> { Items = [] };

        var panelIds = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => x.TicketId == ticketId)
            .Select(x => x.Id)
            .ToListAsync();

        var kits = await TenantContext.InterviewKit.AsNoTracking()
            .Include(x => x.FocusAttributes)
            .Where(x => panelIds.Contains(x.InterviewPanelId) && (excludeInterviewKitId == null || x.Id != excludeInterviewKitId))
            .ToListAsync();

        return new ListItemsModel<ScorecardAttributeCoverageModel>
        {
            Items = scorecard.Categories
            .SelectMany(x => x.Attributes)
            .Select(attribute => new ScorecardAttributeCoverageModel
            {
                ScorecardAttributeId = attribute.Id,
                Name = attribute.Name,
                CoverageCount = kits.Count(kit => kit.FocusAttributes.Any(fa => fa.ScorecardAttributeId == attribute.Id)),
            })
            .ToList()
        };
    }

    private static void ValidateAttributeMembership(SaveInterviewKitModel model, HashSet<Guid> validAttributeIds, string callerName)
    {
        foreach (var attributeId in model.FocusAttributeIds)
        {
            if (!validAttributeIds.Contains(attributeId))
                throw new ArgumentException($"{callerName}: ScorecardAttribute {attributeId} does not belong to this job's Scorecard and cannot be a focus attribute.");
        }

        foreach (var question in model.CustomQuestions)
        {
            if (question.ScorecardAttributeId.HasValue && !validAttributeIds.Contains(question.ScorecardAttributeId.Value))
                throw new ArgumentException($"{callerName}: ScorecardAttribute {question.ScorecardAttributeId} does not belong to this job's Scorecard and cannot be linked to a custom question.");
        }
    }

    private async Task<TenantEntity.Scorecard?> LoadScorecardForPanel(Guid ticketId)
    {
        var jobId = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => (Guid?)x.JobId)
            .FirstOrDefaultAsync();

        if (jobId == null)
            return null;

        return await TenantContext.Scorecard.AsNoTracking()
            .Include(x => x.Categories).ThenInclude(x => x.Attributes)
            .FirstOrDefaultAsync(x => x.JobId == jobId);
    }

    public async Task<Guid?> GetTicketIdForPanel(Guid panelId)
        => await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => x.Id == panelId)
            .Select(x => (Guid?)x.TicketId)
            .FirstOrDefaultAsync();

    private async Task<TenantEntity.InterviewKit?> LoadByPanelId(Guid panelId)
        => await TenantContext.InterviewKit
            .Include(x => x.FocusAttributes)
            .Include(x => x.CustomQuestions)
            .FirstOrDefaultAsync(x => x.InterviewPanelId == panelId);
}
