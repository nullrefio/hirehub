using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Geography;

/// <summary>Chunk 68a: the one writer of a candidate's home location, and the validation behind every path that reaches it.</summary>
public class CandidateHomeLocationTests
{
    private static readonly IZipCentroids Centroids = ZipCentroids.Shared;

    [Fact]
    public void Apply_TrimsUpperCasesTheState_NormalisesTheZip_AndDerivesThePoint()
    {
        var candidate = new TenantEntity.Candidate();

        var changed = CandidateHomeLocation.Apply(candidate, "  Gresham ", " or ", " 97030-1234 ", Centroids);

        Assert.True(changed);
        Assert.Equal("Gresham", candidate.HomeCity);
        Assert.Equal("OR", candidate.HomeState);
        Assert.Equal("97030-1234", candidate.HomePostalCode);
        var expected = Centroids.Find("97030")!.Value;
        Assert.Equal(expected.Latitude, candidate.HomeLatitude);
        Assert.Equal(expected.Longitude, candidate.HomeLongitude);
    }

    [Fact]
    public void Apply_AWellFormedZipThatIsNotAZcta_IsKept_WithNoPoint()
    {
        var candidate = new TenantEntity.Candidate();

        CandidateHomeLocation.Apply(candidate, "Nowhere", "OR", "99999", Centroids);

        Assert.Equal("99999", candidate.HomePostalCode);
        Assert.Null(candidate.HomeLatitude);
        Assert.Null(candidate.HomeLongitude);
    }

    [Fact]
    public void Apply_ChangingTheZip_MovesThePoint_AndClearingItClearsThePoint()
    {
        var candidate = new TenantEntity.Candidate();
        CandidateHomeLocation.Apply(candidate, null, null, "97201", Centroids);
        var portland = candidate.HomeLatitude;

        var moved = CandidateHomeLocation.Apply(candidate, null, null, "98104", Centroids);
        var seattle = candidate.HomeLatitude;
        var cleared = CandidateHomeLocation.Apply(candidate, null, null, "  ", Centroids);

        Assert.True(moved);
        Assert.NotEqual(portland, seattle);
        Assert.True(cleared);
        Assert.Null(candidate.HomePostalCode);
        Assert.Null(candidate.HomeLatitude);
        Assert.Null(candidate.HomeLongitude);
    }

    [Fact]
    public void Apply_TheSameValuesAgain_ReportsNoChange_AndRepairsAMissingPoint()
    {
        var candidate = new TenantEntity.Candidate();
        CandidateHomeLocation.Apply(candidate, "Portland", "OR", "97201", Centroids);

        Assert.False(CandidateHomeLocation.Apply(candidate, "Portland", "OR", "97201", Centroids));

        // A row saved before a newer centroid resource existed: the next save of the same ZIP derives the point.
        candidate.HomeLatitude = null;
        candidate.HomeLongitude = null;
        Assert.True(CandidateHomeLocation.Apply(candidate, "Portland", "OR", "97201", Centroids));
        Assert.NotNull(candidate.HomeLatitude);
    }

    [Fact]
    public void Merge_AnOmittedField_DoesNotClearWhatIsHeld_AndAGivenZipRederivesThePoint()
    {
        var candidate = new TenantEntity.Candidate();
        CandidateHomeLocation.Apply(candidate, "Portland", "OR", "97201", Centroids);

        Assert.False(CandidateHomeLocation.Merge(candidate, null, null, null, Centroids));
        Assert.False(CandidateHomeLocation.Merge(candidate, " ", "", null, Centroids));
        Assert.Equal("Portland", candidate.HomeCity);
        Assert.Equal("97201", candidate.HomePostalCode);

        Assert.True(CandidateHomeLocation.Merge(candidate, null, null, "98104", Centroids));
        Assert.Equal("Portland", candidate.HomeCity);
        Assert.Equal("98104", candidate.HomePostalCode);
        Assert.Equal(Centroids.Find("98104")!.Value.Latitude, candidate.HomeLatitude);
    }

    [Theory]
    [InlineData("97201", true)]
    [InlineData("97201-1234", true)]
    [InlineData("972011234", true)]
    [InlineData("9720", false)]
    [InlineData("ABCDE", false)]
    [InlineData("97201-12", false)]
    public void TheModel_AcceptsOnlyWellFormedZips(string zip, bool valid)
    {
        var model = new SetCandidateHomeLocationModel { HomePostalCode = zip };

        if (valid)
            model.Validate();
        else
            Assert.Throws<RequestValidationException>(model.Validate);
    }

    [Fact]
    public void TheModel_RefusesAnUnknownStateAndATooLongCity_AndAcceptsBlanks()
    {
        Assert.Throws<RequestValidationException>(new SetCandidateHomeLocationModel { HomeState = "ZZ" }.Validate);
        Assert.Throws<RequestValidationException>(new SetCandidateHomeLocationModel { HomeCity = new string('x', 101) }.Validate);
        new SetCandidateHomeLocationModel().Validate();
        new SetCandidateHomeLocationModel { HomeCity = " ", HomeState = " ", HomePostalCode = " " }.Validate();
        new SetCandidateHomeLocationModel { HomeState = "dc" }.Validate();
    }

    [Theory]
    [InlineData(0, "same ZIP")]
    [InlineData(34, "about 34 mi")]
    public void DistanceText_SaysSameZipForZero(int miles, string expected) => Assert.Equal(expected, GeoPoints.DistanceText(miles));

    [Fact]
    public void ForFacility_PrefersTheStoredPoint_ElseLooksUpTheZip_AndNeverGuessesAnUnknownOne()
    {
        Assert.Equal(new GeoPoint(1, 2), GeoPoints.ForFacility(1, 2, "97201", Centroids));
        Assert.Equal(Centroids.Find("97201"), GeoPoints.ForFacility(null, null, "97201", Centroids));
        Assert.Equal(Centroids.Find("97201"), GeoPoints.ForFacility(45, null, "97201-0001", Centroids));
        Assert.Null(GeoPoints.ForFacility(null, null, "99999", Centroids));
        Assert.Null(GeoPoints.ForFacility(null, null, null, Centroids));
    }
}
