using Microsoft.EntityFrameworkCore.InMemory.Query.Internal;
using Microsoft.EntityFrameworkCore.InMemory.Storage.Internal;
using Microsoft.EntityFrameworkCore.Query;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 52f: the flow reports load the job's transitions in ONE query and replay them in memory, so the number of queries is fixed however many
/// tickets or days there are. Queries are counted the way <c>BoardSignalsQueryCountTests</c> counts them (a replaced <c>IQueryContextFactory</c>, whose
/// <c>Create()</c> runs once per query execution); see that class for what this does and does not prove.
/// </summary>
public class StageFlowQueryCountTests : TestBase
{
    private sealed class QueryCounter
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DbContext, QueryCounter> Counters = new();
        public int Count;

        public static QueryCounter Attach(DbContext context)
        {
            var counter = new QueryCounter();
            Counters.Add(context, counter);
            return counter;
        }

        public static void Record(DbContext context)
        {
            if (Counters.TryGetValue(context, out var counter))
            {
                Interlocked.Increment(ref counter.Count);
            }
        }
    }

#pragma warning disable EF1001 // InMemoryQueryContextFactory is EF's own implementation, in an Internal namespace; subclassing it is the only way to count executions
    private sealed class CountingQueryContextFactory(QueryContextDependencies dependencies, IInMemoryStoreProvider storeProvider)
        : InMemoryQueryContextFactory(dependencies, storeProvider)
    {
        public override QueryContext Create()
        {
            QueryCounter.Record(dependencies.CurrentContext.Context);
            return base.Create();
        }
    }
#pragma warning restore EF1001

    protected override void ConfigureTenantOptions(DbContextOptionsBuilder<TenantDataContextType> builder)
        => builder.ReplaceService<IQueryContextFactory, CountingQueryContextFactory>();

    private (Guid JobId, Guid StageId) SeedJobWithTickets(int tickets)
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        var stage = new TenantEntity.PipelineStage
        {
            PipelineId = pipeline.Id, Name = "Screen", Ordinal = 0, Kind = StageKindConstants.Active, TargetDays = 3, Milestone = StageMilestoneConstants.Applied,
        };
        var hired = new TenantEntity.PipelineStage
        {
            PipelineId = pipeline.Id, Name = "Hired", Ordinal = 1, Kind = StageKindConstants.Hired, Milestone = StageMilestoneConstants.Applied,
        };
        context.PipelineStage.AddRange(stage, hired);
        var job = new TenantEntity.Job { Title = "Nurse", PipelineId = pipeline.Id };
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Job.Add(job);
        context.Candidate.Add(candidate);

        var start = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < tickets; i++)
        {
            var ticket = new TenantEntity.Ticket
            {
                PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = candidate.Id, JobId = job.Id,
                CurrentStageId = hired.Id, CurrentStageEnteredAt = start.AddDays(2),
            };
            context.Ticket.Add(ticket);
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, ToStageId = stage.Id, OccurredAt = start });
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticket.Id, FromStageId = stage.Id, ToStageId = hired.Id, OccurredAt = start.AddDays(2) });
        }

        context.SaveChanges();
        return (job.Id, stage.Id);
    }

    private (AnalyticsService Service, QueryCounter Counter) BuildCountingService()
    {
        var context = OpenTenantContext();
        var counter = QueryCounter.Attach(context);
        var configuration = new ServiceConfiguration(context, NullLoggerFactory.Instance, userContext);
        return (new AnalyticsService(configuration, GetJobAuthorizationService()), counter);
    }

    [Fact]
    public async Task GetStageFlow_UsesAFixedNumberOfQueries_HoweverManyTicketsThereAre()
    {
        var counts = new List<int>();
        foreach (var tickets in new[] { 5, 60 })
        {
            var (jobId, _) = SeedJobWithTickets(tickets);
            var (service, counter) = BuildCountingService();

            var report = await service.GetStageFlow(jobId, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 10));

            Assert.Equal(tickets, report.TicketCount);
            counts.Add(counter.Count);
        }

        Assert.Equal(counts[0], counts[1]);
        Assert.Equal(3, counts[0]); // the job, its pipeline's stages, and the one transitions query
    }

    [Fact]
    public async Task GetStageDurations_UsesAFixedNumberOfQueries_HoweverManyTicketsThereAre()
    {
        var counts = new List<int>();
        foreach (var tickets in new[] { 5, 60 })
        {
            var (jobId, stageId) = SeedJobWithTickets(tickets);
            var (service, counter) = BuildCountingService();

            var report = await service.GetStageDurations(jobId, stageId, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 10));

            Assert.Equal(tickets, report.StayCount);
            counts.Add(counter.Count);
        }

        Assert.Equal(counts[0], counts[1]);
        Assert.Equal(3, counts[0]); // the job, the stage, and the one transitions query
    }
}
