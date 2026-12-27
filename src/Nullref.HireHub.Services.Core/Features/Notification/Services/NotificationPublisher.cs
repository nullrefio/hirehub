using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Notification.Services;

public interface INotificationPublisher
{
    /// <summary>Writes one inbox row (which is also the push-outbox row) per recipient party and nothing else: no network, no push, no email, so it is safe
    /// in every host. A recipient whose preference for <paramref name="type"/> has push switched off gets the row with its push status already Skipped.
    /// Never throws: a failure is logged, the rows of that call are dropped and the caller's operation carries on. Not exposed as a command.</summary>
    Task Publish(IReadOnlyCollection<Guid> partyIds, NotificationTypeConstants type, NotificationPayload payload);
}

/// <summary>
/// The only writer of <c>Notification</c> rows (MOBILE-APP-PLAN.md section 7.2). It uses the ambient tenant context, so it must be called after the
/// originating operation has saved: a failure here must not leave half-written rows tracked on the caller's context, which is why the rows are detached
/// again when the save fails. Titles and bodies are cut to the column sizes; callers are responsible for keeping personal data out of them.
/// </summary>
[ScopedLifetime]
public class NotificationPublisher(IServiceConfiguration serviceConfiguration, AdminDataContextType adminContext)
    : ServiceBase(serviceConfiguration), INotificationPublisher
{
    public async Task Publish(IReadOnlyCollection<Guid> partyIds, NotificationTypeConstants type, NotificationPayload payload)
    {
        List<TenantEntity.Notification> rows = [];
        try
        {
            var recipients = partyIds.Where(x => x != Guid.Empty).Distinct().ToList();
            if (recipients.Count == 0)
                return;

            var pushOff = (await TenantContext.NotificationPreference.AsNoTracking()
                    .Where(x => x.Type == type && !x.PushEnabled && recipients.Contains(x.PartyId))
                    .Select(x => x.PartyId)
                    .ToListAsync())
                .ToHashSet();

            var data = new Dictionary<string, string?>(payload.Data ?? new Dictionary<string, string?>())
            {
                ["type"] = JsonNamingPolicy.CamelCase.ConvertName(type.ToString()),
                ["route"] = payload.Route,
            };
            var slug = await FindTenantSlug();
            if (slug != null)
                data["tenantSlug"] = slug;

            var now = DateTime.UtcNow;
            foreach (var partyId in recipients)
            {
                rows.Add(new TenantEntity.Notification
                {
                    PartyId = partyId,
                    Type = type,
                    Title = Cut(payload.Title, TenantEntity.Notification.MaxLengthValues.Title),
                    Body = Cut(payload.Body, TenantEntity.Notification.MaxLengthValues.Body),
                    DataJson = new Dictionary<string, string?>(data),
                    CreatedAt = now,
                    PushStatus = pushOff.Contains(partyId) ? NotificationPushStatusConstants.Skipped : NotificationPushStatusConstants.Pending,
                });
            }

            TenantContext.Notification.AddRange(rows);
            await TenantContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Publishing {Type} notifications failed; the originating operation is unaffected.", type);
            foreach (var row in rows)
            {
                if (TenantContext.Entry(row).State != EntityState.Detached)
                    TenantContext.Entry(row).State = EntityState.Detached;
            }
        }
    }

    private async Task<string?> FindTenantSlug()
    {
        try
        {
            var tenantId = UserContextService.TenantId;
            if (tenantId == Guid.Empty)
                return null;

            return await adminContext.Tenant.AsNoTracking().Where(x => x.Id == tenantId).Select(x => x.Slug).FirstOrDefaultAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The tenant slug for a notification could not be read; it is left out.");
            return null;
        }
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
