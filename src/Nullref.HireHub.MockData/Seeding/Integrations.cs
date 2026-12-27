using Microsoft.AspNetCore.DataProtection;
using Nullref.HireHub.Services.Core.Features.ApiToken.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Models;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Models;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>An API token the seeder created. <see cref="Token"/> is the ONLY place the plaintext exists (the database keeps a
/// SHA-256 hash), so the harness prints it and writes it to a gitignored file at the end of the run. <see cref="Users"/> are the
/// external (job-board) staff the seeder pushed for the same client (see <see cref="IntegrationUsers"/>), so the one JSON file the harness
/// writes also says who can be used with that token.</summary>
public sealed record SeededIntegrationToken(string TenantName, string ClientName, string ClientSlug, string Domain, string TokenName, string Token,
    IReadOnlyList<SeededIntegrationUser>? Users = null);

/// <summary>Slack / Teams channels and job-board integration clients, created through the real ChatChannelService,
/// IntegrationClientService and ApiTokenService once the history exists (so nothing here can influence the stories).</summary>
public static class Integrations
{
    public static async Task Run(SeedContext ctx, DateTime start)
    {
        var t = start;
        DateTime Next() => t = t.AddSeconds(5);
        var admin = ctx.AdminKey;

        // ---- Chat channels. Created INACTIVE (see DemoChatChannel): the allowlisted hosts are real, so an active channel with a
        // fake address would make the RestApi's ChatNotificationBackgroundService POST to hooks.slack.com / logic.azure.com
        // (404, permanent failure, LastError filled in). Inactive channels are never queued or delivered, and the automation
        // "post to chat" action refuses them ("The chat channel is switched off"). An administrator enabling one with a real
        // address (Update with a new WebhookUrl) is the intended way to try the feature. ----
        foreach (var channel in ctx.Profile.ChatChannels)
        {
            await TenantSetup.Step(ctx, Next(), async () =>
            {
                ctx.As(admin);
                await ctx.Chat.Create(new SaveChatChannelModel
                {
                    Name = channel.Name,
                    Provider = channel.Provider,
                    WebhookUrl = channel.WebhookUrl,
                    Events = channel.Events.ToList(),
                    IncludeCandidateNames = channel.IncludeCandidateNames,
                    IsActive = channel.IsActive,
                });
            });
        }

        // ---- Integration clients, one API token each, and the jobs each client owns ----
        var clientIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
        // What IntegrationClientMiddleware would put in the scoped client context for each client's requests (M20): the integration user
        // service and the user resolver read the CALLING client from it, never from a request body.
        var clientContexts = new Dictionary<string, IntegrationClientContextService>(StringComparer.Ordinal);
        foreach (var client in ctx.Profile.IntegrationClients)
        {
            await TenantSetup.Step(ctx, Next(), async () =>
            {
                ctx.As(admin);
                // M20 user settings, set through the same service the Integrations admin page uses (so its role rules apply: a role with an
                // administrative permission is refused). SendUserInvites is ALWAYS false: the RestApi shares this database and sends real
                // e-mail (AWS SES), so no invitation may be sent or queued for a seeded user.
                var roleIds = (await ctx.Roles.List()).Items.ToDictionary(x => x.Name, x => x.Id, StringComparer.Ordinal);
                var created = await ctx.IntegrationClients.Create(new CreateIntegrationClientModel
                {
                    Name = client.Name,
                    Slug = client.Slug,
                    SourceLabel = client.SourceLabel,
                    Description = client.Description,
                    DefaultPipelineId = ctx.Pipelines["default"].PipelineId,
                    DefaultRecruiterUserId = ctx.Users[client.DefaultRecruiterKey],
                    CanReadPostings = client.CanReadPostings,
                    CanManageUsers = client.CanManageUsers,
                    SendUserInvites = false,
                    LinkExistingUsers = client.LinkExistingUsers,
                    DefaultUserRoleId = client.DefaultUserRole == null ? null : roleIds[client.DefaultUserRole],
                    UserRoleMapping = (client.RoleMapping ?? [])
                        .Select(x => new IntegrationClientUserRoleModel { ExternalRole = x.ExternalRole, RoleId = roleIds[x.HireHubRole] })
                        .ToList(),
                });
                clientIds[client.Slug] = created.Id;

                // NeverExpires: the token is pasted into a board's config once; a one-year default would silently break the demo.
                // The token itself is random (OpaqueTokenGenerator inside the real service), so it changes on every re-seed.
                var token = await ctx.ApiTokens.Create(new CreateApiTokenModel
                {
                    Name = client.TokenName,
                    Description = $"Demo token for {client.Domain} (seeded; regenerated on every re-seed).",
                    NeverExpires = true,
                    IntegrationClientId = created.Id,
                });
                ctx.IntegrationTokens.Add(new SeededIntegrationToken(ctx.Profile.TenantName, client.Name, client.Slug, client.Domain, client.TokenName, token.Token));

                clientContexts[client.Slug] = new IntegrationClientContextService
                {
                    ClientId = created.Id,
                    Name = created.Name,
                    Slug = created.Slug,
                    SourceLabel = created.SourceLabel,
                    DefaultPipelineId = created.DefaultPipelineId,
                    DefaultRecruiterUserId = created.DefaultRecruiterUserId,
                    CanReadPostings = created.CanReadPostings,
                    CanManageUsers = created.CanManageUsers,
                    TokenId = token.ApiToken.Id,
                };
            });
        }

        // ---- Where the staff-added applications "came from" (Chunk 55c: the Source yield report's job-board story) ----
        await TicketSources.Run(ctx, clientIds, Next());

        // ---- External staff users of each client (M20), pushed through the real integration user service ----
        var seededUsers = await IntegrationUsers.Run(ctx, clientContexts, Next);
        for (var i = 0; i < ctx.IntegrationTokens.Count; i++)
        {
            var token = ctx.IntegrationTokens[i];
            ctx.IntegrationTokens[i] = token with { Users = seededUsers.Where(x => x.ClientSlug == token.ClientSlug).ToList() };
        }

        // ---- Job ownership. There is no staff service for this (only an Integration API push sets Job.IntegrationClientId), so it is
        // written directly. It happens last because a client-owned job is read-only for JobService (the stories needed to edit
        // and close jobs), and it mirrors what a push would have stored: the owner, the apply URL on the board, and its update time. ----
        var owned = ctx.Jobs.Where(x => x.Definition.IntegrationClientSlug != null && x.Definition.ExternalId != null).ToList();
        if (owned.Count > 0)
        {
            await TenantSetup.Step(ctx, Next(), async () =>
            {
                foreach (var job in owned)
                {
                    var client = ctx.Profile.IntegrationClients.Single(x => x.Slug == job.Definition.IntegrationClientSlug);
                    var entity = await ctx.TenantContext.Job.SingleAsync(x => x.Id == job.JobId);
                    entity.IntegrationClientId = clientIds[client.Slug];
                    entity.ExternalUrl = $"https://{client.Domain}/jobs/{job.Definition.ExternalId}";
                    entity.SourceUpdatedAt = ctx.Latest.AddDays(-1);
                }
                await ctx.TenantContext.SaveChangesAsync();
            });
        }

        // ---- People on the client-owned jobs (recruiter and hiring team by the client's own user ids). Last, after ownership: it
        // reuses the JobService calls the Integration API's job push makes for them, which do not mind the job being client-owned. ----
        await IntegrationUsers.ApplyJobPeople(ctx, clientContexts, Next);
    }
}

/// <summary><see cref="ISecretProtector"/> on ASP.NET Data Protection with the RestApi's application name and per-tenant purpose, so
/// the RestApi can decrypt the seeded webhook addresses when they share a key ring (set <c>MockData:DataProtectionKeysPath</c> to the
/// RestApi's <c>DataProtection:KeysPath</c>; both blank = the machine's default ring, which a RestApi on the same machine/user uses too).
/// If the rings differ the seeded (inactive, fake) channels simply report "could not be read" when tested - harmless.</summary>
internal sealed class SeedSecretProtector(Guid tenantId, string? keysPath) : ISecretProtector
{
    // Keep in step with Nullref.HireHub.Hosting.Chat.DataProtectionSecretProtector.Purpose / AddHireHubChat (MockData does not reference Hosting).
    private const string Purpose = "Nullref.HireHub.ChatWebhookUrl.v1";
    private const string ApplicationName = "Nullref.HireHub";

    private readonly IDataProtector _protector = (string.IsNullOrWhiteSpace(keysPath)
            ? DataProtectionProvider.Create(ApplicationName)
            : DataProtectionProvider.Create(new DirectoryInfo(keysPath), builder => builder.SetApplicationName(ApplicationName)))
        .CreateProtector(Purpose, tenantId.ToString("N"));

    public string Protect(string plainText) => _protector.Protect(plainText);

    public string? Unprotect(string protectedText)
    {
        try { return _protector.Unprotect(protectedText); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }
}

/// <summary>ChatChannelService needs a delivery service for its "Send test" button only; the seeder never calls that, and must never
/// reach the network, so any use fails loudly.</summary>
internal sealed class SeedNoChatDelivery : IChatDeliveryService
{
    public Task Deliver(Guid channelId, string payloadJson, CancellationToken cancellationToken) => throw new NotSupportedException("The seeder never delivers chat posts.");
    public Task<ChatSendResult> Post(DataStorage.TenantDataContext.Entity.ChatChannel channel, string payloadJson, bool singleAttempt, CancellationToken cancellationToken) => throw new NotSupportedException("The seeder never delivers chat posts.");
    public Task Record(DataStorage.TenantDataContext.Entity.ChatChannel channel, ChatSendResult result, CancellationToken cancellationToken) => throw new NotSupportedException("The seeder never delivers chat posts.");
}
