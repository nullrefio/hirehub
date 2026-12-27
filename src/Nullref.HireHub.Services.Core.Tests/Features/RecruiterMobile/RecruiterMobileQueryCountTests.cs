using Microsoft.EntityFrameworkCore.InMemory.Query.Internal;
using Microsoft.EntityFrameworkCore.InMemory.Storage.Internal;
using Microsoft.EntityFrameworkCore.Query;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>
/// The recruiter aggregates run a fixed number of tenant-database queries however much data there is (no N+1), which is what keeps them under the 300 ms
/// budget of MOBILE-APP-PLAN.md section 9. Counting works as in <c>BoardSignalsQueryCountTests</c>: a counting <c>IQueryContextFactory</c> counts query
/// executions per DbContext, and only a context a test attaches a counter to is counted. Each test measures a small data set, adds a much larger one to the
/// same tenant and measures again: the two counts must be equal. (Permission lookups against the admin database are not tenant queries and are not counted.)
/// </summary>
public class RecruiterMobileQueryCountTests : RecruiterMobileTestBase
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
                Interlocked.Increment(ref counter.Count);
        }
    }

#pragma warning disable EF1001 // see BoardSignalsQueryCountTests: subclassing EF's own factory is the only way to count executions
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

    private (ServiceConfiguration Configuration, QueryCounter Counter) Counting()
    {
        var context = OpenTenantContext();
        var counter = QueryCounter.Attach(context);
        return (new ServiceConfiguration(context, NullLoggerFactory.Instance, userContext), counter);
    }

    private sealed class Fixture
    {
        public World World = null!;
        public Guid Me;
        public Guid CandidateId;
        public List<Guid> Jobs = [];
    }

    private Fixture Start()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage,
            PermissionConstants.ApproveOffer, PermissionConstants.EditCandidates);
        SetRecruiter(world.JobId, me);
        var fixture = new Fixture { World = world, Me = me, CandidateId = world.CandidateId, Jobs = [world.JobId] };
        for (var i = 0; i < 2; i++)
        {
            var job = SeedJob(world, title: $"Extra {i}");
            SetRecruiter(job, me);
            fixture.Jobs.Add(job);
        }

        return fixture;
    }

    /// <summary>Adds <paramref name="count"/> candidates with a ticket each, a note and contact log, a transition, an unread conversation and an owed scorecard.</summary>
    private void Grow(Fixture fixture, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var candidate = SeedCandidateWith($"First{Guid.NewGuid():N}"[..14], $"Last{i}", $"c{Guid.NewGuid():N}@x.test", $"555{i:D7}", "tag");
            var ticket = SeedTicketAt(fixture.World, Now.AddHours(-i - 1), enteredAt: Now.AddDays(-(i % 9)), jobId: fixture.Jobs[i % fixture.Jobs.Count], candidateId: candidate,
                blockedReason: i % 3 == 0 ? "Waiting" : null);
            SeedNote(candidate, fixture.Me, $"note {i}", Now.AddHours(-i), i % 2 == 0 ? CandidateNoteKindConstants.Call : CandidateNoteKindConstants.Note,
                i % 2 == 0 ? CandidateContactOutcomeConstants.Connected : null);
            SeedTransition(ticket, null, fixture.World.ActiveStageId, Now.AddHours(-i - 1));
            SeedPanel(ticket, Now.AddDays(-1), [fixture.Me]);
            var email = $"cand{i}@example.com";
            var conversation = SeedConversation(ticket, email, fixture.Me);
            SeedMessage(conversation, email, null, "hello", Now.AddHours(-1));
        }
    }

    private async Task AssertConstantQueries(Func<Fixture, Task<int>> measure, int minimum, int maximum)
    {
        var fixture = Start();
        Grow(fixture, 6);
        var small = await measure(fixture);

        Grow(fixture, 60);
        var large = await measure(fixture);

        Assert.Equal(small, large);
        Assert.InRange(small, minimum, maximum);
    }

    [Fact]
    public async Task TheCountingHarness_ActuallyCountsQueries()
    {
        var fixture = Start();
        Grow(fixture, 4);
        using var context = OpenTenantContext();
        var counter = QueryCounter.Attach(context);
        var ids = await context.Ticket.AsNoTracking().Select(x => x.Id).ToListAsync();

        counter.Count = 0;
        foreach (var id in ids)
            await context.Ticket.AsNoTracking().Where(x => x.Id == id).Select(x => x.Title).FirstAsync();

        Assert.Equal(ids.Count, counter.Count);
    }

    [Fact]
    public Task Today_RunsTheSameNumberOfQueries_WhateverTheDataSize() => AssertConstantQueries(async _ =>
    {
        var (configuration, counter) = Counting();
        var service = new RecruiterTodayService(configuration, GetJobAuthorizationService(), BuildUserAccounts(), BuildOfferService());

        var today = await service.GetAt(Now, null);

        Assert.NotEmpty(today.NewApplicants);
        return counter.Count;
    }, 5, 40);

    [Fact]
    public Task Jobs_RunTheSameNumberOfQueries_WhateverTheDataSize() => AssertConstantQueries(async _ =>
    {
        var (configuration, counter) = Counting();
        var service = new RecruiterJobService(configuration, GetJobAuthorizationService(), BuildUserAccounts());

        var jobs = await service.List();

        Assert.Equal(3, jobs.Items.Count);
        return counter.Count;
    }, 3, 15);

    [Fact]
    public Task Board_RunsTheSameNumberOfQueries_WhateverTheDataSize() => AssertConstantQueries(async fixture =>
    {
        var (configuration, counter) = Counting();
        var service = new RecruiterJobService(configuration, GetJobAuthorizationService(), BuildUserAccounts());

        var board = await service.GetBoardAt(Now, fixture.World.JobId, null, 1);

        Assert.NotEmpty(board.Cards);
        return counter.Count;
    }, 3, 15);

    [Fact]
    public Task Interviews_RunTheSameNumberOfQueries_WhateverTheDataSize() => AssertConstantQueries(async _ =>
    {
        var (configuration, counter) = Counting();
        var service = new RecruiterInterviewService(configuration);

        var result = await service.ListAt(Now, new MobileInterviewsQueryModel { From = Now.AddDays(-3), To = Now.AddDays(1) });

        Assert.NotEmpty(result.Items);
        Assert.NotEmpty(result.ScorecardsDue);
        return counter.Count;
    }, 3, 12);

    [Fact]
    public Task Approvals_RunTheSameNumberOfQueries_WhateverTheDataSize() => AssertConstantQueries(async fixture =>
    {
        using (var context = OpenTenantContext())
        {
            var withOffer = context.Offer.Select(o => o.TicketId).ToHashSet();
            foreach (var ticket in context.Ticket.Where(t => !withOffer.Contains(t.Id)).ToList())
                context.Offer.Add(new TenantEntity.Offer
                {
                    TicketId = ticket.Id, Status = OfferStatusConstants.PendingApproval, CompensationAmount = 100000m, CompensationCurrency = "USD",
                    StartDate = Now.AddDays(30), SubmittedForApprovalAt = Now.AddDays(-1),
                });
            foreach (var jobId in fixture.Jobs.Where(j => !context.Opening.Any(o => o.JobId == j)))
                context.Opening.Add(new TenantEntity.Opening { JobId = jobId, OpeningCode = $"OPN-{Guid.NewGuid():N}"[..20] });
            context.SaveChanges();
        }

        var (configuration, counter) = Counting();
        var service = new RecruiterApprovalService(configuration, GetJobAuthorizationService(), BuildUserAccounts(), BuildOfferService(), BuildJobService(),
            GetService<Nullref.HireHub.Services.Core.Features.JobKickoff.Services.JobKickoffService>());

        var result = await service.List();

        Assert.NotEmpty(result.Offers);
        return counter.Count;
    }, 4, 20);

    [Fact]
    public Task Search_RunsTheSameNumberOfQueries_WhateverTheDataSize() => AssertConstantQueries(async _ =>
    {
        var (configuration, counter) = Counting();
        var service = new RecruiterCandidateService(configuration, GetJobAuthorizationService(), BuildUserAccounts(), GetService<AuditService>(), ResumeStorage);

        var page = await service.Search("tag", 1);

        Assert.NotEmpty(page.Items);
        return counter.Count;
    }, 1, 10);

    [Fact]
    public async Task Card_AndTimeline_RunTheSameNumberOfQueries_WhateverTheDataSize()
    {
        var fixture = Start();
        // One candidate with many applications, notes, transitions, emails and messages.
        async Task<(int Card, int Timeline)> Measure()
        {
            var (configuration, counter) = Counting();
            var service = new RecruiterCandidateService(configuration, GetJobAuthorizationService(), BuildUserAccounts(), GetService<AuditService>(), ResumeStorage);
            var card = await service.Get(fixture.CandidateId);
            var afterCard = counter.Count;
            var timeline = await service.GetTimeline(fixture.CandidateId, 1);
            Assert.NotEmpty(card.Applications);
            Assert.NotEmpty(timeline.Items);
            return (afterCard, counter.Count - afterCard);
        }

        void Add(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var ticket = SeedTicketAt(fixture.World, Now.AddHours(-i - 1), jobId: fixture.Jobs[i % fixture.Jobs.Count]);
                SeedNote(fixture.CandidateId, fixture.Me, $"note {i}", Now.AddMinutes(-i));
                SeedTransition(ticket, null, fixture.World.ActiveStageId, Now.AddHours(-i - 1), actor: fixture.Me);
                var conversation = SeedConversation(ticket, $"ada{i}@example.com", fixture.Me);
                SeedMessage(conversation, $"ada{i}@example.com", null, "hello", Now.AddMinutes(-i));
            }
        }

        Add(RecruiterCandidateService.CardNoteCount + 2); // past the card note cap, where the notes total costs one more query
        var small = await Measure();
        Add(40);
        var large = await Measure();

        Assert.Equal(small, large);
        Assert.InRange(small.Card, 5, 20);
        Assert.InRange(small.Timeline, 5, 20);
    }
}
