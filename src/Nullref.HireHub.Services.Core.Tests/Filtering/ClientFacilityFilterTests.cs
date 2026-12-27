using System.ComponentModel.DataAnnotations;
using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.Services.Core.Tests.Filtering;

/// <summary>
/// Chunk 57b: the <c>ClientId</c> and <c>FacilityId</c> filter fields. Both describe the ticket's JOB (Ticket.Job.FacilityId, and the facility's client), so a saved view "all of Mercy Health" keeps every ticket on
/// a job at any Mercy facility. A job with no facility has neither: Equals / In never match it, IsNull does. Run against real rows in the InMemory provider, like <see cref="TicketFilterEvaluatorTests"/>.
/// </summary>
public class ClientFacilityFilterTests : TestBase
{
    private readonly ITicketFilterEvaluator _evaluator = new TicketFilterEvaluator();
    private readonly Guid _mercyId, _mercyNorth, _mercySouth, _stMaryId, _stMaryMain;
    private readonly Guid _onNorth, _onSouth, _onStMary, _onNoFacility;

    public ClientFacilityFilterTests()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.OrderBy(x => x.Ordinal).First().Id;

        var mercy = new TenantEntity.Client { Name = "Mercy Health" };
        var stMary = new TenantEntity.Client { Name = "St Mary" };
        var north = new TenantEntity.Facility { ClientId = mercy.Id, Name = "Mercy North" };
        var south = new TenantEntity.Facility { ClientId = mercy.Id, Name = "Mercy South" };
        var main = new TenantEntity.Facility { ClientId = stMary.Id, Name = "St Mary Main" };
        context.Client.AddRange(mercy, stMary);
        context.Facility.AddRange(north, south, main);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);

        TenantEntity.Job NewJob(string title, Guid? facilityId) => new() { Title = title, PipelineId = pipelineId, FacilityId = facilityId };
        var jobs = new[] { NewJob("North", north.Id), NewJob("South", south.Id), NewJob("Main", main.Id), NewJob("None", null) };
        context.Job.AddRange(jobs);
        context.SaveChanges();

        Guid Ticket(TenantEntity.Job job)
        {
            var ticket = new TenantEntity.Ticket { PortalToken = OpaqueTokenGenerator.Generate(), Title = job.Title, CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = stageId };
            context.Ticket.Add(ticket);
            context.SaveChanges();
            return ticket.Id;
        }

        (_onNorth, _onSouth, _onStMary, _onNoFacility) = (Ticket(jobs[0]), Ticket(jobs[1]), Ticket(jobs[2]), Ticket(jobs[3]));
        (_mercyId, _mercyNorth, _mercySouth, _stMaryId, _stMaryMain) = (mercy.Id, north.Id, south.Id, stMary.Id, main.Id);
    }

    private static FilterNodeModel Compare(FilterFieldConstants field, FilterOperatorConstants op, string? value = null)
        => new() { NodeType = FilterNodeTypeConstants.Compare, Field = field, Operator = op, Value = value };

    private List<Guid> Ids(FilterNodeModel node)
    {
        using var context = OpenTenantContext();
        return _evaluator.Apply(context.Ticket.AsNoTracking(), node, context).GetAwaiter().GetResult().Select(x => x.Id).OrderBy(x => x).ToList();
    }

    private static List<Guid> Sorted(params Guid[] ids) => ids.OrderBy(x => x).ToList();

    [Fact]
    public void ClientId_Equals_KeepsEveryTicketAtAnyFacilityOfTheClient()
        => Assert.Equal(Sorted(_onNorth, _onSouth), Ids(Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.Equals, _mercyId.ToString())));

    [Fact]
    public void ClientId_NotEquals_KeepsOtherClientsAndJobsWithoutAFacility()
        => Assert.Equal(Sorted(_onStMary, _onNoFacility), Ids(Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.NotEquals, _mercyId.ToString())));

    [Fact]
    public void ClientId_In_KeepsTicketsOfEitherClient()
        => Assert.Equal(Sorted(_onNorth, _onSouth, _onStMary), Ids(Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.In, $"{_mercyId},{_stMaryId}")));

    [Fact]
    public void ClientId_IsNull_KeepsTheJobWithoutAFacility_AndIsNotNullTheRest()
    {
        Assert.Equal([_onNoFacility], Ids(Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.IsNull)));
        Assert.Equal(Sorted(_onNorth, _onSouth, _onStMary), Ids(Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.IsNotNull)));
    }

    [Fact]
    public void FacilityId_Equals_KeepsOneFacility_AndDoesNotMatchTheJobWithoutOne()
    {
        Assert.Equal([_onSouth], Ids(Compare(FilterFieldConstants.FacilityId, FilterOperatorConstants.Equals, _mercySouth.ToString())));
        Assert.Equal([_onStMary], Ids(Compare(FilterFieldConstants.FacilityId, FilterOperatorConstants.Equals, _stMaryMain.ToString())));
    }

    [Fact]
    public void FacilityId_In_AndIsNull_Work()
    {
        Assert.Equal(Sorted(_onNorth, _onSouth), Ids(Compare(FilterFieldConstants.FacilityId, FilterOperatorConstants.In, $"{_mercyNorth},{_mercySouth}")));
        Assert.Equal([_onNoFacility], Ids(Compare(FilterFieldConstants.FacilityId, FilterOperatorConstants.IsNull)));
    }

    [Fact]
    public void ClientAndFacility_ComposeWithAndOrNot()
    {
        var andNode = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.And,
            Clauses = [Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.Equals, _mercyId.ToString()), Compare(FilterFieldConstants.FacilityId, FilterOperatorConstants.Equals, _mercyNorth.ToString())],
        };
        Assert.Equal([_onNorth], Ids(andNode));

        var notMercy = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Not, Clauses = [Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.Equals, _mercyId.ToString())] };
        Assert.Equal(Sorted(_onStMary, _onNoFacility), Ids(notMercy));
    }

    [Fact]
    public void AnUnknownId_MatchesNothing()
        => Assert.Empty(Ids(Compare(FilterFieldConstants.ClientId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString())));

    // ---- validation

    private static List<ValidationResult> Validate(FilterNodeModel node) => node.Validate(new ValidationContext(node)).ToList();

    [Theory]
    [InlineData(FilterFieldConstants.ClientId)]
    [InlineData(FilterFieldConstants.FacilityId)]
    public void Validation_AcceptsGuidsWithEqualityIn_AndIsNull(FilterFieldConstants field)
    {
        Assert.Empty(Validate(Compare(field, FilterOperatorConstants.Equals, Guid.NewGuid().ToString())));
        Assert.Empty(Validate(Compare(field, FilterOperatorConstants.In, $"{Guid.NewGuid()},{Guid.NewGuid()}")));
        Assert.Empty(Validate(Compare(field, FilterOperatorConstants.IsNull)));
    }

    [Theory]
    [InlineData(FilterFieldConstants.ClientId)]
    [InlineData(FilterFieldConstants.FacilityId)]
    public void Validation_RejectsAnythingButAGuid_AndOrderingOperators(FilterFieldConstants field)
    {
        Assert.Contains(Validate(Compare(field, FilterOperatorConstants.Equals, "Mercy Health")), r => r.MemberNames.Contains(nameof(FilterNodeModel.Value)));
        Assert.Contains(Validate(Compare(field, FilterOperatorConstants.GreaterThan, Guid.NewGuid().ToString())), r => r.MemberNames.Contains(nameof(FilterNodeModel.Operator)));
    }
}
