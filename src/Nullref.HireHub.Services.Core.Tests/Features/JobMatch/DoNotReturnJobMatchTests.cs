using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using System.Text.Json;
using Nullref.Common.ModelBases.Exceptions;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

/// <summary>
/// Chunk 67b, decision 9 and plan deviation P3: a candidate is never told they are Do Not Return. The app's job list and the weekly digest drop a job at a facility (or client) that barred them, silently, before scoring; "I'm interested" answers the same
/// 404 as for a job that is not open; and no candidate-facing text contains "Do Not Return" or "DNR". The staff queue's note is the staff side of the same rule (see the redeployment tests).
/// </summary>
public class DoNotReturnJobMatchTests : JobMatchTestBase
{
    private (Guid Barred, Guid Free, Guid StMarys) Seed(string profileEmail = CandidateEmail, DoNotReturnScopeConstants scope = DoNotReturnScopeConstants.Facility, bool cleared = false)
    {
        var profile = SeedProfile(profileEmail);
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var barred = SeedJob("ICU at St. Mary's");
        var free = SeedJob("ICU elsewhere");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == barred).FacilityId = stMarys;
            context.SaveChanges();
        }

        SeedEvaluatedPlacement(profile, stMarys, scope, cleared: cleared);
        return (barred, free, stMarys);
    }

    [Fact]
    public async Task TheList_OmitsAJobAtABarredFacility_AndSaysNothingAboutWhy()
    {
        await BuildAvailability().Save(Open());
        var (barred, free, _) = Seed();

        var page = await BuildMatches().List(1);

        Assert.Equal([free], page.Items.Select(x => x.JobId));
        Assert.DoesNotContain(barred, page.Items.Select(x => x.JobId));
        var json = JsonSerializer.Serialize(page);
        Assert.DoesNotContain("Do Not Return", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DNR", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("St. Mary", json);
    }

    [Fact]
    public async Task TheDistanceReason_IsTheCandidatesOwn_AndLeaksNothingAboutADoNotReturn()
    {
        await BuildAvailability().Save(Open());
        var (barred, free, stMarys) = Seed();
        var home = new Nullref.HireHub.Geo.GeoPoint(45.5, -122.7);
        using (var context = OpenTenantContext())
        {
            foreach (var row in context.Candidate)
            {
                row.HomeLatitude = home.Latitude;
                row.HomeLongitude = home.Longitude;
            }

            // Both jobs sit within a few miles of the candidate; the barred one is the nearest.
            var barredFacility = context.Facility.Single(x => x.Id == stMarys);
            barredFacility.Latitude = home.Latitude;
            barredFacility.Longitude = home.Longitude;
            var other = new TenantEntity.Facility { ClientId = barredFacility.ClientId, Name = "Mercy North", Latitude = home.Latitude + 0.1, Longitude = home.Longitude };
            context.Facility.Add(other);
            context.SaveChanges();
            context.Job.Single(x => x.Id == free).FacilityId = other.Id;
            context.SaveChanges();
        }

        // A client-scoped DNR would bar both; this one is facility scoped, so only the St. Mary's job goes.
        var page = await BuildMatches().List(1);

        var match = Assert.Single(page.Items);
        Assert.Equal(free, match.JobId);
        Assert.Contains(match.MatchReasons, x => x.StartsWith("About ") && x.EndsWith(" mi from home"));
        var json = JsonSerializer.Serialize(page);
        Assert.DoesNotContain("Do Not Return", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DNR", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("St. Mary", json);
        Assert.DoesNotContain(barred, page.Items.Select(x => x.JobId));
    }

    [Fact]
    public async Task AClearedDoNotReturn_DropsNothing()
    {
        await BuildAvailability().Save(Open());
        var (barred, free, _) = Seed(cleared: true);
        Assert.Equal(new[] { barred, free }.Order(), (await BuildMatches().List(1)).Items.Select(x => x.JobId).Order());
    }

    [Fact]
    public async Task AClientScopedDoNotReturn_DropsAJobAtAnotherFacilityOfTheSameClient()
    {
        await BuildAvailability().Save(Open());
        var (barred, free, _) = Seed(scope: DoNotReturnScopeConstants.Client);
        Guid clientId;
        Guid north;
        using (var context = OpenTenantContext())
        {
            clientId = context.Facility.Single(x => x.Name == "St. Mary's").ClientId;
            var facility = new TenantEntity.Facility { ClientId = clientId, Name = "Mercy North" };
            context.Facility.Add(facility);
            context.SaveChanges();
            north = facility.Id;
        }

        var sibling = SeedJob("ICU at Mercy North");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == sibling).FacilityId = north;
            context.SaveChanges();
        }

        var page = await BuildMatches().List(1);

        Assert.Equal([free], page.Items.Select(x => x.JobId));
        Assert.DoesNotContain(page.Items, x => x.JobId == barred || x.JobId == sibling);
    }

    [Fact]
    public async Task ADoNotReturnOnAnotherRowWithTheSameEmail_AlsoDropsTheJob()
    {
        await BuildAvailability().Save(Open());
        SeedProfile();
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var barred = SeedJob("ICU at St. Mary's");
        var free = SeedJob("ICU elsewhere");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == barred).FacilityId = stMarys;
            context.SaveChanges();
        }

        var duplicateRow = SeedProfile(CandidateEmail.ToUpperInvariant(), resume: false, first: "Nia", last: "Duplicate");
        SeedEvaluatedPlacement(duplicateRow, stMarys);

        Assert.Equal([free], (await BuildMatches().List(1)).Items.Select(x => x.JobId));
    }

    [Fact]
    public async Task Interest_InABarredJob_IsTheSame404AsAJobThatIsNotOpen_WithNoReason_AndCreatesNoTicket()
    {
        await BuildAvailability().Save(Open());
        var (barred, free, _) = Seed();
        var closed = SeedJob("ICU closed", open: false);

        var forBarred = await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildMatches().Interest(barred));
        var forClosed = await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildMatches().Interest(closed));

        Assert.Equal(forClosed.Message, forBarred.Message);
        Assert.DoesNotContain("Do Not Return", forBarred.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DNR", forBarred.Message);
        Assert.Equal(0, TicketCount(barred));
        Assert.False((await BuildMatches().Interest(free)).AlreadyInterested);
    }

    [Fact]
    public async Task TheDigest_SkipsABarredJob_SoItNeverCountsTowardsTheMessage()
    {
        await BuildAvailability().Save(Open());
        var (_, _, _) = Seed();

        Assert.Equal(1, await BuildDigest().SendDigests());

        var row = Assert.Single(Rows().Where(x => x.Type == NotificationTypeConstants.JobMatches));
        Assert.Equal("1 new assignment matches your availability.", row.Body);
        Assert.DoesNotContain("Do Not Return", row.Title + row.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheDigest_SendsNothing_WhenTheOnlyNewJobIsBarred()
    {
        await BuildAvailability().Save(Open());
        var profile = SeedProfile();
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var barred = SeedJob("ICU at St. Mary's");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == barred).FacilityId = stMarys;
            context.SaveChanges();
        }

        SeedEvaluatedPlacement(profile, stMarys);

        Assert.Equal(0, await BuildDigest().SendDigests());
        Assert.Empty(Rows().Where(x => x.Type == NotificationTypeConstants.JobMatches));
    }
}
