using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

public class IntegrationJobServiceTests : IntegrationServiceTestBase
{
    [Fact]
    public async Task Upsert_NewExternalId_CreatesClientOwnedJobWithOpenedEventAndNullActor()
    {
        var result = await Jobs(ClientA).Upsert("ext-1", Push());

        Assert.True(result.Created);
        Assert.True(result.Applied);
        Assert.Equal("ext-1", result.ExternalId);
        Assert.Equal(IntegrationJobStatusConstants.Open, result.Status);
        Assert.False(result.IsPosted);

        var row = Row(result.Id);
        Assert.Equal(ClientA, row.IntegrationClientId);
        Assert.Equal("ext-1", row.ExternalId);
        Assert.Equal(new[] { JobEventTypeConstants.Created, JobEventTypeConstants.Opened }, EventTypes(result.Id));

        using var context = OpenTenantContext();
        Assert.All(context.JobEvent.Where(x => x.JobId == result.Id), e => Assert.Null(e.ActorUserId));
    }

    [Fact]
    public async Task Upsert_SameExternalIdTwice_ReplacesInPlaceAndReturnsNotCreated()
    {
        var service = Jobs(ClientA);
        var first = await service.Upsert("ext-1", Push(title: "One"));
        var second = await service.Upsert("ext-1", Push(title: "Two"));

        Assert.False(second.Created);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("Two", Row(first.Id).Title);
        Assert.Equal(1, JobCount());
    }

    [Fact]
    public async Task Upsert_IdenticalReplay_DoesNotDuplicateEvents()
    {
        var service = Jobs(ClientA);
        var first = await service.Upsert("ext-1", Push());
        await service.Upsert("ext-1", Push());

        Assert.Equal(new[] { JobEventTypeConstants.Created, JobEventTypeConstants.Opened }, EventTypes(first.Id));
    }

    [Fact]
    public async Task Upsert_ExternalIdIsCaseSensitive()
    {
        var service = Jobs(ClientA);
        var lower = await service.Upsert("abc", Push());
        var upper = await service.Upsert("ABC", Push());

        Assert.NotEqual(lower.Id, upper.Id);
        Assert.Equal(2, JobCount());
    }

    [Fact]
    public async Task Upsert_SourceUpdatedAt_StaleIsNotAppliedAndReturnsStoredState()
    {
        var service = Jobs(ClientA);
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var created = await service.Upsert("ext-1", Push(title: "Newer", sourceUpdatedAt: t));

        var stale = await service.Upsert("ext-1", Push(title: "Older", sourceUpdatedAt: t.AddHours(-1)));

        Assert.False(stale.Applied);
        Assert.Equal("Newer", stale.Title);
        Assert.Equal("Newer", Row(created.Id).Title);
    }

    [Fact]
    public async Task Upsert_SourceUpdatedAt_EqualNewerAndOmittedApply()
    {
        var service = Jobs(ClientA);
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var created = await service.Upsert("ext-1", Push(title: "A", sourceUpdatedAt: t));

        Assert.True((await service.Upsert("ext-1", Push(title: "B", sourceUpdatedAt: t))).Applied);
        Assert.True((await service.Upsert("ext-1", Push(title: "C", sourceUpdatedAt: t.AddMinutes(1)))).Applied);
        Assert.True((await service.Upsert("ext-1", Push(title: "D", sourceUpdatedAt: null))).Applied);
        Assert.Equal("D", Row(created.Id).Title);
    }

    [Theory]
    [InlineData(IntegrationJobStatusConstants.OnHold, JobEventTypeConstants.OnHold)]
    [InlineData(IntegrationJobStatusConstants.Closed, JobEventTypeConstants.Closed)]
    [InlineData(IntegrationJobStatusConstants.Filled, JobEventTypeConstants.Filled)]
    [InlineData(IntegrationJobStatusConstants.Cancelled, JobEventTypeConstants.Cancelled)]
    public async Task Upsert_StatusChange_RecordsMatchingEvent(IntegrationJobStatusConstants status, JobEventTypeConstants expected)
    {
        var service = Jobs(ClientA);
        var job = await service.Upsert("ext-1", Push());

        var result = await service.Upsert("ext-1", Push(status: status));

        Assert.Equal(status, result.Status);
        Assert.Equal(expected, EventTypes(job.Id).Last());
    }

    [Fact]
    public async Task Upsert_BackToOpen_RecordsReopened()
    {
        var service = Jobs(ClientA);
        var job = await service.Upsert("ext-1", Push());
        await service.Upsert("ext-1", Push(status: IntegrationJobStatusConstants.OnHold));
        var result = await service.Upsert("ext-1", Push(status: IntegrationJobStatusConstants.Open));

        Assert.Equal(IntegrationJobStatusConstants.Open, result.Status);
        Assert.Equal(JobEventTypeConstants.Reopened, EventTypes(job.Id).Last());
    }

    [Fact]
    public async Task Upsert_NewJobPushedClosed_IsCreatedWithoutOpenedRequirement()
    {
        var result = await Jobs(ClientA).Upsert("ext-1", Push(status: IntegrationJobStatusConstants.Closed));

        Assert.Equal(IntegrationJobStatusConstants.Closed, result.Status);
    }

    [Fact]
    public async Task Upsert_PostToCareerSite_PostsJobAndRecordsPostedEvent()
    {
        var result = await Jobs(ClientA).Upsert("ext-1", Push(post: true, compensation: true));

        Assert.True(result.IsPosted);
        Assert.NotNull(result.PostedAt);
        Assert.Equal("https://board-a.example/jobs/4821", result.ExternalUrl);
        Assert.Contains(JobEventTypeConstants.Posted, EventTypes(result.Id));
        Assert.Equal("USD", Row(result.Id).CompensationCurrency);
    }

    [Fact]
    public async Task Upsert_PostToCareerSiteWithoutCompensation_Returns422AndWritesNothing()
    {
        ConfigureCompany(c => c.RequireCompensationRangeForPosting = true);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Jobs(ClientA).Upsert("ext-1", Push(post: true)));

        Assert.Equal("compensation_required_for_posting", ex.Code);
        Assert.Equal(0, JobCount());
    }

    [Fact]
    public async Task Upsert_PostWithoutCompensation_IsAllowedWhenCompanyDoesNotRequireIt()
    {
        var result = await Jobs(ClientA).Upsert("ext-1", Push(post: true));

        Assert.True(result.IsPosted);
    }

    [Fact]
    public async Task Upsert_NewOpenJobWhenCompanyRequiresOpenings_Returns422AndWritesNothing()
    {
        ConfigureCompany(c => c.RequireOpeningsForJobs = true);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Jobs(ClientA).Upsert("ext-1", Push()));

        Assert.Equal("openings_required", ex.Code);
        Assert.Equal(0, JobCount());
    }

    [Fact]
    public async Task Upsert_PostToCareerSiteWithoutExternalUrl_IsAValidationError()
    {
        var model = Push(post: true, compensation: true);
        model.ExternalUrl = null;

        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).Upsert("ext-1", model));
        Assert.Equal(0, JobCount());
    }

    [Fact]
    public async Task Upsert_UnpostAnOpenJob_ClearsIsPosted()
    {
        var service = Jobs(ClientA);
        var job = await service.Upsert("ext-1", Push(post: true, compensation: true));
        var result = await service.Upsert("ext-1", Push(post: false, compensation: true));

        Assert.False(result.IsPosted);
        Assert.False(Row(job.Id).IsPosted);
    }

    [Fact]
    public async Task Upsert_ClosingAPostedJob_TakesItOffTheCareerSite()
    {
        var service = Jobs(ClientA);
        var job = await service.Upsert("ext-1", Push(post: true, compensation: true));
        await service.Upsert("ext-1", Push(post: true, compensation: true, status: IntegrationJobStatusConstants.Closed));

        var row = Row(job.Id);
        Assert.False(row.IsOpen);
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("slash/id")]
    public async Task Upsert_InvalidExternalId_IsRejected(string id)
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).Upsert(id, Push()));
    }

    [Fact]
    public async Task Upsert_ExternalIdLongerThan100_IsRejected()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).Upsert(new string('a', 101), Push()));
    }

    [Fact]
    public async Task Upsert_MissingStatus_IsRejected()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).Upsert("ext-1", Push(status: null)));
    }

    [Fact]
    public async Task Upsert_RelativeExternalUrl_IsRejected()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).Upsert("ext-1", Push(externalUrl: "/jobs/1")));
    }

    [Fact]
    public async Task Upsert_CompensationMinAboveMax_IsRejected()
    {
        var model = Push(compensation: true);
        model.Compensation!.Min = 3000;
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).Upsert("ext-1", model));
    }

    [Fact]
    public async Task Upsert_SameExternalIdUnderTwoClients_CreatesTwoJobs()
    {
        var a = await Jobs(ClientA).Upsert("shared", Push(title: "A"));
        var b = await Jobs(ClientB).Upsert("shared", Push(title: "B"));

        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal("A", Row(a.Id).Title);
        Assert.Equal("B", Row(b.Id).Title);
    }

    [Fact]
    public async Task Upsert_DoesNotTouchNativeJobWithTheSameExternalId()
    {
        var native = SeedNativeJob(externalId: "x-1", title: "Native");
        var result = await Jobs(ClientA).Upsert("x-1", Push(title: "Pushed"));

        Assert.NotEqual(native.Id, result.Id);
        Assert.Equal("Native", Row(native.Id).Title);
        Assert.Null(Row(native.Id).IntegrationClientId);
    }

    [Fact]
    public async Task Get_OtherClientsJob_Returns404NotFound()
    {
        await Jobs(ClientA).Upsert("ext-1", Push());

        var ex = await Assert.ThrowsAsync<CodedNotFoundException>(() => Jobs(ClientB).Get("ext-1"));
        Assert.Equal("job_not_found", ex.Code);
    }

    [Fact]
    public async Task Get_Unknown_Returns404()
    {
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Jobs(ClientA).Get("nope"));
    }

    [Fact]
    public async Task Get_ReturnsCareerSiteUrlOnlyWhenBaseUrlConfigured()
    {
        await Jobs(ClientA).Upsert("ext-1", Push(post: true, compensation: true));

        var withUrl = await Jobs(ClientA).Get("ext-1");
        var without = await Jobs(ClientA, withBaseUrl: false).Get("ext-1");

        Assert.Equal($"{SiteBaseUrl}/careers/{TenantSlug}", withUrl.CareerSiteUrl?.TrimEnd('/').Split("/jobs/")[0]);
        Assert.Null(without.CareerSiteUrl);
    }

    [Fact]
    public async Task Get_ApplicationCount_CountsLiveTicketsOnly()
    {
        var job = await Jobs(ClientA).Upsert("ext-1", Push());
        SeedTicket(job.Id, StageKindConstants.Active);
        SeedTicket(job.Id, StageKindConstants.Active);

        var result = await Jobs(ClientA).Get("ext-1");

        Assert.Equal(2, result.ApplicationCount);
    }

    [Fact]
    public async Task List_ReturnsOnlyOwnJobs_AndPages()
    {
        var a = Jobs(ClientA);
        for (var i = 0; i < 5; i++)
            await a.Upsert($"a-{i}", Push(title: $"A{i}"));
        await Jobs(ClientB).Upsert("b-0", Push());
        SeedNativeJob();

        var page1 = await a.List(new ListIntegrationJobsModel { Page = 1, PageSize = 2 });
        var page3 = await a.List(new ListIntegrationJobsModel { Page = 3, PageSize = 2 });

        Assert.Equal(5, page1.TotalItems);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.Single(page3.Items);
        Assert.False(page3.HasMore);
        Assert.All(page1.Items.Concat(page3.Items), x => Assert.StartsWith("a-", x.ExternalId));
    }

    [Fact]
    public async Task List_StatusFilter_UsesLatestStatusEvent()
    {
        var service = Jobs(ClientA);
        await service.Upsert("open", Push());
        await service.Upsert("held", Push());
        await service.Upsert("held", Push(status: IntegrationJobStatusConstants.OnHold));
        await service.Upsert("reopened", Push());
        await service.Upsert("reopened", Push(status: IntegrationJobStatusConstants.OnHold));
        await service.Upsert("reopened", Push(status: IntegrationJobStatusConstants.Open));

        var open = await service.List(new ListIntegrationJobsModel { Status = IntegrationJobStatusConstants.Open });
        var held = await service.List(new ListIntegrationJobsModel { Status = IntegrationJobStatusConstants.OnHold });

        Assert.Equal(new[] { "open", "reopened" }, open.Items.Select(x => x.ExternalId).OrderBy(x => x).ToArray());
        Assert.Equal(new[] { "held" }, held.Items.Select(x => x.ExternalId).ToArray());
    }

    [Fact]
    public async Task List_UpdatedSince_IsInclusive_AndNextUpdatedSinceIsTheMaxUpdatedAt()
    {
        var service = Jobs(ClientA);
        var first = await service.Upsert("a", Push());
        var all = await service.List(new ListIntegrationJobsModel());

        var again = await service.List(new ListIntegrationJobsModel { UpdatedSince = first.UpdatedAt });

        Assert.Contains(again.Items, x => x.ExternalId == "a");
        Assert.Equal(all.Items.Max(x => x.UpdatedAt), all.NextUpdatedSince);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 201)]
    public async Task List_InvalidPaging_IsRejectedNotClamped(int page, int size)
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).List(new ListIntegrationJobsModel { Page = page, PageSize = size }));
    }

    [Fact]
    public async Task Upsert_NoClientBound_Throws()
    {
        var service = GetService<IntegrationJobService>(new IntegrationClientContextService(), CareerSiteLinks(), UserResolver(ClientA), JobService());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Upsert("x", Push()));
    }

    [Fact]
    public async Task SecondTenant_SameClientSlugAndExternalId_AreIndependent()
    {
        var other = BuildOtherTenant();
        var here = await Jobs(ClientA).Upsert("ext-1", Push(title: "Tenant one"));
        var there = await other.Jobs.Upsert("ext-1", Push(title: "Tenant two"));

        Assert.True(there.Created);
        Assert.NotEqual(here.Id, there.Id);
        Assert.Equal(1, JobCount());
        await Assert.ThrowsAsync<CodedNotFoundException>(() => other.Jobs.Get("nonexistent"));
    }

    // ---------- UpsertBatch (POST /jobs:batch) ----------

    private static string Shape(IntegrationJobModel m)
        => string.Join("|", m.Title, m.Status, m.IsPosted, m.ExternalRecruiterUserId ?? "-", m.Applied, m.Created, m.ApplicationCount, m.ExternalUrl ?? "-",
            m.Compensation?.Min, m.Compensation?.Max, string.Join(",", m.ExternalActors.Select(a => $"{a.ExternalUserId}:{a.Role}")));

    /// <summary>What a job left in the database besides its own columns: hiring team, recruiter history and lifecycle events (ids and timestamps left out).</summary>
    private string Snapshot(Guid jobId)
    {
        using var context = OpenTenantContext();
        var job = context.Job.AsNoTracking().Single(x => x.Id == jobId);
        var actors = context.JobRoleActor.AsNoTracking().Where(x => x.JobId == jobId).ToList()
            .OrderBy(x => x.JobRole).ThenBy(x => x.UserId).Select(x => $"{x.JobRole}:{x.UserId}");
        var history = context.JobRecruiterHistory.AsNoTracking().Where(x => x.JobId == jobId).ToList()
            .OrderBy(x => x.ValidFrom).Select(x => $"{x.RecruiterUserId}:{(x.ValidTo.HasValue ? "closed" : "open")}");
        return string.Join("|", job.Title, job.RecruiterUserId, job.IsOpen, job.IsPosted, job.CompensationMin, job.CompensationMax, job.ExternalUrl,
            string.Join(",", actors), string.Join(",", history), string.Join(",", EventTypes(jobId)));
    }

    [Fact]
    public async Task UpsertBatch_MixedCreateAndUpdate_ReturnsOneResultPerItemInOrder()
    {
        var existing = await Jobs(ClientA).Upsert("ext-2", Push(title: "Old"));

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", Push(title: "New one")),
            Item("ext-2", Push(title: "Renamed")),
            Item("ext-3", Push(title: "New three", status: IntegrationJobStatusConstants.OnHold))));

        Assert.Equal(3, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(new[] { "ext-1", "ext-2", "ext-3" }, result.Items.Select(x => x.ExternalId).ToArray());
        Assert.Equal(
            new[] { IntegrationBatchItemStatusConstants.Created, IntegrationBatchItemStatusConstants.Updated, IntegrationBatchItemStatusConstants.Created },
            result.Items.Select(x => x.Status).ToArray());
        Assert.All(result.Items, x => Assert.Null(x.Error));
        Assert.All(result.Items, x => Assert.True(x.Job!.Applied));
        Assert.Equal(new[] { true, false, true }, result.Items.Select(x => x.Job!.Created).ToArray());
        Assert.Equal(existing.Id, result.Items[1].Job!.Id);
        Assert.Equal("Renamed", Row(existing.Id).Title);
        Assert.Equal(IntegrationJobStatusConstants.OnHold, result.Items[2].Job!.Status);
        Assert.Equal(3, JobCount());
        Assert.All(result.Items.Select(x => Row(x.Job!.Id)), row => Assert.Equal(ClientA, row.IntegrationClientId));
    }

    [Fact]
    public async Task UpsertBatch_IdenticalReplay_IsUpdated_AndDoesNotDuplicateEvents()
    {
        var first = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", Push())));
        var second = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", Push())));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, first.Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, second.Items[0].Status);
        Assert.Equal(first.Items[0].Job!.Id, second.Items[0].Job!.Id);
        Assert.Equal(new[] { JobEventTypeConstants.Created, JobEventTypeConstants.Opened }, EventTypes(first.Items[0].Job!.Id));
        Assert.Equal(1, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_StaleSourceUpdatedAt_IsIgnoredAndChangesNothing_WhileTheOthersApply()
    {
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var created = await Jobs(ClientA).Upsert("ext-1", Push(title: "Newer", sourceUpdatedAt: t));
        var before = Row(created.Id);
        var eventsBefore = EventTypes(created.Id);

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", Push(title: "Older", status: IntegrationJobStatusConstants.Closed, sourceUpdatedAt: t.AddHours(-1))),
            Item("ext-2", Push(title: "Fresh"))));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, result.Items[0].Status);
        Assert.False(result.Items[0].Job!.Applied);
        Assert.False(result.Items[0].Job!.Created);
        Assert.Equal("Newer", result.Items[0].Job!.Title);
        Assert.Equal(IntegrationJobStatusConstants.Open, result.Items[0].Job!.Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);

        var after = Row(created.Id);
        Assert.Equal("Newer", after.Title);
        Assert.Equal(before.ModifiedTimestamp, after.ModifiedTimestamp);
        Assert.Equal(before.SourceUpdatedAt, after.SourceUpdatedAt);
        Assert.Equal(eventsBefore, EventTypes(created.Id));
    }

    [Fact]
    public async Task UpsertBatch_OnlyStaleItems_ReturnsThemIgnored()
    {
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        await Jobs(ClientA).Upsert("ext-1", Push(title: "Newer", sourceUpdatedAt: t));

        var result = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", Push(title: "Older", sourceUpdatedAt: t.AddMinutes(-1)))));

        Assert.Equal(1, result.Succeeded);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, result.Items.Single().Status);
        Assert.Equal("Newer", result.Items.Single().Job!.Title);
    }

    [Fact]
    public async Task UpsertBatch_SourceUpdatedAt_EqualNewerAndOmittedApply()
    {
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var created = await Jobs(ClientA).Upsert("ext-1", Push(title: "A", sourceUpdatedAt: t));
        await Jobs(ClientA).Upsert("ext-2", Push(title: "A", sourceUpdatedAt: t));
        await Jobs(ClientA).Upsert("ext-3", Push(title: "A", sourceUpdatedAt: t));

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", Push(title: "B", sourceUpdatedAt: t)),
            Item("ext-2", Push(title: "C", sourceUpdatedAt: t.AddMinutes(1))),
            Item("ext-3", Push(title: "D", sourceUpdatedAt: null))));

        Assert.All(result.Items, x => Assert.Equal(IntegrationBatchItemStatusConstants.Updated, x.Status));
        Assert.Equal(new[] { "B", "C", "D" }, result.Items.Select(x => x.Job!.Title).ToArray());
        Assert.Equal("B", Row(created.Id).Title);
    }

    [Fact]
    public async Task UpsertBatch_InvalidItems_FailWithTheSingleRoutesCode_WhileTheOthersApply()
    {
        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ok-1", Push(title: "One")),
            Item("no-status", Push(status: null)),
            Item("has space", Push()),
            Item("no-title", Push(title: "")),
            Item("ok-2", Push(title: "Two"))));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(3, result.Failed);
        Assert.Equal(5, result.Items.Count);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[4].Status);
        foreach (var index in new[] { 1, 2, 3 })
        {
            var failed = result.Items[index];
            Assert.Equal(IntegrationBatchItemStatusConstants.Failed, failed.Status);
            Assert.Null(failed.Job);
            Assert.Equal("validation_failed", failed.Error!.Code);
            Assert.Equal(422, failed.Error.Status);
        }

        Assert.Equal("has space", result.Items[2].ExternalId);
        Assert.Equal(2, JobCount());
        using var context = OpenTenantContext();
        Assert.DoesNotContain(context.Job, x => x.ExternalId == "no-status" || x.ExternalId == "no-title" || x.ExternalId == "has space");
    }

    [Fact]
    public async Task UpsertBatch_InvalidItemForAnExistingJob_FailsAndLeavesTheJobAsItWas()
    {
        var created = await Jobs(ClientA).Upsert("ext-1", Push(title: "Keep me"));
        var eventsBefore = EventTypes(created.Id);

        var result = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", Push(title: "Changed", status: null)), Item("ext-2", Push())));

        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, result.Items[0].Status);
        Assert.Equal("validation_failed", result.Items[0].Error!.Code);
        Assert.Equal("Keep me", Row(created.Id).Title);
        Assert.Equal(eventsBefore, EventTypes(created.Id));
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
    }

    [Fact]
    public async Task UpsertBatch_RepeatedExternalId_FailsTheLaterItemAsDuplicateInBatch()
    {
        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", Push(title: "First")),
            Item("ext-2", Push(title: "Other")),
            Item("ext-1", Push(title: "Second"))));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(1, result.Failed);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, result.Items[2].Status);
        Assert.Equal("duplicate_in_batch", result.Items[2].Error!.Code);
        Assert.Equal(422, result.Items[2].Error!.Status);
        Assert.Equal("ext-1", result.Items[2].ExternalId);
        Assert.Equal("First", Row(result.Items[0].Job!.Id).Title);
        Assert.Equal(2, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_ExternalIdsAreCaseSensitive_NotDuplicates()
    {
        var result = await Jobs(ClientA).UpsertBatch(Batch(Item("abc", Push()), Item("ABC", Push())));

        Assert.Equal(2, result.Succeeded);
        Assert.NotEqual(result.Items[0].Job!.Id, result.Items[1].Job!.Id);
        Assert.Equal(2, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_NewJobs_HaveExactlyOneCreatedEventAndTheSingleRoutesStatusEvents_WithNullActor()
    {
        var statuses = new[]
        {
            IntegrationJobStatusConstants.Open, IntegrationJobStatusConstants.OnHold, IntegrationJobStatusConstants.Closed,
            IntegrationJobStatusConstants.Filled, IntegrationJobStatusConstants.Cancelled,
        };
        var singleIds = new List<Guid>();
        foreach (var status in statuses)
            singleIds.Add((await Jobs(ClientA).Upsert($"single-{status}", Push(status: status))).Id);

        var result = await Jobs(ClientA).UpsertBatch(Batch(statuses.Select(x => Item($"batch-{x}", Push(status: x))).ToArray()));

        Assert.Equal(statuses.Length, result.Succeeded);
        for (var i = 0; i < statuses.Length; i++)
        {
            var batchId = result.Items[i].Job!.Id;
            var events = EventTypes(batchId);
            Assert.Single(events.Where(x => x == JobEventTypeConstants.Created));
            Assert.Equal(EventTypes(singleIds[i]), events);
            Assert.Equal(statuses[i], result.Items[i].Job!.Status);

            using var context = OpenTenantContext();
            Assert.All(context.JobEvent.Where(x => x.JobId == batchId), e => Assert.Null(e.ActorUserId));
        }

        Assert.Equal(new[] { JobEventTypeConstants.Created, JobEventTypeConstants.Opened }, EventTypes(result.Items[0].Job!.Id));
    }

    [Fact]
    public async Task UpsertBatch_StatusChanges_RecordTheMatchingEventOnlyWhenTheStatusDiffers()
    {
        var a = await Jobs(ClientA).Upsert("ext-1", Push());
        var b = await Jobs(ClientA).Upsert("ext-2", Push());
        var c = await Jobs(ClientA).Upsert("ext-3", Push());
        await Jobs(ClientA).Upsert("ext-3", Push(status: IntegrationJobStatusConstants.OnHold));

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", Push(status: IntegrationJobStatusConstants.Filled)),
            Item("ext-2", Push(status: IntegrationJobStatusConstants.Open)),
            Item("ext-3", Push(status: IntegrationJobStatusConstants.Open))));

        Assert.Equal(new[] { IntegrationJobStatusConstants.Filled, IntegrationJobStatusConstants.Open, IntegrationJobStatusConstants.Open }, result.Items.Select(x => x.Job!.Status).ToArray());
        Assert.Equal(new[] { JobEventTypeConstants.Created, JobEventTypeConstants.Opened, JobEventTypeConstants.Filled }, EventTypes(a.Id));
        Assert.Equal(new[] { JobEventTypeConstants.Created, JobEventTypeConstants.Opened }, EventTypes(b.Id));
        Assert.Equal(JobEventTypeConstants.Reopened, EventTypes(c.Id).Last());
    }

    [Fact]
    public async Task UpsertBatch_PostToCareerSite_PostsAndUnposts_LikeTheSingleRoute()
    {
        var existing = await Jobs(ClientA).Upsert("ext-2", Push(post: true, compensation: true));

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", Push(post: true, compensation: true)),
            Item("ext-2", Push(post: false, compensation: true)),
            Item("ext-3", Push(post: true, compensation: true, status: IntegrationJobStatusConstants.Closed))));

        Assert.True(result.Items[0].Job!.IsPosted);
        Assert.NotNull(result.Items[0].Job!.PostedAt);
        Assert.Equal("https://board-a.example/jobs/4821", result.Items[0].Job!.ExternalUrl);
        Assert.Contains(JobEventTypeConstants.Posted, EventTypes(result.Items[0].Job!.Id));
        Assert.Equal("USD", Row(result.Items[0].Job!.Id).CompensationCurrency);
        Assert.False(result.Items[1].Job!.IsPosted);
        Assert.False(Row(existing.Id).IsPosted);
        Assert.False(result.Items[2].Job!.IsPosted);
        Assert.False(Row(result.Items[2].Job!.Id).IsOpen);
    }

    [Fact]
    public async Task UpsertBatch_PostToCareerSiteWithoutExternalUrl_FailsOnlyThatItem()
    {
        var bad = Item("bad", Push(post: true, compensation: true));
        bad.ExternalUrl = null;

        var result = await Jobs(ClientA).UpsertBatch(Batch(bad, Item("good", Push())));

        Assert.Equal("validation_failed", result.Items[0].Error!.Code);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        Assert.Equal(1, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_RecruiterAndTeam_LeaveTheSameRowsAsTheSinglePutPath()
    {
        SeedUser(ClientA, "rec-1");
        SeedUser(ClientA, "rec-2");
        SeedUser(ClientA, "hm-1");
        SeedUser(ClientA, "hm-2");
        SeedUser(ClientA, "int-1");

        // Create, replace people, leave them alone (not sent), then clear the team (sent empty): each applied once as PUT /jobs/single-1 and
        // once as one item of a batch under another external id; the rows, the recruiter history, the events and the response must agree.
        Func<UpsertIntegrationJobModel>[] phases =
        [
            () => PushWithPeople("rec-1", ("hm-1", JobRoleConstants.HiringManager), ("int-1", JobRoleConstants.Interviewer)),
            () => PushWithPeople("rec-2", ("hm-2", JobRoleConstants.HiringManager)),
            () => Push(),
            () => PushWithPeople("rec-2"),
        ];

        var batchId = Guid.Empty;
        for (var i = 0; i < phases.Length; i++)
        {
            var single = await Jobs(ClientA).Upsert("single-1", phases[i]());
            var batch = await Jobs(ClientA).UpsertBatch(Batch(Item("batch-1", phases[i]())));

            Assert.Equal(IntegrationBatchItemStatusConstants.Created == batch.Items[0].Status, single.Created);
            Assert.Equal(single.Created ? IntegrationBatchItemStatusConstants.Created : IntegrationBatchItemStatusConstants.Updated, batch.Items[0].Status);
            Assert.Equal(Shape(single), Shape(batch.Items[0].Job!));
            batchId = batch.Items[0].Job!.Id;
            Assert.Equal(Snapshot(single.Id), Snapshot(batchId));
        }

        // Spot-check the end state so the comparison cannot pass on two equally wrong results.
        using (var context = OpenTenantContext())
        {
            var rec2 = context.Job.AsNoTracking().Single(x => x.Id == batchId).RecruiterUserId!.Value;
            var rows = context.JobRoleActor.AsNoTracking().Where(x => x.JobId == batchId).ToList();
            var onlyRow = Assert.Single(rows);
            Assert.Equal(JobRoleConstants.Recruiter, onlyRow.JobRole);
            Assert.Equal(rec2, onlyRow.UserId);

            var history = context.JobRecruiterHistory.AsNoTracking().Where(x => x.JobId == batchId).OrderBy(x => x.ValidFrom).ToList();
            Assert.Equal(2, history.Count);
            Assert.NotNull(history[0].ValidTo);
            Assert.Null(history[1].ValidTo);
            Assert.Equal(rec2, history[1].RecruiterUserId);
        }

        Assert.Equal("rec-2", (await Jobs(ClientA).Get("batch-1")).ExternalRecruiterUserId);
        Assert.Empty((await Jobs(ClientA).Get("batch-1")).ExternalActors);
    }

    private static UpsertIntegrationJobModel PushWithPeople(string recruiter, params (string UserId, JobRoleConstants Role)[] team)
    {
        var push = Push();
        push.ExternalRecruiterUserId = recruiter;
        push.ExternalActors = team.Select(x => new IntegrationJobActorModel { ExternalUserId = x.UserId, Role = x.Role }).ToList();
        return push;
    }

    [Fact]
    public async Task UpsertBatch_NewJobWithRecruiterAndTeam_WritesHistoryAndRolesInTheCreate()
    {
        var recruiter = SeedUser(ClientA, "rec-1");
        var manager = SeedUser(ClientA, "hm-1");

        var result = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", PushWithPeople("rec-1", ("hm-1", JobRoleConstants.HiringManager)))));

        var job = result.Items.Single().Job!;
        Assert.Equal("rec-1", job.ExternalRecruiterUserId);
        Assert.Equal("hm-1", Assert.Single(job.ExternalActors).ExternalUserId);
        using var context = OpenTenantContext();
        Assert.Equal(recruiter, context.Job.AsNoTracking().Single(x => x.Id == job.Id).RecruiterUserId);
        var history = Assert.Single(context.JobRecruiterHistory.AsNoTracking().Where(x => x.JobId == job.Id));
        Assert.Equal(recruiter, history.RecruiterUserId);
        Assert.Null(history.ValidTo);
        var actors = context.JobRoleActor.AsNoTracking().Where(x => x.JobId == job.Id).ToList();
        Assert.Contains(actors, x => x.UserId == recruiter && x.JobRole == JobRoleConstants.Recruiter);
        Assert.Contains(actors, x => x.UserId == manager && x.JobRole == JobRoleConstants.HiringManager);
        Assert.Equal(2, actors.Count);
    }

    [Fact]
    public async Task UpsertBatch_TeamReconcile_OnlyRemovesThisClientsLinkedUsers()
    {
        var native = SeedUser(ClientA, "native", link: false);
        SeedUser(ClientA, "hm-1");
        SeedUser(ClientA, "hm-2");
        var job = await Jobs(ClientA).Upsert("ext-1", PushWithPeople("hm-1", ("hm-1", JobRoleConstants.HiringManager)));
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = job.Id, UserId = native, JobRole = JobRoleConstants.Observer });
            context.SaveChanges();
        }

        await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", PushWithPeople("hm-2", ("hm-2", JobRoleConstants.HiringManager)))));

        using var check = OpenTenantContext();
        var actors = check.JobRoleActor.AsNoTracking().Where(x => x.JobId == job.Id).ToList();
        Assert.Contains(actors, x => x.UserId == native && x.JobRole == JobRoleConstants.Observer);   // a hand-added member is never removed
        Assert.Single(actors, x => x.JobRole == JobRoleConstants.HiringManager);
        Assert.Single(actors, x => x.JobRole == JobRoleConstants.Recruiter);
    }

    [Fact]
    public async Task UpsertBatch_UnknownForeignAndInactiveUsers_FailOnlyTheirItem_WithTheSingleRoutesCodes()
    {
        SeedUser(ClientB, "b-user");
        SeedUser(ClientA, "off", active: false);
        SeedUser(ClientA, "ok-user");

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("e-1", PushWithPeople("nobody")),
            Item("e-2", PushWithPeople("b-user")),
            Item("e-3", PushWithPeople("off")),
            Item("e-4", PushWithPeople("ok-user", ("off", JobRoleConstants.Observer))),
            Item("e-5", PushWithPeople("ok-user", ("ghost", JobRoleConstants.Observer))),
            Item("e-6", PushWithPeople("ok-user"))));

        Assert.Equal(1, result.Succeeded);
        Assert.Equal(5, result.Failed);
        Assert.Equal(new[] { "user_not_found", "user_not_found", "user_inactive", "user_inactive", "user_not_found" }, result.Items.Take(5).Select(x => x.Error!.Code).ToArray());
        Assert.All(result.Items.Take(5), x => Assert.Equal(422, x.Error!.Status));
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[5].Status);
        Assert.Equal(1, JobCount());
        using var context = OpenTenantContext();
        var only = Assert.Single(context.Job.ToList());
        Assert.Equal("e-6", only.ExternalId);
        Assert.All(context.JobRoleActor.ToList(), x => Assert.Equal(only.Id, x.JobId));
    }

    [Fact]
    public async Task UpsertBatch_UnknownUserOnAnExistingJob_FailsTheItem_AndTheJobIsUntouched()
    {
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var created = await Jobs(ClientA).Upsert("ext-1", Push(title: "Keep me", sourceUpdatedAt: t));
        var staleBadUser = PushWithPeople("nobody");
        staleBadUser.SourceUpdatedAt = t.AddHours(-1);

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", PushWithPeople("nobody")),
            Item("ext-1", Push(title: "Dup")),
            Item("ext-2", Push())));

        Assert.Equal("user_not_found", result.Items[0].Error!.Code);
        Assert.Equal("duplicate_in_batch", result.Items[1].Error!.Code);
        Assert.Equal("Keep me", Row(created.Id).Title);

        // The single route resolves the people before it looks at sourceUpdatedAt, so a stale push naming an unknown user is refused, not ignored.
        var stale = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", staleBadUser)));
        Assert.Equal("user_not_found", stale.Items.Single().Error!.Code);
        Assert.Equal("user_not_found", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Jobs(ClientA).Upsert("ext-1", staleBadUser))).Code);
    }

    [Fact]
    public async Task UpsertBatch_CompensationRequiredForPosting_FailsOnlyTheOffendingItems_AndLeavesNoRowsForThem()
    {
        var existing = await Jobs(ClientA).Upsert("ext-9", Push());
        ConfigureCompany(c => c.RequireCompensationRangeForPosting = true);

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("p-1", Push(post: true)),
            Item("p-2", Push(post: true, compensation: true)),
            Item("p-3", Push()),
            Item("ext-9", Push(post: true))));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(2, result.Failed);
        Assert.Equal("compensation_required_for_posting", result.Items[0].Error!.Code);
        Assert.Equal(422, result.Items[0].Error!.Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        Assert.True(result.Items[1].Job!.IsPosted);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[2].Status);
        Assert.False(result.Items[2].Job!.IsPosted);
        Assert.Equal("compensation_required_for_posting", result.Items[3].Error!.Code);
        Assert.False(Row(existing.Id).IsPosted);
        Assert.Equal(new[] { JobEventTypeConstants.Created, JobEventTypeConstants.Opened }, EventTypes(existing.Id));

        using var context = OpenTenantContext();
        Assert.DoesNotContain(context.Job, x => x.ExternalId == "p-1");
        Assert.Equal(3, context.Job.Count());
        var knownJobIds = context.Job.Select(x => x.Id).ToList();
        Assert.All(context.JobEvent, e => Assert.Contains(e.JobId, knownJobIds));
    }

    [Fact]
    public async Task UpsertBatch_OpeningsRequired_FailsNewOpenJobs_ButNotOnHoldJobsOrReopens()
    {
        var held = await Jobs(ClientA).Upsert("ext-held", Push(status: IntegrationJobStatusConstants.OnHold));
        ConfigureCompany(c => c.RequireOpeningsForJobs = true);

        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("o-1", Push()),
            Item("o-2", Push(status: IntegrationJobStatusConstants.OnHold)),
            Item("ext-held", Push(status: IntegrationJobStatusConstants.Open))));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(1, result.Failed);
        Assert.Equal("openings_required", result.Items[0].Error!.Code);
        Assert.Equal(422, result.Items[0].Error!.Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[2].Status);
        Assert.Equal(JobEventTypeConstants.Reopened, EventTypes(held.Id).Last());
        using var context = OpenTenantContext();
        Assert.DoesNotContain(context.Job, x => x.ExternalId == "o-1");
        Assert.Equal(2, context.Job.Count());
    }

    [Fact]
    public async Task UpsertBatch_NewOpenJobWhenCompanyRequiresOpenings_AgreesWithTheSingleRoute()
    {
        ConfigureCompany(c => c.RequireOpeningsForJobs = true);

        var single = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Jobs(ClientA).Upsert("ext-1", Push()));
        var batch = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", Push())));

        Assert.Equal(single.Code, batch.Items.Single().Error!.Code);
        Assert.Equal(1, batch.Failed);
        Assert.Equal(0, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_AnotherClientsJobWithTheSameExternalId_IsNotTouched()
    {
        var theirs = await Jobs(ClientB).Upsert("shared", Push(title: "B's job"));

        var result = await Jobs(ClientA).UpsertBatch(Batch(Item("shared", Push(title: "A's job"))));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items.Single().Status);
        Assert.NotEqual(theirs.Id, result.Items.Single().Job!.Id);
        Assert.Equal("B's job", Row(theirs.Id).Title);
        Assert.Equal(ClientB, Row(theirs.Id).IntegrationClientId);
        Assert.Equal("A's job", (await Jobs(ClientA).Get("shared")).Title);
        Assert.Equal("B's job", (await Jobs(ClientB).Get("shared")).Title);
    }

    [Fact]
    public async Task UpsertBatch_DoesNotTouchNativeJobWithTheSameExternalId()
    {
        var native = SeedNativeJob(externalId: "x-1", title: "Native");

        var result = await Jobs(ClientA).UpsertBatch(Batch(Item("x-1", Push(title: "Pushed"))));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items.Single().Status);
        Assert.NotEqual(native.Id, result.Items.Single().Job!.Id);
        Assert.Equal("Native", Row(native.Id).Title);
        Assert.Null(Row(native.Id).IntegrationClientId);
    }

    [Fact]
    public async Task UpsertBatch_SecondTenant_SameClientSlugAndExternalId_AreIndependent()
    {
        var other = BuildOtherTenant();
        var here = await Jobs(ClientA).UpsertBatch(Batch(Item("ext-1", Push(title: "Tenant one"))));
        var there = await other.Jobs.UpsertBatch(Batch(Item("ext-1", Push(title: "Tenant two"))));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, there.Items.Single().Status);
        Assert.NotEqual(here.Items.Single().Job!.Id, there.Items.Single().Job!.Id);
        Assert.Equal(1, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_EmptyBatch_IsRejected()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).UpsertBatch(new BatchUpsertIntegrationJobsModel { Items = [] }));
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).UpsertBatch(new BatchUpsertIntegrationJobsModel { Items = null! }));
        Assert.Equal(0, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_MoreThan250Items_IsRejected_AndWritesNothing()
    {
        var items = Enumerable.Range(0, BatchUpsertIntegrationJobsModel.MaxItems + 1).Select(i => Item($"bulk-{i}", Push())).ToArray();

        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).UpsertBatch(Batch(items)));

        Assert.Equal(0, JobCount());
    }

    [Fact]
    public async Task UpsertBatch_ANullItem_IsRejected()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Jobs(ClientA).UpsertBatch(new BatchUpsertIntegrationJobsModel { Items = [null!] }));
    }

    [Fact]
    public async Task UpsertBatch_Exactly250Items_AreAllApplied()
    {
        var items = Enumerable.Range(0, BatchUpsertIntegrationJobsModel.MaxItems).Select(i => Item($"bulk-{i}", Push(title: $"Job {i}"))).ToArray();

        var result = await Jobs(ClientA).UpsertBatch(Batch(items));

        Assert.Equal(250, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(250, JobCount());
        Assert.Equal(items.Select(x => x.ExternalId), result.Items.Select(x => x.ExternalId));
    }

    [Fact]
    public async Task UpsertBatch_Response_MatchesWhatGetReturnsForTheSameJobAfterwards()
    {
        SeedUser(ClientA, "rec-1");
        SeedUser(ClientA, "hm-1");
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var withTicket = await Jobs(ClientA).Upsert("ext-2", Push(post: true, compensation: true));
        SeedTicket(withTicket.Id, StageKindConstants.Active);
        var stale = await Jobs(ClientA).Upsert("ext-3", Push(title: "Newer", sourceUpdatedAt: t));
        SeedTicket(stale.Id, StageKindConstants.Active);
        SeedTicket(stale.Id, StageKindConstants.Active);

        var posted = Push(post: true, compensation: true, sourceUpdatedAt: t);
        posted.ExternalRecruiterUserId = "rec-1";
        posted.ExternalActors = [new IntegrationJobActorModel { ExternalUserId = "hm-1", Role = JobRoleConstants.HiringManager }];
        var result = await Jobs(ClientA).UpsertBatch(Batch(
            Item("ext-1", posted),
            Item("ext-2", Push(title: "Renamed", post: true, compensation: true)),
            Item("ext-3", Push(title: "Older", sourceUpdatedAt: t.AddHours(-1))),
            Item("ext-4", Push(status: IntegrationJobStatusConstants.Closed))));

        Assert.Equal(4, result.Succeeded);
        foreach (var item in result.Items)
        {
            var fetched = await Jobs(ClientA).Get(item.ExternalId);
            var answered = item.Job!;
            Assert.Equal(item.Status != IntegrationBatchItemStatusConstants.Ignored, answered.Applied);
            Assert.Equal(item.Status == IntegrationBatchItemStatusConstants.Created, answered.Created);

            // Only the two flags describe the call rather than the job; everything else must be what a GET shows.
            answered.Applied = fetched.Applied;
            answered.Created = fetched.Created;
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(fetched), System.Text.Json.JsonSerializer.Serialize(answered));
        }

        Assert.Equal(1, result.Items[1].Job!.ApplicationCount);
        Assert.Equal(2, result.Items[2].Job!.ApplicationCount);
        Assert.Equal("rec-1", result.Items[0].Job!.ExternalRecruiterUserId);
        Assert.NotNull(result.Items[0].Job!.CareerSiteUrl);
    }

    [Fact]
    public async Task UpsertBatch_NoClientBound_Throws()
    {
        var service = GetService<IntegrationJobService>(new IntegrationClientContextService(), CareerSiteLinks(), UserResolver(ClientA), JobService());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpsertBatch(Batch(Item("x", Push()))));
    }
}
