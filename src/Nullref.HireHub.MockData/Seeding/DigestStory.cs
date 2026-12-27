using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 63d: weekly digests for the healthcare demo tenant (Cedar Grove Health), created through <see cref="ScheduledDigestService"/> so every rule runs. The settings page is populated on day one:
/// <list type="bullet">
/// <item>Mara Ellison gets her desk numbers and queue counts by e-mail on Mondays at 8:00 (Central time).</item>
/// <item>The administrator, who holds View Rates and View Analytics, gets the desk, the queues and the spread by e-mail on Fridays at 16:00, and a desk and queues post in the first active chat channel on Mondays at 9:00 (the spread never goes to chat).</item>
/// </list>
/// Nothing is sent while seeding (a new digest starts with the current week slot marked as passed), so the first real send is the next Monday or Friday. Other tenants have none. No random numbers, so it never shifts the seed.
/// </summary>
public static class DigestStory
{
    private const string Zone = "America/Chicago";

    public static async Task Run(SeedContext ctx, DateTime start)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(start), async () =>
        {
            var jobs = ctx.JobAuth;
            var filter = new TicketFilterEvaluator();
            var grid = new TicketGridService(ctx.ServiceConfig, jobs, filter, new BoardSignalsService(ctx.ServiceConfig, jobs, filter));
            var radar = new CredentialExpiryRadarService(ctx.ServiceConfig, jobs);
            var queues = new QueueService(ctx.ServiceConfig, jobs, filter, grid, radar);
            var offers = new OfferService(ctx.ServiceConfig, jobs, ctx.Audit, new OfferLetterRenderingService());
            var desk = new DeskService(ctx.ServiceConfig, jobs, ctx.UserAccounts, new RecruiterTodayService(ctx.ServiceConfig, jobs, ctx.UserAccounts, offers), radar);
            var service = new ScheduledDigestService(
                ctx.ServiceConfig, desk, queues, ctx.UserAccounts, jobs, ctx.EmailSender, new ChatNotifier(ctx.ServiceConfig, new ChatDeliveryQueue(), ctx.Configuration), ctx.Audit, ctx.Configuration);

            async Task Add(string userKey, int day, int hour, DigestChannelConstants channel, Guid? chatChannel, params DigestSectionConstants[] sections)
            {
                if (!ctx.Users.ContainsKey(userKey))
                    return;
                ctx.As(userKey);
                await service.Create(new SaveScheduledDigestModel { DayOfWeek = day, Hour = hour, TimeZone = Zone, Channel = channel, ChatChannelId = chatChannel, Sections = sections.ToList() });
            }

            await Add("mara", 1, 8, DigestChannelConstants.Email, null, DigestSectionConstants.Desk, DigestSectionConstants.Queues);
            await Add(ctx.AdminKey, 5, 16, DigestChannelConstants.Email, null, DigestSectionConstants.Desk, DigestSectionConstants.Queues, DigestSectionConstants.Spread, DigestSectionConstants.BookedGp);

            var channel = await ctx.TenantContext.ChatChannel.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).FirstOrDefaultAsync();
            if (channel != null)
                await Add(ctx.AdminKey, 1, 9, DigestChannelConstants.Chat, channel.Id, DigestSectionConstants.Desk, DigestSectionConstants.Queues);

            ctx.As(ctx.AdminKey);
            var mine = (await service.ListMine()).Items;
            ctx.Logger.LogInformation("Digests: admin has {Count}, next send {Next:u}", mine.Count, mine.Min(x => x.NextSendAt));
        });
    }
}
