using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Notification.Services;

public interface INotificationService
{
    /// <summary>The caller's notifications, newest first, <see cref="NotificationService.PageSize"/> per page (<paramref name="page"/> is 1-based).</summary>
    [QueryMethod]
    Task<NotificationInboxModel> GetInbox(int page);

    /// <summary>Marks one of the caller's notifications read (idempotent). Someone else's id is a 404.</summary>
    [CommandMethod]
    Task MarkRead(Guid id);

    /// <summary>Marks every unread notification of the caller read.</summary>
    [CommandMethod]
    Task MarkAllRead();

    /// <summary>The caller's choice for every type of their side (recruiter or candidate), defaults filled in.</summary>
    [QueryMethod]
    Task<ListItemsModel<NotificationPreferenceModel>> GetPreferences();

    /// <summary>Upserts the choices for the given types (all of them must belong to the caller's side) and returns the full list.</summary>
    [CommandMethod]
    Task<ListItemsModel<NotificationPreferenceModel>> UpdatePreferences(UpdateNotificationPreferencesModel model);
}

/// <summary>
/// The inbox and preferences of the signed-in recruiter or candidate (MOBILE-APP-PLAN.md sections 7.1, 7.2, 7.5). The caller is resolved exactly like
/// the device registration: the candidate context when the candidate middleware filled it, otherwise the federated staff user. Reads never create a
/// party; preferences do (a first PUT is the first thing that needs one).
/// </summary>
[ScopedLifetime]
public class NotificationService(IServiceConfiguration serviceConfiguration, ICandidateContextService candidateContext)
    : ServiceBase(serviceConfiguration), INotificationService
{
    public const int PageSize = 25;

    public async Task<NotificationInboxModel> GetInbox(int page)
    {
        page = Math.Max(1, page);
        var partyId = await MobileSessionEngine.FindCallerPartyId(TenantContext, UserContextService, candidateContext);
        if (partyId == null)
            return new NotificationInboxModel { Items = [], Page = page, PageSize = PageSize, HasMore = false, UnreadCount = 0 };

        var mine = TenantContext.Notification.AsNoTracking().Where(x => x.PartyId == partyId);
        var unread = await mine.CountAsync(x => x.ReadAt == null);
        var rows = await mine
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize + 1)
            .ToListAsync();

        return new NotificationInboxModel
        {
            Items = rows.Take(PageSize).Select(ToModel).ToList(),
            Page = page,
            PageSize = PageSize,
            HasMore = rows.Count > PageSize,
            UnreadCount = unread,
        };
    }

    public async Task MarkRead(Guid id)
    {
        var partyId = await MobileSessionEngine.FindCallerPartyId(TenantContext, UserContextService, candidateContext);
        var entity = partyId == null
            ? null
            : await TenantContext.Notification.FirstOrDefaultAsync(x => x.Id == id && x.PartyId == partyId);
        entity.ThrowIfNotFound(nameof(MarkRead));

        if (entity!.ReadAt != null)
            return;

        entity.ReadAt = DateTime.UtcNow;
        await TenantContext.SaveChangesAsync();
    }

    public async Task MarkAllRead()
    {
        var partyId = await MobileSessionEngine.FindCallerPartyId(TenantContext, UserContextService, candidateContext);
        if (partyId == null)
            return;

        var unread = await TenantContext.Notification.Where(x => x.PartyId == partyId && x.ReadAt == null).ToListAsync();
        if (unread.Count == 0)
            return;

        var now = DateTime.UtcNow;
        foreach (var row in unread)
            row.ReadAt = now;
        await TenantContext.SaveChangesAsync();
    }

    public async Task<ListItemsModel<NotificationPreferenceModel>> GetPreferences()
    {
        var partyId = await MobileSessionEngine.FindCallerPartyId(TenantContext, UserContextService, candidateContext);
        var saved = partyId == null
            ? []
            : await TenantContext.NotificationPreference.AsNoTracking().Where(x => x.PartyId == partyId).ToListAsync();
        return Merge(saved);
    }

    public async Task<ListItemsModel<NotificationPreferenceModel>> UpdatePreferences(UpdateNotificationPreferencesModel model)
    {
        model.Validate();

        var sideTypes = NotificationTypes.For(candidateContext.HasCandidate);
        foreach (var item in model.Preferences)
        {
            if (!sideTypes.Contains(item.Type))
                throw new RequestValidationException(nameof(item.Type), $"{item.Type} is not a notification type of this account.");
            if ((item.QuietHoursStart == null) != (item.QuietHoursEnd == null))
                throw new RequestValidationException(nameof(item.QuietHoursStart), "Quiet hours need both a start and an end, or neither.");
        }

        var partyId = await MobileSessionEngine.GetOrCreateCallerPartyId(TenantContext, UserContextService, candidateContext);
        var saved = await TenantContext.NotificationPreference.Where(x => x.PartyId == partyId).ToListAsync();

        // The last entry of a type wins.
        foreach (var item in model.Preferences.GroupBy(x => x.Type).Select(x => x.Last()))
        {
            var entity = saved.FirstOrDefault(x => x.Type == item.Type);
            if (entity == null)
            {
                entity = new TenantEntity.NotificationPreference { PartyId = partyId, Type = item.Type };
                TenantContext.NotificationPreference.Add(entity);
                saved.Add(entity);
            }

            entity.PushEnabled = item.PushEnabled;
            entity.EmailEnabled = item.EmailEnabled;
            entity.QuietHoursStart = item.QuietHoursStart;
            entity.QuietHoursEnd = item.QuietHoursEnd;
        }

        await TenantContext.SaveChangesAsync();
        return Merge(saved);
    }

    private ListItemsModel<NotificationPreferenceModel> Merge(List<TenantEntity.NotificationPreference> saved)
        => new()
        {
            Items = NotificationTypes.For(candidateContext.HasCandidate)
                .Select(type =>
                {
                    var row = saved.FirstOrDefault(x => x.Type == type);
                    return new NotificationPreferenceModel
                    {
                        Type = type,
                        PushEnabled = row?.PushEnabled ?? true,
                        EmailEnabled = row?.EmailEnabled ?? true,
                        QuietHoursStart = row?.QuietHoursStart,
                        QuietHoursEnd = row?.QuietHoursEnd,
                    };
                })
                .ToList(),
        };

    private static NotificationModel ToModel(TenantEntity.Notification entity) => new()
    {
        Id = entity.Id,
        Type = entity.Type,
        Title = entity.Title,
        Body = entity.Body,
        Data = new Dictionary<string, string?>(entity.DataJson),
        CreatedAt = entity.CreatedAt,
        ReadAt = entity.ReadAt,
    };
}
