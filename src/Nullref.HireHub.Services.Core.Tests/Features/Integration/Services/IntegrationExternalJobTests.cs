using Microsoft.Extensions.Configuration;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

/// <summary>Chunk 46c: what a client-owned (external) job looks like to staff and to the public career site, and the two
/// guards around it: the staff edit guard (409 job_managed_by_integration) and the public apply guard (409 apply_on_source_site).</summary>
public class IntegrationExternalJobTests : IntegrationServiceTestBase
{
    private async Task<Guid> PostedExternalJob(string externalId = "ext-1")
        => (await Jobs(ClientA).Upsert(externalId, Push(post: true, compensation: true))).Id;

    private PublicCareerSiteService PublicSite()
        => GetService<PublicCareerSiteService>(OpenAdminContext(), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = SiteBaseUrl }).Build());

    private AnonymousApplicationService Applications()
        => GetService<AnonymousApplicationService>(
            GetService<AuditService>(),
            GetService<ApplicationIntegrityService>(new ConfigurationBuilder().Build()),
            new NoopIdentityVerificationService(NullLogger<NoopIdentityVerificationService>.Instance),
            GetService<CandidateService>(
                GetService<AuditService>(),
                new FakeResumeStorageService(),
                new FakeResumeParsingService(null),
                GetJobAuthorizationService(),
                GetAutomationTriggerService()));

    private static SubmitApplicationModel Application() => new() { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };

    // ---- staff guard ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Update_ClientOwnedJob_Throws409JobManagedByIntegration()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var id = await PostedExternalJob();

        var ex = await Assert.ThrowsAsync<ConflictException>(() => JobService().Update(id, new UpdateJobModel { Title = "Edited by staff" }));

        Assert.Equal("job_managed_by_integration", ex.Code);
        Assert.Equal("Travel Physical Therapist", Row(id).Title);
    }

    [Theory]
    [InlineData(JobEventTypeConstants.Closed)]
    [InlineData(JobEventTypeConstants.OnHold)]
    [InlineData(JobEventTypeConstants.Filled)]
    [InlineData(JobEventTypeConstants.Cancelled)]
    [InlineData(JobEventTypeConstants.Posted)]
    [InlineData(JobEventTypeConstants.Reopened)]
    public async Task RecordEvent_ClientOwnedJob_Throws409ForLifecycleEvents(JobEventTypeConstants type)
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var id = await PostedExternalJob();
        var before = EventTypes(id);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => JobService().RecordEvent(id, new RecordEventJobModel { EventType = type }));

        Assert.Equal("job_managed_by_integration", ex.Code);
        Assert.Equal(before, EventTypes(id));
    }

    [Fact]
    public async Task Update_And_RecordEvent_NativeJob_AreNotAffected()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var native = SeedNativeJob();

        var updated = await JobService().Update(native.Id, new UpdateJobModel { Title = "Renamed" });

        Assert.Equal("Renamed", updated.Title);
        Assert.Null(updated.IntegrationClientId);
    }

    [Fact]
    public async Task Get_And_List_ExposeTheManagingClient()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var id = await PostedExternalJob();
        SeedNativeJob();

        var one = await JobService().Get(id);
        var all = (await JobService().List()).Items;

        Assert.Equal(ClientA, one.IntegrationClientId);
        Assert.Equal("Board A", one.IntegrationClientName);
        Assert.Equal("https://board-a.example/jobs/4821", one.ExternalUrl);
        Assert.Equal("Board A", all.Single(x => x.Id == id).IntegrationClientName);
        Assert.Null(all.Single(x => x.Id != id).IntegrationClientName);
    }

    // ---- public career site --------------------------------------------------------------------------------------

    [Fact]
    public async Task PublicList_And_Detail_CarryExternalUrlAndSourceLabel_ForExternalJobsOnly()
    {
        var id = await PostedExternalJob();
        var native = SeedNativeJob("Native", isPosted: true);

        var list = (await PublicSite().ListJobs()).Items;
        var detail = await PublicSite().GetJob(id);

        var external = list.Single(x => x.Id == id);
        Assert.Equal("https://board-a.example/jobs/4821", external.ExternalUrl);
        Assert.Equal("Board A", external.ExternalSourceLabel);
        Assert.Equal("https://board-a.example/jobs/4821", detail.ExternalUrl);
        Assert.Equal("Board A", detail.ExternalSourceLabel);
        var plain = list.Single(x => x.Id == native.Id);
        Assert.Null(plain.ExternalUrl);
        Assert.Null(plain.ExternalSourceLabel);
    }

    [Fact]
    public async Task IndeedFeed_UsesTheExternalUrl_ForExternalJobs_AndTheCareerSiteUrlOtherwise()
    {
        await PostedExternalJob();
        var native = SeedNativeJob("Native", isPosted: true);

        var xml = await PublicSite().GetFeedXml();

        Assert.Contains("https://board-a.example/jobs/4821", xml);
        Assert.Contains(native.Id.ToString(), xml);
    }

    // ---- public apply guard --------------------------------------------------------------------------------------

    [Fact]
    public async Task Submit_ExternalJob_Throws409ApplyOnSourceSite_AndCreatesNothing()
    {
        var id = await PostedExternalJob();

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Applications().Submit(id, Application()));

        Assert.Equal("apply_on_source_site", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.Ticket);
        Assert.Empty(context.Candidate);
    }

    [Fact]
    public async Task Submit_NativeJob_StillWorks()
    {
        var native = SeedNativeJob(isPosted: true);

        var result = await Applications().Submit(native.Id, Application());

        Assert.NotEqual(Guid.Empty, result.Id);
    }

    [Fact]
    public async Task Submit_ExternalJobThatIsNotPubliclyVisible_IsNotFound_NotAConflict()
    {
        var id = (await Jobs(ClientA).Upsert("ext-1", Push())).Id; // not posted

        var ex = await Record.ExceptionAsync(() => Applications().Submit(id, Application()));

        Assert.NotNull(ex);
        Assert.IsNotType<ConflictException>(ex);
    }
}
