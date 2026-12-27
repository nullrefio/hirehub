namespace Nullref.HireHub.Services.Core.Features.Offer.Services;

public interface IOfferLetterRenderingService
{
    /// <summary>Renders a stored OfferLetterTemplate's Subject/Body against OfferLetterTokens'
    /// fixed token set (TIER0-CHUNK11B-SPEC.md §0 Decision 6). Pure string substitution — no
    /// IServiceConfiguration/database access of its own; callers pass in the already-loaded
    /// entities.</summary>
    (string Subject, string Body) Render(
        TenantDataContext.Entity.OfferLetterTemplate template,
        TenantDataContext.Entity.Offer offer,
        TenantDataContext.Entity.Ticket ticket,
        TenantDataContext.Entity.Candidate candidate,
        TenantDataContext.Entity.Job job,
        TenantDataContext.Entity.Company company);
}

/// <summary>
/// Kept deliberately separate from IEmailRenderingService — different token set, different
/// entity (TIER0-CHUNK11B-SPEC.md §0 Decision 6) — small, pure, and easily unit-tested on its
/// own, the same "pure, no I/O" shape IEmailRenderingService already established in Chunk 9.
///
/// Substitution is a plain string Replace per fixed token — no expression language, no
/// conditional logic. An unknown "{{...}}" left in a stored template shouldn't be reachable given
/// SaveOfferLetterTemplateModel's own save-time validation, but this renders defensively anyway:
/// an unrecognised token is simply left as literal text, never throws.
/// </summary>
[Nullref.Common.DependencyInjection.ScopedLifetime]
public class OfferLetterRenderingService : IOfferLetterRenderingService
{
    public (string Subject, string Body) Render(
        TenantDataContext.Entity.OfferLetterTemplate template,
        TenantDataContext.Entity.Offer offer,
        TenantDataContext.Entity.Ticket ticket,
        TenantDataContext.Entity.Candidate candidate,
        TenantDataContext.Entity.Job job,
        TenantDataContext.Entity.Company company)
    {
        string Substitute(string text) => text
            .Replace("{{candidate.first_name}}", candidate.FirstName)
            .Replace("{{candidate.last_name}}", candidate.LastName)
            .Replace("{{job.title}}", job.Title)
            .Replace("{{company.name}}", company.Name)
            .Replace("{{offer.compensation}}", $"{offer.CompensationAmount:N2} {offer.CompensationCurrency}")
            .Replace("{{offer.start_date}}", offer.StartDate.ToString("yyyy-MM-dd"));

        return (Substitute(template.Subject), Substitute(template.Body));
    }
}
