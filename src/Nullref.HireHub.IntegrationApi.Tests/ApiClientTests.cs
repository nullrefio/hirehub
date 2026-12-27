using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.IntegrationApi.ApiClient;
using StageKindConstants = Nullref.HireHub.DataStorage.Domain.Types.StageKindConstants;
using StageMilestoneConstants = Nullref.HireHub.DataStorage.Domain.Types.StageMilestoneConstants;
using Api = Nullref.HireHub.IntegrationApi.ApiClient;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// The NuGet client (<c>Nullref.HireHub.IntegrationApi.ApiClient</c>, generated from openapi-v1.json) against the real IntegrationApi in memory: every
/// generated client makes real calls through the facade-style wiring and the server accepts and answers what the client
/// sends, plus the guards that keep the hand-written parts in step with the generated ones (a new API tag must get auth, a facade property and clear method names).
/// The client's types share names with the server-side models, hence the <c>Api</c> alias.
/// </summary>
public class ApiClientTests : IClassFixture<IntegrationApiFactory>
{
    private readonly IntegrationApiFactory _factory;

    public ApiClientTests(IntegrationApiFactory factory) => _factory = factory;

    private (Api.HireHubIntegrationClient Client, string Token) NewClient(string slug, bool canReadPostings = false, bool canManageUsers = false)
    {
        var clientId = _factory.SeedClient(slug, slug, canReadPostings: canReadPostings, canManageUsers: canManageUsers);
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, "t", clientId);
        // The in-memory server's HttpClient stands in for the network; the facade must not dispose a client it did not create.
        return (new Api.HireHubIntegrationClient(new Uri("http://localhost/"), token, _factory.CreateClient(), disposeHttpClient: false), token);
    }

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";

    private TenantDataContextType Open() => TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);

    private void AddWithdrawnStage()
    {
        using var tenant = Open();
        var pipelineId = tenant.Pipeline.Single(x => x.IsDefault).Id;
        if (tenant.PipelineStage.Any(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Withdrawn))
            return;

        var stage = new TenantEntity.PipelineStage { PipelineId = pipelineId, Name = "Withdrawn", Ordinal = 50, Kind = StageKindConstants.Withdrawn, Milestone = StageMilestoneConstants.Archived };
        tenant.PipelineStage.Add(stage);
        tenant.StageTransition.Add(new TenantEntity.StageTransition { PipelineId = pipelineId, FromStageId = null, ToStageId = stage.Id, Name = "Withdraw", IsActive = true });
        tenant.SaveChanges();
    }

    /// <summary>Every write is a batch now: one item is a batch of one. Fails the test when the item did not succeed.</summary>
    private static async Task<Api.IntegrationJobModel> UpsertJob(Api.IJobClient jobs, Api.BatchIntegrationJobItemModel item, string? correlationId = null)
    {
        var result = await jobs.UpsertBatchAsync(correlationId, new Api.BatchUpsertIntegrationJobsModel { Items = [item] });
        var itemResult = Assert.Single(result.Items);
        Assert.True(itemResult.Status != Api.IntegrationBatchItemStatusConstants.Failed, itemResult.Error?.Message);
        return itemResult.Job;
    }

    // ---------- round trip ----------

    [Fact]
    public async Task EveryGeneratedClient_RoundTripsAgainstTheRealApi()
    {
        var (hirehub, _) = NewClient("rt-board", canReadPostings: true);
        AddWithdrawnStage();

        var ping = await hirehub.Ping.PingAsync(null);
        Assert.Equal("rt-board", ping.ClientSlug);

        var company = await hirehub.Company.GetAsync(null);
        Assert.NotNull(company);

        var job = await UpsertJob(hirehub.Jobs, new Api.BatchIntegrationJobItemModel
        {
            ExternalId = "job-1",
            Title = "Travel PT",
            Status = Api.IntegrationJobStatusConstants.Open,
            PostToCareerSite = false,
            StartDate = new DateOnly(2027, 1, 15),
            SourceUpdatedAt = DateTimeOffset.UtcNow,
        }, "corr-1");
        Assert.Equal("job-1", job.ExternalId);
        Assert.Equal("Travel PT", job.Title);
        Assert.Equal(new DateOnly(2027, 1, 15), job.StartDate);

        Assert.Equal("Travel PT", (await hirehub.Jobs.GetAsync("job-1", null)).Title);
        var jobs = await hirehub.Jobs.ListAsync(null, null, 1, 50, null);
        Assert.Contains(jobs.Items, x => x.ExternalId == "job-1");

        var postings = await hirehub.Postings.ListAsync(null, 1, 50, null);
        Assert.NotNull(postings.Items);

        var candidateBatch = await hirehub.Candidates.UpsertBatchAsync(null, new Api.BatchUpsertIntegrationCandidatesModel
        {
            Items = [new Api.BatchIntegrationCandidateItemModel { ExternalId = "cand-1", FirstName = "Dana", LastName = "Reyes", Email = UniqueEmail(), Phone = "+15125550100" }],
        });
        var candidate = Assert.Single(candidateBatch.Items);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Created, candidate.Status);
        Assert.True(candidate.Candidate.Created);

        // The resumes go up as one multipart batch (repeated externalIds and files, paired by position); the helper chunks by 20.
        var resumes = await hirehub.Candidates.UploadResumesManyAsync([new Api.CandidateResumeFile("cand-1", Encoding.ASCII.GetBytes("%PDF-1.4 test"), "Dana Reyes CV.pdf")]);
        var withResume = Assert.Single(resumes.Items);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Updated, withResume.Status);
        Assert.True(withResume.Candidate.HasResume);
        Assert.Equal("Dana Reyes CV.pdf", withResume.Candidate.ResumeFileName);

        // ... and through the generated method itself.
        await using (var pdf = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 test")))
        {
            var raw = await hirehub.Candidates.UploadResumesAsync(x_Correlation_Id: null, externalIds: ["cand-1", "nobody"], files: [new Api.FileParameter(pdf, "again.pdf", "application/pdf"), new Api.FileParameter(new MemoryStream([1]), "x.pdf", "application/pdf")]);
            Assert.Equal(2, raw.Items.Count);
            Assert.Equal(Api.IntegrationBatchItemStatusConstants.Updated, raw.Items.First().Status);
            Assert.Equal("candidate_not_found", raw.Items.Last().Error!.Code);
        }

        var applicationBatch = await hirehub.Applications.UpsertBatchAsync(null, new Api.BatchUpsertIntegrationApplicationsModel
        {
            Items = [new Api.BatchIntegrationApplicationItemModel { ExternalId = "app-1", CandidateExternalId = "cand-1", JobExternalId = "job-1" }],
        });
        var application = Assert.Single(applicationBatch.Items);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Created, application.Status);
        Assert.True(application.Application.Created);
        Assert.Equal("app-1", (await hirehub.Applications.GetAsync("app-1", null)).ExternalId);
        Assert.Contains((await hirehub.Applications.ListAsync(null, null, 1, 50, null)).Items, x => x.ExternalId == "app-1");
        Assert.Contains((await hirehub.Candidates.GetAsync("cand-1", null)).Applications, x => x.ExternalId == "app-1");

        var withdrawal = await hirehub.Applications.WithdrawBatchAsync(null, new Api.IntegrationApplicationWithdrawBatchModel
        {
            Items = [new Api.IntegrationApplicationWithdrawItemModel { ExternalId = "app-1", Reason = "Took another job" }],
        });
        var withdrawn = Assert.Single(withdrawal.Items);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Updated, withdrawn.Status);
        Assert.Equal(Api.IntegrationApplicationStatusConstants.Withdrawn, withdrawn.Application.Status);

        var unlinked = await hirehub.Candidates.UnlinkBatchAsync(null, new Api.IntegrationCandidateActionBatchModel { Items = [new Api.IntegrationCandidateActionItemModel { ExternalId = "cand-1" }] });
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Updated, Assert.Single(unlinked.Items).Status);
        var gone = await Assert.ThrowsAsync<Api.ApiException<Api.IntegrationProblem>>(() => hirehub.Candidates.GetAsync("cand-1", null));
        Assert.Equal("candidate_not_found", gone.Result.Code);
    }

    [Fact]
    public async Task TheUsersClient_UpsertsBatchesListsDeactivatesAndReactivates()
    {
        var (hirehub, _) = NewClient("users-board", canManageUsers: true);
        var email = UniqueEmail();

        // A single user is a batch of one.
        var created = await hirehub.Users.UpsertBatchAsync(null, new Api.BatchUpsertIntegrationUsersModel { Items = [new Api.BatchIntegrationUserItemModel { ExternalId = "u-1", Email = email, FirstName = "Sam", LastName = "Lee" }] });
        var first = Assert.Single(created.Items);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Created, first.Status);
        Assert.True(first.User.Created);
        Assert.False(first.User.HasPassword);

        var batch = await hirehub.Users.UpsertBatchAsync(null, new Api.BatchUpsertIntegrationUsersModel { Items = [
            new Api.BatchIntegrationUserItemModel { ExternalId = "u-2", Email = UniqueEmail(), FirstName = "Kim", LastName = "Park" },
            new Api.BatchIntegrationUserItemModel { ExternalId = "u-3", Email = UniqueEmail(), FirstName = "Bad", LastName = "Role", ExternalRoles = ["nope"] } ] });
        Assert.Equal(1, batch.Succeeded);
        Assert.Equal("role_not_mapped", batch.Items.Last().Error!.Code);

        Assert.Equal(email, (await hirehub.Users.GetAsync("u-1", null)).Email);
        Assert.Equal(2, (await hirehub.Users.ListAsync(null, null, 1, 50, null)).Items.Count);

        static Api.IntegrationUserActionBatchModel Ids(params string[] ids) => new() { Items = new System.Collections.ObjectModel.Collection<Api.IntegrationUserActionItemModel>(ids.Select(x => new Api.IntegrationUserActionItemModel { ExternalId = x }).ToList()) };

        var deactivated = await hirehub.Users.DeactivateBatchAsync(null, Ids("u-1", "missing"));
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Updated, deactivated.Items.First().Status);
        Assert.False(deactivated.Items.First().User.IsActive);
        Assert.Equal("user_not_found", deactivated.Items.Last().Error!.Code);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Ignored, Assert.Single((await hirehub.Users.DeactivateBatchAsync(null, Ids("u-1"))).Items).Status);   // nothing to change

        var reactivated = Assert.Single((await hirehub.Users.ReactivateBatchAsync(null, Ids("u-1"))).Items);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Updated, reactivated.Status);
        Assert.True(reactivated.User.IsActive);

        Assert.Single((await hirehub.Users.InviteBatchAsync(null, Ids("u-1"))).Items);   // one result per item (Updated, or Failed when invites are off for the client)

        var gone = await Assert.ThrowsAsync<Api.ApiException<Api.IntegrationProblem>>(() => hirehub.Users.GetAsync("missing", null));
        Assert.Equal("user_not_found", gone.Result.Code);
    }

    [Fact]
    public async Task TheUpsertManyHelpers_SplitIntoBatches_KeepTheOrder_AndGuardTheBatchSize()
    {
        var (hirehub, _) = NewClient("many-board", canManageUsers: true);

        var users = await hirehub.Users.UpsertManyAsync(Enumerable.Range(1, 5).Select(i => new Api.BatchIntegrationUserItemModel { ExternalId = $"mu-{i}", Email = UniqueEmail(), FirstName = "U", LastName = $"{i}" }), batchSize: 2);
        Assert.Equal(5, users.Succeeded);
        Assert.Equal(Enumerable.Range(1, 5).Select(i => $"mu-{i}"), users.Items.Select(x => x.ExternalId));

        var candidates = await hirehub.Candidates.UpsertManyAsync(Enumerable.Range(1, 5).Select(i => new Api.BatchIntegrationCandidateItemModel { ExternalId = $"mc-{i}", FirstName = "C", LastName = $"{i}", Email = UniqueEmail() }), batchSize: 2);
        Assert.Equal(5, candidates.Succeeded);
        Assert.Equal(Enumerable.Range(1, 5).Select(i => $"mc-{i}"), candidates.Items.Select(x => x.ExternalId));

        // Resumes: 3 files in requests of 2; the unknown candidate fails its own item only.
        var resumes = await hirehub.Candidates.UploadResumesManyAsync(
            [new Api.CandidateResumeFile("mc-1", Encoding.ASCII.GetBytes("%PDF-1.4 a"), "a.pdf"), new Api.CandidateResumeFile("nobody", Encoding.ASCII.GetBytes("%PDF-1.4 b"), "b.pdf"), new Api.CandidateResumeFile("mc-2", Encoding.ASCII.GetBytes("%PDF-1.4 c"), "c.pdf")],
            batchSize: 2);
        Assert.Equal(["mc-1", "nobody", "mc-2"], resumes.Items.Select(x => x.ExternalId));
        Assert.Equal(2, resumes.Succeeded);
        Assert.Equal(1, resumes.Failed);

        Assert.Equal(100, Api.UserClientExtensions.MaxBatchSize);
        Assert.Equal(250, Api.CandidateClientExtensions.MaxBatchSize);
        Assert.Equal(20, Api.CandidateClientExtensions.MaxResumeBatchSize);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => hirehub.Users.UpsertManyAsync([], batchSize: 101));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => hirehub.Candidates.UpsertManyAsync([], batchSize: 251));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => hirehub.Candidates.UploadResumesManyAsync([], batchSize: 21));
    }

    [Fact]
    public async Task TheChangeFeedCursor_IsSentAsUtc_WhateverTheOffsetOfTheDateTimeOffset()
    {
        var (hirehub, _) = NewClient("cursor-board");
        await UpsertJob(hirehub.Jobs, new Api.BatchIntegrationJobItemModel { ExternalId = "job-1", Title = "Job", Status = Api.IntegrationJobStatusConstants.Open });

        // The same instant written with a +14h offset: sent as its local clock time it would be 14 hours in the future and hide the job.
        var justBefore = DateTimeOffset.UtcNow.AddMinutes(-10).ToOffset(TimeSpan.FromHours(14));
        var feed = await hirehub.Jobs.ListAsync(null, justBefore, 1, 50, null);
        Assert.Contains(feed.Items, x => x.ExternalId == "job-1");

        Assert.Empty((await hirehub.Jobs.ListAsync(null, DateTimeOffset.UtcNow.AddHours(1), 1, 50, null)).Items);

        // The cursor the API hands back is accepted as the next updatedSince.
        Assert.NotNull(feed.NextUpdatedSince);
        var next = await hirehub.Jobs.ListAsync(null, feed.NextUpdatedSince, 1, 50, null);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task TheDependencyInjectionExtension_ResolvesAWorkingClient()
    {
        var clientId = _factory.SeedClient("di-board", "di-board");
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, "t", clientId);

        var services = new ServiceCollection();
        Api.ServiceCollectionExtensions.AddHireHubIntegrationClient(services, o =>
        {
            o.BaseUrl = new Uri("http://localhost");
            o.ApiToken = token;
            o.Timeout = TimeSpan.FromSeconds(30);
        }).ConfigurePrimaryHttpMessageHandler(() => _factory.Server.CreateHandler());
        await using var provider = services.BuildServiceProvider();

        var hirehub = provider.GetRequiredService<Api.IHireHubIntegrationClient>();
        Assert.Equal("di-board", (await hirehub.Ping.PingAsync(null)).ClientSlug);
        Assert.IsType<Api.HireHubIntegrationClient>(provider.GetRequiredService<Api.HireHubIntegrationClient>());
    }

    // ---------- errors ----------

    [Fact]
    public async Task ABadToken_IsAnApiException401_AnInvalidEnvelope_IsAProblemWithItsCode_AndABadItemFailsOnItsOwn()
    {
        var (hirehub, _) = NewClient("err-board");

        using var stranger = new Api.HireHubIntegrationClient(new Uri("http://localhost"), "hh_not-a-real-token", _factory.CreateClient(), disposeHttpClient: false);
        var unauthorized = await Assert.ThrowsAsync<Api.ApiException>(() => stranger.Ping.PingAsync(null));
        Assert.Equal(401, unauthorized.StatusCode);

        // An empty batch is refused as a whole (422) ...
        var invalid = await Assert.ThrowsAsync<Api.ApiException<Api.IntegrationProblem>>(() =>
            hirehub.Jobs.UpsertBatchAsync(null, new Api.BatchUpsertIntegrationJobsModel { Items = [] }));
        Assert.Equal(422, invalid.StatusCode);
        Assert.Equal("validation_failed", invalid.Result.Code);

        // ... while a bad item only fails itself: the call is a 200 with the item's own code.
        var bad = await hirehub.Jobs.UpsertBatchAsync(null, new Api.BatchUpsertIntegrationJobsModel { Items = [new Api.BatchIntegrationJobItemModel { ExternalId = "job-1", Title = "", Status = Api.IntegrationJobStatusConstants.Open }] });
        var badItem = Assert.Single(bad.Items);
        Assert.Equal(Api.IntegrationBatchItemStatusConstants.Failed, badItem.Status);
        Assert.Equal("validation_failed", badItem.Error!.Code);

        var missing = await Assert.ThrowsAsync<Api.ApiException<Api.IntegrationProblem>>(() => hirehub.Jobs.GetAsync("nope", null));
        Assert.Equal(404, missing.StatusCode);
        Assert.Equal("job_not_found", missing.Result.Code);
    }

    [Fact]
    public async Task TheCorrelationId_IsSentWhenGiven_AndAFixedHeaderCanBeAddedToEveryClient()
    {
        var recorder = new RecordingHandler();
        using var hirehub = new Api.HireHubIntegrationClient(new Uri("https://integration.hirehub.cc/"), " hh_secret ", new HttpClient(recorder));
        hirehub.AddRequestHeader("X-Batch", "nightly");

        await Assert.ThrowsAsync<Api.ApiException>(() => hirehub.Jobs.GetAsync("job-1", "my-corr"));

        var request = Assert.Single(recorder.Requests);
        Assert.Equal("https://integration.hirehub.cc/api/v1/jobs/job-1", request.Uri);
        Assert.Equal("Bearer hh_secret", request.Headers["Authorization"]);
        Assert.Equal("my-corr", request.Headers["X-Correlation-Id"]);
        Assert.Equal("nightly", request.Headers["X-Batch"]);
    }

    // ---------- guards for the hand-written parts ----------

    [Fact]
    public void EveryGeneratedClient_DerivesFromClientBase_AndAppliesTheAuthorizationHeader()
    {
        var clients = ClientTypes().ToList();
        Assert.Equal(7, clients.Count);
        Assert.All(clients, x => Assert.True(x.IsAssignableTo(typeof(Api.ClientBase)), $"{x.Name} does not derive from ClientBase"));

        // Deriving is not enough: a generated client with no PrepareRequest partial would silently send no token. Prove every one of them sends it.
        var recorder = new RecordingHandler();
        using var http = new HttpClient(recorder);
        foreach (var type in clients)
        {
            var client = (Api.ClientBase)Activator.CreateInstance(type, "https://integration.hirehub.cc", http)!;
            client.TemplateAuthorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "hh_x");
            client.TemplateRequestHeaders.Add(Tuple.Create("X-Template", "yes"));
            // The simplest call of the client: fewest parameters, no cancellation token (an id and the correlation id, or just the correlation id).
            // Only calls whose arguments are all plain strings or ids (a batch call takes a body, and a null body is refused before any request is made).
            var method = type.GetMethods()
                .Where(x => x.Name.EndsWith("Async", StringComparison.Ordinal) && x.GetParameters().All(p => p.ParameterType == typeof(string) || p.ParameterType == typeof(Guid)))
                .OrderBy(x => x.GetParameters().Length).ThenBy(x => x.Name).First();
            var arguments = method.GetParameters().Select(p => p.ParameterType == typeof(string) ? "a" : p.ParameterType == typeof(Guid) ? (object)Guid.NewGuid() : null).ToArray();
            try { ((Task)method.Invoke(client, arguments)!).GetAwaiter().GetResult(); }
            catch (Api.ApiException) { /* the recorder answers 401; only the request matters */ }
        }

        Assert.Equal(7, recorder.Requests.Count);
        Assert.All(recorder.Requests, x =>
        {
            Assert.Equal("Bearer hh_x", x.Headers["Authorization"]);
            Assert.Equal("yes", x.Headers["X-Template"]);
        });
    }

    [Fact]
    public async Task TheFacade_ExposesOneClientPerTagOfTheDocument()
    {
        using var stream = await _factory.CreateClient().GetStreamAsync("swagger/v1/swagger.json");
        using var document = await JsonDocument.ParseAsync(stream);
        var tags = document.RootElement.GetProperty("tags").EnumerateArray().Select(x => x.GetProperty("name").GetString()!).ToList();

        var properties = typeof(Api.IHireHubIntegrationClient).GetProperties();
        Assert.Equal(tags.Count, properties.Length);
        foreach (var tag in tags)
        {
            var interfaceType = typeof(Api.IHireHubIntegrationClient).Assembly.GetType($"{typeof(Api.IHireHubIntegrationClient).Namespace}.I{tag}Client");
            Assert.True(interfaceType != null, $"tag {tag} has no generated client");
            Assert.Single(properties, x => x.PropertyType == interfaceType);
        }

        // ... and the facade implementation exposes the same properties.
        Assert.Equal(properties.Select(x => x.Name).Order(), typeof(Api.HireHubIntegrationClient).GetProperties().Select(x => x.Name).Order());
    }

    [Fact]
    public void EveryMethodOfAClient_HasAClearUniqueName()
    {
        foreach (var type in typeof(Api.IHireHubIntegrationClient).GetProperties().Select(x => x.PropertyType))
        {
            var names = type.GetMethods().Where(x => x.GetParameters().All(p => p.ParameterType != typeof(CancellationToken))).Select(x => x.Name).ToList();
            Assert.Equal(names.Count, names.Distinct().Count());
            // The path-derived names the post-processor renames (JobsGetAsync, PostingsPutAsync, ...) mean an operation slipped past its table.
            Assert.All(names, name => Assert.DoesNotMatch("^[A-Z][a-z]+s(Get|Put|Post|Delete)Async$", name));
            // ... and a path with a colon ("Users:batchAsync", "Candidates:resumesAsync") must have been renamed to a real method name.
            Assert.All(names, name => Assert.Matches("^[A-Z][A-Za-z]*Async$", name));
        }
    }

    [Fact]
    public void TheClientPackage_ReferencesNoHireHubAssembly_AndNoNodaTime()
    {
        var referenced = typeof(Api.IHireHubIntegrationClient).Assembly.GetReferencedAssemblies().Select(x => x.Name!).ToList();
        Assert.DoesNotContain(referenced, x => x.StartsWith("Nullref", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced, x => x.StartsWith("NodaTime", StringComparison.Ordinal));
    }

    private static IEnumerable<Type> ClientTypes()
        => typeof(Api.IHireHubIntegrationClient).Assembly.GetTypes()
            .Where(x => x is { IsClass: true, IsAbstract: false } && x.Name.EndsWith("Client", StringComparison.Ordinal) && x.Name != nameof(Api.HireHubIntegrationClient));

    /// <summary>Answers every request 401 and remembers it.</summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<(string Uri, Dictionary<string, string> Headers)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Headers.ToDictionary(x => x.Key, x => string.Join(",", x.Value))));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }
    }
}
