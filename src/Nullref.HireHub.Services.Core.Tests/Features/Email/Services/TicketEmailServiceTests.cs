using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

/// <summary>A capturing fake IEmailSender — TicketEmailServiceTests only needs to know Send was
/// called with the rendered text, not that a real file was written (LoggingEmailSenderTests
/// covers the placeholder's own file-writing behaviour directly).</summary>
public class FakeEmailSender : IEmailSender
{
    public List<(string ToEmail, string Subject, string Body)> Sent { get; } = [];

    public Task Send(string toEmail, string subject, string body)
    {
        Sent.Add((toEmail, subject, body));
        return Task.CompletedTask;
    }
}

/// <summary>TIER0-CHUNK9-SPEC.md §0 Decisions 7-9/12 — TicketEmailService.Send's render-send-log-
/// audit round trip, from a template and ad hoc, plus the no-email-on-file rejection.</summary>
public class TicketEmailServiceTests : TestBase
{
    private (Guid CandidateId, Guid JobId, Guid TicketId) SeedTicket(string? candidateEmail = "ada@example.com")
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = candidateEmail };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticketService = GetTicketService();
        var ticket = ticketService.Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
        }).GetAwaiter().GetResult();

        return (candidate.Id, job.Id, ticket.Id);
    }

    private (TicketEmailService Service, FakeEmailSender Sender) BuildService()
    {
        var sender = new FakeEmailSender();
        var service = GetService<TicketEmailService>(
            GetJobAuthorizationService(),
            GetService<AuditService>(),
            sender,
            new EmailRenderingService());
        return (service, sender);
    }

    [Fact]
    public async Task Send_FromATemplate_RendersTokensSendsWritesAndAudits()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var (service, sender) = BuildService();

        var templateService = GetService<EmailTemplateService>();
        var template = await templateService.Create(new SaveEmailTemplateModel
        {
            Name = "Rejection",
            Subject = "About {{job.title}}",
            Body = "Hi {{candidate.first_name}}, sorry.",
        });

        var result = await service.Send(ticketId, new SendTicketEmailModel { EmailTemplateId = template.Id });

        Assert.Equal("About Staff Engineer", result.Subject);
        Assert.Equal("Hi Ada, sorry.", result.Body);
        Assert.Equal("ada@example.com", result.ToEmail);
        Assert.Equal(template.Id, result.EmailTemplateId);

        var sent = Assert.Single(sender.Sent);
        Assert.Equal("ada@example.com", sent.ToEmail);

        using var context = OpenTenantContext();
        var row = Assert.Single(context.TicketEmail);
        Assert.Equal(ticketId, row.TicketId);
        Assert.Single(context.AuditEntry);
        Assert.Equal(AuditSubjectTypeConstants.Candidate, context.AuditEntry.Single().SubjectType);
    }

    [Fact]
    public async Task Send_AdHoc_RendersTokensAndSucceeds()
    {
        var (_, _, ticketId) = SeedTicket();
        var (service, sender) = BuildService();

        var result = await service.Send(ticketId, new SendTicketEmailModel
        {
            Subject = "Custom subject for {{job.title}}",
            Body = "Custom body for {{candidate.first_name}}",
        });

        Assert.Equal("Custom subject for Staff Engineer", result.Subject);
        Assert.Equal("Custom body for Ada", result.Body);
        Assert.Null(result.EmailTemplateId);
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task Send_AdHoc_RejectsAnUnknownToken()
    {
        var (_, _, ticketId) = SeedTicket();
        var (service, _) = BuildService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.Send(ticketId, new SendTicketEmailModel
        {
            Subject = "s",
            Body = "{{nonsense.token}}",
        }));
    }

    [Fact]
    public async Task Send_ThrowsWhenCandidateHasNoEmailOnFile()
    {
        var (_, _, ticketId) = SeedTicket(candidateEmail: null);
        var (service, _) = BuildService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Send(ticketId, new SendTicketEmailModel { Subject = "s", Body = "b" }));
    }

    [Fact]
    public async Task Send_ThrowsForAnUnknownTicket()
    {
        var (service, _) = BuildService();

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.Send(Guid.NewGuid(), new SendTicketEmailModel { Subject = "s", Body = "b" }));
    }

    [Fact]
    public async Task Send_RequiresSubjectAndBody_WhenNoEmailTemplateIdSupplied()
    {
        var (_, _, ticketId) = SeedTicket();
        var (service, _) = BuildService();

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.Send(ticketId, new SendTicketEmailModel()));
    }

    [Fact]
    public async Task List_ReturnsSentEmails_OldestFirst()
    {
        var (_, _, ticketId) = SeedTicket();
        var (service, _) = BuildService();

        await service.Send(ticketId, new SendTicketEmailModel { Subject = "first", Body = "b" });
        await service.Send(ticketId, new SendTicketEmailModel { Subject = "second", Body = "b" });

        var list = (await service.List(ticketId)).Items;

        Assert.Equal(2, list.Count);
        Assert.Equal("first", list[0].Subject);
        Assert.Equal("second", list[1].Subject);
    }

    [Fact]
    public async Task List_ReturnsEmpty_ForAnUnknownTicket()
    {
        var (service, _) = BuildService();

        var list = (await service.List(Guid.NewGuid())).Items;

        Assert.Empty(list);
    }
}
