using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Services;
using Nullref.HireHub.Services.Core.Features.Interview.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Interview.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;

/// <summary>Arrangement for the candidate-mobile slice tests: the "acme" tenant of the notification base (recruiter Jane, real notification events), a signed-in candidate
/// (<see cref="CandidateEmail"/>) and builders for the four services. "Someone else" is another email in the same tenant; another tenant is a session whose TenantId
/// differs from the ambient one.</summary>
public abstract class CandidateMobileTestBase : NotificationTestBase
{
    protected const string Other = "other@example.com";

    protected CandidateContextService Session = new();

    protected CandidateMobileTestBase()
    {
        SignInCandidate(CandidateEmail);
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme Staffing", LogoUrl = "https://cdn.example.com/logo.png", PrimaryColorHex = "#112233" });
        context.SaveChanges();
    }

    protected void SignInCandidate(string email, Guid? tenantId = null)
        => Session = new CandidateContextService { Email = email, TenantId = tenantId ?? TenantId, Slug = Slug };

    protected CandidateApplicationService BuildApplications() => GetService<CandidateApplicationService>(Session);

    protected CandidateProfileService BuildProfile() => GetService<CandidateProfileService>(Session, GetService<AuditService>());

    protected InterviewSlotOfferService BuildSlotOffers(bool withEvents = true)
    {
        var jobAuthorization = GetJobAuthorizationService();
        var scheduling = GetService<InterviewSchedulingService>(jobAuthorization, GetService<AuditService>(), new FakeCalendarSyncService());
        return withEvents
            ? GetService<InterviewSlotOfferService>(jobAuthorization, scheduling, BuildEvents())
            : GetService<InterviewSlotOfferService>(jobAuthorization, scheduling);
    }

    protected CandidateInterviewService BuildInterviews() => GetService<CandidateInterviewService>(Session, BuildSlotOffers());

    protected OfferService BuildOfferService(bool withEvents = true)
        => GetService<OfferService>(GetJobAuthorizationService(), GetService<AuditService>(), new OfferLetterRenderingService(), null, null, withEvents ? BuildEvents() : null);

    protected CandidateOfferService BuildOffers() => GetService<CandidateOfferService>(Session, BuildOfferService());

    protected Guid AddStage(Guid jobId, StageKindConstants kind, string? candidateFacingName, int ordinal)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Job.Single(x => x.Id == jobId).PipelineId;
        var stage = new TenantEntity.PipelineStage
        {
            PipelineId = pipelineId, Name = $"Internal {kind} {ordinal}", CandidateFacingName = candidateFacingName, Ordinal = ordinal, Kind = kind,
        };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    protected void MoveTicket(Guid ticketId, Guid stageId, DateTime at)
    {
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.Id == ticketId);
        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
        {
            TicketId = ticketId, FromStageId = ticket.CurrentStageId, ToStageId = stageId, OccurredAt = at, Note = "INTERNAL-NOTE-SECRET", IsAutomated = true,
        });
        ticket.CurrentStageId = stageId;
        ticket.CurrentStageEnteredAt = at;
        context.SaveChanges();
    }

    protected (Guid OfferId, string Token, List<Guid> OptionIds) SeedSlotOffer(Guid ticketId, DateTime? expiresAt = null, InterviewSlotOfferStatusConstants status = InterviewSlotOfferStatusConstants.Open,
        int options = 2, Guid? participant = null)
    {
        using var context = OpenTenantContext();
        var jobId = context.Ticket.Single(x => x.Id == ticketId).JobId;
        var interviewer = participant ?? UserId;
        if (!context.JobRoleActor.Any(x => x.JobId == jobId && x.UserId == interviewer))
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, UserId = interviewer, JobRole = JobRoleConstants.Interviewer });
        var offer = new TenantEntity.InterviewSlotOffer
        {
            TicketId = ticketId, Token = Guid.NewGuid().ToString("N"), Status = status, ExpiresAt = expiresAt ?? DateTime.UtcNow.AddDays(3),
            CreatedByUserId = UserId, ParticipantUserIds = [participant ?? UserId],
        };
        for (var i = 0; i < options; i++)
            offer.Options.Add(new TenantEntity.InterviewSlotOption { Start = DateTime.UtcNow.AddDays(2).AddHours(i), End = DateTime.UtcNow.AddDays(2).AddHours(i).AddMinutes(30) });
        context.InterviewSlotOffer.Add(offer);
        context.SaveChanges();
        return (offer.Id, offer.Token, offer.Options.OrderBy(x => x.Start).Select(x => x.Id).ToList());
    }

    protected Guid SeedOffer(Guid ticketId, OfferStatusConstants status = OfferStatusConstants.Extended, string? token = "offer-token")
    {
        using var context = OpenTenantContext();
        var offer = new TenantEntity.Offer
        {
            TicketId = ticketId, Status = status, CompensationAmount = 120000m, CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(30),
            RenderedSubject = "Your offer", RenderedBody = "Welcome aboard", Token = token, ExtendedAt = DateTime.UtcNow.AddDays(-1),
            RejectionReason = "INTERNAL-REJECTION-REASON",
        };
        context.Offer.Add(offer);
        context.SaveChanges();
        return offer.Id;
    }

    protected Guid SeedDeclineReason(string name)
    {
        using var context = OpenTenantContext();
        var reason = new TenantEntity.OfferDeclineReason { Name = name };
        context.OfferDeclineReason.Add(reason);
        context.SaveChanges();
        return reason.Id;
    }
}
