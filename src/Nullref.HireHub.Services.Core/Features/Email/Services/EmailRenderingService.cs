namespace Nullref.HireHub.Services.Core.Features.Email.Services;

public interface IEmailRenderingService
{
    /// <summary>Renders a stored EmailTemplate's Subject/Body against the four fixed tokens
    /// (TIER0-CHUNK9-SPEC.md §0 Decision 5). Pure string substitution — no
    /// IServiceConfiguration/database access of its own; callers pass in the already-loaded
    /// entities.</summary>
    (string Subject, string Body) Render(
        TenantDataContext.Entity.EmailTemplate template,
        TenantDataContext.Entity.Ticket ticket,
        TenantDataContext.Entity.Candidate candidate,
        TenantDataContext.Entity.Job job,
        TenantDataContext.Entity.Company company);

    /// <summary>The same rendering rule applied directly to caller-supplied text, for
    /// TicketEmailService.Send's ad-hoc (no EmailTemplateId) case — there is no EmailTemplate
    /// entity to pass in that case, so the raw Subject/Body strings are rendered instead.</summary>
    (string Subject, string Body) Render(
        string subject,
        string body,
        TenantDataContext.Entity.Ticket ticket,
        TenantDataContext.Entity.Candidate candidate,
        TenantDataContext.Entity.Job job,
        TenantDataContext.Entity.Company company);
}

/// <summary>
/// Kept deliberately separate from TicketEmailService, which does the loading/orchestration —
/// this class is small, pure, and easily unit-tested on its own (TIER0-CHUNK9-SPEC.md §6).
///
/// Substitution is a plain string Replace per fixed token — no expression language, no
/// conditional logic (Decision 5). An unknown "{{...}}" left in a stored template shouldn't be
/// reachable given SaveEmailTemplateModel/SendTicketEmailModel's own save-time validation, but
/// this renders defensively anyway: an unrecognised token is simply left as literal text, never
/// throws.
/// </summary>
[Nullref.Common.DependencyInjection.ScopedLifetime]
public class EmailRenderingService : IEmailRenderingService
{
    public (string Subject, string Body) Render(
        TenantDataContext.Entity.EmailTemplate template,
        TenantDataContext.Entity.Ticket ticket,
        TenantDataContext.Entity.Candidate candidate,
        TenantDataContext.Entity.Job job,
        TenantDataContext.Entity.Company company)
        => Render(template.Subject, template.Body, ticket, candidate, job, company);

    public (string Subject, string Body) Render(
        string subject,
        string body,
        TenantDataContext.Entity.Ticket ticket,
        TenantDataContext.Entity.Candidate candidate,
        TenantDataContext.Entity.Job job,
        TenantDataContext.Entity.Company company)
    {
        string Substitute(string text) => text
            .Replace("{{candidate.first_name}}", candidate.FirstName)
            .Replace("{{candidate.last_name}}", candidate.LastName)
            .Replace("{{job.title}}", job.Title)
            .Replace("{{company.name}}", company.Name);

        return (Substitute(subject), Substitute(body));
    }
}
