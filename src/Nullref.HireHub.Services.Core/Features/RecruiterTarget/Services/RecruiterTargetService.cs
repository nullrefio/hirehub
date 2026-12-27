using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.RecruiterTarget.Services;

public interface IRecruiterTargetService
{
    /// <summary>Every target row, the team default first and then each recruiter by name, within a person by metric and then newest first. Rows for Spread are left out unless the caller holds ViewRates. Needs ManageUsers (at the controller).</summary>
    [QueryMethod]
    Task<ListItemsModel<RecruiterTargetModel>> List();

    /// <summary>Adds a target row. A Spread row needs ViewRates (403 <c>view_rates_required</c>); a person must exist (422 <c>user_not_found</c>); the same person, metric and date twice is 409 <c>target_exists</c>. Audited.</summary>
    [CommandMethod]
    Task<RecruiterTargetModel> Create(SaveRecruiterTargetModel model);

    /// <summary>Changes the amount and first day of a row (never its person or metric). A Spread row needs ViewRates, and a Spread row is a 404 to a caller without it. A date another row of the same person and metric already has is 409 <c>target_exists</c>. Audited.</summary>
    [CommandMethod]
    Task<RecruiterTargetModel> Update(Guid id, UpdateRecruiterTargetModel model);

    /// <summary>Removes a row (the earlier row, or the team default, applies again). Same ViewRates rule as <see cref="Update"/>. Audited.</summary>
    [CommandMethod]
    Task Delete(Guid id);
}

/// <summary>
/// Weekly recruiter targets (Chunk 62b, AGENCY-WORKFLOW-PLAN.md): "10 submittals a week", per recruiter or as the team default, effective-dated (see <see cref="RecruiterTargetRules"/>). Staff with ManageUsers keep them;
/// My Desk and the Team tab only read them (<see cref="RecruiterTargetQueries"/>). A spread target is money: it is invisible to, and cannot be changed by, a caller without ViewRates. Every change is audited. Write only here.
/// </summary>
[ScopedLifetime]
public class RecruiterTargetService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IRecruiterTargetService
{
    /// <summary>The most rows the page lists (a tenant has a handful of recruiters and four or five metrics).</summary>
    public const int MaxRows = 5000;

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<ListItemsModel<RecruiterTargetModel>> List()
    {
        var canSeeRates = await CanSeeRates();
        var query = TenantContext.RecruiterTarget.AsNoTracking();
        if (!canSeeRates)
            query = query.Where(x => x.Metric != RecruiterTargetMetricConstants.Spread);

        var rows = await query.Take(MaxRows).ToListAsync();
        return new ListItemsModel<RecruiterTargetModel> { Items = await ToModels(rows, rows) };
    }

    public async Task<RecruiterTargetModel> Create(SaveRecruiterTargetModel model)
    {
        model.Validate();
        await EnsureMayTouch(model.Metric);

        var perWeek = RecruiterTargetRules.Normalise(model.PerWeek);
        if (model.UserId is { } userId && !await TenantContext.UserAccount.AsNoTracking().AnyAsync(x => x.UserId == userId))
            throw new CodedUnprocessableException("user_not_found", "That user does not exist.");

        await EnsureNoDuplicate(model.UserId, model.Metric, model.EffectiveFrom, exceptId: null);

        var entity = new TenantEntity.RecruiterTarget { UserId = model.UserId, Metric = model.Metric, PerWeek = perWeek, EffectiveFrom = model.EffectiveFrom };
        TenantContext.RecruiterTarget.Add(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, AuditActionConstants.Create);
        return await ToModel(entity);
    }

    public async Task<RecruiterTargetModel> Update(Guid id, UpdateRecruiterTargetModel model)
    {
        model.Validate();
        var entity = await Load(id);
        await EnsureMayTouch(entity.Metric);

        var failure = RecruiterTargetModelChecks.Check(entity.Metric, model.PerWeek, model.EffectiveFrom).FirstOrDefault();
        if (failure != null)
            throw new RequestValidationException(failure.MemberNames.FirstOrDefault() ?? nameof(model.PerWeek), failure.ErrorMessage ?? "Invalid target.");

        await EnsureNoDuplicate(entity.UserId, entity.Metric, model.EffectiveFrom, exceptId: id);

        entity.PerWeek = RecruiterTargetRules.Normalise(model.PerWeek);
        entity.EffectiveFrom = model.EffectiveFrom;
        await TenantContext.SaveChangesAsync();
        await Audit(id, AuditActionConstants.Update);
        return await ToModel(entity);
    }

    public async Task Delete(Guid id)
    {
        var entity = await Load(id);
        await EnsureMayTouch(entity.Metric);

        TenantContext.RecruiterTarget.Remove(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(id, AuditActionConstants.Delete);
    }

    private Task<bool> CanSeeRates() => jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewRates);

    /// <summary>A Spread row is money: a caller without ViewRates may not add or change one (403), and an existing one is simply not theirs to see (see <see cref="Load"/>).</summary>
    private async Task EnsureMayTouch(RecruiterTargetMetricConstants metric)
    {
        if (RecruiterTargetRules.IsMoney(metric) && !await CanSeeRates())
            throw new CodedForbiddenException("view_rates_required", "A spread target needs the View Rates permission.");
    }

    private async Task<TenantEntity.RecruiterTarget> Load(Guid id)
    {
        var entity = await TenantContext.RecruiterTarget.FirstOrDefaultAsync(x => x.Id == id);
        if (entity == null || (RecruiterTargetRules.IsMoney(entity.Metric) && !await CanSeeRates()))
            throw new EntityNotFoundException(nameof(Load));
        return entity;
    }

    private async Task EnsureNoDuplicate(Guid? userId, RecruiterTargetMetricConstants metric, DateOnly effectiveFrom, Guid? exceptId)
    {
        var exists = await TenantContext.RecruiterTarget.AsNoTracking()
            .AnyAsync(x => x.UserId == userId && x.Metric == metric && x.EffectiveFrom == effectiveFrom && x.Id != exceptId);
        if (exists)
            throw new ConflictException("target_exists", "There is already a target for that person, metric and date. Edit it instead.");
    }

    private Task Audit(Guid id, AuditActionConstants action)
        => auditService.Log(AuditSubjectTypeConstants.RecruiterTarget, id, action, DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);

    /// <summary>One row with its status among the rows of the same person and metric (read fresh, so a row just saved is judged against its siblings).</summary>
    private async Task<RecruiterTargetModel> ToModel(TenantEntity.RecruiterTarget entity)
    {
        var siblings = await TenantContext.RecruiterTarget.AsNoTracking().Where(x => x.UserId == entity.UserId && x.Metric == entity.Metric).ToListAsync();
        return (await ToModels([entity], siblings))[0];
    }

    private async Task<List<RecruiterTargetModel>> ToModels(List<TenantEntity.RecruiterTarget> rows, List<TenantEntity.RecruiterTarget> siblings)
    {
        var today = DateOnly.FromDateTime(NowUtc());
        var allForStatus = siblings.Select(x => (x.Id, new TargetRow(x.UserId, x.Metric, x.PerWeek, x.EffectiveFrom)));
        var statuses = RecruiterTargetRules.Statuses(allForStatus, today);

        var userIds = rows.Where(x => x.UserId != null).Select(x => x.UserId!.Value).Distinct().ToList();
        var names = (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        string? NameOf(Guid? id) => id is { } v ? (names.TryGetValue(v, out var n) ? n : "Unknown user") : null;

        return rows
            .OrderBy(x => x.UserId != null)
            .ThenBy(x => NameOf(x.UserId), StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Metric)
            .ThenByDescending(x => x.EffectiveFrom)
            .Select(x => new RecruiterTargetModel
            {
                Id = x.Id,
                UserId = x.UserId,
                UserName = NameOf(x.UserId),
                Metric = x.Metric,
                PerWeek = x.PerWeek,
                EffectiveFrom = x.EffectiveFrom,
                Status = statuses[x.Id],
            })
            .ToList();
    }
}
