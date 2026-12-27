using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>
/// Chunk 67b: "is this clinician barred from this job's facility or client?" A facility-scoped Do Not Return blocks only that facility, a client-scoped one every facility of the client and no other client; a cleared one blocks nothing;
/// another candidate row with the same e-mail is the same person; a job without a facility record is never blocked.
/// </summary>
public class DoNotReturnLookupTests : BoardSignalsTestBase
{
    private static readonly DateTime SetOn = new(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>Records an assignment of <paramref name="candidateId"/> at <paramref name="facilityId"/> with an evaluation that holds a Do Not Return, and returns the evaluation id.</summary>
    private Guid SeedDoNotReturn(World world, Guid candidateId, Guid facilityId, DoNotReturnScopeConstants scope, bool cleared = false, bool active = true)
    {
        var ticketId = SeedTicket(world, stageId: world.HiredStageId, jobId: SeedJob(world), candidateId: candidateId);
        var assignmentId = SeedAssignment(ticketId, new DateOnly(2026, 1, 5), new DateOnly(2026, 4, 5));
        using var context = OpenTenantContext();
        context.Assignment.Single(x => x.Id == assignmentId).FacilityId = facilityId;
        var evaluation = new TenantEntity.AssignmentEvaluation
        {
            AssignmentId = assignmentId, Source = AssignmentEvaluationSourceConstants.Staff, DoNotReturn = active && !cleared, DoNotReturnScope = scope,
            DoNotReturnSetAt = SetOn, DoNotReturnSetByUserId = Guid.NewGuid(), RecordedByUserId = Guid.NewGuid(), RecordedAt = SetOn,
            DoNotReturnClearedAt = cleared ? SetOn.AddDays(3) : null,
        };
        context.AssignmentEvaluation.Add(evaluation);
        context.SaveChanges();
        return evaluation.Id;
    }

    /// <summary>A ticket for <paramref name="candidateId"/> on a new job at <paramref name="facilityId"/> (null: a job with no facility record).</summary>
    private Guid TicketAt(World world, Guid? facilityId, Guid? candidateId = null)
    {
        var jobId = SeedJob(world);
        if (facilityId != null)
        {
            using var context = OpenTenantContext();
            var job = context.Job.Single(x => x.Id == jobId);
            job.FacilityId = facilityId;
            context.SaveChanges();
        }

        return SeedTicket(world, jobId: jobId, candidateId: candidateId);
    }

    private (Guid ClientId, Guid FacilityId) AnotherFacilityOfClient(Guid clientId, string name)
    {
        using var context = OpenTenantContext();
        var facility = new TenantEntity.Facility { ClientId = clientId, Name = name };
        context.Facility.Add(facility);
        context.SaveChanges();
        return (clientId, facility.Id);
    }

    [Fact]
    public async Task FacilityScope_BlocksOnlyThatFacility_NotASiblingFacilityOfTheSameClient()
    {
        var world = SeedWorld();
        var (clientId, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var (_, northSide) = AnotherFacilityOfClient(clientId, "Mercy North");
        var evaluationId = SeedDoNotReturn(world, world.CandidateId, stMarys, DoNotReturnScopeConstants.Facility);

        var blocked = await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, stMarys));
        var sibling = await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, northSide));

        var hit = Assert.Single(blocked);
        Assert.Equal(evaluationId, hit.EvaluationId);
        Assert.Equal(DoNotReturnScopeConstants.Facility, hit.Scope);
        Assert.Equal(stMarys, hit.FacilityId);
        Assert.Equal("St. Mary's", hit.FacilityName);
        Assert.Equal(clientId, hit.ClientId);
        Assert.Equal("Mercy Health", hit.ClientName);
        Assert.Equal(SetOn, hit.SetAt);
        Assert.Empty(sibling);
    }

    [Fact]
    public async Task ClientScope_BlocksEveryFacilityOfTheClient_AndNotAnotherClient()
    {
        var world = SeedWorld();
        var (clientId, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var (_, northSide) = AnotherFacilityOfClient(clientId, "Mercy North");
        var (_, otherClientFacility) = SeedClientWithFacility("Sutter Health", "Sutter General");
        SeedDoNotReturn(world, world.CandidateId, stMarys, DoNotReturnScopeConstants.Client);

        Assert.Single(await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, stMarys)));
        Assert.Single(await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, northSide)));
        Assert.Empty(await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, otherClientFacility)));
    }

    [Fact]
    public async Task AClearedDoNotReturn_BlocksNothing()
    {
        var world = SeedWorld();
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        SeedDoNotReturn(world, world.CandidateId, stMarys, DoNotReturnScopeConstants.Facility, cleared: true);
        SeedDoNotReturn(world, world.CandidateId, stMarys, DoNotReturnScopeConstants.Client, active: false);

        var ticketId = TicketAt(world, stMarys);

        Assert.Empty(await DoNotReturnLookup.ForTicket(OpenTenantContext(), ticketId));
        Assert.Empty(await DoNotReturnLookup.ForCandidates(OpenTenantContext(), [world.CandidateId]));
    }

    [Fact]
    public async Task AJobWithoutAFacilityRecord_IsNeverBlocked()
    {
        var world = SeedWorld();
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        SeedDoNotReturn(world, world.CandidateId, stMarys, DoNotReturnScopeConstants.Client);

        Assert.Empty(await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, null)));
        Assert.Empty(await DoNotReturnLookup.ForTicket(OpenTenantContext(), Guid.NewGuid()));
    }

    [Fact]
    public async Task ASecondCandidateRowWithTheSameEmail_IsTheSamePerson_AndIsBlocked()
    {
        var world = SeedWorld();
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        Guid duplicateId, strangerId;
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == world.CandidateId).Email = "ada@example.test";
            var duplicate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "  ADA@Example.test " };
            var stranger = new TenantEntity.Candidate { FirstName = "Grace", LastName = "Hopper", Email = "grace@example.test" };
            var noEmail = new TenantEntity.Candidate { FirstName = "No", LastName = "Email" };
            context.Candidate.AddRange(duplicate, stranger, noEmail);
            context.SaveChanges();
            duplicateId = duplicate.Id;
            strangerId = stranger.Id;
        }

        SeedDoNotReturn(world, world.CandidateId, stMarys, DoNotReturnScopeConstants.Facility);

        Assert.Single(await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, stMarys, duplicateId)));
        Assert.Empty(await DoNotReturnLookup.ForTicket(OpenTenantContext(), TicketAt(world, stMarys, strangerId)));
    }

    [Fact]
    public async Task ForCandidates_ReturnsTheHitsOfEachCandidate_NewestFirst_AndLeavesOthersOut()
    {
        var world = SeedWorld();
        var (clientId, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var (_, northSide) = AnotherFacilityOfClient(clientId, "Mercy North");
        Guid other;
        using (var context = OpenTenantContext())
        {
            var grace = new TenantEntity.Candidate { FirstName = "Grace", LastName = "Hopper", Email = "grace@example.test" };
            context.Candidate.Add(grace);
            context.SaveChanges();
            other = grace.Id;
        }

        var older = SeedDoNotReturn(world, world.CandidateId, stMarys, DoNotReturnScopeConstants.Facility);
        var newer = SeedDoNotReturn(world, world.CandidateId, northSide, DoNotReturnScopeConstants.Facility);
        using (var context = OpenTenantContext())
        {
            context.AssignmentEvaluation.Single(x => x.Id == newer).DoNotReturnSetAt = SetOn.AddDays(10);
            context.SaveChanges();
        }

        var result = await DoNotReturnLookup.ForCandidates(OpenTenantContext(), [world.CandidateId, other]);

        var hits = Assert.Single(result).Value;
        Assert.Equal([newer, older], hits.Select(x => x.EvaluationId).ToList());
        Assert.False(result.ContainsKey(other));
        Assert.Empty(await DoNotReturnLookup.ForCandidates(OpenTenantContext(), []));
    }

    [Fact]
    public void Matches_And_Message_FollowTheScope()
    {
        var facilityId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var facilityHit = new DoNotReturnHit(Guid.NewGuid(), DoNotReturnScopeConstants.Facility, facilityId, "St. Mary's", clientId, "Mercy Health", SetOn);
        var clientHit = facilityHit with { Scope = DoNotReturnScopeConstants.Client };

        Assert.True(DoNotReturnLookup.Matches(facilityHit, facilityId, clientId));
        Assert.False(DoNotReturnLookup.Matches(facilityHit, Guid.NewGuid(), clientId));
        Assert.False(DoNotReturnLookup.Matches(facilityHit, null, null));
        Assert.True(DoNotReturnLookup.Matches(clientHit, Guid.NewGuid(), clientId));
        Assert.False(DoNotReturnLookup.Matches(clientHit, facilityId, Guid.NewGuid()));
        Assert.False(DoNotReturnLookup.Matches(clientHit, facilityId, null));

        Assert.Equal("Do Not Return at St. Mary's (facility), set 2026-09-12.", DoNotReturnLookup.Message(facilityHit));
        Assert.Equal("Do Not Return at any Mercy Health facility (client), set 2026-09-12.", DoNotReturnLookup.Message(clientHit));
        Assert.Equal("Do Not Return at any facility of the client (client), set 2026-09-12.", DoNotReturnLookup.Message(clientHit with { ClientName = null }));
    }
}
