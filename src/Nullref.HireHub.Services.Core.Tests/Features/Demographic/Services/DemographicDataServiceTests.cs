using System.Text.Json;
using Nullref.HireHub.Services.Core.Features.Demographic.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Demographic.Services;

/// <summary>
/// Covers IDemographicDataService against both the demographic and tenant InMemory databases
/// TestBase wires up (TIER0-CHUNK3-SPEC.md §10): a submitted/declined response lands in the
/// demographic schema and NOWHERE in the tenant schema, and every call is audited in the tenant
/// schema's AuditEntry, not the demographic schema. GetAggregates' suppression rules are covered
/// through the public API (seeding CandidateDemographic rows directly via
/// OpenDemographicContext) rather than calling DemographicDataService.ApplySuppression
/// directly — it's `internal`, and this project has no InternalsVisibleTo into Services.Core.
/// </summary>
public class DemographicDataServiceTests : TestBase
{
    private static SubmitDemographicModel ResponsesJson(string race) => new() { ResponsesJson = JsonSerializer.Serialize(new Dictionary<string, string> { ["race"] = race }) };

    [Fact]
    public async Task Submit_CreatesARowInTheDemographicSchemaKeyedByCandidateId()
    {
        var candidateId = Guid.NewGuid();
        var service = GetDemographicService();

        await service.Submit(candidateId, ResponsesJson("A"));

        using var context = OpenDemographicContext();
        var entity = context.CandidateDemographic.Single();
        Assert.Equal(candidateId, entity.CandidateId);
        Assert.Equal(DemographicResponseStateConstants.Answered, entity.ResponseState);
        Assert.NotNull(entity.CollectedAt);
    }

    [Fact]
    public async Task Submit_WritesNothingToTheTenantSchema()
    {
        var candidateId = Guid.NewGuid();
        var service = GetDemographicService();

        await service.Submit(candidateId, ResponsesJson("A"));

        // No table in the tenant schema is CandidateDemographic-shaped at all - the strongest
        // available assertion here is that the tenant AuditEntry table is the ONLY thing that
        // changed (checked in the sibling test below), since the type itself doesn't exist on
        // TenantDataContextType (a compile-time guarantee, not just a runtime one).
        using var tenantContext = OpenTenantContext();
        Assert.Single(tenantContext.AuditEntry); // the audit row Submit itself writes - nothing else
    }

    [Fact]
    public async Task Submit_WritesItsAuditEntryToTheTenantSchemaNotTheDemographicSchema()
    {
        var candidateId = Guid.NewGuid();
        var service = GetDemographicService();

        await service.Submit(candidateId, ResponsesJson("A"));

        using var tenantContext = OpenTenantContext();
        var entry = Assert.Single(tenantContext.AuditEntry);
        Assert.Equal(AuditSubjectTypeConstants.CandidateDemographic, entry.SubjectType);
        Assert.Equal(candidateId, entry.SubjectId);
        Assert.Equal(DataClassConstants.DemographicSelfId, entry.DataClass);
    }

    [Fact]
    public async Task Decline_SetsResponseStateDeclinedAndLeavesResponsesNull()
    {
        var candidateId = Guid.NewGuid();
        var service = GetDemographicService();

        await service.Decline(candidateId);

        using var context = OpenDemographicContext();
        var entity = context.CandidateDemographic.Single();
        Assert.Equal(DemographicResponseStateConstants.Declined, entity.ResponseState);
        Assert.Null(entity.ResponsesJson);
    }

    [Fact]
    public async Task Submit_ThenDecline_ReusesTheSameRowRatherThanCreatingASecondOne()
    {
        var candidateId = Guid.NewGuid();
        var service = GetDemographicService();

        await service.Submit(candidateId, ResponsesJson("A"));
        await service.Decline(candidateId);

        using var context = OpenDemographicContext();
        Assert.Single(context.CandidateDemographic);
        Assert.Equal(DemographicResponseStateConstants.Declined, context.CandidateDemographic.Single().ResponseState);
    }

    [Fact]
    public async Task GetAggregates_GroupsBelowFiveAreFoldedIntoOther()
    {
        var service = GetDemographicService();
        // 6 "A" (shown), 3 "B" + 2 "C" (both below 5, suppressed - TWO suppressed groups, so the
        // complementary-suppression rule below does NOT also fold "A" in (that rule only fires
        // when exactly one group is suppressed - see the next test).
        await SeedAnswered("A", 6);
        await SeedAnswered("B", 3);
        await SeedAnswered("C", 2);

        var result = await service.GetAggregates("race");

        Assert.Equal(6, result.Counts["A"]);
        Assert.Equal(5, result.Counts["Other"]); // B(3) + C(2)
        Assert.False(result.Counts.ContainsKey("B"));
        Assert.False(result.Counts.ContainsKey("C"));
        Assert.Equal(11, result.TotalAnswered);
    }

    [Fact]
    public async Task GetAggregates_ComplementarySuppression_FoldsTheSmallestShownGroupTooWhenOnlyOneWouldOtherwiseBeHidden()
    {
        var service = GetDemographicService();
        // "C" alone is below 5 - showing "A"=6 and "B"=5 next to a known total would let "C" be
        // recovered by subtraction, so the smallest shown group ("B") must fold in too.
        await SeedAnswered("A", 6);
        await SeedAnswered("B", 5);
        await SeedAnswered("C", 2);

        var result = await service.GetAggregates("race");

        Assert.Equal(6, result.Counts["A"]);
        Assert.False(result.Counts.ContainsKey("B"));
        Assert.False(result.Counts.ContainsKey("C"));
        Assert.Equal(7, result.Counts["Other"]); // B(5) + C(2)
    }

    [Fact]
    public async Task GetAggregates_AllGroupsAtOrAboveFive_SuppressesNothing()
    {
        var service = GetDemographicService();
        await SeedAnswered("A", 5);
        await SeedAnswered("B", 6);

        var result = await service.GetAggregates("race");

        Assert.Equal(5, result.Counts["A"]);
        Assert.Equal(6, result.Counts["B"]);
        Assert.False(result.Counts.ContainsKey("Other"));
    }

    [Fact]
    public async Task GetAggregates_WritesOneComplianceReviewAuditEntry()
    {
        var service = GetDemographicService();
        await SeedAnswered("A", 5);

        using (var context = OpenTenantContext())
        {
            context.AuditEntry.RemoveRange(context.AuditEntry); // clear the Submit-time entries from seeding
            context.SaveChanges();
        }

        await service.GetAggregates("race");

        using var tenantContext = OpenTenantContext();
        var entry = Assert.Single(tenantContext.AuditEntry);
        Assert.Equal(PurposeCodeConstants.ComplianceReview, entry.PurposeCode);
        Assert.Equal(AuditActionConstants.ListView, entry.Action);
    }

    private async Task SeedAnswered(string race, int count)
    {
        var service = GetDemographicService();
        for (var i = 0; i < count; i++)
        {
            await service.Submit(Guid.NewGuid(), ResponsesJson(race));
        }
    }
}
