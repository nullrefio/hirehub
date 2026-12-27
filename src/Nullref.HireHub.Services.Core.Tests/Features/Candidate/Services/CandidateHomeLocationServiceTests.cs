using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Geography.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Chunk 68a: PUT candidates/{id}/home-location (SetHomeLocation): ZIP + city + state only, the point derived from the ZIP, audited only on a real change, and nothing else on the candidate touched.</summary>
public class CandidateHomeLocationServiceTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    private async Task<CandidateModel> NewCandidate(CandidateService service)
        => await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com", Phone = "555-0100" });

    private int UpdateAudits(Guid candidateId)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectId == candidateId && x.Action == AuditActionConstants.Update);
    }

    private TenantEntity.Candidate Row(Guid id)
    {
        using var context = OpenTenantContext();
        return context.Candidate.AsNoTracking().Single(x => x.Id == id);
    }

    [Fact]
    public async Task ZipPlusFour_IsAcceptedAndNormalised_AndTheModelSaysTheZipIsRecognised()
    {
        var service = BuildService();
        var candidate = await NewCandidate(service);

        var result = await service.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomeCity = " Gresham ", HomeState = "or", HomePostalCode = "970301234" });

        Assert.Equal("Gresham", result.HomeCity);
        Assert.Equal("OR", result.HomeState);
        Assert.Equal("97030-1234", result.HomePostalCode);
        Assert.True(result.HasHomePoint);
        var row = Row(candidate.Id);
        Assert.NotNull(row.HomeLatitude);
        Assert.NotNull(row.HomeLongitude);
        Assert.Equal("555-0100", row.Phone);
        Assert.Equal("ada@example.com", row.Email);
    }

    [Theory]
    [InlineData("9720", null)]
    [InlineData("ABCDE", null)]
    [InlineData(null, "ZZ")]
    [InlineData(null, "Oregon")]
    public async Task AMalformedZipOrABadState_Is422_AndNothingIsWritten(string? zip, string? state)
    {
        var service = BuildService();
        var candidate = await NewCandidate(service);

        await Assert.ThrowsAsync<RequestValidationException>(() => service.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomeCity = "X", HomeState = state, HomePostalCode = zip }));

        var row = Row(candidate.Id);
        Assert.Null(row.HomeCity);
        Assert.Null(row.HomePostalCode);
    }

    [Fact]
    public async Task AnUnknownZip_KeepsTheFields_WithNoPoint()
    {
        var service = BuildService();
        var candidate = await NewCandidate(service);

        var result = await service.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomeCity = "Nowhere", HomeState = "OR", HomePostalCode = "99999" });

        Assert.Equal("99999", result.HomePostalCode);
        Assert.Equal("Nowhere", result.HomeCity);
        Assert.False(result.HasHomePoint);
        Assert.Null(Row(candidate.Id).HomeLatitude);
    }

    [Fact]
    public async Task SavingAgain_RecomputesThePoint_AndClearingTheZipClearsIt()
    {
        var service = BuildService();
        var candidate = await NewCandidate(service);
        await service.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomePostalCode = "97201" });
        var portland = Row(candidate.Id).HomeLatitude;

        await service.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomePostalCode = "98104" });
        Assert.Equal(ZipCentroids.Shared.Find("98104")!.Value.Latitude, Row(candidate.Id).HomeLatitude);
        Assert.NotEqual(portland, Row(candidate.Id).HomeLatitude);

        var cleared = await service.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomeCity = "Seattle", HomeState = "WA" });

        Assert.False(cleared.HasHomePoint);
        Assert.Null(cleared.HomePostalCode);
        var row = Row(candidate.Id);
        Assert.Null(row.HomeLatitude);
        Assert.Null(row.HomeLongitude);
        Assert.Equal("Seattle", row.HomeCity);
    }

    [Fact]
    public async Task TheAuditRow_IsWrittenOnlyWhenSomethingChanged()
    {
        var service = BuildService();
        var candidate = await NewCandidate(service);
        var body = new SetCandidateHomeLocationModel { HomeCity = "Portland", HomeState = "OR", HomePostalCode = "97201" };

        await service.SetHomeLocation(candidate.Id, body);
        Assert.Equal(1, UpdateAudits(candidate.Id));

        await service.SetHomeLocation(candidate.Id, body);
        Assert.Equal(1, UpdateAudits(candidate.Id));

        body.HomeCity = "Portland, OR";
        await service.SetHomeLocation(candidate.Id, body);
        Assert.Equal(2, UpdateAudits(candidate.Id));

        using var context = OpenTenantContext();
        var entry = context.AuditEntry.Where(x => x.SubjectId == candidate.Id && x.Action == AuditActionConstants.Update).OrderBy(x => x.SequenceNumber).First();
        Assert.Equal(AuditSubjectTypeConstants.Candidate, entry.SubjectType);
        Assert.Equal(DataClassConstants.Recruiting, entry.DataClass);
        Assert.Equal(PurposeCodeConstants.RoutineRecruiting, entry.PurposeCode);
    }

    [Fact]
    public async Task AnUnknownCandidate_Is404()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().SetHomeLocation(Guid.NewGuid(), new SetCandidateHomeLocationModel { HomePostalCode = "97201" }));

    [Fact]
    public async Task TheListAndGet_CarryTheFields_AndNeverTheCoordinates()
    {
        var service = BuildService();
        var candidate = await NewCandidate(service);
        await service.SetHomeLocation(candidate.Id, new SetCandidateHomeLocationModel { HomeCity = "Portland", HomeState = "OR", HomePostalCode = "97201" });

        var read = await service.Get(candidate.Id);
        var listed = (await service.List(new CandidateListQueryModel())).Items.Single();

        Assert.Equal("97201", read.HomePostalCode);
        Assert.True(listed.HasHomePoint);
        Assert.Equal("Portland", listed.HomeCity);
        Assert.Null(listed.DistanceMiles);
        Assert.DoesNotContain(typeof(CandidateModel).GetProperties(), x => x.Name.Contains("Latitude") || x.Name.Contains("Longitude"));
    }
}
