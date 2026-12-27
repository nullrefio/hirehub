using Nullref.HireHub.Services.Core.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

/// <summary>TIER0-CHUNK9-SPEC.md §6 — pure token substitution, no I/O. Every fixed token
/// substitutes correctly, and an unknown token left in a (defensively, shouldn't-be-reachable)
/// stored template does not throw.</summary>
public class EmailRenderingServiceTests
{
    private static (TenantEntity.Ticket Ticket, TenantEntity.Candidate Candidate, TenantEntity.Job Job, TenantEntity.Company Company) BuildEntities()
        => (
            new TenantEntity.Ticket(),
            new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" },
            new TenantEntity.Job { Title = "Staff Engineer" },
            new TenantEntity.Company { Name = "Acme Corp" });

    [Fact]
    public void Render_SubstitutesEveryFixedToken()
    {
        var service = new EmailRenderingService();
        var (ticket, candidate, job, company) = BuildEntities();
        var template = new TenantEntity.EmailTemplate
        {
            Name = "T",
            Subject = "Update on {{job.title}} at {{company.name}}",
            Body = "Dear {{candidate.first_name}} {{candidate.last_name}}, thanks for applying to {{company.name}}.",
        };

        var (subject, body) = service.Render(template, ticket, candidate, job, company);

        Assert.Equal("Update on Staff Engineer at Acme Corp", subject);
        Assert.Equal("Dear Ada Lovelace, thanks for applying to Acme Corp.", body);
    }

    [Fact]
    public void Render_AdHocStringOverload_SubstitutesTheSameWay()
    {
        var service = new EmailRenderingService();
        var (ticket, candidate, job, company) = BuildEntities();

        var (subject, body) = service.Render("Hi {{candidate.first_name}}", "Re: {{job.title}}", ticket, candidate, job, company);

        Assert.Equal("Hi Ada", subject);
        Assert.Equal("Re: Staff Engineer", body);
    }

    /// <summary>Defensive: an unknown token shouldn't be reachable given save-time validation,
    /// but rendering must not throw if one somehow ends up stored — it's left as literal text.</summary>
    [Fact]
    public void Render_LeavesAnUnknownTokenAsLiteralText_DoesNotThrow()
    {
        var service = new EmailRenderingService();
        var (ticket, candidate, job, company) = BuildEntities();
        var template = new TenantEntity.EmailTemplate { Name = "T", Subject = "Hi {{candidate.middle_name}}", Body = "b" };

        var (subject, _) = service.Render(template, ticket, candidate, job, company);

        Assert.Equal("Hi {{candidate.middle_name}}", subject);
    }
}
