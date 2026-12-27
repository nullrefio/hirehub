using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat.Services;

/// <summary>Chunk 50b -- ChatNotifier: who a post goes to, what it says (and never says), and that it can never hurt its caller.</summary>
public class ChatNotifierTests : TestBase
{
    private readonly ChatDeliveryQueue _queue = new() { IsConsumerRunning = true };
    private readonly FakeSecretProtector _protector = new();

    private ChatNotifier Build(IChatDeliveryQueue? queue = null, string? appBaseUrl = "https://app.example.com", string? publicBaseUrl = null)
    {
        var values = new Dictionary<string, string?>();
        if (appBaseUrl != null) values["AppBaseUrl"] = appBaseUrl;
        if (publicBaseUrl != null) values["PublicSiteBaseUrl"] = publicBaseUrl;
        return GetService<ChatNotifier>(queue ?? _queue, new ConfigurationBuilder().AddInMemoryCollection(values).Build());
    }

    private record Fixture(Guid TicketId, Guid JobId, Guid CandidateId);

    private Fixture SeedTicket(bool confidential = false)
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Phone screen", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        context.PipelineStage.Add(stage);
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipeline.Id, IsConfidential = confidential };
        context.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        context.Candidate.Add(candidate);
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = candidate.Id, JobId = job.Id,
            CurrentStageId = stage.Id, CurrentStageEnteredAt = DateTime.UtcNow,
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return new Fixture(ticket.Id, job.Id, candidate.Id);
    }

    private Guid SeedChannel(
        string name,
        ChatProviderConstants provider = ChatProviderConstants.Slack,
        ChatEventKindConstants[]? events = null,
        bool names = true,
        bool active = true)
    {
        using var context = OpenTenantContext();
        var channel = new TenantEntity.ChatChannel
        {
            Name = name, Provider = provider, WebhookUrlProtected = _protector.Protect("https://hooks.slack.com/services/T/B/x"), WebhookUrlHint = "xxxxxx",
            Events = (events ?? [ChatEventKindConstants.NewApplication]).ToList(), IncludeCandidateNames = names, IsActive = active,
        };
        context.ChatChannel.Add(channel);
        context.SaveChanges();
        return channel.Id;
    }

    private List<ChatDelivery> Drain()
    {
        var items = new List<ChatDelivery>();
        while (_queue.Reader.TryRead(out var item)) items.Add(item);
        return items;
    }

    // ---- fan-out ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Notify_PostsOnlyToActiveChannelsSubscribedToThatEvent()
    {
        var f = SeedTicket();
        var subscribed = SeedChannel("subscribed", events: [ChatEventKindConstants.NewApplication, ChatEventKindConstants.OfferAccepted]);
        SeedChannel("other event", events: [ChatEventKindConstants.CandidateHired]);
        SeedChannel("no events", events: []);
        SeedChannel("switched off", events: [ChatEventKindConstants.NewApplication], active: false);
        var secondSubscribed = SeedChannel("teams", ChatProviderConstants.Teams, [ChatEventKindConstants.NewApplication]);

        await Build().Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));

        var items = Drain();
        Assert.Equal(new[] { subscribed, secondSubscribed }.Order(), items.Select(x => x.ChannelId).Order());
        Assert.All(items, x => Assert.Equal(TenantId, x.TenantId));
    }

    [Fact]
    public async Task Notify_WithNoSubscribedChannel_QueuesNothing()
    {
        var f = SeedTicket();
        SeedChannel("hired only", events: [ChatEventKindConstants.CandidateHired]);

        await Build().Notify(new ChatEvent(ChatEventKindConstants.OfferDeclined, f.TicketId));

        Assert.Empty(Drain());
    }

    [Theory]
    [InlineData(ChatEventKindConstants.NewApplication, "New application")]
    [InlineData(ChatEventKindConstants.FeedbackOverdue, "Interview feedback overdue")]
    [InlineData(ChatEventKindConstants.OfferAwaitingApproval, "Offer awaiting approval")]
    [InlineData(ChatEventKindConstants.OfferAccepted, "Offer accepted")]
    [InlineData(ChatEventKindConstants.OfferDeclined, "Offer declined")]
    [InlineData(ChatEventKindConstants.CandidateHired, "Candidate hired")]
    public async Task Notify_EachEventHasItsOwnTitle_AndNamesJobStageAndALink(ChatEventKindConstants kind, string title)
    {
        var f = SeedTicket();
        SeedChannel("all", events: [kind]);

        await Build().Notify(new ChatEvent(kind, f.TicketId));

        var body = Assert.Single(Drain()).PayloadJson;
        Assert.Contains(title, body);
        Assert.Contains("Staff Engineer", body);
        Assert.Contains("Phone screen", body);
        Assert.Contains($"https://app.example.com/tickets/{f.TicketId}", body);
    }

    [Fact]
    public async Task Notify_ShapesThePayloadForTheChannelsProduct()
    {
        var f = SeedTicket();
        SeedChannel("slack", ChatProviderConstants.Slack);
        SeedChannel("teams", ChatProviderConstants.Teams);

        await Build().Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));

        var bodies = Drain().Select(x => x.PayloadJson).ToList();
        Assert.Single(bodies, x => x.Contains("\"blocks\""));
        Assert.Single(bodies, x => x.Contains("application/vnd.microsoft.card.adaptive"));
    }

    [Fact]
    public async Task Notify_FeedbackOverdue_SaysHowManyInterviewersAndWhichReminder()
    {
        var f = SeedTicket();
        SeedChannel("all", events: [ChatEventKindConstants.FeedbackOverdue]);

        await Build().Notify(new ChatEvent(ChatEventKindConstants.FeedbackOverdue, f.TicketId, ReminderNumber: 2, PendingCount: 3));

        var body = Assert.Single(Drain()).PayloadJson;
        Assert.Contains("3 interviewers", body);
        Assert.Contains("2 of 2", body);
    }

    // ---- what a post may say ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Notify_NamesTheCandidateOnlyWhenTheChannelAllowsIt()
    {
        var f = SeedTicket();
        SeedChannel("with names", names: true);
        SeedChannel("without names", names: false);

        await Build().Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));

        var items = Drain();
        Assert.Equal(2, items.Count);
        var bodies = items.Select(x => x.PayloadJson).ToList();
        Assert.Single(bodies, x => x.Contains("Ada Lovelace"));
        var anonymous = Assert.Single(bodies, x => !x.Contains("Ada Lovelace"));
        Assert.DoesNotContain("Ada", anonymous);
        Assert.DoesNotContain("Lovelace", anonymous);
        Assert.DoesNotContain("ada@example.com", anonymous);
        Assert.Contains("Staff Engineer", anonymous);
    }

    [Fact]
    public async Task Notify_NeverIncludesCompensationNotesScorecardsOrEmail()
    {
        var f = SeedTicket();
        using (var context = OpenTenantContext())
        {
            context.Offer.Add(new TenantEntity.Offer
            {
                TicketId = f.TicketId, Status = OfferStatusConstants.Accepted, CompensationAmount = 184321m, CompensationCurrency = "USD",
                StartDate = DateTime.UtcNow.AddDays(30),
            });
            context.CandidateNote.Add(new TenantEntity.CandidateNote { CandidateId = f.CandidateId, AuthorUserId = Guid.NewGuid(), Body = "PRIVATE-NOTE-TEXT" });
            context.SaveChanges();
        }
        SeedChannel("everything", events: Enum.GetValues<ChatEventKindConstants>());

        foreach (var kind in Enum.GetValues<ChatEventKindConstants>())
            await Build().Notify(new ChatEvent(kind, f.TicketId, 1, 1));

        var all = string.Join(" ", Drain().Select(x => x.PayloadJson));
        Assert.NotEmpty(all);
        Assert.DoesNotContain("184321", all);
        Assert.DoesNotContain("USD", all);
        Assert.DoesNotContain("PRIVATE-NOTE-TEXT", all);
        Assert.DoesNotContain("ada@example.com", all);
    }

    [Fact]
    public async Task Notify_PostsNothingForAConfidentialJob()
    {
        var f = SeedTicket(confidential: true);
        SeedChannel("all");

        await Build().Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));

        Assert.Empty(Drain());
    }

    [Fact]
    public async Task Notify_LinkFallsBackToPublicSiteBaseUrl_AndIsLeftOutWhenNeitherIsConfigured()
    {
        var f = SeedTicket();
        SeedChannel("all");

        await Build(appBaseUrl: null, publicBaseUrl: "https://public.example.com/").Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));
        await Build(appBaseUrl: null).Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));

        var items = Drain();
        Assert.Contains($"https://public.example.com/tickets/{f.TicketId}", items[0].PayloadJson);
        Assert.DoesNotContain("actions", items[1].PayloadJson);
        Assert.DoesNotContain("/tickets/", items[1].PayloadJson);
    }

    // ---- can never hurt the caller ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Notify_WhenNothingIsDrainingTheQueue_QueuesNothingAndDoesNotThrow()
    {
        var f = SeedTicket();
        SeedChannel("all");
        var idle = new ChatDeliveryQueue { IsConsumerRunning = false };

        await Build(idle).Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));

        Assert.False(idle.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Notify_WhenTheQueueThrows_DoesNotThrowIntoTheCaller()
    {
        var f = SeedTicket();
        SeedChannel("all");

        await Build(new ThrowingChatQueue()).Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));
    }

    [Fact]
    public async Task Notify_WhenTheQueueIsFull_DropsTheOverflowWithoutThrowing()
    {
        var f = SeedTicket();
        SeedChannel("all");
        var notifier = Build();

        for (var i = 0; i < ChatDeliveryQueue.Capacity + 25; i++)
            await notifier.Notify(new ChatEvent(ChatEventKindConstants.NewApplication, f.TicketId));

        Assert.Equal(ChatDeliveryQueue.Capacity, Drain().Count);
    }

    [Fact]
    public async Task Notify_ForAMissingTicket_DoesNothing()
    {
        SeedChannel("all");

        await Build().Notify(new ChatEvent(ChatEventKindConstants.NewApplication, Guid.NewGuid()));

        Assert.Empty(Drain());
    }

    // ---- automation post ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PostToChannel_IgnoresTheChannelsEventSubscriptions_AndFillsTheTemplate()
    {
        var f = SeedTicket();
        var channel = SeedChannel("rule target", events: []);

        var refused = await Build().PostToChannel(channel, f.TicketId, "{candidate} reached {stage} for {job}");

        Assert.Null(refused);
        var item = Assert.Single(Drain());
        Assert.Equal(channel, item.ChannelId);
        Assert.Contains("Ada Lovelace reached Phone screen for Staff Engineer", item.PayloadJson);
        Assert.Contains("HireHub automation", item.PayloadJson);
    }

    [Fact]
    public async Task PostToChannel_HidesTheNameWhenTheChannelHidesNames()
    {
        var f = SeedTicket();
        var channel = SeedChannel("anonymous", names: false);

        await Build().PostToChannel(channel, f.TicketId, "{candidate} reached {stage}");

        var body = Assert.Single(Drain()).PayloadJson;
        Assert.Contains("the candidate reached Phone screen", body);
        Assert.DoesNotContain("Lovelace", body);
    }

    [Fact]
    public async Task PostToChannel_ExplainsWhyNothingWasQueued()
    {
        var f = SeedTicket();
        var confidential = SeedTicket(confidential: true);
        var off = SeedChannel("off", active: false);
        var on = SeedChannel("on");

        Assert.Contains("no longer exists", (await Build().PostToChannel(Guid.NewGuid(), f.TicketId, null))!);
        Assert.Contains("switched off", (await Build().PostToChannel(off, f.TicketId, null))!);
        Assert.Contains("confidential", (await Build().PostToChannel(on, confidential.TicketId, null))!);
        Assert.Contains("could not be found", (await Build().PostToChannel(on, Guid.NewGuid(), null))!);
        Assert.Contains("not running", (await Build(new ChatDeliveryQueue()).PostToChannel(on, f.TicketId, null))!);
        Assert.Empty(Drain());
    }

    [Fact]
    public async Task PostToChannel_WithNoTemplate_PostsTheDefaultCard()
    {
        var f = SeedTicket();
        var channel = SeedChannel("on");

        Assert.Null(await Build().PostToChannel(channel, f.TicketId, "  "));

        var body = Assert.Single(Drain()).PayloadJson;
        Assert.Contains("Staff Engineer", body);
        Assert.Contains("Ada Lovelace", body);
    }
}
