using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>Chunk 46e: the staff API's ticket carries where the application came from and what the integration client's own form
/// collected (the Angular ticket shows it read-only as "Submitted via {client}").</summary>
public class TicketServiceIntegrationFieldsTests : TestBase
{
    private (Guid Native, Guid FromClient, Guid ClientId) Seed()
    {
        SignInAsAdmin();
        var clientId = SeedIntegrationClient("board-a", "Board A");
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).First().Id;
        var job = new TenantEntity.Job { Title = "Nurse", PipelineId = pipelineId };
        context.Job.Add(job);

        TenantEntity.Ticket Make(string name, Action<TenantEntity.Ticket>? change = null)
        {
            var candidate = new TenantEntity.Candidate { FirstName = name, LastName = "Applicant", Email = $"{Guid.NewGuid():N}@example.com" };
            context.Candidate.Add(candidate);
            var ticket = new TenantEntity.Ticket
            {
                Title = name, CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = stageId,
                CurrentStageEnteredAt = DateTime.UtcNow, PortalToken = Guid.NewGuid().ToString("N"),
            };
            change?.Invoke(ticket);
            context.Ticket.Add(ticket);
            return ticket;
        }

        var native = Make("Native");
        var fromClient = Make("Client", t =>
        {
            t.IntegrationClientId = clientId;
            t.Source = "Board A / Indeed";
            t.ExternalSubmission = new TenantEntity.TicketExternalSubmission
            {
                CoverLetter = "Hello",
                SubmittedAt = new DateTime(2026, 9, 29, 13, 58, 0, DateTimeKind.Utc),
                SupplementalAnswers = [new TenantEntity.TicketExternalAnswer { Question = "Compact licence?", Answer = "Yes" }],
            };
        });
        context.SaveChanges();
        return (native.Id, fromClient.Id, clientId);
    }

    private static void AssertClientTicket(TicketModel ticket, Guid clientId)
    {
        Assert.Equal(clientId, ticket.IntegrationClientId);
        Assert.Equal("Board A", ticket.IntegrationClientName);
        Assert.Equal("Board A / Indeed", ticket.Source);
        Assert.Equal("Hello", ticket.ExternalSubmission!.CoverLetter);
        Assert.Equal(DateTimeKind.Utc, ticket.ExternalSubmission.SubmittedAt.Kind);
        var answer = Assert.Single(ticket.ExternalSubmission.SupplementalAnswers);
        Assert.Equal(("Compact licence?", "Yes"), (answer.Question, answer.Answer));
    }

    private static void AssertNativeTicket(TicketModel ticket)
    {
        Assert.Null(ticket.IntegrationClientId);
        Assert.Null(ticket.IntegrationClientName);
        Assert.Null(ticket.ExternalSubmission);
        Assert.Null(ticket.Source);
    }

    [Fact]
    public async Task Get_CarriesTheClientNameAndSubmission_OnlyForAnIntegrationTicket()
    {
        var (native, fromClient, clientId) = Seed();
        var service = GetTicketService();

        AssertClientTicket(await service.Get(fromClient), clientId);
        AssertNativeTicket(await service.Get(native));
    }

    [Fact]
    public async Task ListBoard_And_List_CarryTheSameFields()
    {
        var (native, fromClient, clientId) = Seed();
        var service = GetTicketService();

        var board = (await service.ListBoard()).Items;
        var list = (await service.List(new TicketListQueryModel { PageNumber = 1, PageSize = 50 })).Items;

        foreach (var items in new[] { board, list })
        {
            AssertClientTicket(items.Single(x => x.Id == fromClient), clientId);
            AssertNativeTicket(items.Single(x => x.Id == native));
        }
    }
}
