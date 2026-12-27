using System.ComponentModel.DataAnnotations;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Geography;

/// <summary>Chunk 68c: the candidate list's radius filter (nearFacilityId / nearZip + withinMiles): box prefilter then exact whole miles, inclusive; nearest first with the distance on the row; candidates with no point never match;
/// the other list filters still apply before paging; unknown origins are 404 / 422.</summary>
public class CandidateRadiusListTests : GeoRadiusTestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    private static CandidateListQueryModel Near(int miles, string zip = "97201") => new() { NearZip = zip, WithinMiles = miles, PageSize = 50 };

    private void ClearSeededCandidates()
    {
        using var context = OpenTenantContext();
        context.Candidate.RemoveRange(context.Candidate);
        context.SaveChanges();
    }

    [Fact]
    public async Task NearZip_ListsWhoIsWithinTheRadius_NearestFirst_WithTheDistanceOnTheRow()
    {
        ClearSeededCandidates();
        SeedPerson("Gia", "Mid", North(Portland, 30));
        SeedPerson("Hal", "Close", North(Portland, 4));
        SeedPerson("Ivy", "Edge", North(Portland, 50.0));
        SeedPerson("Jon", "Beyond", North(Portland, 51));
        SeedPerson("Kim", "Nowhere", null);

        var page = await BuildService().List(Near(50));

        Assert.Equal(["Close", "Mid", "Edge"], page.Items.Select(x => x.LastName).ToList());
        Assert.Equal([4, 30, 50], page.Items.Select(x => x.DistanceMiles!.Value).ToList());
        Assert.Equal(3, page.TotalItems);
    }

    [Fact]
    public async Task TheBoundary_IsOnWholeMiles_ExactlyFiftyIsIn_FiftyPointSixIsOut()
    {
        ClearSeededCandidates();
        SeedPerson("A", "In", North(Portland, 50.0));
        SeedPerson("B", "AlsoIn", North(Portland, 50.4));
        SeedPerson("C", "Out", North(Portland, 50.6));

        var page = await BuildService().List(Near(50));

        // Both print as 50 mi (so ties by name); the third is 51.
        Assert.Equal(["AlsoIn", "In"], page.Items.Select(x => x.LastName).ToList());
        Assert.All(page.Items, x => Assert.Equal(50, x.DistanceMiles));
    }

    [Fact]
    public async Task EveryDirection_IsFoundByTheBoundingBox()
    {
        ClearSeededCandidates();
        var east = new GeoPoint(Portland.Latitude, Portland.Longitude + 0.5);
        var west = new GeoPoint(Portland.Latitude, Portland.Longitude - 0.5);
        var south = new GeoPoint(Portland.Latitude - 0.5, Portland.Longitude);
        SeedPerson("E", "East", east);
        SeedPerson("W", "West", west);
        SeedPerson("S", "South", south);
        SeedPerson("N", "North", North(Portland, 30));

        var page = await BuildService().List(Near(100));

        Assert.Equal(4, page.TotalItems);
    }

    [Fact]
    public async Task NearFacility_MeasuresFromTheFacilitiesPoint()
    {
        var world = SeedWorld();
        var facility = SeedFacilityAt(world.JobId, Portland, "97201");
        SeedPerson("Gia", "Close", North(Portland, 8));
        SeedPerson("Hal", "Far", North(Portland, 300));

        var page = await BuildService().List(new CandidateListQueryModel { NearFacilityId = facility, WithinMiles = 25, PageSize = 50 });

        Assert.Equal("Close", Assert.Single(page.Items).LastName);
        Assert.Equal(8, page.Items[0].DistanceMiles);
    }

    [Fact]
    public async Task NearFacility_WithOnlyAZipText_UsesTheLookup()
    {
        var world = SeedWorld();
        var facility = SeedFacilityAt(world.JobId, null, "97201");
        SeedPerson("Gia", "Close", North(Portland, 8));

        var page = await BuildService().List(new CandidateListQueryModel { NearFacilityId = facility, WithinMiles = 25, PageSize = 50 });

        Assert.Single(page.Items);
    }

    [Fact]
    public async Task PagingFollowsTheDistanceOrder_TiesByName_AndTheTotalIsEveryMatch()
    {
        ClearSeededCandidates();
        SeedPerson("Z", "Zulu", North(Portland, 5));
        SeedPerson("A", "Alpha", North(Portland, 5));
        SeedPerson("M", "Mike", North(Portland, 5));
        SeedPerson("N", "November", North(Portland, 20));
        SeedPerson("F", "Foxtrot", North(Portland, 40));
        var service = BuildService();

        var first = await service.List(new CandidateListQueryModel { NearZip = "97201", WithinMiles = 50, PageNumber = 1, PageSize = 2 });
        var second = await service.List(new CandidateListQueryModel { NearZip = "97201", WithinMiles = 50, PageNumber = 2, PageSize = 2 });
        var third = await service.List(new CandidateListQueryModel { NearZip = "97201", WithinMiles = 50, PageNumber = 3, PageSize = 2 });

        Assert.Equal(["Alpha", "Mike"], first.Items.Select(x => x.LastName).ToList());
        Assert.Equal(["Zulu", "November"], second.Items.Select(x => x.LastName).ToList());
        Assert.Equal(["Foxtrot"], third.Items.Select(x => x.LastName).ToList());
        Assert.All(new[] { first, second, third }, x => Assert.Equal(5, x.TotalItems));
    }

    [Fact]
    public async Task TheOtherFilters_StillApplyBeforePaging()
    {
        var world = SeedWorld();
        var inPool = SeedPerson("Pool", "Person", North(Portland, 5));
        var applied = SeedPerson("Applied", "Person", North(Portland, 6));
        SeedPerson("Pool", "Other", North(Portland, 7));
        SeedTicket(world, candidateId: applied);

        var poolOnly = await BuildService().List(new CandidateListQueryModel { NearZip = "97201", WithinMiles = 25, InTalentPoolOnly = true, PageSize = 50 });
        var searched = await BuildService().List(new CandidateListQueryModel { NearZip = "97201", WithinMiles = 25, Search = "other", PageSize = 50 });

        Assert.DoesNotContain(poolOnly.Items, x => x.Id == applied);
        Assert.Contains(poolOnly.Items, x => x.Id == inPool);
        Assert.Equal("Other", Assert.Single(searched.Items).LastName);
        Assert.Equal(1, searched.TotalItems);
    }

    [Fact]
    public async Task NobodyNear_IsAnEmptyPage_NotAnUnfilteredOne()
    {
        ClearSeededCandidates();
        SeedPerson("Gia", "Far", North(Portland, 400));
        SeedPerson("Hal", "None", null);

        var page = await BuildService().List(Near(25));

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalItems);
    }

    [Fact]
    public async Task WithoutANearFilter_NoDistanceIsReported()
    {
        ClearSeededCandidates();
        SeedPerson("Gia", "Near", North(Portland, 5));

        var page = await BuildService().List(new CandidateListQueryModel { PageSize = 50 });

        Assert.Null(Assert.Single(page.Items).DistanceMiles);
    }

    [Fact]
    public async Task AnUnknownFacility_Is404_WithItsCode()
    {
        var ex = await Assert.ThrowsAsync<CodedNotFoundException>(() => BuildService().List(new CandidateListQueryModel { NearFacilityId = Guid.NewGuid(), WithinMiles = 25 }));

        Assert.Equal("facility_not_found", ex.Code);
    }

    [Fact]
    public async Task AFacilityWithNoRecognisedZip_Is422()
    {
        var world = SeedWorld();
        var facility = SeedFacilityAt(world.JobId, null, "99999");

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildService().List(new CandidateListQueryModel { NearFacilityId = facility, WithinMiles = 25 }));

        Assert.Equal("facility_zip_unknown", ex.Code);
    }

    [Theory]
    [InlineData("99999")]
    [InlineData("00000")]
    public async Task AWellFormedZipThatIsNotAKnownCentre_Is422(string zip)
    {
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildService().List(Near(25, zip)));

        Assert.Equal("zip_not_recognised", ex.Code);
    }

    // ---- validation

    private static List<ValidationResult> Validate(CandidateListQueryModel query) => query.Validate(new ValidationContext(query)).ToList();

    [Fact]
    public void Validation_AcceptsEitherOriginWithARadius()
    {
        Assert.Empty(Validate(new CandidateListQueryModel { NearZip = "97201", WithinMiles = 50 }));
        Assert.Empty(Validate(new CandidateListQueryModel { NearZip = "97201-1234", WithinMiles = 1 }));
        Assert.Empty(Validate(new CandidateListQueryModel { NearFacilityId = Guid.NewGuid(), WithinMiles = 500 }));
        Assert.Empty(Validate(new CandidateListQueryModel()));
    }

    [Fact]
    public void Validation_NeedsBothOrNeither()
    {
        Assert.Contains(Validate(new CandidateListQueryModel { NearZip = "97201" }), x => x.MemberNames.Contains(nameof(CandidateListQueryModel.WithinMiles)));
        Assert.Contains(Validate(new CandidateListQueryModel { NearFacilityId = Guid.NewGuid() }), x => x.MemberNames.Contains(nameof(CandidateListQueryModel.WithinMiles)));
        Assert.Contains(Validate(new CandidateListQueryModel { WithinMiles = 50 }), x => x.MemberNames.Contains(nameof(CandidateListQueryModel.WithinMiles)));
    }

    [Fact]
    public void Validation_NotBothOrigins()
        => Assert.Contains(Validate(new CandidateListQueryModel { NearZip = "97201", NearFacilityId = Guid.NewGuid(), WithinMiles = 50 }), x => x.MemberNames.Contains(nameof(CandidateListQueryModel.NearZip)));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(501)]
    public void Validation_RadiusIsOneToFiveHundred(int miles)
        => Assert.Contains(Validate(new CandidateListQueryModel { NearZip = "97201", WithinMiles = miles }), x => x.MemberNames.Contains(nameof(CandidateListQueryModel.WithinMiles)));

    [Theory]
    [InlineData("9720")]
    [InlineData("ABCDE")]
    [InlineData("97201-12")]
    public void Validation_TheZipMustBeWellFormed(string zip)
        => Assert.Contains(Validate(new CandidateListQueryModel { NearZip = zip, WithinMiles = 50 }), x => x.MemberNames.Contains(nameof(CandidateListQueryModel.NearZip)));

    [Fact]
    public async Task AnInvalidQuery_IsRejectedByTheList()
        => await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().List(new CandidateListQueryModel { WithinMiles = 50 }));
}
