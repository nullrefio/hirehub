using System.ComponentModel.DataAnnotations;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.Services.Core.Tests.Features.Geography;

/// <summary>
/// Chunk 68c: the <c>WithinMilesOf</c> ticket filter field: straight-line whole miles between the ticket's candidate's home ZIP centre and its job's facility's ZIP centre ("50"), or from a ZIP ("50@97201").
/// LessThanOrEqual keeps who lives that close, GreaterThan who lives farther; a candidate or facility with no point matches neither. Serves saved views, board chips and automation conditions through the one evaluator.
/// Cast on one job at a facility in Portland: Close (12 mi), Edge (exactly 50.0), Past (50.6, prints 51), Far (485), NoZip (no point). A second job has no facility.
/// </summary>
public class WithinMilesOfFilterTests : GeoRadiusTestBase
{
    private sealed record Cast(World World, Guid Close, Guid Edge, Guid Past, Guid Far, Guid NoZip, Guid OnNoFacility);

    private Cast SeedCast()
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, Portland, "97201");
        Guid Ticket(string last, GeoPoint? point) => SeedTicket(world, candidateId: SeedPerson("P", last, point));
        var noFacilityJob = SeedJob(world);

        return new Cast(world,
            Ticket("Close", North(Portland, 12)), Ticket("Edge", North(Portland, 50.0)), Ticket("Past", North(Portland, 50.6)), Ticket("Far", North(Portland, 485)), Ticket("NoZip", null),
            SeedTicket(world, jobId: noFacilityJob, candidateId: SeedPerson("P", "Orphan", North(Portland, 3))));
    }

    private static FilterNodeModel Miles(string value, FilterOperatorConstants op = FilterOperatorConstants.LessThanOrEqual)
        => new() { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.WithinMilesOf, Operator = op, Value = value };

    private async Task<List<Guid>> Matching(FilterNodeModel node)
    {
        using var context = OpenTenantContext();
        var query = await new TicketFilterEvaluator().Apply(context.Ticket.AsNoTracking(), node, context);
        return (await query.Select(x => x.Id).ToListAsync()).OrderBy(x => x).ToList();
    }

    private static List<Guid> Sorted(params Guid[] ids) => ids.OrderBy(x => x).ToList();

    // ---- evaluator

    [Fact]
    public async Task LessThanOrEqual_KeepsWhoLivesThatClose_TheBoundaryIsInclusive()
    {
        var cast = SeedCast();

        Assert.Equal(Sorted(cast.Close, cast.Edge), await Matching(Miles("50")));
        Assert.Equal(Sorted(cast.Close), await Matching(Miles("49")));
        Assert.Equal(Sorted(cast.Close, cast.Edge, cast.Past), await Matching(Miles("51")));
    }

    [Fact]
    public async Task GreaterThan_KeepsWhoLivesFarther_AndNeverTheOnesWithNoPoint()
    {
        var cast = SeedCast();

        Assert.Equal(Sorted(cast.Past, cast.Far), await Matching(Miles("50", FilterOperatorConstants.GreaterThan)));
        Assert.Equal(Sorted(cast.Far), await Matching(Miles("51", FilterOperatorConstants.GreaterThan)));
    }

    [Fact]
    public async Task ATicketWhoseJobHasNoFacility_OrWhoseCandidateHasNoZip_MatchesNeitherOperator()
    {
        var cast = SeedCast();

        var near = await Matching(Miles("1000"));
        var far = await Matching(Miles("1", FilterOperatorConstants.GreaterThan));

        Assert.DoesNotContain(cast.OnNoFacility, near.Concat(far));
        Assert.DoesNotContain(cast.NoZip, near.Concat(far));
    }

    [Fact]
    public async Task AFacilityWithOnlyAZipText_UsesTheLookup()
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, null, "97201");
        var ticket = SeedTicket(world, candidateId: SeedPerson("P", "Close", North(Portland, 12)));

        Assert.Equal([ticket], await Matching(Miles("25")));
    }

    [Fact]
    public async Task AFacilityWithNoRecognisedZip_MatchesNothing()
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, null, "99999");
        SeedTicket(world, candidateId: SeedPerson("P", "Close", North(Portland, 12)));

        Assert.Empty(await Matching(Miles("500")));
        Assert.Empty(await Matching(Miles("1", FilterOperatorConstants.GreaterThan)));
    }

    [Fact]
    public async Task TheZipForm_MeasuresFromThatZipsCentre_IgnoringTheFacility()
    {
        var cast = SeedCast();

        // From 97201 the candidates are where they are; the job's facility is not read. The orphan ticket (no facility) counts: only the candidate's point matters.
        Assert.Equal(Sorted(cast.Close, cast.Edge, cast.OnNoFacility), await Matching(Miles("50@97201")));
        Assert.Equal(Sorted(cast.Past, cast.Far), await Matching(Miles("50@97201", FilterOperatorConstants.GreaterThan)));

        // From Seattle (98104, about 146 mi from Portland) nobody in the cast lives within 40 miles.
        Assert.Empty(await Matching(Miles("40@98104")));
    }

    [Fact]
    public async Task TheZipForm_AnUnknownZipMatchesNobody_AndNoPointIsInNeitherList()
    {
        var cast = SeedCast();

        Assert.Empty(await Matching(Miles("50@99999")));
        Assert.Empty(await Matching(Miles("50@99999", FilterOperatorConstants.GreaterThan)));
        Assert.DoesNotContain(cast.NoZip, await Matching(Miles("50@97201", FilterOperatorConstants.GreaterThan)));
        Assert.DoesNotContain(cast.NoZip, await Matching(Miles("1000@97201")));
    }

    [Fact]
    public async Task ItComposesWithAndOrNot()
    {
        var cast = SeedCast();
        var and = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.And,
            Clauses = [Miles("50"), new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.CandidateId, Operator = FilterOperatorConstants.Equals, Value = CandidateOf(cast.Edge).ToString() }],
        };
        var or = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Or, Clauses = [Miles("20"), Miles("300", FilterOperatorConstants.GreaterThan)] };

        Assert.Equal([cast.Edge], await Matching(and));
        Assert.Equal(Sorted(cast.Close, cast.Far), await Matching(or));
    }

    private Guid CandidateOf(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.Ticket.Single(x => x.Id == ticketId).CandidateId;
    }

    // ---- saved views, chips, automations

    [Fact]
    public async Task ASavedView_WithTheField_RoundTripsAndFiltersTheBoard()
    {
        var cast = SeedCast();
        SignInAsAdmin();

        var view = await GetService<SavedViewService>().Create(new CreateSavedViewModel
        {
            Name = "Lives within 50 mi",
            ShareScope = SavedViewShareScopeConstants.Tenant,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = Miles("50"),
        });
        var stored = (await GetService<SavedViewService>().List(SavedViewSubjectConstants.TicketBoard)).Items.Single(x => x.Id == view.Id);
        var board = (await GetTicketService().ListBoard(view.Id)).Items.Select(x => x.Id).OrderBy(x => x).ToList();

        Assert.Equal((FilterFieldConstants.WithinMilesOf, FilterOperatorConstants.LessThanOrEqual, "50"), (stored.FilterAst.Field!.Value, stored.FilterAst.Operator!.Value, stored.FilterAst.Value));
        Assert.Equal(Sorted(cast.Close, cast.Edge), board);
    }

    [Fact]
    public async Task ASavedView_WithABadValue_IsRefused()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.RequestValidationException>(() => GetService<SavedViewService>().Create(new CreateSavedViewModel
        {
            Name = "Bad", ShareScope = SavedViewShareScopeConstants.Tenant, Subject = SavedViewSubjectConstants.TicketBoard, FilterAst = Miles("far"),
        }));
    }

    // ---- validation

    private static List<ValidationResult> Validate(FilterNodeModel node) => node.Validate(new ValidationContext(node)).ToList();

    [Theory]
    [InlineData("1")]
    [InlineData("50")]
    [InlineData("1000")]
    [InlineData("50@97201")]
    [InlineData("0050")]
    public void Validation_AcceptsMilesOrMilesAtZip(string value)
    {
        Assert.Empty(Validate(Miles(value)));
        Assert.Empty(Validate(Miles(value, FilterOperatorConstants.GreaterThan)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1001")]
    [InlineData("-5")]
    [InlineData("5.5")]
    [InlineData("far")]
    [InlineData("50@9720")]
    [InlineData("50@97201-1234")]
    [InlineData("@97201")]
    [InlineData("50@")]
    [InlineData("12345")]
    public void Validation_RejectsAnythingElse(string value)
        => Assert.Contains(Validate(Miles(value)), x => x.MemberNames.Contains(nameof(FilterNodeModel.Value)));

    [Theory]
    [InlineData(FilterOperatorConstants.Equals)]
    [InlineData(FilterOperatorConstants.NotEquals)]
    [InlineData(FilterOperatorConstants.In)]
    [InlineData(FilterOperatorConstants.LessThan)]
    [InlineData(FilterOperatorConstants.GreaterThanOrEqual)]
    [InlineData(FilterOperatorConstants.IsNull)]
    [InlineData(FilterOperatorConstants.IsNotNull)]
    public void Validation_OnlyLessThanOrEqualAndGreaterThan(FilterOperatorConstants op)
        => Assert.Contains(Validate(Miles("50", op)), x => x.MemberNames.Contains(nameof(FilterNodeModel.Operator)));

    [Fact]
    public void Validation_AValueIsRequired()
        => Assert.Contains(Validate(new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.WithinMilesOf, Operator = FilterOperatorConstants.LessThanOrEqual }),
            x => x.MemberNames.Contains(nameof(FilterNodeModel.Value)));

    [Theory]
    [InlineData("50", true, 50, null)]
    [InlineData("50@97201", true, 50, "97201")]
    [InlineData(" 12 ", true, 12, null)]
    [InlineData("0", false, 0, null)]
    [InlineData("1001", false, 0, null)]
    [InlineData("50@1", false, 0, null)]
    [InlineData(null, false, 0, null)]
    public void TheValueGrammar_AgreesWithTheValidator(string? value, bool ok, int miles, string? zip)
    {
        Assert.Equal(ok, WithinMilesValue.TryParse(value, out var parsedMiles, out var parsedZip));
        if (ok)
            Assert.Equal((miles, zip), (parsedMiles, parsedZip));
    }
}
