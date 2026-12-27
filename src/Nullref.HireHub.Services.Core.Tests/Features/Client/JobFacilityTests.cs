using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Client;

/// <summary>Chunk 57a: a job points at a facility record and keeps its text <c>Facility</c> in step; a bare string with no id still works.</summary>
public class JobFacilityTests : TestBase
{
    private JobService Service() => GetService<JobService>(GetJobAuthorizationService());

    private (Guid ClientId, Guid FacilityId) SeedFacility(string client = "Mercy Health", string facility = "Mercy General", bool active = true, bool clientActive = true)
    {
        using var context = OpenTenantContext();
        var c = new TenantEntity.Client { Name = client, IsActive = clientActive };
        var f = new TenantEntity.Facility { ClientId = c.Id, Name = facility, IsActive = active };
        context.Client.Add(c);
        context.Facility.Add(f);
        context.SaveChanges();
        return (c.Id, f.Id);
    }

    [Fact]
    public async Task Create_WithAFacilityId_WritesTheRecordAndTheName_AndReturnsTheClient()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var (clientId, facilityId) = SeedFacility();

        var job = await Service().Create(new CreateJobModel { Title = "ICU RN", FacilityId = facilityId, Facility = "typed over" });

        Assert.Equal(facilityId, job.FacilityId);
        Assert.Equal("Mercy General", job.Facility);
        Assert.Equal(clientId, job.ClientId);
        Assert.Equal("Mercy Health", job.ClientName);
        var read = await Service().Get(job.Id);
        Assert.Equal(facilityId, read.FacilityId);
        Assert.Equal("Mercy Health", read.ClientName);
        Assert.Equal("Mercy Health", (await Service().List()).Items.Single().ClientName);
    }

    [Fact]
    public async Task Create_WithOnlyAFacilityString_StillWorks_AndLeavesNoRecord()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);

        var job = await Service().Create(new CreateJobModel { Title = "ICU RN", Facility = "Riverside Medical Center" });

        Assert.Equal("Riverside Medical Center", job.Facility);
        Assert.Null(job.FacilityId);
        Assert.Null(job.ClientName);
    }

    [Fact]
    public async Task Create_AnUnknownOrRetiredFacility_Is422()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var (_, retired) = SeedFacility("Old Health", "Old General", active: false);
        var (_, retiredClient) = SeedFacility("Closed Health", "Closed General", clientActive: false);

        var unknown = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Create(new CreateJobModel { Title = "x", FacilityId = Guid.NewGuid() }));
        var inactive = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Create(new CreateJobModel { Title = "x", FacilityId = retired }));
        var inactiveClient = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Create(new CreateJobModel { Title = "x", FacilityId = retiredClient }));

        Assert.Equal("facility_not_found", unknown.Code);
        Assert.Equal("facility_inactive", inactive.Code);
        Assert.Equal("facility_inactive", inactiveClient.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.Job);
    }

    [Fact]
    public async Task Update_SetsTheFacility_LeavesItWhenOmitted_AndClearsItOnRequest()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var (_, first) = SeedFacility("Mercy Health", "Mercy General");
        var (secondClient, second) = SeedFacility("Baptist Health", "Baptist East");
        var job = await Service().Create(new CreateJobModel { Title = "ICU RN", FacilityId = first });

        var moved = await Service().Update(job.Id, new UpdateJobModel { Title = "ICU RN", FacilityId = second });
        Assert.Equal(second, moved.FacilityId);
        Assert.Equal("Baptist East", moved.Facility);
        Assert.Equal(secondClient, moved.ClientId);

        // An update from before facilities existed sends neither field: the facility must survive it.
        var untouched = await Service().Update(job.Id, new UpdateJobModel { Title = "ICU RN (nights)" });
        Assert.Equal(second, untouched.FacilityId);
        Assert.Equal("Baptist East", untouched.Facility);
        Assert.Equal("Baptist Health", untouched.ClientName);

        var cleared = await Service().Update(job.Id, new UpdateJobModel { Title = "ICU RN (nights)", ClearFacility = true });
        Assert.Null(cleared.FacilityId);
        Assert.Null(cleared.Facility);
        Assert.Null(cleared.ClientName);
    }

    [Fact]
    public async Task Update_AJobMayKeepAFacilityThatWasRetiredAfterItWasChosen()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var (_, facilityId) = SeedFacility();
        var job = await Service().Create(new CreateJobModel { Title = "ICU RN", FacilityId = facilityId });
        using (var context = OpenTenantContext())
        {
            context.Facility.Single().IsActive = false;
            context.SaveChanges();
        }

        var updated = await Service().Update(job.Id, new UpdateJobModel { Title = "ICU RN 2", FacilityId = facilityId });

        Assert.Equal(facilityId, updated.FacilityId);
    }
}
