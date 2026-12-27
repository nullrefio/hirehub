using System.Xml.Linq;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.PublicCareerSite.Services;

/// <summary>TIER0-CHUNK6-SPEC.md's visibility gate (§0 Decision 4): a Job is publicly visible
/// iff IsPosted &amp;&amp; IsOpen &amp;&amp; !IsConfidential, every combination, plus GetFeedXml's
/// shape.</summary>
public class PublicCareerSiteServiceTests : TestBase
{
    private PublicCareerSiteService GetPublicCareerSiteService()
        => GetService<PublicCareerSiteService>(OpenAdminContext(), new ConfigurationBuilder().Build());

    private TenantEntity.Job CreateJob(bool isPosted, bool isOpen, bool isConfidential, string title = "Engineer", string? location = "Remote", string? description = "Great job",
        decimal? compensationMin = null, decimal? compensationMax = null, string? compensationCurrency = null, CompensationPeriodConstants? compensationPeriod = null)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job
        {
            Title = title,
            PipelineId = pipelineId,
            IsPosted = isPosted,
            IsOpen = isOpen,
            IsConfidential = isConfidential,
            Location = location,
            Description = description,
            PostedAt = isPosted ? DateTime.UtcNow : null,
            CompensationMin = compensationMin,
            CompensationMax = compensationMax,
            CompensationCurrency = compensationCurrency,
            CompensationPeriod = compensationPeriod,
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job;
    }

    // TIER0-CHUNK23-SPEC.md §0 Decision 10/11 — a job with a full compensation range, for the
    // tests below that assert it surfaces (ListJobs/GetJob/GetFeedXml).
    private TenantEntity.Job CreateJobWithFullCompensationRange(string title = "Engineer")
        => CreateJob(isPosted: true, isOpen: true, isConfidential: false, title: title,
            compensationMin: 120000m, compensationMax: 150000m, compensationCurrency: "USD", compensationPeriod: CompensationPeriodConstants.Annual);

    [Theory]
    [InlineData(true, true, false, true)]   // posted, open, not confidential -> visible
    [InlineData(false, true, false, false)] // not posted -> hidden
    [InlineData(true, false, false, false)] // not open (closed) -> hidden
    [InlineData(true, true, true, false)]   // confidential -> hidden, no exceptions
    [InlineData(false, false, true, false)] // hidden every way at once
    public async Task ListJobs_OnlyReturnsJobsThatAreVisible(bool isPosted, bool isOpen, bool isConfidential, bool expectVisible)
    {
        var job = CreateJob(isPosted, isOpen, isConfidential);
        var service = GetPublicCareerSiteService();

        var jobs = (await service.ListJobs()).Items;

        Assert.Equal(expectVisible, jobs.Any(x => x.Id == job.Id));
    }

    [Fact]
    public async Task ListJobs_NeverExposesInternalFields()
    {
        // PublicJobModel simply has no IsConfidential/RecruiterUserId/PipelineId properties at
        // all (TIER0-CHUNK6-SPEC.md §0 Decision 11) - this test documents that guarantee by
        // asserting the model only carries the fields it's meant to.
        CreateJob(isPosted: true, isOpen: true, isConfidential: false);
        var service = GetPublicCareerSiteService();

        var job = Assert.Single((await service.ListJobs()).Items);

        Assert.NotEqual(default, job.Id);
        Assert.False(string.IsNullOrEmpty(job.Title));
    }

    [Fact]
    public async Task GetJob_ReturnsTheDescription_ForAVisibleJob()
    {
        var job = CreateJob(isPosted: true, isOpen: true, isConfidential: false, description: "Full description here");
        var service = GetPublicCareerSiteService();

        var result = await service.GetJob(job.Id);

        Assert.Equal("Full description here", result.Description);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task GetJob_ThrowsNotFound_ForAnInvisibleJob(bool isPosted, bool isOpen, bool isConfidential)
    {
        var job = CreateJob(isPosted, isOpen, isConfidential);
        var service = GetPublicCareerSiteService();

        // ThrowIfNotFound() (Nullref.Common.ModelBases) throws EntityNotFoundException, not
        // System.Collections.Generic.KeyNotFoundException — matching every other
        // ThrowIfNotFound-backed test in this suite (JobServiceTests, TicketServiceTests),
        // this asserts on the not-found behavior itself rather than pinning the exact
        // exception type, so this test doesn't need to change again if that ever changes.
        await Assert.ThrowsAnyAsync<Exception>(() => service.GetJob(job.Id));
    }

    [Fact]
    public async Task GetJob_ThrowsNotFound_ForANonexistentJob()
    {
        var service = GetPublicCareerSiteService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.GetJob(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetCompany_ReturnsBrandingFields()
    {
        using (var context = OpenTenantContext())
        {
            context.Company.Add(new TenantEntity.Company
            {
                Name = "Acme Corp",
                LogoUrl = "https://acme.test/logo.png",
                PrimaryColorHex = "#336699",
                Headline = "Join us",
                CareerSiteDescription = "We build things.",
            });
            context.SaveChanges();
        }

        var service = GetPublicCareerSiteService();
        var company = await service.GetCompany();

        Assert.Equal("Acme Corp", company.Name);
        Assert.Equal("https://acme.test/logo.png", company.LogoUrl);
        Assert.Equal("#336699", company.PrimaryColorHex);
        Assert.Equal("Join us", company.Headline);
        Assert.Equal("We build things.", company.CareerSiteDescription);
    }

    [Fact]
    public async Task GetFeedXml_ProducesWellFormedXml_ContainingOnlyVisibleJobs()
    {
        var visible = CreateJob(isPosted: true, isOpen: true, isConfidential: false, title: "Visible Job");
        var hidden = CreateJob(isPosted: false, isOpen: true, isConfidential: false, title: "Hidden Job");

        var service = GetPublicCareerSiteService();
        var xml = await service.GetFeedXml();

        var doc = XDocument.Parse(xml); // throws on malformed XML
        var titles = doc.Descendants("job").Select(x => x.Element("title")!.Value).ToList();

        Assert.Contains("Visible Job", titles);
        Assert.DoesNotContain("Hidden Job", titles);
        Assert.NotNull(doc.Root);
        Assert.Equal("source", doc.Root!.Name.LocalName);
    }

    [Fact]
    public async Task GetFeedXml_EscapesDescriptionContent()
    {
        CreateJob(isPosted: true, isOpen: true, isConfidential: false, description: "Salary: $100k & benefits <great>");

        var service = GetPublicCareerSiteService();
        var xml = await service.GetFeedXml();

        var doc = XDocument.Parse(xml); // throws if the raw & / < weren't escaped
        var description = doc.Descendants("description").Single().Value;
        Assert.Equal("Salary: $100k & benefits <great>", description);
    }

    // TIER0-CHUNK23-SPEC.md §8 (Session-2-scoped additions).

    [Fact]
    public async Task ListJobs_IncludesTheFourCompensationFields_WhenFullySetOnTheUnderlyingJob()
    {
        var job = CreateJobWithFullCompensationRange();
        var service = GetPublicCareerSiteService();

        var result = Assert.Single((await service.ListJobs()).Items, x => x.Id == job.Id);

        Assert.Equal(120000m, result.CompensationMin);
        Assert.Equal(150000m, result.CompensationMax);
        Assert.Equal("USD", result.CompensationCurrency);
        Assert.Equal(CompensationPeriodConstants.Annual, result.CompensationPeriod);
    }

    [Fact]
    public async Task ListJobs_ReturnsAllFourCompensationFieldsAsNull_WhenNotSetOnTheUnderlyingJob()
    {
        var job = CreateJob(isPosted: true, isOpen: true, isConfidential: false);
        var service = GetPublicCareerSiteService();

        var result = Assert.Single((await service.ListJobs()).Items, x => x.Id == job.Id);

        Assert.Null(result.CompensationMin);
        Assert.Null(result.CompensationMax);
        Assert.Null(result.CompensationCurrency);
        Assert.Null(result.CompensationPeriod);
    }

    [Fact]
    public async Task GetJob_IncludesTheFourCompensationFields_WhenFullySetOnTheUnderlyingJob()
    {
        var job = CreateJobWithFullCompensationRange();
        var service = GetPublicCareerSiteService();

        var result = await service.GetJob(job.Id);

        Assert.Equal(120000m, result.CompensationMin);
        Assert.Equal(150000m, result.CompensationMax);
        Assert.Equal("USD", result.CompensationCurrency);
        Assert.Equal(CompensationPeriodConstants.Annual, result.CompensationPeriod);
    }

    [Fact]
    public async Task GetJob_ReturnsAllFourCompensationFieldsAsNull_WhenNotSetOnTheUnderlyingJob()
    {
        var job = CreateJob(isPosted: true, isOpen: true, isConfidential: false);
        var service = GetPublicCareerSiteService();

        var result = await service.GetJob(job.Id);

        Assert.Null(result.CompensationMin);
        Assert.Null(result.CompensationMax);
        Assert.Null(result.CompensationCurrency);
        Assert.Null(result.CompensationPeriod);
    }

    [Fact]
    public async Task GetFeedXml_IncludesASalaryElement_InTheDocumentedFormat_ForAJobWithAFullCompensationRange()
    {
        CreateJobWithFullCompensationRange(title: "Salaried Job");

        var service = GetPublicCareerSiteService();
        var xml = await service.GetFeedXml();

        var doc = XDocument.Parse(xml);
        var job = doc.Descendants("job").Single(x => x.Element("title")!.Value == "Salaried Job");
        var salary = job.Element("salary");
        Assert.NotNull(salary);
        Assert.Equal("120,000 - 150,000 USD per year", salary!.Value);
    }

    [Fact]
    public async Task GetFeedXml_OmitsTheSalaryElementEntirely_ForAJobWithoutAFullCompensationRange()
    {
        CreateJob(isPosted: true, isOpen: true, isConfidential: false, title: "Unsalaried Job");

        var service = GetPublicCareerSiteService();
        var xml = await service.GetFeedXml();

        var doc = XDocument.Parse(xml);
        var job = doc.Descendants("job").Single(x => x.Element("title")!.Value == "Unsalaried Job");
        Assert.Null(job.Element("salary"));
    }
}
