using System.Reflection;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.InMemory.Query.Internal;
using Microsoft.EntityFrameworkCore.InMemory.Storage.Internal;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 52a guardrail 6: board signals are computed in a fixed number of queries however many tickets there are, and guardrail 1: the
/// signals service has no dependency on the demographic data context.
///
/// How queries are counted: the InMemory provider runs no SQL, so there is no command to intercept. Instead
/// <see cref="CountingQueryContextFactory"/> replaces EF's <c>IQueryContextFactory</c>, whose <c>Create()</c> runs once per query
/// EXECUTION (compiled queries are cached, but a QueryContext is created for every run). A query issued once per ticket would therefore
/// count once per ticket, which is exactly what this test must catch. What it does NOT prove is the shape of the SQL Postgres runs;
/// that was checked by hand against a scratch Postgres (see AGENTS.md, Chunk 52a).
/// </summary>
public class BoardSignalsQueryCountTests : BoardSignalsTestBase
{
    /// <summary>Counts query executions per DbContext instance. Keyed by the context (not a static or an AsyncLocal), so parallel test
    /// classes and any number of contexts never mix their counts.</summary>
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

    /// <summary>Every context of this test class counts (see <see cref="TestBase.ConfigureTenantOptions"/>); only a context a test attaches a
    /// <see cref="QueryCounter"/> to is actually counted, so seeding is never included.</summary>
    protected override void ConfigureTenantOptions(DbContextOptionsBuilder<TenantDataContextType> builder)
        => builder.ReplaceService<IQueryContextFactory, CountingQueryContextFactory>();

    private (BoardSignalsService Service, QueryCounter Counter) BuildCountingService()
    {
        var context = OpenTenantContext();
        var counter = QueryCounter.Attach(context);
        var configuration = new ServiceConfiguration(context, NullLoggerFactory.Instance, userContext);
        return (new BoardSignalsService(configuration, GetJobAuthorizationService(), new Nullref.HireHub.Services.Core.Filtering.TicketFilterEvaluator()), counter);
    }

    /// <summary>Seeds <paramref name="tickets"/> tickets, each carrying every signal family, spread over a few jobs and candidates.</summary>
    private void SeedEverySignal(int tickets, bool withColorRules = false, bool withReadiness = false)
    {
        var world = SeedWorld();
        var jobs = new[] { world.JobId, SeedJob(world), SeedJob(world) };
        if (withColorRules)
        {
            // Chunk 52d: four Tenant-shared rules in Ordinal order. The second matches a job with no ticket at all, so no rule is skipped by the
            // "everything already coloured" shortcut: the query count is one rules query plus exactly four rule queries.
            SetColorMode(BoardCardColorModeConstants.Rules);
            SeedColorRule(SeedJobView(jobs[1]), "violet", 0);
            SeedColorRule(SeedJobView(SeedJob(world, title: "no cards")), "cyan", 1);
            SeedColorRule(SeedJobView(jobs[2]), "amber", 2);
            SeedColorRule(SeedJobView(jobs[0]), "teal", 3);
        }
        var candidates = Enumerable.Range(0, Math.Max(1, tickets / 4)).Select(i => SeedCandidate($"C{i}", "Test")).ToArray();
        var interviewer = SeedUser("Ivy");
        var viewer = userContext.UserId;

        using var context = OpenTenantContext();
        var field = new TenantEntity.CustomField { Name = "License", Type = CustomFieldTypeConstants.Text, IsRequired = true };
        context.CustomField.Add(field);
        foreach (var job in jobs)
            context.JobCustomField.Add(new TenantEntity.JobCustomField { JobId = job, CustomFieldId = field.Id });
        var viewerParty = new TenantEntity.Party { StaffUserId = viewer };
        var otherParty = new TenantEntity.Party { CandidateEmail = "c@candidate.test" };
        context.Party.AddRange(viewerParty, otherParty);

        for (var i = 0; i < tickets; i++)
        {
            var candidate = candidates[i % candidates.Length];
            var ticket = new TenantEntity.Ticket
            {
                PortalToken = Guid.NewGuid().ToString("N"), Title = $"card {i}", CandidateId = candidate, JobId = jobs[i % jobs.Length],
                CurrentStageId = i % 5 == 0 ? world.NoTargetStageId : world.ActiveStageId, CurrentStageEnteredAt = Now.AddDays(-(i % 9)),
                // Chunk 52c: every third card is blocked; the blocked flag is a column on the ticket row, so it costs no query.
                BlockedReason = i % 3 == 0 ? "Waiting on the licence check" : null,
            };
            context.Ticket.Add(ticket);

            var panel = new TenantEntity.InterviewPanel { TicketId = ticket.Id, ScheduledStart = Now.AddHours(-30), ScheduledEnd = Now.AddHours(-29) };
            var upcoming = new TenantEntity.InterviewPanel { TicketId = ticket.Id, ScheduledStart = Now.AddDays(1), ScheduledEnd = Now.AddDays(1).AddHours(1) };
            var kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
            context.InterviewPanel.AddRange(panel, upcoming);
            context.InterviewKit.Add(kit);
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panel.Id, UserId = interviewer });
            context.ScorecardSubmission.Add(new TenantEntity.ScorecardSubmission
            {
                InterviewKitId = kit.Id, InterviewerUserId = interviewer, Status = ScorecardSubmissionStatusConstants.Submitted,
                OverallRecommendation = ScorecardRatingConstants.Yes,
            });
            context.FeedbackReminder.Add(new TenantEntity.FeedbackReminder { InterviewPanelId = panel.Id, UserId = interviewer, ReminderNumber = 1, SentAt = Now.AddHours(-5) });

            context.InterviewSlotOffer.Add(new TenantEntity.InterviewSlotOffer
            {
                TicketId = ticket.Id, Token = Guid.NewGuid().ToString("N"), ExpiresAt = Now.AddDays(2), CreatedByUserId = viewer,
            });
            context.Offer.Add(new TenantEntity.Offer
            {
                TicketId = ticket.Id, Status = OfferStatusConstants.Extended, StartDate = Now.AddDays(30), Token = Guid.NewGuid().ToString("N"), ExtendedAt = Now,
            });

            var conversation = new TenantEntity.Conversation { TicketId = ticket.Id, Subject = "Hi", LastMessageTimestamp = Now };
            conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = viewerParty.Id });
            conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = otherParty.Id });
            conversation.MessageList.Add(new TenantEntity.Message { SenderPartyId = otherParty.Id, Body = "hello", SentTimestamp = Now.AddHours(-1) });
            context.Conversation.Add(conversation);

            context.LegalHold.Add(new TenantEntity.LegalHold { Scope = LegalHoldScopeConstants.Ticket, ScopeId = ticket.Id, MatterRef = $"M-{i}", OpenedByUserId = viewer });
            context.AutomationRun.Add(new TenantEntity.AutomationRun
            {
                AutomationRuleId = Guid.NewGuid(), TicketId = ticket.Id, TriggeredAt = Now.AddHours(-2), ConditionPassed = true,
                TriggerKind = AutomationTriggerKindConstants.TicketCreated,
                ActionResults = [new TenantEntity.AutomationRunActionResult { ActionKind = AutomationActionKindConstants.SendEmail, Succeeded = false }],
            });
        }

        // Chunk 52c: closed cards past the company's hide setting (default 14 days) are filtered out inside query 1, so they add no rows and no queries.
        for (var i = 0; i < 5; i++)
            context.Ticket.Add(new TenantEntity.Ticket
            {
                PortalToken = Guid.NewGuid().ToString("N"), Title = $"old closed {i}", CandidateId = candidates[0], JobId = jobs[0],
                CurrentStageId = world.HiredStageId, CurrentStageEnteredAt = Now.AddDays(-60),
            });

        foreach (var candidate in candidates)
            context.CandidateNote.Add(new TenantEntity.CandidateNote { CandidateId = candidate, AuthorUserId = viewer, Body = "note" });

        if (withReadiness)
        {
            // Chunk 53a: two required credential types on every job, and a wallet (a verified BLS) for every other candidate.
            var bls = new TenantEntity.CredentialType { Name = "BLS", Category = CredentialCategoryConstants.Certification };
            var tb = new TenantEntity.CredentialType { Name = "TB test", Category = CredentialCategoryConstants.Health, SortOrder = 1 };
            context.CredentialType.AddRange(bls, tb);
            foreach (var job in jobs)
            {
                context.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = job, CredentialTypeId = bls.Id });
                context.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = job, CredentialTypeId = tb.Id });
            }

            for (var i = 0; i < candidates.Length; i++)
            {
                var email = $"c{i}@candidate.test";
                context.Candidate.Single(x => x.Id == candidates[i]).Email = email;
                var party = new TenantEntity.Party { CandidateEmail = email };
                context.Party.Add(party);
                if (i % 2 == 0)
                    context.CandidateCredential.Add(new TenantEntity.CandidateCredential
                    {
                        PartyId = party.Id, CredentialTypeId = bls.Id, Status = CandidateCredentialStatusConstants.Verified, ExpiresOn = DateOnly.FromDateTime(Now).AddDays(300),
                        DocumentId = Guid.NewGuid(), FileName = "bls.pdf", ContentType = "application/pdf", SizeBytes = 100,
                    });
            }
        }

        context.SaveChanges();
    }

    private async Task<(int Queries, int Rows)> CountQueries(int tickets, bool withColorRules = false, bool withReadiness = false, bool withDoNotReturn = false)
    {
        SignInAsAdmin();
        SeedEverySignal(tickets, withColorRules, withReadiness);
        if (withDoNotReturn)
        {
            // Chunk 67b: every job at one facility, and one Do Not Return there for the first ticket's candidate.
            var (_, facilityId) = SeedClientWithFacility("Mercy Health", "St. Mary's");
            Guid firstCandidate;
            using (var context = OpenTenantContext())
            {
                foreach (var job in context.Job)
                    job.FacilityId = facilityId;
                firstCandidate = context.Ticket.OrderBy(x => x.Id).Select(x => x.CandidateId).First();
                context.SaveChanges();
            }

            SeedEvaluatedPlacement(firstCandidate, facilityId);
        }

        var (service, counter) = BuildCountingService();

        var result = await service.ListSignals(Now);

        if (withColorRules)
            Assert.All(result.Items, x => Assert.NotNull(x.ColorRuleId));
        if (withReadiness)
            Assert.All(result.Items, x => Assert.Equal(2, x.Readiness?.Required));
        if (withDoNotReturn)
            Assert.Contains(result.Items, x => x.DoNotReturn.Count > 0);

        return (counter.Count, result.Items.Count);
    }

    [Fact]
    public async Task TheCountingHarness_ActuallyCountsQueries_IncludingOnePerTicketLoops()
    {
        // Proof that the counter is not vacuous: N single-row reads through the same factory are N executions.
        SignInAsAdmin();
        SeedEverySignal(6);
        using var context = OpenTenantContext();
        var counter = QueryCounter.Attach(context);
        var ids = await context.Ticket.AsNoTracking().Select(x => x.Id).ToListAsync();

        counter.Count = 0;
        foreach (var id in ids)
            await context.Ticket.AsNoTracking().Where(x => x.Id == id).Select(x => x.Title).FirstAsync();

        Assert.Equal(ids.Count, counter.Count);
    }

    [Fact]
    public async Task FiftyAndTwoHundredTickets_RunTheSameNumberOfQueries()
    {
        var (fiftyQueries, fiftyRows) = await CountQueries(50);
        var (twoHundredQueries, twoHundredRows) = await CountQueriesInAFreshTenant(200);

        Assert.Equal(50, fiftyRows);
        Assert.Equal(200, twoHundredRows);
        Assert.Equal(fiftyQueries, twoHundredQueries);
        Assert.InRange(fiftyQueries, 10, 40); // "about a dozen": a sanity bound, so a rewrite that explodes the count cannot pass unnoticed
    }

    /// <summary>The second measurement needs an empty tenant of its own, so it runs in a second test-class instance.</summary>
    private async Task<(int Queries, int Rows)> CountQueriesInAFreshTenant(int tickets, bool withColorRules = false, bool withReadiness = false, bool withDoNotReturn = false)
    {
        var other = new BoardSignalsQueryCountTests();
        try
        {
            return await other.CountQueries(tickets, withColorRules, withReadiness, withDoNotReturn);
        }
        finally
        {
            other.Dispose();
        }
    }

    [Fact]
    public async Task ColourRulesMode_RunsOneRulesQueryPlusOneQueryPerRule_WhateverTheTicketCount()
    {
        var (withoutRules, _) = await CountQueries(50);
        var (fiftyQueries, fiftyRows) = await CountQueriesInAFreshTenant(50, withColorRules: true);
        var (twoHundredQueries, twoHundredRows) = await CountQueriesInAFreshTenant(200, withColorRules: true);

        Assert.Equal(50, fiftyRows);
        Assert.Equal(200, twoHundredRows);
        Assert.Equal(fiftyQueries, twoHundredQueries);
        Assert.Equal(withoutRules + 1 + 4, fiftyQueries);
    }

    [Fact]
    public async Task CredentialReadiness_AddsAtMostTwoQueries_WhateverTheTicketCount()
    {
        // Chunk 53a: the requirements of the visible jobs (one query, run even when none has a requirement; Chunk 57c adds a second, the client and facility requirements) and, only when some job has one, the candidates.
        // wallets (one more). So against a board whose jobs have no requirements the cost is one query more, and never more than one query beyond that.
        var (withoutRequirements, _) = await CountQueries(50);
        var (fiftyQueries, fiftyRows) = await CountQueriesInAFreshTenant(50, withReadiness: true);
        var (twoHundredQueries, twoHundredRows) = await CountQueriesInAFreshTenant(200, withReadiness: true);

        Assert.Equal(50, fiftyRows);
        Assert.Equal(200, twoHundredRows);
        Assert.Equal(fiftyQueries, twoHundredQueries);
        Assert.Equal(withoutRequirements + 1, fiftyQueries);
    }

    [Fact]
    public async Task DoNotReturn_AddsAFixedNumberOfQueries_WhateverTheTicketCount_AndNoneWhenNoJobHasAFacility()
    {
        // Chunk 67b: one ForCandidates call (the candidates, the same-e-mail rows, the evaluations), skipped when no live ticket's job has a facility.
        var (withoutFacilities, _) = await CountQueries(50);
        var (fiftyQueries, fiftyRows) = await CountQueriesInAFreshTenant(50, withDoNotReturn: true);
        var (twoHundredQueries, twoHundredRows) = await CountQueriesInAFreshTenant(200, withDoNotReturn: true);

        Assert.Equal(50, fiftyRows);
        Assert.Equal(200, twoHundredRows);
        Assert.Equal(fiftyQueries, twoHundredQueries);
        Assert.InRange(fiftyQueries - withoutFacilities, 1, 3);
    }

    [Fact]
    public async Task ZeroTickets_IsOneQueryPlusThePermissionChecks_NotTheFullFamilySet()
    {
        SignInAsAdmin();
        var (service, counter) = BuildCountingService();

        var result = await service.ListSignals(Now);

        Assert.Empty(result.Items);
        Assert.InRange(counter.Count, 1, 10);
    }

    // ---- guardrail 1: no demographic data, ever

    [Fact]
    public void TheSignalsService_HasNoDependencyOnTheDemographicContext()
    {
        var forbidden = new[] { "Demographic" };
        var serviceType = typeof(BoardSignalsService);

        var dependencies = serviceType.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
            .Concat(serviceType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Select(f => f.FieldType))
            .Concat(serviceType.GetProperties(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Select(p => p.PropertyType))
            .ToList();

        Assert.NotEmpty(dependencies);
        Assert.DoesNotContain(dependencies, t => forbidden.Any(f => (t.FullName ?? t.Name).Contains(f, StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(dependencies, t => t.IsAssignableTo(typeof(DbContext)) && t != typeof(TenantDataContextType));
    }

    [Fact]
    public void NothingInTheBoardSignalsSlice_MentionsDemographics()
    {
        var sliceTypes = typeof(BoardSignalsService).Assembly.GetTypes()
            .Where(t => (t.Namespace ?? string.Empty).Contains(".Features.BoardSignals", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(sliceTypes);

        foreach (var type in sliceTypes)
        {
            var members = type.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Select(p => p.Name)
                .Concat(type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Select(f => f.Name));
            Assert.DoesNotContain(members, name => name.Contains("Demographic", StringComparison.OrdinalIgnoreCase) || name.Contains("Ethnic", StringComparison.OrdinalIgnoreCase) || name.Contains("SelfIdentif", StringComparison.OrdinalIgnoreCase));
        }
    }
}
