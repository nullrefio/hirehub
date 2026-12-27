using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Chat.Models;
using Nullref.HireHub.Services.Core.Features.Chat.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Chat.Services;

public interface IChatChannelService
{
    [QueryMethod]
    Task<ListItemsModel<ChatChannelModel>> List();

    [QueryMethod]
    Task<ChatChannelModel> Get(Guid id);

    [CommandMethod]
    Task<ChatChannelModel> Create(SaveChatChannelModel model);

    /// <summary>A blank <c>WebhookUrl</c> keeps the saved address (but it must still be allowed for the possibly new provider).</summary>
    [CommandMethod]
    Task<ChatChannelModel> Update(Guid id, SaveChatChannelModel model);

    [CommandMethod]
    Task Delete(Guid id);

    /// <summary>Sends one test message to the channel, right now, in one attempt (the one deliberate exception to "never post on the
    /// request thread": an administrator pressed a button and is waiting for the answer; the call is capped at the sender's 10 second
    /// timeout). The outcome is also recorded as the channel's last delivery status.</summary>
    [CommandMethod]
    Task<ChatChannelTestResultModel> Test(Guid id);
}

/// <summary>
/// Slack / Teams channel configuration (Chunk 50b). The webhook address is a secret: it is checked against the provider allowlist,
/// encrypted with <see cref="ISecretProtector"/> before it is stored, and only its last six characters are ever returned.
/// </summary>
[ScopedLifetime]
public class ChatChannelService(
    IServiceConfiguration serviceConfiguration,
    ISecretProtector secretProtector,
    IChatDeliveryService deliveryService)
    : ServiceBase(serviceConfiguration), IChatChannelService
{
    public const int MaxChannels = 25;

    public async Task<ListItemsModel<ChatChannelModel>> List()
    {
        var items = await TenantContext.ChatChannel.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        return new ListItemsModel<ChatChannelModel> { Items = items.Select(x => x.ToModel()).ToList() };
    }

    public async Task<ChatChannelModel> Get(Guid id)
    {
        var entity = await TenantContext.ChatChannel.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<ChatChannelModel> Create(SaveChatChannelModel model)
    {
        model.Validate();

        if (string.IsNullOrWhiteSpace(model.WebhookUrl))
            throw new RequestValidationException(nameof(SaveChatChannelModel.WebhookUrl), "The webhook address is required.");

        if (await TenantContext.ChatChannel.CountAsync() >= MaxChannels)
            throw new RequestValidationException(nameof(SaveChatChannelModel.Name), $"At most {MaxChannels} chat channels can be set up.");

        await RequireUniqueName(model.Name.Trim(), null);

        var url = model.WebhookUrl.Trim();
        var entity = new TenantDataContext.Entity.ChatChannel
        {
            Name = model.Name.Trim(),
            Provider = model.Provider,
            WebhookUrlProtected = secretProtector.Protect(url),
            WebhookUrlHint = ChatWebhookUrlRules.Hint(url),
            Events = model.Events.Distinct().Order().ToList(),
            IncludeCandidateNames = model.IncludeCandidateNames,
            IsActive = model.IsActive,
        };

        TenantContext.ChatChannel.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<ChatChannelModel> Update(Guid id, SaveChatChannelModel model)
    {
        model.Validate();

        var entity = await TenantContext.ChatChannel
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        await RequireUniqueName(model.Name.Trim(), id);

        if (!string.IsNullOrWhiteSpace(model.WebhookUrl))
        {
            var url = model.WebhookUrl.Trim();
            entity.WebhookUrlProtected = secretProtector.Protect(url);
            entity.WebhookUrlHint = ChatWebhookUrlRules.Hint(url);
            // A new address starts with a clean status.
            entity.LastError = null;
        }
        else
        {
            // Keeping the saved address: it must also be allowed for the (possibly changed) provider.
            var saved = secretProtector.Unprotect(entity.WebhookUrlProtected);
            var error = saved == null ? "The saved webhook address could not be read; enter the address again." : ChatWebhookUrlRules.Validate(model.Provider, saved);
            if (error != null)
                throw new RequestValidationException(nameof(SaveChatChannelModel.WebhookUrl), error);
        }

        entity.Name = model.Name.Trim();
        entity.Provider = model.Provider;
        entity.Events = model.Events.Distinct().Order().ToList();
        entity.IncludeCandidateNames = model.IncludeCandidateNames;
        entity.IsActive = model.IsActive;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.ChatChannel
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        TenantContext.ChatChannel.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    public async Task<ChatChannelTestResultModel> Test(Guid id)
    {
        var entity = await TenantContext.ChatChannel
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Test));

        var message = new ChatMessage(
            "HireHub test message",
            [new ChatField("Channel", entity.Name)],
            null,
            "If you can read this, HireHub can post to this channel.");
        var payload = ChatPayloadBuilder.Build(entity.Provider, message);

        var result = await deliveryService.Post(entity, payload, singleAttempt: true, CancellationToken.None);
        await deliveryService.Record(entity, result, CancellationToken.None);

        return new ChatChannelTestResultModel { Succeeded = result.Succeeded, Error = result.Succeeded ? null : entity.LastError, Channel = entity.ToModel() };
    }

    private async Task RequireUniqueName(string name, Guid? exceptId)
    {
        var lower = name.ToLowerInvariant();
        var clash = (await TenantContext.ChatChannel.AsNoTracking().Select(x => new { x.Id, x.Name }).ToListAsync())
            .Any(x => x.Id != exceptId && x.Name.ToLowerInvariant() == lower);
        if (clash)
            throw new RequestValidationException(nameof(SaveChatChannelModel.Name), "A chat channel with this name already exists.");
    }
}
