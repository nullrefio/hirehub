using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Client;

/// <summary>Chunk 57a: the Integration API still accepts a bare <c>facility</c> string; HireHub now resolves it to a facility record (creating a client and facility when needed). The optional <c>facilityExternalId</c> pins the record.</summary>
public class IntegrationFacilityTests : IntegrationServiceTestBase
{
    [Fact]
    public async Task ABareFacilityString_CreatesAClientAndFacility_AndTheJobPointsAtIt()
    {
        var result = await Jobs(ClientA).Upsert("ext-1", Push());

        // The contract is unchanged: the same string comes back.
        Assert.Equal("St. David's Medical Center", result.Facility);
        using var context = OpenTenantContext();
        var job = context.Job.Single();
        var facility = context.Facility.Include(x => x.Client).Single();
        Assert.Equal(facility.Id, job.FacilityId);
        Assert.Equal("St. David's Medical Center", job.Facility);
        Assert.Equal("St. David's Medical Center", facility.Client!.Name);
        Assert.Equal(ClientKindConstants.Other, facility.Client.Kind);
    }

    [Fact]
    public async Task APushNamingAnExistingFacility_IgnoringCase_ReusesIt()
    {
        Guid facilityId;
        using (var context = OpenTenantContext())
        {
            var client = new TenantEntity.Client { Name = "Ascension Seton", Kind = ClientKindConstants.HealthSystem };
            var facility = new TenantEntity.Facility { ClientId = client.Id, Name = "St. David's Medical Center" };
            context.Client.Add(client);
            context.Facility.Add(facility);
            context.SaveChanges();
            facilityId = facility.Id;
        }
        var push = Push();
        push.Facility = "ST. DAVID'S MEDICAL CENTER";

        await Jobs(ClientA).Upsert("ext-1", push);
        await Jobs(ClientB).Upsert("ext-2", push);

        using var verify = OpenTenantContext();
        Assert.Equal(1, verify.Facility.Count());
        Assert.Equal(1, verify.Client.Count());
        Assert.All(verify.Job, job => Assert.Equal(facilityId, job.FacilityId));
        Assert.All(verify.Job, job => Assert.Equal("St. David's Medical Center", job.Facility));
    }

    [Fact]
    public async Task TheFacilityExternalId_PinsTheRecord_WhateverTheNameSays()
    {
        var first = Push();
        first.FacilityExternalId = "fac-42";
        await Jobs(ClientA).Upsert("ext-1", first);
        var second = Push();
        second.Facility = "Renamed By The Board";
        second.FacilityExternalId = "fac-42";

        await Jobs(ClientA).Upsert("ext-2", second);

        using var context = OpenTenantContext();
        var facility = Assert.Single(context.Facility);
        Assert.Equal("fac-42", facility.ExternalId);
        Assert.All(context.Job, job => Assert.Equal(facility.Id, job.FacilityId));
    }

    [Fact]
    public async Task APushWithNoFacility_ClearsTheJobsFacilityLikeEveryOtherOmittedField()
    {
        var service = Jobs(ClientA);
        await service.Upsert("ext-1", Push());
        var without = Push();
        without.Facility = null;

        await service.Upsert("ext-1", without);

        using var context = OpenTenantContext();
        var job = context.Job.Single();
        Assert.Null(job.FacilityId);
        Assert.Null(job.Facility);
    }

    [Fact]
    public async Task ABatchNamingTheSameNewFacilityThreeTimes_CreatesOneFacilityAndOneClient()
    {
        var result = await Jobs(ClientA).UpsertBatch(Batch(Item("a", Push()), Item("b", Push()), Item("c", Push())));

        Assert.Equal(3, result.Items.Count);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Facility.Count());
        Assert.Equal(1, context.Client.Count());
        Assert.Equal(3, context.Job.Count(x => x.FacilityId != null));
    }

    [Fact]
    public async Task ARefusedPush_LeavesNoFacilityBehind()
    {
        var service = Jobs(ClientA);
        await service.Upsert("ext-1", Push(post: false));
        using (var context = OpenTenantContext())
        {
            var company = context.Company.FirstOrDefault() ?? context.Company.Add(new TenantEntity.Company { Name = "Acme" }).Entity;
            company.RequireCompensationRangeForPosting = true;
            context.SaveChanges();
        }
        var refused = Push(post: true);
        refused.Facility = "A Brand New Hospital";

        await Assert.ThrowsAnyAsync<Exception>(() => service.Upsert("ext-1", refused));

        using var verify = OpenTenantContext();
        Assert.DoesNotContain(verify.Facility, x => x.Name == "A Brand New Hospital");
    }
}
