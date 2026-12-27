using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Geography;

/// <summary>Chunk 68c: GET jobs/{id}/nearby-candidates (GeographyService.GetNearbyCandidates): who lives within 25/50/100/250 miles of the job's facility, nearest 25, the count within, the count with no ZIP, the Local flag,
/// the confidential-job rule and the radius choices. The ViewCandidates gate is the controller's (see JobControllerIT).</summary>
public class NearbyCandidatesTests : GeoRadiusTestBase
{
    private GeographyService Service() => GetService<GeographyService>(ZipCentroids.Shared, GetJobAuthorizationService());

    private (World World, Guid FacilityId) JobAtPortland(bool confidential = false)
    {
        var world = SeedWorld(confidential);
        return (world, SeedFacilityAt(world.JobId, Portland, "97201"));
    }

    [Fact]
    public async Task FindsWhoLivesWithinTheRadius_NearestFirst_InclusiveAtTheBoundary()
    {
        var (world, _) = JobAtPortland();
        SeedPerson("Far", "Fifty", North(Portland, 50.0));
        SeedPerson("Near", "Twelve", North(Portland, 12));
        SeedPerson("Over", "Fiftyone", North(Portland, 51));
        SeedPerson("Same", "Zip", Portland);
        SeedPerson("Nopoint", "Person", null);

        var fifty = await Service().GetNearbyCandidates(world.JobId, 50);
        var hundred = await Service().GetNearbyCandidates(world.JobId, 100);

        Assert.Equal(NearbyOriginStatusConstants.Known, fifty.OriginStatus);
        Assert.Equal(["Zip", "Twelve", "Fifty"], fifty.Items.Select(x => x.Name.Split(' ')[1]).ToList());
        Assert.Equal([0, 12, 50], fifty.Items.Select(x => x.Miles).ToList());
        Assert.Equal(3, fifty.TotalWithin);
        Assert.Equal(4, hundred.TotalWithin);
        Assert.Equal(50, fifty.WithinMiles);
        Assert.Equal("Cedar Grove Riverside", fifty.FacilityName);
        Assert.NotNull(fifty.FacilityLatitude);
    }

    [Fact]
    public async Task CandidatesWithNoPoint_AreNeverListed_ButAreCounted()
    {
        var (world, _) = JobAtPortland();
        SeedPerson("Has", "Point", North(Portland, 5));
        SeedPerson("No", "Zip", null);
        SeedPerson("Also", "None", null, city: null, state: null);

        var result = await Service().GetNearbyCandidates(world.JobId, 250);

        Assert.Equal(1, result.TotalWithin);
        // The seeded world's own candidate has no ZIP either.
        Assert.Equal(3, result.NoLocationCount);
        Assert.DoesNotContain(result.Items, x => x.Name.StartsWith("No ") || x.Name.StartsWith("Also"));
    }

    [Fact]
    public async Task TheLocalFlag_FollowsTheCompanyRadius_AndIsFalseWhenItIsOff()
    {
        var (world, _) = JobAtPortland();
        SeedPerson("Close", "By", North(Portland, 34));
        SeedPerson("Not", "Close", North(Portland, 80));
        SetLocalRadius(50);

        var on = await Service().GetNearbyCandidates(world.JobId, 100);
        SetLocalRadius(null);
        var off = await Service().GetNearbyCandidates(world.JobId, 100);

        Assert.Equal(50, on.LocalRadiusMiles);
        Assert.True(on.Items.Single(x => x.Miles == 34).IsLocal);
        Assert.False(on.Items.Single(x => x.Miles == 80).IsLocal);
        Assert.Null(off.LocalRadiusMiles);
        Assert.All(off.Items, x => Assert.False(x.IsLocal));
    }

    [Fact]
    public async Task ShowsTheNearest25_ButCountsEveryone_AndBreaksTiesByName()
    {
        var (world, _) = JobAtPortland();
        for (var i = 0; i < 30; i++)
            SeedPerson("First", $"L{i:00}", North(Portland, 10));

        var result = await Service().GetNearbyCandidates(world.JobId, 25);

        Assert.Equal(30, result.TotalWithin);
        Assert.Equal(GeographyService.NearbyListSize, result.Items.Count);
        Assert.Equal(Enumerable.Range(0, 25).Select(i => $"First L{i:00}").ToList(), result.Items.Select(x => x.Name).ToList());
    }

    [Fact]
    public async Task ACloserCandidate_BeatsAnEarlierName_AtTheCutoff()
    {
        var (world, _) = JobAtPortland();
        for (var i = 0; i < 25; i++)
            SeedPerson("Ten", $"A{i:00}", North(Portland, 10));
        SeedPerson("Five", "Zed", North(Portland, 5));

        var result = await Service().GetNearbyCandidates(world.JobId, 25);

        Assert.Equal("Five Zed", result.Items[0].Name);
        Assert.Equal(26, result.TotalWithin);
        Assert.Equal(25, result.Items.Count);
    }

    [Fact]
    public async Task FlagsWhoAlreadyHasATicketOnThisJob()
    {
        var (world, _) = JobAtPortland();
        var applied = SeedPerson("Has", "Applied", North(Portland, 3));
        SeedPerson("Has", "Not", North(Portland, 4));
        SeedTicket(world, candidateId: applied);
        var other = SeedJob(world);
        var elsewhere = SeedPerson("Other", "Job", North(Portland, 5));
        SeedTicket(world, jobId: other, candidateId: elsewhere);

        var result = await Service().GetNearbyCandidates(world.JobId, 25);

        Assert.True(result.Items.Single(x => x.CandidateId == applied).HasLiveApplication);
        Assert.False(result.Items.Single(x => x.Name == "Has Not").HasLiveApplication);
        Assert.False(result.Items.Single(x => x.CandidateId == elsewhere).HasLiveApplication);
    }

    [Fact]
    public async Task OnlyTheZipCentre_IsExposed_AndTheNameAndArea()
    {
        var (world, _) = JobAtPortland();
        var home = North(Portland, 7);
        SeedPerson("Gia", "Near", home, city: "Gresham", state: "OR");

        var item = (await Service().GetNearbyCandidates(world.JobId, 25)).Items.Single();

        Assert.Equal("Gia Near", item.Name);
        Assert.Equal(("Gresham", "OR"), (item.HomeCity, item.HomeState));
        Assert.Equal((home.Latitude, home.Longitude), (item.Latitude, item.Longitude));
        Assert.DoesNotContain(typeof(NearbyCandidateModel).GetProperties(), x => x.Name.Contains("Postal") || x.Name.Contains("Zip") || x.Name.Contains("Street") || x.Name.Contains("Address") || x.Name.Contains("Email") || x.Name.Contains("Phone"));
    }

    [Fact]
    public void TheModels_CarryNoMoney()
    {
        var words = new[] { "rate", "pay", "bill", "margin", "price", "money", "amount", "cost", "salary", "compensation" };
        foreach (var type in new[] { typeof(NearbyCandidatesModel), typeof(NearbyCandidateModel), typeof(TicketDistanceModel) })
            Assert.DoesNotContain(type.GetProperties(), p => words.Any(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task AJobWithNoFacility_SaysSo()
    {
        var world = SeedWorld();
        SeedPerson("Gia", "Near", North(Portland, 5));

        var result = await Service().GetNearbyCandidates(world.JobId, 50);

        Assert.Equal(NearbyOriginStatusConstants.NoFacility, result.OriginStatus);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalWithin);
        Assert.Null(result.FacilityLatitude);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("99999")]
    public async Task AFacilityWithNoRecognisedZip_SaysSo(string? zip)
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, null, zip);
        SeedPerson("Gia", "Near", North(Portland, 5));

        var result = await Service().GetNearbyCandidates(world.JobId, 50);

        Assert.Equal(NearbyOriginStatusConstants.FacilityZipUnknown, result.OriginStatus);
        Assert.Equal("Cedar Grove Riverside", result.FacilityName);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task AFacilityWithOnlyAZipText_FallsBackToTheLookup()
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, null, "97201");
        SeedPerson("Gia", "Near", North(Portland, 5));

        var result = await Service().GetNearbyCandidates(world.JobId, 50);

        Assert.Equal(NearbyOriginStatusConstants.Known, result.OriginStatus);
        Assert.Single(result.Items);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(500)]
    [InlineData(-25)]
    public async Task OnlyTheFourChipRadii_AreAccepted(int miles)
    {
        var (world, _) = JobAtPortland();

        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetNearbyCandidates(world.JobId, miles));
    }

    [Theory]
    [InlineData(25)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(250)]
    public async Task EachChipRadius_Works(int miles)
    {
        var (world, _) = JobAtPortland();

        Assert.Equal(miles, (await Service().GetNearbyCandidates(world.JobId, miles)).WithinMiles);
    }

    [Fact]
    public async Task AnUnknownJob_Is404()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetNearbyCandidates(Guid.NewGuid(), 50));

    [Fact]
    public async Task AConfidentialJob_Is404ForSomeoneWithoutAccess_AndOpenForViewConfidentialJobsOrAGrant()
    {
        var (world, _) = JobAtPortland(confidential: true);
        SeedPerson("Gia", "Near", North(Portland, 5));

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetNearbyCandidates(world.JobId, 50));

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewConfidentialJobs);
        Assert.Single((await Service().GetNearbyCandidates(world.JobId, 50)).Items);

        var granted = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        GrantJobRole(world.JobId, granted, JobRoleConstants.Recruiter);
        Assert.Single((await Service().GetNearbyCandidates(world.JobId, 50)).Items);
    }
}
