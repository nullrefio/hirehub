using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

public class IntegrationPostingServiceTests : IntegrationServiceTestBase
{
    [Fact]
    public async Task List_ClientWithoutOptIn_Returns403WithCode()
    {
        SeedNativeJob(isPosted: true);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Postings(ClientA).List(new ListIntegrationPostingsModel()));

        Assert.Equal("postings_not_enabled", ex.Code);
    }

    [Fact]
    public async Task Get_And_GetQuestions_ClientWithoutOptIn_Return403()
    {
        var job = SeedNativeJob(isPosted: true);

        await Assert.ThrowsAsync<CodedForbiddenException>(() => Postings(ClientA).Get(job.Id));
        await Assert.ThrowsAsync<CodedForbiddenException>(() => Postings(ClientA).GetQuestions(job.Id));
    }

    [Fact]
    public async Task List_WithOptIn_ReturnsEveryPublicJob_ButNotUnpostedClosedOrConfidential()
    {
        EnablePostings(ClientA);
        var visible = SeedNativeJob("Visible", isPosted: true);
        SeedNativeJob("Unposted");
        SeedNativeJob("Closed", isPosted: true, isOpen: false);
        SeedNativeJob("Secret", isPosted: true, isConfidential: true);

        var result = await Postings(ClientA).List(new ListIntegrationPostingsModel());

        var item = Assert.Single(result.Items);
        Assert.Equal(visible.Id, item.Id);
        Assert.True(item.IsAvailable);
        Assert.Null(item.Description);
    }

    [Fact]
    public async Task List_OwnedByYou_IsTrueOnlyForTheCallersOwnJobs_AndExposesItsExternalId()
    {
        EnablePostings(ClientA);
        EnablePostings(ClientB);
        var mine = await Jobs(ClientA).Upsert("mine-1", Push(post: true, compensation: true));
        var theirs = await Jobs(ClientB).Upsert("theirs-1", Push(post: true, compensation: true));
        SeedNativeJob("Native", isPosted: true, externalId: "native-1");

        var result = await Postings(ClientA).List(new ListIntegrationPostingsModel());

        Assert.Equal(3, result.Items.Count);
        var own = result.Items.Single(x => x.Id == mine.Id);
        Assert.True(own.OwnedByYou);
        Assert.Equal("mine-1", own.ExternalId);
        var other = result.Items.Single(x => x.Id == theirs.Id);
        Assert.False(other.OwnedByYou);
        Assert.Null(other.ExternalId);
        Assert.Null(result.Items.Single(x => x.Title == "Native").ExternalId);
    }

    [Fact]
    public async Task Get_ReturnsDescription_AndCareerSiteUrl()
    {
        EnablePostings(ClientA);
        var job = SeedNativeJob("Nurse", isPosted: true);

        var result = await Postings(ClientA).Get(job.Id);

        Assert.Equal("Native description", result.Description);
        Assert.Contains(job.Id.ToString(), result.CareerSiteUrl);
    }

    [Theory]
    [InlineData("unposted")]
    [InlineData("closed")]
    [InlineData("confidential")]
    [InlineData("unknown")]
    public async Task Get_InvisibleJob_Returns404JobNotFound(string kind)
    {
        EnablePostings(ClientA);
        var id = kind switch
        {
            "unposted" => SeedNativeJob().Id,
            "closed" => SeedNativeJob(isPosted: true, isOpen: false).Id,
            "confidential" => SeedNativeJob(isPosted: true, isConfidential: true).Id,
            _ => Guid.NewGuid(),
        };

        var ex = await Assert.ThrowsAsync<CodedNotFoundException>(() => Postings(ClientA).Get(id));
        Assert.Equal("job_not_found", ex.Code);
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Postings(ClientA).GetQuestions(id));
    }

    [Fact]
    public async Task List_UpdatedSince_IncludesTombstonesForEverPostedJobs_WithoutAnyContent()
    {
        EnablePostings(ClientA);
        var since = DateTime.UtcNow.AddMinutes(-5);
        var job = await Jobs(ClientB).Upsert("b-1", Push(post: true, compensation: true));
        await Jobs(ClientB).Upsert("b-1", Push(post: true, compensation: true, status: IntegrationJobStatusConstants.Closed));
        SeedNativeJob("Never posted");
        SeedNativeJob("Secret", isPosted: true, isConfidential: true);

        var result = await Postings(ClientA).List(new ListIntegrationPostingsModel { UpdatedSince = since });

        var tomb = Assert.Single(result.Items);
        Assert.Equal(job.Id, tomb.Id);
        Assert.False(tomb.IsAvailable);
        Assert.Null(tomb.Title);
        Assert.Null(tomb.Description);
        Assert.Null(tomb.ExternalUrl);
        Assert.False(tomb.OwnedByYou);
        Assert.Null(tomb.ExternalId);
        Assert.NotNull(tomb.UpdatedAt);
    }

    [Fact]
    public async Task List_Paging_And_Validation()
    {
        EnablePostings(ClientA);
        for (var i = 0; i < 3; i++)
            SeedNativeJob($"J{i}", isPosted: true);

        var first = await Postings(ClientA).List(new ListIntegrationPostingsModel { PageSize = 2 });
        var second = await Postings(ClientA).List(new ListIntegrationPostingsModel { Page = 2, PageSize = 2 });

        Assert.Equal(3, first.TotalItems);
        Assert.True(first.HasMore);
        Assert.Single(second.Items);
        Assert.False(second.HasMore);
        await Assert.ThrowsAsync<RequestValidationException>(() => Postings(ClientA).List(new ListIntegrationPostingsModel { PageSize = 500 }));
    }

    [Fact]
    public async Task GetQuestions_ExcludesConfidential_AppliesRequiredOverride_AndOrders()
    {
        EnablePostings(ClientA);
        var job = SeedNativeJob(isPosted: true);
        var second = SeedQuestion(job.Id, "Licensed?", required: false, requiredOverride: true, order: 2, ghost: "Yes or no");
        var first = SeedQuestion(job.Id, "Years of experience", required: true, order: 1, type: CustomFieldTypeConstants.Multiline);
        SeedQuestion(job.Id, "Secret", confidential: true, order: 0);

        var result = await Postings(ClientA).GetQuestions(job.Id);

        Assert.Equal(new[] { first, second }, result.Select(x => x.Id).ToArray());
        Assert.True(result[0].IsRequired);
        Assert.True(result[1].IsRequired);
        Assert.Equal("Yes or no", result[1].GhostText);
        Assert.Equal(CustomFieldTypeConstants.Multiline, result[0].Type);
    }

    [Fact]
    public async Task List_HasQuestions_IsReportedPerPosting()
    {
        EnablePostings(ClientA);
        var withQ = SeedNativeJob("With", isPosted: true);
        SeedNativeJob("Without", isPosted: true);
        SeedQuestion(withQ.Id, "Q");

        var result = await Postings(ClientA).List(new ListIntegrationPostingsModel());

        Assert.True(result.Items.Single(x => x.Id == withQ.Id).HasQuestions);
        Assert.False(result.Items.Single(x => x.Title == "Without").HasQuestions);
    }

    [Fact]
    public async Task SecondTenant_SeesOnlyItsOwnPostings()
    {
        EnablePostings(ClientA);
        SeedNativeJob("Tenant one job", isPosted: true);
        var other = BuildOtherTenant();

        var result = await other.Postings.List(new ListIntegrationPostingsModel());

        Assert.Empty(result.Items);
    }
}

public class IntegrationCompanyServiceTests : IntegrationServiceTestBase
{
    [Fact]
    public async Task Get_ReturnsPublicProfile_AndCareerSiteUrl()
    {
        ConfigureCompany(c =>
        {
            c.Name = "Acme Health";
            c.Website = "https://acme.example";
            c.Headline = "Care that travels";
            c.PrimaryColorHex = "#112233";
        });

        var result = await Company().Get();

        Assert.Equal("Acme Health", result.Name);
        Assert.Equal("https://acme.example", result.Website);
        Assert.Equal("Care that travels", result.Headline);
        Assert.Equal("#112233", result.PrimaryColorHex);
        Assert.StartsWith(SiteBaseUrl, result.CareerSiteUrl);
    }

    [Fact]
    public async Task Get_WithoutBaseUrl_HasNoCareerSiteUrl()
    {
        ConfigureCompany(c => c.Name = "Acme Health");

        Assert.Null((await Company(withBaseUrl: false).Get()).CareerSiteUrl);
    }
}
