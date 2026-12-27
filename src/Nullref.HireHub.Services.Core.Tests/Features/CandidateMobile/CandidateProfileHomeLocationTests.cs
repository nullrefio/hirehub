using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;

/// <summary>Chunk 68a: PUT candidate/profile/home-location: every Candidate row of the session's email (and nobody else's), audited per changed row, shown on the profile.</summary>
public class CandidateProfileHomeLocationTests : CandidateMobileTestBase
{
    private static SetCandidateHomeLocationModel Body(string? zip = "97030", string? city = "Gresham", string? state = "OR")
        => new() { HomeCity = city, HomeState = state, HomePostalCode = zip };

    [Fact]
    public async Task UpdateHomeLocation_ChangesEveryRowOfTheEmail_AndNobodyElses_AndAuditsEachChangedRow()
    {
        var first = SeedTicket();
        var second = SeedTicket();
        var other = SeedTicket(Other);

        var profile = await BuildProfile().UpdateHomeLocation(Body());

        Assert.Equal("Gresham", profile.HomeCity);
        Assert.Equal("OR", profile.HomeState);
        Assert.Equal("97030", profile.HomePostalCode);
        using var context = OpenTenantContext();
        foreach (var id in new[] { first.CandidateId, second.CandidateId })
        {
            var row = context.Candidate.Single(x => x.Id == id);
            Assert.Equal("97030", row.HomePostalCode);
            Assert.Equal(ZipCentroids.Shared.Find("97030")!.Value.Latitude, row.HomeLatitude);
        }

        var untouched = context.Candidate.Single(x => x.Id == other.CandidateId);
        Assert.Null(untouched.HomePostalCode);
        Assert.Null(untouched.HomeLatitude);
        Assert.Equal(2, context.AuditEntry.Count(x => x.Action == AuditActionConstants.Update && (x.SubjectId == first.CandidateId || x.SubjectId == second.CandidateId)));
        Assert.Equal(0, context.AuditEntry.Count(x => x.SubjectId == other.CandidateId));
    }

    [Fact]
    public async Task SavingTheSameValuesAgain_WritesNoMoreAuditRows()
    {
        var seeded = SeedTicket();
        await BuildProfile().UpdateHomeLocation(Body());

        await BuildProfile().UpdateHomeLocation(Body());

        using var context = OpenTenantContext();
        Assert.Equal(1, context.AuditEntry.Count(x => x.SubjectId == seeded.CandidateId && x.Action == AuditActionConstants.Update));
    }

    [Fact]
    public async Task BlanksClear_AndAnUnknownZipIsKeptWithoutAPoint()
    {
        var seeded = SeedTicket();
        await BuildProfile().UpdateHomeLocation(Body());

        await BuildProfile().UpdateHomeLocation(Body(zip: "99999"));
        using (var context = OpenTenantContext())
            Assert.Null(context.Candidate.Single(x => x.Id == seeded.CandidateId).HomeLatitude);

        var cleared = await BuildProfile().UpdateHomeLocation(new SetCandidateHomeLocationModel());
        Assert.Null(cleared.HomeCity);
        Assert.Null(cleared.HomePostalCode);
    }

    [Fact]
    public async Task AMalformedZipOrAnUnknownState_Is422()
    {
        SeedTicket();

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildProfile().UpdateHomeLocation(Body(zip: "abc")));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildProfile().UpdateHomeLocation(Body(state: "ZZ")));
    }

    [Fact]
    public async Task Get_ShowsTheHomeLocationOfTheNewestRow()
    {
        SeedTicket();
        await BuildProfile().UpdateHomeLocation(Body());

        var profile = await BuildProfile().Get();

        Assert.Equal("Gresham", profile.HomeCity);
        Assert.Equal("97030", profile.HomePostalCode);
    }

    [Fact]
    public async Task AnEmailWithNoCandidateRow_Is404()
    {
        SignInCandidate("nobody@example.com");

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildProfile().UpdateHomeLocation(Body()));
    }
}
