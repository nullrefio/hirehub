using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Models;

/// <summary>
/// TicketListQueryModel.Validate's FilterAst/SavedViewId mutual-exclusivity rule
/// (TIER0-CHUNK5-SPEC.md §8), through the same ValidatableObjectExtensions.Validate() ->
/// RequestValidationException pathway TicketService.List actually calls — see this class's
/// referenced-from comment on FilterNodeTests.
/// </summary>
public class TicketListQueryModelTests
{
    private static FilterNodeModel SimpleFilter() => new()
    {
        NodeType = FilterNodeTypeConstants.Compare,
        Field = FilterFieldConstants.AssignedToUserId,
        Operator = FilterOperatorConstants.IsNotNull,
    };

    [Fact]
    public void Validate_NeitherFilterAstNorSavedViewId_Passes()
    {
        var query = new TicketListQueryModel();

        query.Validate();
    }

    [Fact]
    public void Validate_OnlyFilterAst_Passes()
    {
        var query = new TicketListQueryModel { FilterAst = SimpleFilter() };

        query.Validate();
    }

    [Fact]
    public void Validate_OnlySavedViewId_Passes()
    {
        var query = new TicketListQueryModel { SavedViewId = Guid.NewGuid() };

        query.Validate();
    }

    [Fact]
    public void Validate_BothFilterAstAndSavedViewId_ThrowsRequestValidationException()
    {
        var query = new TicketListQueryModel { FilterAst = SimpleFilter(), SavedViewId = Guid.NewGuid() };

        Assert.Throws<RequestValidationException>(() => query.Validate());
    }
}
