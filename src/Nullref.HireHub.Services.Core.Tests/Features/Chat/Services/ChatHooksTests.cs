using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat.Services;

/// <summary>
/// Chunk 50b -- the hook points: each place that knows a chat-worthy thing happened publishes exactly the right event, publishes
/// nothing when it should not, and a broken chat pipeline never breaks the operation that triggered it.
/// </summary>
public class ChatHooksTests : TestBase
{
    private readonly RecordingChatNotifier _chat = new();

    private List<TenantEntity.PipelineStage> Stages()
    {
        using var context = OpenTenantContext();
        return context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
    }

    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob(bool confidential = false)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId, IsPosted = true, IsOpen = true, PostedAt = DateTime.UtcNow, IsConfidential = confidential };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.Company.Add(new TenantEntity.Company { Name = "Acme" });
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    private async Task<Guid> CreateTicket(TicketService service)
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        return ticket.Id;
    }

    // ---- staff-created ticket ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task CreatingATicket_PublishesNewApplication()
    {
        SignInAsAdmin();
        var service = GetTicketService(_chat);

        var ticketId = await CreateTicket(service);

        Assert.Equal(new ChatEvent(ChatEventKindConstants.NewApplication, ticketId), Assert.Single(_chat.Events));
    }

    // ---- hired ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task MovingIntoAHiredStage_PublishesCandidateHired_AndOtherMovesDoNot()
    {
        SignInAsAdmin();
        var service = GetTicketService(_chat);
        var ticketId = await CreateTicket(service);
        _chat.Events.Clear();
        var stages = Stages();
        var hired = stages.Single(x => x.Kind == StageKindConstants.Hired);

        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages[1].Id });
        Assert.Empty(_chat.Events);

        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = hired.Id });
        Assert.Equal(new ChatEvent(ChatEventKindConstants.CandidateHired, ticketId), Assert.Single(_chat.Events));
    }

    [Fact]
    public async Task MovingToTheStageItIsAlreadyIn_PublishesNothing()
    {
        SignInAsAdmin();
        var service = GetTicketService(_chat);
        var ticketId = await CreateTicket(service);
        _chat.Events.Clear();

        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = Stages()[0].Id });

        Assert.Empty(_chat.Events);
    }

    [Fact]
    public async Task ARejectedMove_PublishesNothing()
    {
        SignInAsAdmin();
        var service = GetTicketService(_chat);
        var ticketId = await CreateTicket(service);
        _chat.Events.Clear();
        var rejected = Stages().Single(x => x.Kind == StageKindConstants.Rejected);

        // A Rejected-kind move needs an outcome reason, so this throws before anything is saved.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.MoveStage(ticketId, new MoveTicketStageModel { StageId = rejected.Id }));

        Assert.Empty(_chat.Events);
    }

    // ---- offers -----------------------------------------------------------------------------------------------------------

    private OfferService BuildOfferService() => GetService<OfferService>(
        GetJobAuthorizationService(), GetService<AuditService>(), new OfferLetterRenderingService(), null!, _chat);

    private async Task<(OfferService Service, Guid TicketId, Guid OfferId)> SeedDraftOffer()
    {
        SignInAsAdmin();
        var ticketId = await CreateTicket(GetTicketService());
        Guid templateId;
        using (var context = OpenTenantContext())
        {
            var template = new TenantEntity.OfferLetterTemplate { Name = "t", Subject = "s", Body = "Dear {{candidate.first_name}}", Version = 1 };
            context.OfferLetterTemplate.Add(template);
            context.SaveChanges();
            templateId = template.Id;
        }
        var service = BuildOfferService();
        var offer = await service.Create(ticketId, new SaveOfferModel
        {
            CompensationAmount = 150000m, CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(30), OfferLetterTemplateId = templateId,
        });
        return (service, ticketId, offer.Id);
    }

    [Fact]
    public async Task SubmittingAnOfferForApproval_PublishesOfferAwaitingApproval_AndCreatingOrApprovingDoesNot()
    {
        var (service, ticketId, offerId) = await SeedDraftOffer();
        Assert.Empty(_chat.Events);

        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offerId });
        Assert.Equal(new ChatEvent(ChatEventKindConstants.OfferAwaitingApproval, ticketId), Assert.Single(_chat.Events));

        await service.Approve(ticketId, new ApproveOfferModel { OfferId = offerId });
        Assert.Single(_chat.Events);
    }

    private async Task<(OfferService Service, string Token, Guid TicketId)> SeedExtendedOffer()
    {
        var (service, ticketId, offerId) = await SeedDraftOffer();
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offerId });
        await service.Approve(ticketId, new ApproveOfferModel { OfferId = offerId });
        var extended = await service.Extend(ticketId, new ExtendOfferModel { OfferId = offerId });
        _chat.Events.Clear();
        return (service, extended.Token!, ticketId);
    }

    [Fact]
    public async Task ACandidateAcceptingAnOffer_PublishesOfferAccepted()
    {
        var (service, token, ticketId) = await SeedExtendedOffer();

        await service.Accept(token, new AcceptOfferModel { SignedByName = "Ada Lovelace" });

        Assert.Equal(new ChatEvent(ChatEventKindConstants.OfferAccepted, ticketId), Assert.Single(_chat.Events));
    }

    [Fact]
    public async Task ACandidateDecliningAnOffer_PublishesOfferDeclined()
    {
        var (service, token, ticketId) = await SeedExtendedOffer();

        await service.Decline(token, new DeclineOfferModel());

        Assert.Equal(new ChatEvent(ChatEventKindConstants.OfferDeclined, ticketId), Assert.Single(_chat.Events));
    }

    [Fact]
    public async Task AFailedAcceptance_PublishesNothing()
    {
        var (service, _, _) = await SeedExtendedOffer();

        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.EntityNotFoundException>(() => service.Accept("wrong-token", new AcceptOfferModel { SignedByName = "Ada Lovelace" }));

        Assert.Empty(_chat.Events);
    }

    // ---- career-site application --------------------------------------------------------------------------------------------

    private AnonymousApplicationService BuildApplicationService(IChatNotifier? notifier)
    {
        var candidateService = GetService<CandidateService>(
            GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());
        var identity = new NoopIdentityVerificationService(Microsoft.Extensions.Logging.Abstractions.NullLogger<NoopIdentityVerificationService>.Instance);
        var integrity = GetService<ApplicationIntegrityService>(new ConfigurationBuilder().Build());
        return notifier == null
            ? GetService<AnonymousApplicationService>(GetService<AuditService>(), integrity, identity, candidateService)
            : GetService<AnonymousApplicationService>(GetService<AuditService>(), integrity, identity, candidateService, notifier);
    }

    [Fact]
    public async Task ACareerSiteApplication_PublishesNewApplicationForTheNewTicket()
    {
        var (_, jobId) = SeedCandidateAndJob();

        var ticket = await BuildApplicationService(_chat).Submit(jobId, new SubmitApplicationModel { FirstName = "Grace", LastName = "Hopper", Email = "grace@example.com" });

        Assert.Equal(new ChatEvent(ChatEventKindConstants.NewApplication, ticket.Id), Assert.Single(_chat.Events));
    }

    [Fact]
    public async Task ARefusedCareerSiteApplication_PublishesNothing()
    {
        var (_, jobId) = SeedCandidateAndJob();
        using (var context = OpenTenantContext())
        {
            context.SpamBlocklistEntry.Add(new TenantEntity.SpamBlocklistEntry { Type = SpamBlocklistEntryTypeConstants.Email, Value = "grace@example.com", AddedByUserId = Guid.NewGuid() });
            context.SaveChanges();
        }

        await Assert.ThrowsAnyAsync<Exception>(() => BuildApplicationService(_chat).Submit(jobId, new SubmitApplicationModel { FirstName = "Grace", LastName = "Hopper", Email = "grace@example.com" }));

        Assert.Empty(_chat.Events);
    }

    [Fact]
    public async Task ApplicationServicesBuiltWithoutANotifier_StillWork()
    {
        var (_, jobId) = SeedCandidateAndJob();

        var ticket = await BuildApplicationService(null).Submit(jobId, new SubmitApplicationModel { FirstName = "Grace", LastName = "Hopper", Email = "grace@example.com" });

        Assert.NotEqual(Guid.Empty, ticket.Id);
    }

    // ---- a broken chat pipeline never breaks the caller ------------------------------------------------------------------------

    private Guid SeedSubscribedChannel(params ChatEventKindConstants[] events)
    {
        using var context = OpenTenantContext();
        var channel = new TenantEntity.ChatChannel
        {
            Name = "all", Provider = ChatProviderConstants.Slack, WebhookUrlProtected = new FakeSecretProtector().Protect("https://hooks.slack.com/services/T/B/x"),
            WebhookUrlHint = "xxxxxx", Events = events.ToList(),
        };
        context.ChatChannel.Add(channel);
        context.SaveChanges();
        return channel.Id;
    }

    private ChatNotifier RealNotifier(IChatDeliveryQueue queue)
        => GetService<ChatNotifier>(queue, new ConfigurationBuilder().Build());

    [Fact]
    public async Task WithARealNotifier_CreatingATicketQueuesOnePostPerSubscribedChannel()
    {
        SignInAsAdmin();
        var queue = new ChatDeliveryQueue { IsConsumerRunning = true };
        var channelId = SeedSubscribedChannel(ChatEventKindConstants.NewApplication);

        var ticketId = await CreateTicket(GetTicketService(RealNotifier(queue)));

        Assert.True(queue.Reader.TryRead(out var delivery));
        Assert.Equal(channelId, delivery!.ChannelId);
        Assert.Equal(TenantId, delivery.TenantId);
        Assert.Contains("New application", delivery.PayloadJson);
        Assert.False(queue.Reader.TryRead(out _));
        Assert.NotEqual(Guid.Empty, ticketId);
    }

    [Fact]
    public async Task WhenTheQueueBlowsUp_TheTicketIsStillCreatedAndTheMoveStillWorks()
    {
        SignInAsAdmin();
        SeedSubscribedChannel(ChatEventKindConstants.NewApplication, ChatEventKindConstants.CandidateHired);
        var service = GetTicketService(RealNotifier(new ThrowingChatQueue()));

        var ticketId = await CreateTicket(service);
        var hired = Stages().Single(x => x.Kind == StageKindConstants.Hired);
        var moved = await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = hired.Id });

        Assert.Equal(hired.Id, moved.CurrentStageId);
    }

    // ---- automation action ----------------------------------------------------------------------------------------------------

    private AutomationActionExecutionService BuildExecutor(IChatNotifier? notifier)
    {
        var services = new ServiceCollection();
        if (notifier != null) services.AddSingleton(notifier);
        return GetService<AutomationActionExecutionService>(GetTicketEmailService(), services.BuildServiceProvider());
    }

    private Guid SeedPostRule(Guid? channelId, string? template)
    {
        using var context = OpenTenantContext();
        var rule = new TenantEntity.AutomationRule { Name = $"rule-{Guid.NewGuid():N}", TriggerKind = AutomationTriggerKindConstants.TicketCreated, IsActive = true };
        context.AutomationRule.Add(rule);
        context.AutomationAction.Add(new TenantEntity.AutomationAction
        {
            AutomationRuleId = rule.Id, ActionKind = AutomationActionKindConstants.PostToChat, Ordinal = 0,
            Config = new TenantEntity.AutomationActionConfig { ChatChannelId = channelId, Value = template },
        });
        context.SaveChanges();
        return rule.Id;
    }

    [Fact]
    public async Task PostToChatAction_QueuesAPostToTheConfiguredChannel()
    {
        SignInAsAdmin();
        var ticketId = await CreateTicket(GetTicketService());
        var channel = Guid.NewGuid();
        var ruleId = SeedPostRule(channel, "ready: {candidate}");

        var results = await BuildExecutor(_chat).Execute(ruleId, ticketId, null, false);

        Assert.True(Assert.Single(results).Succeeded);
        Assert.Equal((channel, ticketId, "ready: {candidate}"), Assert.Single(_chat.Posts));
    }

    [Fact]
    public async Task PostToChatAction_ARefusalIsRecordedAsAFailedAction()
    {
        SignInAsAdmin();
        var ticketId = await CreateTicket(GetTicketService());
        _chat.PostResult = "Nothing is posted to chat for a confidential job.";
        var ruleId = SeedPostRule(Guid.NewGuid(), null);

        var result = Assert.Single(await BuildExecutor(_chat).Execute(ruleId, ticketId, null, false));

        Assert.False(result.Succeeded);
        Assert.Equal("Nothing is posted to chat for a confidential job.", result.Error);
    }

    [Fact]
    public async Task PostToChatAction_WithoutAChannelOrATicketOrAnAvailableNotifier_FailsCleanly()
    {
        SignInAsAdmin();
        var ticketId = await CreateTicket(GetTicketService());

        var noChannel = Assert.Single(await BuildExecutor(_chat).Execute(SeedPostRule(null, null), ticketId, null, false));
        var noTicket = Assert.Single(await BuildExecutor(_chat).Execute(SeedPostRule(Guid.NewGuid(), null), null, Guid.NewGuid(), false));
        var noNotifier = Assert.Single(await BuildExecutor(null).Execute(SeedPostRule(Guid.NewGuid(), null), ticketId, null, false));

        Assert.All(new[] { noChannel, noTicket, noNotifier }, x => Assert.False(x.Succeeded));
        Assert.Empty(_chat.Posts);
    }
}
