using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Email.Services;

public interface ITicketEmailService
{
    /// <summary>Ticket-scoped email history, oldest first. Same 404-shaped confidentiality rule
    /// TicketService.GetHistory already uses — a ticket on a job the caller can't see returns an
    /// empty list, silently.</summary>
    [QueryMethod]
    Task<ListItemsModel<TicketEmailModel>> List(Guid ticketId);

    /// <summary>Renders (from an EmailTemplate, or ad-hoc), calls IEmailSender.Send, writes one
    /// TicketEmail row, and audits (TIER0-CHUNK9-SPEC.md §0 Decision 9/12).</summary>
    [CommandMethod]
    Task<TicketEmailModel> Send(Guid ticketId, SendTicketEmailModel model);
}

[ScopedLifetime]
public class TicketEmailService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IAuditService auditService,
    IEmailSender emailSender,
    IEmailRenderingService emailRenderingService)
    : ServiceBase(serviceConfiguration), ITicketEmailService
{
    public async Task<ListItemsModel<TicketEmailModel>> List(Guid ticketId)
    {
        // Same 404-shaped confidentiality rule as TicketService.GetHistory — permission on the
        // ticket itself was already checked at the controller via [HasJobPermission].
        var jobId = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => (Guid?)x.JobId)
            .FirstOrDefaultAsync();

        if (jobId != null)
        {
            var jobIsConfidential = await TenantContext.Job.AsNoTracking()
                .Where(x => x.Id == jobId)
                .Select(x => x.IsConfidential)
                .FirstOrDefaultAsync();

            if (jobIsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, jobId.Value))
                jobId = null;
        }

        if (jobId == null)
            return new ListItemsModel<TicketEmailModel> { Items = [] };

        return new ListItemsModel<TicketEmailModel>
        {
            Items = await TenantContext.TicketEmail.AsNoTracking()
            .Where(x => x.TicketId == ticketId)
            .OrderBy(x => x.SentAt)
            .Select(x => x.ToModel())
            .ToListAsync()
        };
    }

    public async Task<TicketEmailModel> Send(Guid ticketId, SendTicketEmailModel model)
    {
        model.Validate();

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);

        var job = ticket == null
            ? null
            : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);

        // Same 404-shaped confidentiality rule TicketService.Get already uses — a caller who
        // can't see this ticket's job can't email its candidate either. Nulling the ticket out
        // and letting the existing not-found path do the rest (rather than a distinguishable
        // 403) matches that established pattern exactly.
        if (job != null && job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, job.Id))
        {
            ticket = null;
            job = null;
        }

        ticket.ThrowIfNotFound(nameof(Send));
        job.ThrowIfNotFound(nameof(Send));

        var candidate = await TenantContext.Candidate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == ticket!.CandidateId)
            .ThrowIfNotFoundAsync(nameof(Send));

        if (string.IsNullOrWhiteSpace(candidate.Email))
            throw new InvalidOperationException($"{nameof(Send)}: candidate {candidate.Id} has no email on file and cannot be emailed.");

        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync()
            ?? new TenantDataContext.Entity.Company { Name = string.Empty };

        string subject, body;

        if (model.EmailTemplateId.HasValue)
        {
            var template = await TenantContext.EmailTemplate.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == model.EmailTemplateId.Value)
                .ThrowIfNotFoundAsync(nameof(Send));

            (subject, body) = emailRenderingService.Render(template, ticket!, candidate, job!, company);
        }
        else
        {
            // Decision 5, re-validated defensively here (reused, not duplicated, from the same
            // static EmailTemplateService.Create/Update uses via SaveEmailTemplateModel.Validate)
            // — an ad-hoc send never went through that model's own validation.
            var disallowed = EmailTemplateTokens.FindDisallowedTokens(model.Subject)
                .Concat(EmailTemplateTokens.FindDisallowedTokens(model.Body))
                .Distinct()
                .ToList();

            if (disallowed.Count > 0)
                throw new ArgumentException($"{nameof(Send)}: unknown template token(s): {string.Join(", ", disallowed)}");

            (subject, body) = emailRenderingService.Render(model.Subject!, model.Body!, ticket!, candidate, job!, company);
        }

        await emailSender.Send(candidate.Email!, subject, body);

        var entity = new TenantDataContext.Entity.TicketEmail
        {
            TicketId = ticketId,
            EmailTemplateId = model.EmailTemplateId,
            ToEmail = candidate.Email!,
            Subject = subject,
            Body = body,
            SentByUserId = UserContextService.UserId,
            SentAt = DateTime.UtcNow,
        };

        TenantContext.TicketEmail.Add(entity);
        await TenantContext.SaveChangesAsync();

        // TIER0-CHUNK9-SPEC.md §0 Decision 12 (corrected rationale, see the spec itself): keyed
        // to the candidate, not the ticket, on principle — audit coverage in this codebase is
        // scoped to "the person something happened to or about," matching Chunk 3/8's precedent,
        // not to the transient ticket a person happens to be passing through.
        await auditService.Log(
            AuditSubjectTypeConstants.Candidate,
            candidate.Id,
            AuditActionConstants.Update,
            DataClassConstants.CandidateContact,
            PurposeCodeConstants.RoutineRecruiting);

        return entity.ToModel();
    }
}
