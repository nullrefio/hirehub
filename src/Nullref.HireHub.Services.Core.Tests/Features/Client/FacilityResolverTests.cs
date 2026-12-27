using Nullref.HireHub.Services.Core.Features.Client.Services;
using Nullref.HireHub.Services.Core.Features.Client.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Client;

/// <summary>Chunk 57a: <c>FacilityResolver.ResolveOrCreate</c>, the rule the Integration API and CSV import use to turn a bare facility name (or an external id) into a facility record.</summary>
public class FacilityResolverTests : TestBase
{
    private FacilityResolver Resolver() => GetService<FacilityResolver>();

    private (Guid ClientId, Guid FacilityId) Seed(string client = "Mercy Health", string facility = "Mercy General", string? externalId = null, bool active = true)
    {
        using var context = OpenTenantContext();
        var c = context.Client.FirstOrDefault(x => x.Name == client) ?? new TenantEntity.Client { Name = client };
        if (c.CreatedTimestamp == default)
            context.Client.Add(c);
        var f = new TenantEntity.Facility { ClientId = c.Id, Name = facility, ExternalId = externalId, IsActive = active };
        context.Facility.Add(f);
        context.SaveChanges();
        return (c.Id, f.Id);
    }

    [Fact]
    public async Task ABlankNameAndExternalId_ResolveToNothing()
    {
        Assert.Null(await Resolver().ResolveOrCreate("  ", null));
        Assert.Null(await Resolver().ResolveOrCreate(null, " "));
    }

    [Fact]
    public async Task AnExactNameMatch_IgnoresCaseAndSpaces_AndCreatesNothing()
    {
        var (_, facilityId) = Seed();

        var resolved = await Resolver().ResolveOrCreate("  MERCY general ");
        await serviceConfiguration.TenantContext.SaveChangesAsync();

        Assert.NotNull(resolved);
        Assert.False(resolved!.Created);
        Assert.Equal(facilityId, resolved.FacilityId);
        Assert.Equal("Mercy General", resolved.Name);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Facility.Count());
        Assert.Equal(1, context.Client.Count());
    }

    [Fact]
    public async Task ANewName_CreatesAFacilityUnderAClientWithTheSameName_KindOther()
    {
        var resolved = await Resolver().ResolveOrCreate("St. David's Medical Center");
        await serviceConfiguration.TenantContext.SaveChangesAsync();

        Assert.True(resolved!.Created);
        using var context = OpenTenantContext();
        var facility = context.Facility.Include(x => x.Client).Single();
        Assert.Equal(resolved.FacilityId, facility.Id);
        Assert.Equal("St. David's Medical Center", facility.Name);
        Assert.Equal("St. David's Medical Center", facility.Client!.Name);
        Assert.Equal(ClientKindConstants.Other, facility.Client.Kind);
        Assert.True(facility.IsActive);
    }

    [Fact]
    public async Task ANewName_WithAClientHint_GoesUnderThatExistingClient()
    {
        var (clientId, _) = Seed("Mercy Health", "Mercy General");

        var resolved = await Resolver().ResolveOrCreate("Mercy North", clientHint: "mercy health");
        await serviceConfiguration.TenantContext.SaveChangesAsync();

        Assert.True(resolved!.Created);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Client.Count());
        Assert.Equal(clientId, context.Facility.Single(x => x.Id == resolved.FacilityId).ClientId);
    }

    [Fact]
    public async Task AnExternalIdThatMatches_WinsOverTheName()
    {
        var (_, facilityId) = Seed(externalId: "fac-9");

        var resolved = await Resolver().ResolveOrCreate("A Completely Different Name", "fac-9");

        Assert.False(resolved!.Created);
        Assert.Equal(facilityId, resolved.FacilityId);
        Assert.Equal("Mercy General", resolved.Name);
    }

    [Fact]
    public async Task AFacilityFoundByName_AdoptsTheExternalIdTheBoardNowSupplies()
    {
        var (_, facilityId) = Seed();

        var resolved = await Resolver().ResolveOrCreate("Mercy General", "fac-7");
        await serviceConfiguration.TenantContext.SaveChangesAsync();

        Assert.Equal(facilityId, resolved!.FacilityId);
        using var context = OpenTenantContext();
        Assert.Equal("fac-7", context.Facility.Single().ExternalId);
    }

    [Fact]
    public async Task AnUnknownExternalId_CreatesTheFacilityWithIt_UsingTheNameWhenGiven()
    {
        var withName = await Resolver().ResolveOrCreate("Bayview", "fac-1");
        var withoutName = await Resolver().ResolveOrCreate(null, "fac-2");
        await serviceConfiguration.TenantContext.SaveChangesAsync();

        Assert.True(withName!.Created);
        Assert.Equal("Bayview", withName.Name);
        Assert.Equal("fac-2", withoutName!.Name);
        using var context = OpenTenantContext();
        Assert.Equal(new[] { "fac-1", "fac-2" }, context.Facility.Select(x => x.ExternalId!).OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task TwoResolvesOfTheSameNewNameInOneBatch_CreateOneFacilityAndOneClient()
    {
        var first = await Resolver().ResolveOrCreate("Harbor Hospital");
        var second = await Resolver().ResolveOrCreate("harbor hospital");
        await serviceConfiguration.TenantContext.SaveChangesAsync();

        Assert.True(first!.Created);
        Assert.False(second!.Created);
        Assert.Equal(first.FacilityId, second.FacilityId);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Facility.Count());
        Assert.Equal(1, context.Client.Count());
    }

    [Fact]
    public async Task AnActiveFacilityIsPreferredOverARetiredOneOfTheSameName()
    {
        Seed("Old Client", "Shared Name", active: false);
        var (_, activeId) = Seed("New Client", "Shared Name", active: true);

        var resolved = await Resolver().ResolveOrCreate("Shared Name");

        Assert.Equal(activeId, resolved!.FacilityId);
    }

    [Fact]
    public async Task Find_ChangesNothing()
    {
        var found = await FacilityLookup.Find(serviceConfiguration.TenantContext, "Nowhere General");

        Assert.Null(found);
        Assert.Empty(serviceConfiguration.TenantContext.ChangeTracker.Entries());
    }
}
