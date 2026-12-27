using Microsoft.EntityFrameworkCore.InMemory.Query.Internal;
using Microsoft.EntityFrameworkCore.InMemory.Storage.Internal;
using Microsoft.EntityFrameworkCore.Query;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 66a: the bench is read with a fixed number of queries, however many people there are (availability rows, the candidate records of those e-mails, the live assignments, and the two licence-map reads). Queries are counted the way
/// <see cref="StageFlowQueryCountTests"/> counts them (a replaced <c>IQueryContextFactory</c>), see that class for what this does and does not prove.
/// </summary>
public class SupplyDemandQueryCountTests : SupplyDemandTestBase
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

    [Fact]
    public async Task TheBench_IsReadWithAFixedNumberOfQueries_HoweverManyPeopleThereAre()
    {
        var counts = new List<int>();
        foreach (var people in new[] { 3, 40 })
        {
            Bench(people, $"c{people}x", ["ICU"], StateLicenceName, "OR", ["OR"]);
            var context = OpenTenantContext();
            var counter = QueryCounter.Attach(context);

            var snapshot = await BenchEngine.Load(context, Today, 30, Now);

            Assert.True(snapshot.OnBench.Count >= people);
            counts.Add(counter.Count);
        }

        Assert.Equal(counts[0], counts[1]);
        Assert.Equal(5, counts[0]); // availability rows, candidate records, live assignments, then the licence map's candidates and credentials
    }
}
