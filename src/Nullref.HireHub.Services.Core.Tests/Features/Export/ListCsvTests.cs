using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Export;

/// <summary>Chunk 59c: the candidates and submittals tables (headers, the importer's layout, the rate columns that exist only when asked for).</summary>
public class ListCsvTests
{
    private static SubmittalListItemModel Item(Guid? id = null, string candidate = "Ada Lovelace") => new()
    {
        Id = id ?? Guid.NewGuid(), CandidateName = candidate, JobTitle = "ICU RN", ClientName = "Mercy Health", FacilityName = "Mercy North", ContactName = "Jo Ortiz",
        SubmittedAt = new DateTime(2026, 10, 1, 9, 30, 0, DateTimeKind.Utc), SubmittedByName = "Sam Lee", Status = SubmittalStatusConstants.ClientReviewing, IsAwaiting = true, DaysWaiting = 8, IsNoReply = true,
    };

    [Fact]
    public void Candidates_KeepTheImportersFiveColumnsInItsOrder()
    {
        var table = ListCsv.ForCandidates([new CandidateModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@x.test", Phone = "+1 555 0100", Source = "Referral" }]);

        Assert.Equal(["FirstName", "LastName", "Email", "Phone", "Source"], table.Headers);
        Assert.Equal(["Ada", "Lovelace", "ada@x.test", "+1 555 0100", "Referral"], table.Rows.Single());
    }

    [Fact]
    public void Submittals_WithoutRates_HaveNoRateColumns()
    {
        var table = ListCsv.ForSubmittals([Item()], rates: null);

        Assert.DoesNotContain(table.Headers, h => h.Contains("rate", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(table.Headers.Count, table.Rows.Single().Count);
        Assert.Equal(["Candidate", "Job", "Client", "Facility", "Contact", "Submitted (UTC)", "Submitted by", "Status", "Client responded (UTC)", "Client response note", "Awaiting client", "No reply", "Days waiting"], table.Headers);
    }

    [Fact]
    public void Submittals_WithRates_AddsBillAndPayColumns_PerSubmittal_AndBlankWhenNoneWerePresented()
    {
        var withRates = Guid.NewGuid();
        var without = Guid.NewGuid();
        var table = ListCsv.ForSubmittals([Item(withRates), Item(without, "Grace Hopper")], new Dictionary<Guid, SubmittalRates> { [withRates] = new(95m, 70m), [without] = new(null, null) });

        Assert.Equal(["Bill rate presented", "Pay rate presented"], table.Headers.TakeLast(2));
        Assert.Equal([95m, 70m], table.Rows[0].TakeLast(2));
        Assert.Equal(new object?[] { null, null }, table.Rows[1].TakeLast(2));
    }

    [Fact]
    public void Submittals_CarryTheFlagsAsTypedValues()
    {
        var row = ListCsv.ForSubmittals([Item()], null).Rows.Single();

        Assert.Equal(SubmittalStatusConstants.ClientReviewing, row[7]);
        Assert.Equal([true, true, 8], [row[10], row[11], row[12]]);
    }
}
