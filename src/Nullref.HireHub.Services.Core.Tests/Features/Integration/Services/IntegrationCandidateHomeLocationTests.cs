using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Integration.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

/// <summary>Chunk 68a: the optional home city / state / ZIP on the Integration API candidate (single, batch, and the applications batch's inline candidate). Additive and optional: leaving it out never clears what HireHub holds.</summary>
public class IntegrationCandidateHomeLocationTests : IntegrationServiceTestBase
{
    private static UpsertIntegrationCandidateModel Body(string email = "dana@example.com", string? city = "Gresham", string? state = "or", string? zip = "97030")
        => new() { FirstName = "Dana", LastName = "Reyes", Email = email, Phone = "+15125550100", HomeCity = city, HomeState = state, HomePostalCode = zip };

    private TenantEntity.Candidate Row(Guid id)
    {
        using var context = OpenTenantContext();
        return context.Candidate.AsNoTracking().Single(x => x.Id == id);
    }

    private int UpdateAudits(Guid id)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectId == id && x.Action == AuditActionConstants.Update);
    }

    [Fact]
    public async Task Push_WithAZip_SetsTheHomeLocationAndThePoint_AndTheProfileReadsBackWhatTheClientSent()
    {
        var result = await Candidates(ClientA).Upsert("c-1", Body(zip: "970301234"));

        var row = Row(result.CandidateId);
        Assert.Equal("Gresham", row.HomeCity);
        Assert.Equal("OR", row.HomeState);
        Assert.Equal("97030-1234", row.HomePostalCode);
        Assert.Equal(ZipCentroids.Shared.Find("97030")!.Value.Latitude, row.HomeLatitude);

        Assert.Equal("Gresham", result.HomeCity);
        Assert.Equal("OR", result.HomeState);
        Assert.Equal("97030-1234", result.HomePostalCode);
        var read = await Candidates(ClientA).Get("c-1");
        Assert.Equal("97030-1234", read.HomePostalCode);
        Assert.Equal("Gresham", read.HomeCity);
    }

    [Fact]
    public async Task ASecondPush_WithoutTheFields_LeavesThemAlone_OnTheRowAndInTheProfile()
    {
        var first = await Candidates(ClientA).Upsert("c-1", Body());

        var second = await Candidates(ClientA).Upsert("c-1", Body(city: null, state: null, zip: null));

        var row = Row(first.CandidateId);
        Assert.Equal("Gresham", row.HomeCity);
        Assert.Equal("OR", row.HomeState);
        Assert.Equal("97030", row.HomePostalCode);
        Assert.NotNull(row.HomeLatitude);
        // The reference profile is what THIS client last sent: a push without the fields no longer names them, but the shared row keeps them.
        Assert.True(second.Applied);
    }

    [Fact]
    public async Task ASecondPush_WithANewZip_MovesThePoint_AndAuditsOnce()
    {
        var first = await Candidates(ClientA).Upsert("c-1", Body());
        var before = UpdateAudits(first.CandidateId);

        await Candidates(ClientA).Upsert("c-1", Body(city: "Seattle", state: "WA", zip: "98104"));

        var row = Row(first.CandidateId);
        Assert.Equal(ZipCentroids.Shared.Find("98104")!.Value.Latitude, row.HomeLatitude);
        Assert.Equal("Seattle", row.HomeCity);
        Assert.Equal(before + 1, UpdateAudits(first.CandidateId));

        await Candidates(ClientA).Upsert("c-1", Body(city: "Seattle", state: "WA", zip: "98104"));
        Assert.Equal(before + 1, UpdateAudits(first.CandidateId));
    }

    [Fact]
    public async Task AMatchedExistingCandidate_GetsTheHomeLocationMerged()
    {
        Guid existing;
        using (var context = OpenTenantContext())
        {
            var candidate = new TenantEntity.Candidate { FirstName = "Dana", LastName = "Reyes", Email = "dana@example.com", HomeCity = "Salem", HomeState = "OR" };
            context.Candidate.Add(candidate);
            context.SaveChanges();
            existing = candidate.Id;
        }

        var result = await Candidates(ClientA).Upsert("c-1", Body(city: null, state: null, zip: "97301"));

        Assert.True(result.MatchedExisting);
        var row = Row(existing);
        Assert.Equal("Salem", row.HomeCity);
        Assert.Equal("97301", row.HomePostalCode);
        Assert.NotNull(row.HomeLatitude);
    }

    [Fact]
    public async Task AWellFormedZipThatIsNotAZcta_IsKeptWithNoPoint()
    {
        var result = await Candidates(ClientA).Upsert("c-1", Body(zip: "99999"));

        var row = Row(result.CandidateId);
        Assert.Equal("99999", row.HomePostalCode);
        Assert.Null(row.HomeLatitude);
    }

    [Theory]
    [InlineData("97", null, "HomePostalCode")]
    [InlineData(null, "ZZ", "HomeState")]
    public async Task AMalformedZipOrAnUnknownState_Is422(string? zip, string? state, string member)
    {
        var body = Body(zip: zip, state: state);
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => Candidates(ClientA).Upsert("c-1", body));
        Assert.Contains(member, ex.Message + string.Join(",", ex.Errors?.Keys ?? []), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ACityOver100Characters_Is422()
        => await Assert.ThrowsAsync<RequestValidationException>(() => Candidates(ClientA).Upsert("c-1", Body(city: new string('x', 101))));

    [Fact]
    public async Task TheCandidateBatch_CreatesWithThePoint_AndAnItemWithABadZipFailsAlone()
    {
        var good = new BatchIntegrationCandidateItemModel { ExternalId = "c-1", FirstName = "Dana", LastName = "Reyes", Email = "dana@example.com", HomeCity = "Gresham", HomeState = "OR", HomePostalCode = "97030" };
        var bad = new BatchIntegrationCandidateItemModel { ExternalId = "c-2", FirstName = "Eli", LastName = "Park", Email = "eli@example.com", HomePostalCode = "12" };

        var result = await Candidates(ClientA).UpsertBatch(new BatchUpsertIntegrationCandidatesModel { Items = [good, bad] });

        Assert.Equal(1, result.Succeeded);
        Assert.Equal(1, result.Failed);
        var row = Row(result.Items[0].Candidate!.CandidateId);
        Assert.Equal("Gresham", row.HomeCity);
        Assert.NotNull(row.HomeLatitude);
        Assert.Equal("97030", result.Items[0].Candidate!.HomePostalCode);
    }

    [Fact]
    public async Task TheApplicationsBatch_StageCreate_SetsThePointOnAnInlineCandidate()
    {
        await Jobs(ClientA).Upsert("4821", Push());
        var inline = new UpsertIntegrationApplicationCandidateModel
        {
            ExternalId = "c-9", FirstName = "Eli", LastName = "Park", Email = "eli@example.com", HomeCity = "Portland", HomeState = "OR", HomePostalCode = "97201",
        };
        var item = new BatchIntegrationApplicationItemModel { ExternalId = "a-1", Candidate = inline, JobExternalId = "4821", Answers = [], SupplementalAnswers = [] };

        var result = await Applications(ClientA).UpsertBatch(new BatchUpsertIntegrationApplicationsModel { Items = [item] });

        Assert.Equal(1, result.Succeeded);
        var read = await Candidates(ClientA).Get("c-9");
        var row = Row(read.CandidateId);
        Assert.Equal("Portland", row.HomeCity);
        Assert.Equal("97201", row.HomePostalCode);
        Assert.Equal(ZipCentroids.Shared.Find("97201")!.Value.Latitude, row.HomeLatitude);
        Assert.Equal("97201", read.HomePostalCode);
    }

    [Fact]
    public async Task AnotherClientsProfile_NeverShowsWhatThisClientSent()
    {
        await Candidates(ClientA).Upsert("c-1", Body());

        var other = await Candidates(ClientB).Upsert("b-1", Body(city: null, state: null, zip: null));

        Assert.Null(other.HomeCity);
        Assert.Null(other.HomePostalCode);
    }

    [Fact]
    public async Task AChangedCityAlone_UpdatesTheStoredProfile_SoTheReadBackNamesIt()
    {
        await Candidates(ClientA).Upsert("c-1", Body());

        await Candidates(ClientA).Upsert("c-1", Body(city: "East Gresham"));

        Assert.Equal("East Gresham", (await Candidates(ClientA).Get("c-1")).HomeCity);
    }
}
