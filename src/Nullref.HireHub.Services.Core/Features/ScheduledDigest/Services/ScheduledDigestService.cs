using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.ScheduledDigest.Services;

public interface IScheduledDigestService
{
    /// <summary>The signed-in user's own digests, by day and hour. Nobody else's are ever listed.</summary>
    [QueryMethod]
    Task<ListItemsModel<ScheduledDigestModel>> ListMine();

    /// <summary>What the settings page may offer this user: the chat channels (only for a user who holds Manage Company Settings or Manage Automations, the people who see the channels), whether Spread and Queues are theirs to pick, and the limit.</summary>
    [QueryMethod]
    Task<DigestOptionsModel> GetOptions();

    /// <summary>Adds a digest for the signed-in user. 422 <c>too_many_digests</c> past the limit, 422 <c>chat_channel_not_found</c> for a channel that is missing or switched off, 403 <c>chat_digest_not_allowed</c> for chat without the permission to see the channels,
    /// 403 <c>spread_not_allowed</c> for Spread without View Rates and View Analytics, 403 <c>queues_not_allowed</c> for Queues without View Kanban Board. The current week slot counts as passed, so a digest never sends a slot from before it existed. Audited.</summary>
    [CommandMethod]
    Task<ScheduledDigestModel> Create(SaveScheduledDigestModel model);

    /// <summary>Replaces the schedule, channel and sections of one of the caller's own digests (404 for anyone else's). The same checks as <see cref="Create"/>. Audited.</summary>
    [CommandMethod]
    Task<ScheduledDigestModel> Update(Guid id, SaveScheduledDigestModel model);

    /// <summary>Removes one of the caller's own digests (404 for anyone else's). Audited.</summary>
    [CommandMethod]
    Task Delete(Guid id);

    /// <summary>Builds the digest as it would go out now and sends it, without waiting for its slot and without using up the week's slot. A digest that could not go out is reported in the result, not as an error. Audited.</summary>
    [CommandMethod]
    Task<DigestSendResultModel> SendNow(Guid id);

    /// <summary>One tenant's whole digest step, at the current time. Background-only: called from AutomationPollingBackgroundService's digest loop, never from a controller, so no [QueryMethod]/[CommandMethod]. Returns how many digests went out.</summary>
    Task<int> SendDue();

    /// <summary>The same step with the clock passed in, so the slot rules are testable.</summary>
    Task<int> SendDue(DateTime nowUtc);
}

/// <summary>
/// The weekly digest (Chunk 63d, AGENCY-WORKFLOW-PLAN.md): "every Monday at 8, send me my numbers". A staff user keeps up to <see cref="ScheduledDigestRules.MaxPerUser"/> digests, each on a day and hour in their own time zone, by e-mail to
/// themselves or into one Slack / Teams channel, holding any of: the desk numbers (this week so far and the target), the queue counts (the team's, see below) and, by e-mail only, their spread.
///
/// <b>Built as the owner.</b> The numbers are the ones My Desk and the Queues page show that person: the service switches the scope's user to the owner while it builds a digest (and puts the caller back afterwards), so job visibility, confidential jobs
/// and the rates rule are exactly the owner's, and a permission lost since the digest was made simply drops that section. <b>The queue counts are team-wide</b> (decided after 63: everyone's tickets, as the Queues page's "Everyone's" chip shows them, narrowed by the owner's
/// visibility and confidential-job rules) for an owner who holds the gate of that chip, View Kanban Board (the Queues page and its endpoints have no other); an owner without it keeps the Mine counts (the private Access.CanTeamQueues flag), and the block's heading says which
/// ("Team queue counts" or "Your queue counts"). <b>The spread</b> needs View Rates and View Analytics when it is sent and never goes to chat (a channel's members may not hold
/// View Rates). A chat digest needs the permission to see the channels (Manage Company Settings or Manage Automations) when it is saved and when it is sent. No candidate name appears anywhere in a digest.
///
/// <b>Once per week slot.</b> <see cref="SendDue(DateTime)"/> (the background loop ticks every few minutes) sends a digest whose slot has come and was not sent yet (<see cref="ScheduledDigestRules.DueSlot"/>). The slot is recorded BEFORE the send, so a
/// second run, or a second process, sends nothing; if an e-mail send then fails the slot is released for the next tick (until the catch-up window passes), while a permanent problem (the owner is inactive, the channel is gone) is recorded in
/// <c>LastError</c> and not retried. There is no distributed lock, so run one RestApi instance (as for the feedback reminders). Every send, scheduled or "send now", is audited as an export by the owner.
/// </summary>
[ScopedLifetime]
public class ScheduledDigestService(
    IServiceConfiguration serviceConfiguration,
    IDeskService deskService,
    IQueueService queueService,
    IUserAccountService userAccountService,
    IJobAuthorizationService jobAuthorizationService,
    IEmailSender emailSender,
    IChatNotifier chatNotifier,
    IAuditService auditService,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IScheduledDigestService
{
    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<ListItemsModel<ScheduledDigestModel>> ListMine()
    {
        var userId = UserContextService.UserId;
        var rows = await TenantContext.ScheduledDigest.AsNoTracking().Where(x => x.UserId == userId).ToListAsync();
        return new ListItemsModel<ScheduledDigestModel> { Items = await ToModels(rows) };
    }

    public async Task<DigestOptionsModel> GetOptions()
    {
        var access = await AccessOf(UserContextService.UserId);
        var model = new DigestOptionsModel { CanIncludeSpread = access.CanSpread, CanIncludeQueues = access.CanQueues, MaxDigests = ScheduledDigestRules.MaxPerUser };
        if (access.CanChat)
        {
            model.Channels = (await TenantContext.ChatChannel.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync())
                .Select(x => new DigestChannelChoiceModel { Id = x.Id, Name = x.Name, Provider = x.Provider })
                .ToList();
        }

        return model;
    }

    public async Task<ScheduledDigestModel> Create(SaveScheduledDigestModel model)
    {
        model.Validate();
        var userId = UserContextService.UserId;
        if (await TenantContext.ScheduledDigest.AsNoTracking().CountAsync(x => x.UserId == userId) >= ScheduledDigestRules.MaxPerUser)
            throw new CodedUnprocessableException("too_many_digests", $"You can keep up to {ScheduledDigestRules.MaxPerUser} digests.");

        await EnsureAllowed(userId, model);

        var entity = new TenantEntity.ScheduledDigest { UserId = userId };
        Apply(entity, model);
        TenantContext.ScheduledDigest.Add(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, AuditActionConstants.Create);
        return (await ToModels([entity]))[0];
    }

    public async Task<ScheduledDigestModel> Update(Guid id, SaveScheduledDigestModel model)
    {
        model.Validate();
        var userId = UserContextService.UserId;
        var entity = await LoadOwn(id, userId);
        await EnsureAllowed(userId, model);

        Apply(entity, model);
        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, AuditActionConstants.Update);
        return (await ToModels([entity]))[0];
    }

    public async Task Delete(Guid id)
    {
        var entity = await LoadOwn(id, UserContextService.UserId);
        TenantContext.ScheduledDigest.Remove(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(id, AuditActionConstants.Delete);
    }

    public async Task<DigestSendResultModel> SendNow(Guid id)
    {
        var userId = UserContextService.UserId;
        var entity = await LoadOwn(id, userId);
        var outcome = await Deliver(entity, NowUtc());
        if (outcome.Sent)
        {
            entity.LastSentAt = NowUtc();
            await TenantContext.SaveChangesAsync();
            await Audit(entity.Id, AuditActionConstants.Export);
        }

        return new DigestSendResultModel { Sent = outcome.Sent, Error = outcome.Error, Digest = (await ToModels([entity]))[0] };
    }

    public Task<int> SendDue() => SendDue(NowUtc());

    public async Task<int> SendDue(DateTime nowUtc)
    {
        var digests = await TenantContext.ScheduledDigest.Where(x => x.IsActive).ToListAsync();
        if (digests.Count == 0)
            return 0;

        var caller = UserContextService.UserId;
        var sent = 0;
        try
        {
            foreach (var digest in digests.OrderBy(x => x.UserId).ThenBy(x => x.Id))
            {
                var zone = DeskRules.ResolveZone(digest.TimeZone);
                if (ScheduledDigestRules.DueSlot(digest.DayOfWeek, digest.Hour, zone, nowUtc, digest.LastSlotStartUtc) is not { } slot)
                    continue;

                try
                {
                    if (await SendSlot(digest, slot, nowUtc))
                        sent++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Weekly digest {DigestId} could not be sent.", digest.Id);
                    TenantContext.ChangeTracker.Clear();
                }
            }
        }
        finally
        {
            UserContextService.UserId = caller;
        }

        return sent;
    }

    /// <summary>Claims the slot, builds and delivers as the owner, and records the outcome. True when the digest went out.</summary>
    private async Task<bool> SendSlot(TenantEntity.ScheduledDigest digest, DateTime slot, DateTime nowUtc)
    {
        var previous = digest.LastSlotStartUtc;
        digest.LastSlotStartUtc = slot;
        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            TenantContext.Entry(digest).State = EntityState.Detached;
            _logger.LogInformation(ex, "Weekly digest {DigestId} was claimed by another run; skipping.", digest.Id);
            return false;
        }

        UserContextService.UserId = digest.UserId;
        var outcome = await Deliver(digest, nowUtc);
        if (outcome.Sent)
        {
            digest.LastSentAt = nowUtc;
            digest.LastError = null;
        }
        else
        {
            digest.LastError = Cut(outcome.Error ?? "The digest could not be sent.");
            if (outcome.Retryable)
                digest.LastSlotStartUtc = previous;
        }

        await TenantContext.SaveChangesAsync();
        if (outcome.Sent)
            await Audit(digest.Id, AuditActionConstants.Export);
        return outcome.Sent;
    }

    private sealed record Outcome(bool Sent, string? Error, bool Retryable);

    /// <summary>Builds the digest for its owner (the scope's user is already the owner) and sends it.</summary>
    private async Task<Outcome> Deliver(TenantEntity.ScheduledDigest digest, DateTime nowUtc)
    {
        var owner = await TenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == digest.UserId);
        if (owner is not { IsActive: true })
            return new Outcome(false, "The owner of this digest is no longer an active user.", false);

        var access = await AccessOf(digest.UserId);
        if (digest.Channel == DigestChannelConstants.Email && string.IsNullOrWhiteSpace(owner.Email))
            return new Outcome(false, "The owner has no e-mail address.", false);
        if (digest.Channel == DigestChannelConstants.Chat && !access.CanChat)
            return new Outcome(false, "The owner no longer has permission to post digests to chat.", false);

        var content = await Build(digest, access, nowUtc);
        if (content.Blocks.Count == 0)
            return new Outcome(false, "Nothing to send: the owner's permissions no longer cover the sections picked.", false);

        var baseUrl = (configuration["AppBaseUrl"] is { Length: > 0 } app ? app : configuration["PublicSiteBaseUrl"])?.Trim().TrimEnd('/');
        var link = baseUrl is { Length: > 0 } ? $"{baseUrl}/desk" : null;

        if (digest.Channel == DigestChannelConstants.Email)
        {
            try
            {
                await emailSender.Send(owner.Email, ScheduledDigestRules.Subject(content.WeekStartsOn), ScheduledDigestRules.EmailBody(owner.FirstName, content, link));
                return new Outcome(true, null, false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Weekly digest e-mail for digest {DigestId} failed.", digest.Id);
                return new Outcome(false, "The e-mail could not be sent.", true);
            }
        }

        var failure = await chatNotifier.PostMessage(digest.ChatChannelId ?? Guid.Empty, ScheduledDigestRules.ChatMessageFor(owner.FullName, content, link));
        return failure == null ? new Outcome(true, null, false) : new Outcome(false, failure, false);
    }

    /// <summary>The sections the owner picked and still may have, built as them (the scope's user).</summary>
    private async Task<DigestContent> Build(TenantEntity.ScheduledDigest digest, Access access, DateTime nowUtc)
    {
        var desk = await deskService.GetMineAt(nowUtc, digest.TimeZone);
        var blocks = new List<DigestBlock>();
        if (digest.Sections.Contains(DigestSectionConstants.Desk))
            blocks.Add(ScheduledDigestRules.DeskBlock(desk));

        if (digest.Sections.Contains(DigestSectionConstants.Queues) && access.CanQueues)
            blocks.Add(ScheduledDigestRules.QueuesBlock(await queueService.GetCounts(mine: !access.CanTeamQueues)));

        if (digest.Sections.Contains(DigestSectionConstants.Spread) && digest.Channel == DigestChannelConstants.Email && access.CanSpread && desk.Spread != null)
            blocks.Add(ScheduledDigestRules.SpreadBlock(desk.Spread));

        if (digest.Sections.Contains(DigestSectionConstants.BookedGp) && digest.Channel == DigestChannelConstants.Email && access.CanSpread && desk.BookedGp != null)
            blocks.Add(ScheduledDigestRules.BookedGpBlock(desk.BookedGp));

        return new DigestContent(desk.WeekStartsOn, blocks);
    }

    /// <param name="CanTeamQueues">Everyone's queue counts instead of Mine: the permission the Queues page's "Everyone's" chip uses (View Kanban Board, global or on some job), the same one that lets the owner have the section at all.</param>
    private sealed record Access(bool CanSpread, bool CanQueues, bool CanChat, bool CanTeamQueues);

    private async Task<Access> AccessOf(Guid userId)
    {
        var permissions = await userAccountService.GetEffectivePermissions(userId);
        var canQueues = permissions.Contains(PermissionConstants.ViewKanbanBoard)
            || (await jobAuthorizationService.GetAccessibleJobIds(userId, PermissionConstants.ViewKanbanBoard)).Count > 0;
        return new Access(
            permissions.Contains(PermissionConstants.ViewRates) && permissions.Contains(PermissionConstants.ViewAnalytics),
            canQueues,
            permissions.Contains(PermissionConstants.ManageCompanySettings) || permissions.Contains(PermissionConstants.ManageAutomations),
            canQueues);
    }

    private async Task EnsureAllowed(Guid userId, SaveScheduledDigestModel model)
    {
        var access = await AccessOf(userId);
        if (model.Sections.Contains(DigestSectionConstants.Spread) && !access.CanSpread)
            throw new CodedForbiddenException("spread_not_allowed", "The spread needs the View Rates and View Analytics permissions.");
        if (model.Sections.Contains(DigestSectionConstants.BookedGp) && !access.CanSpread)
            throw new CodedForbiddenException("booked_gp_not_allowed", "The GP booked needs the View Rates and View Analytics permissions.");
        if (model.Sections.Contains(DigestSectionConstants.Queues) && !access.CanQueues)
            throw new CodedForbiddenException("queues_not_allowed", "The queue counts need the View Kanban Board permission.");

        if (model.Channel != DigestChannelConstants.Chat)
            return;

        if (!access.CanChat)
            throw new CodedForbiddenException("chat_digest_not_allowed", "Posting a digest to chat needs the Manage Company Settings or Manage Automations permission.");
        if (!await TenantContext.ChatChannel.AsNoTracking().AnyAsync(x => x.Id == model.ChatChannelId && x.IsActive))
            throw new CodedUnprocessableException("chat_channel_not_found", "That chat channel does not exist or is switched off.");
    }

    /// <summary>Writes the schedule onto the row and marks the current slot as passed, so saving never sends a slot from before the change.</summary>
    private void Apply(TenantEntity.ScheduledDigest entity, SaveScheduledDigestModel model)
    {
        entity.DayOfWeek = (DayOfWeek)model.DayOfWeek;
        entity.Hour = model.Hour;
        entity.TimeZone = model.TimeZone.Trim();
        entity.Channel = model.Channel;
        entity.ChatChannelId = model.Channel == DigestChannelConstants.Chat ? model.ChatChannelId : null;
        entity.Sections = model.Sections.Distinct().Order().ToList();
        entity.IsActive = model.IsActive;
        entity.LastError = null;
        entity.LastSlotStartUtc = ScheduledDigestRules.CurrentSlotStartUtc(entity.DayOfWeek, entity.Hour, DeskRules.ResolveZone(entity.TimeZone), NowUtc());
    }

    private async Task<TenantEntity.ScheduledDigest> LoadOwn(Guid id, Guid userId)
    {
        var entity = await TenantContext.ScheduledDigest.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
        return entity ?? throw new EntityNotFoundException(nameof(LoadOwn));
    }

    private Task Audit(Guid id, AuditActionConstants action)
        => auditService.Log(AuditSubjectTypeConstants.ScheduledDigest, id, action, DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);

    private static string Cut(string value) => value.Length <= TenantEntity.ScheduledDigest.MaxLengthValues.LastError ? value : value[..(TenantEntity.ScheduledDigest.MaxLengthValues.LastError - 1)] + "…";

    private async Task<List<ScheduledDigestModel>> ToModels(List<TenantEntity.ScheduledDigest> rows)
    {
        var now = NowUtc();
        var channelIds = rows.Where(x => x.ChatChannelId != null).Select(x => x.ChatChannelId!.Value).Distinct().ToList();
        var names = channelIds.Count == 0
            ? []
            : await TenantContext.ChatChannel.AsNoTracking().Where(x => channelIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);

        return rows
            .OrderBy(x => x.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)x.DayOfWeek)
            .ThenBy(x => x.Hour)
            .ThenBy(x => x.Id)
            .Select(x => new ScheduledDigestModel
            {
                Id = x.Id,
                DayOfWeek = (int)x.DayOfWeek,
                Hour = x.Hour,
                TimeZone = x.TimeZone,
                Channel = x.Channel,
                ChatChannelId = x.ChatChannelId,
                ChatChannelName = x.ChatChannelId is { } channel && names.TryGetValue(channel, out var name) ? name : null,
                Sections = x.Sections.ToList(),
                IsActive = x.IsActive,
                NextSendAt = x.IsActive ? ScheduledDigestRules.NextSendUtc(x.DayOfWeek, x.Hour, DeskRules.ResolveZone(x.TimeZone), now, x.LastSlotStartUtc) : null,
                LastSentAt = x.LastSentAt,
                LastError = x.LastError,
            })
            .ToList();
    }
}
