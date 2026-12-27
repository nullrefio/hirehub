using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.StaffAction.Services;

/// <summary>Shared arrangement for the Chunk 51 tests: one tenant "acme" with a company, a default pipeline (New, Screening,
/// Interview, Offer, Hired, Rejected), a capturing email sender, and builders that wire the token service, the notifier and an
/// OfferService the way DI does. Everything shares TestBase's one tenant context, so a row a test wants to change after a service
/// loaded it is changed through <see cref="Ctx"/> (the same tracked context), not through a fresh one.</summary>
public abstract class StaffActionTestBase : TestBase
{
    protected const string BaseUrl = "https://hirehub.example.com";
    protected const string Slug = "acme";

    protected readonly FakeEmailSender Sender = new();

    protected StaffActionTestBase()
    {
        using var admin = OpenAdminContext();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme Test Co", Slug = Slug, IsCreated = true });
        admin.SaveChanges();

        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme Test Co" });
        context.SaveChanges();
    }

    protected TenantDataContextType Ctx => serviceConfiguration.TenantContext;

    protected static IConfiguration Config(string? baseUrl = BaseUrl)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = baseUrl }).Build();

    protected OfferService PlainOffers()
        => GetService<OfferService>(GetJobAuthorizationService(), GetService<AuditService>(), new OfferLetterRenderingService());

    protected StaffActionTokenService BuildTokens(IOfferService? offers = null, ITicketService? tickets = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(offers ?? PlainOffers());
        services.AddSingleton(tickets ?? GetTicketService());
        return GetService<StaffActionTokenService>(
            GetJobAuthorizationService(), GetService<AuditService>(), GetTransitionRuleEvaluationService(), services.BuildServiceProvider());
    }

    protected StaffActionNotifier BuildNotifier(IStaffActionTokenService? tokens = null, IEmailSender? sender = null, string? baseUrl = BaseUrl)
        => GetService<StaffActionNotifier>(OpenAdminContext(), tokens ?? BuildTokens(), GetJobAuthorizationService(), sender ?? Sender, Config(baseUrl));

    /// <summary>An OfferService wired with the notifier, so SubmitForApproval sends the approval emails.</summary>
    protected OfferService OffersWithNotifier(IStaffActionNotifier notifier)
        => GetService<OfferService>(GetJobAuthorizationService(), GetService<AuditService>(), new OfferLetterRenderingService(), notifier);

    protected (Guid CandidateId, Guid JobId, Guid TicketId) SeedTicket(string candidateFirst = "Ada", string candidateLast = "Lovelace", string jobTitle = "Staff Engineer")
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = candidateFirst, LastName = candidateLast, Email = "ada@example.com" };
        var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticket = GetTicketService().Create(new CreateTicketModel { Title = "t", CandidateId = candidate.Id, JobId = job.Id }).GetAwaiter().GetResult();
        return (candidate.Id, job.Id, ticket.Id);
    }

    protected List<Guid> StageIds()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        return context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).Select(x => x.Id).ToList();
    }

    /// <summary>A user holding exactly these permissions tenant-wide; the caller stays signed in as whoever they were.</summary>
    protected Guid NewUser(params PermissionConstants[] permissions)
    {
        var previous = userContext.UserId;
        var id = SignInAsUserWithPermissions(permissions);
        userContext.UserId = previous;
        return id;
    }

    protected Guid NewApprover()
        => NewUser(PermissionConstants.ApproveOffer, PermissionConstants.ViewCompensation, PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

    protected string EmailOf(Guid userId)
    {
        using var context = OpenTenantContext();
        return context.UserAccount.Single(x => x.UserId == userId).Email;
    }

    /// <summary>Creates an offer as the admin (compensation 150000 USD, start in 30 days) and submits it WITHOUT any email
    /// (a plain OfferService); returns the offer id. The signed-in user afterwards is the admin.</summary>
    protected async Task<Guid> PendingOffer(Guid ticketId, IOfferService? offers = null)
    {
        SignInAsAdmin();
        offers ??= PlainOffers();
        var offer = await offers.Create(ticketId, new SaveOfferModel { CompensationAmount = 150000m, CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(30) });
        await offers.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        return offer.Id;
    }

    protected async Task<StaffActionTokenService> ServiceWithOfferLink(Guid userId, Guid offerId, Action<string>? token = null)
    {
        var service = BuildTokens();
        token?.Invoke(await service.Issue(StaffActionPurposeConstants.OfferDecision, userId, offerId));
        return service;
    }

    protected static string ExtractToken(string emailBody, string label)
    {
        var match = Regex.Match(emailBody, Regex.Escape(label) + @": \S*#token=([A-Za-z0-9_-]+)");
        Assert.True(match.Success, $"no '{label}' link in the email:\n{emailBody}");
        return match.Groups[1].Value;
    }

    protected TenantEntity.StaffActionToken TokenRow(string token)
        => Ctx.StaffActionToken.Single(x => x.TokenHash == StaffActionTokenHasher.Hash(token));

    protected void ChangeToken(string token, Action<TenantEntity.StaffActionToken> change)
    {
        change(TokenRow(token));
        Ctx.SaveChanges();
    }

    protected List<TenantEntity.AuditEntry> AuditEntries()
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.AsNoTracking().ToList();
    }

    protected TenantEntity.Offer OfferRow(Guid offerId)
    {
        using var context = OpenTenantContext();
        return context.Offer.AsNoTracking().Single(x => x.Id == offerId);
    }

    protected Guid CurrentStageOf(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.Ticket.AsNoTracking().Single(x => x.Id == ticketId).CurrentStageId;
    }
}
