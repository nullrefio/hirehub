using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Job.Services;

public class JobServiceTests : TestBase
{
    [Fact]
    public async Task Create_InsertsARecruiterJobRoleActorRowForTheCaller()
    {
        var callerId = SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.Create(new CreateJobModel { Title = "Staff Engineer" });

        using var context = OpenTenantContext();
        var actor = Assert.Single(context.JobRoleActor.Where(x => x.JobId == job.Id));
        Assert.Equal(JobRoleConstants.Recruiter, actor.JobRole);
        Assert.Equal(callerId, actor.UserId);
    }

    [Fact]
    public async Task Create_PersistsCopiedBoardFieldsAndReturnsThem()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var start = new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc);

        var job = await service.Create(new CreateJobModel
        {
            Title = "Travel RN - Med/Surg",
            ExternalId = "  board-4821  ",
            Specialty = "Med/Surg",
            Facility = "Riverside Medical Center",
            Summary = "Night shift coverage.",
            EmploymentType = "Travel Contract",
            StartDate = start,
            DurationWeeks = 13,
            Shift = "Nights, 12-hour shifts",
            CompensationMin = 2200,
            CompensationMax = 2650,
            CompensationCurrency = "USD",
            CompensationPeriod = CompensationPeriodConstants.Weekly,
        });

        Assert.Equal("board-4821", job.ExternalId);
        using var context = OpenTenantContext();
        var row = context.Job.Single(x => x.Id == job.Id);
        Assert.Equal("Med/Surg", row.Specialty);
        Assert.Equal("Riverside Medical Center", row.Facility);
        Assert.Equal("Night shift coverage.", row.Summary);
        Assert.Equal("Travel Contract", row.EmploymentType);
        Assert.Equal(start, row.StartDate);
        Assert.Equal(13, row.DurationWeeks);
        Assert.Equal("Nights, 12-hour shifts", row.Shift);
        Assert.Equal(CompensationPeriodConstants.Weekly, row.CompensationPeriod);
    }

    [Fact]
    public async Task Create_DuplicateExternalId_IsRejected()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        await service.Create(new CreateJobModel { Title = "First", ExternalId = "board-1" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Create(new CreateJobModel { Title = "Second", ExternalId = "board-1" }));
    }

    [Fact]
    public async Task Create_BlankExternalId_IsStoredAsNullAndMayRepeat()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var first = await service.Create(new CreateJobModel { Title = "First", ExternalId = " " });
        var second = await service.Create(new CreateJobModel { Title = "Second" });

        Assert.Null(first.ExternalId);
        Assert.Null(second.ExternalId);
    }

    [Fact]
    public async Task Update_DoesNotTouchCopiedBoardFields()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Locum", ExternalId = "board-9", Specialty = "Family Medicine", Facility = "Hood River Clinic" });

        var updated = await service.Update(job.Id, new UpdateJobModel { Title = "Locum (edited)" });

        Assert.Equal("board-9", updated.ExternalId);
        Assert.Equal("Family Medicine", updated.Specialty);
        Assert.Equal("Hood River Clinic", updated.Facility);
    }

    [Fact]
    public async Task Get_ConfidentialJob_404sForCallerWithNeitherTenantWidePermissionNorActorGrant()
    {
        Guid jobId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Confidential req", PipelineId = pipelineId, IsConfidential = true };
            context.Job.Add(job);
            context.SaveChanges();
            jobId = job.Id;
        }

        SignInAsUserWithPermissions(); // no permissions, no grant
        var service = GetService<JobService>(GetJobAuthorizationService());

        await Assert.ThrowsAnyAsync<Exception>(() => service.Get(jobId));
    }

    [Fact]
    public async Task Get_ConfidentialJob_SucceedsForCallerWithTenantWideViewConfidentialJobs()
    {
        Guid jobId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Confidential req", PipelineId = pipelineId, IsConfidential = true };
            context.Job.Add(job);
            context.SaveChanges();
            jobId = job.Id;
        }

        SignInAsUserWithPermissions(PermissionConstants.ViewConfidentialJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var fetched = await service.Get(jobId);

        Assert.Equal(jobId, fetched.Id);
    }

    [Fact]
    public async Task Get_ConfidentialJob_SucceedsForCallerWithAnActorGrantOnItAlone()
    {
        Guid jobId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var job = new TenantEntity.Job { Title = "Confidential req", PipelineId = pipelineId, IsConfidential = true };
            context.Job.Add(job);
            context.SaveChanges();
            jobId = job.Id;
        }

        var callerId = SignInAsUserWithPermissions(); // no tenant-wide permission at all
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Observer, UserId = callerId });
            context.SaveChanges();
        }

        var service = GetService<JobService>(GetJobAuthorizationService());
        var fetched = await service.Get(jobId);

        Assert.Equal(jobId, fetched.Id);
    }

    [Fact]
    public async Task CreateActor_IsIdempotentOnADuplicateGrant()
    {
        var callerId = SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Staff Engineer" });
        var userId = Guid.NewGuid();

        var first = await service.CreateActor(job.Id, new CreateJobRoleActorModel { UserId = userId, JobRole = JobRoleConstants.Interviewer });
        var second = await service.CreateActor(job.Id, new CreateJobRoleActorModel { UserId = userId, JobRole = JobRoleConstants.Interviewer });

        Assert.Equal(first.Id, second.Id);

        using var context = OpenTenantContext();
        var rowsForUser = context.JobRoleActor.Count(x => x.JobId == job.Id && x.UserId == userId && x.JobRole == JobRoleConstants.Interviewer);
        Assert.Equal(1, rowsForUser);
    }

    [Fact]
    public async Task Create_SetsDescriptionAndLocation()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.Create(new CreateJobModel { Title = "Engineer", Description = "Build things", Location = "Remote" });

        Assert.Equal("Build things", job.Description);
        Assert.Equal("Remote", job.Location);
    }

    [Fact]
    public async Task Update_ChangesTitleDescriptionAndLocation_ButNothingElse()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Old Title" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        var updated = await service.Update(job.Id, new UpdateJobModel { Title = "New Title", Description = "New description", Location = "NYC" });

        Assert.Equal("New Title", updated.Title);
        Assert.Equal("New description", updated.Description);
        Assert.Equal("NYC", updated.Location);
        Assert.True(updated.IsPosted); // Update() must not touch fields it doesn't own.
    }

    [Fact]
    public async Task RecordEvent_Posted_SetsIsPostedAndPostedAt()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        Assert.False(job.IsPosted);

        var posted = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        Assert.True(posted.IsPosted);
        Assert.NotNull(posted.PostedAt);
    }

    [Theory]
    [InlineData(JobEventTypeConstants.Closed)]
    [InlineData(JobEventTypeConstants.Cancelled)]
    [InlineData(JobEventTypeConstants.Filled)]
    [InlineData(JobEventTypeConstants.OnHold)]
    public async Task RecordEvent_TakeDownEvents_ClearIsPosted(JobEventTypeConstants eventType)
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        var result = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = eventType });

        Assert.False(result.IsPosted);
    }

    [Fact]
    public async Task RecordEvent_Opened_DoesNotImplyPosted()
    {
        // TIER0-CHUNK6-SPEC.md §5: a tenant can open a req for internal candidates only, never
        // publishing it — Opened and Posted are independent editorial decisions.
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        var opened = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        Assert.True(opened.IsOpen);
        Assert.False(opened.IsPosted);
    }

    [Fact]
    public async Task RecordEvent_Reopened_RestoresIsPostedIfMostRecentlyPosted()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.OnHold });

        var result = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Reopened });

        Assert.True(result.IsPosted);
        Assert.True(result.IsOpen);
    }

    [Fact]
    public async Task RecordEvent_Reopened_DoesNotRestoreIsPostedIfCancelledAfterLastPosted()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.OnHold });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Cancelled });

        var result = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Reopened });

        Assert.False(result.IsPosted);
    }

    [Fact]
    public async Task RecordEvent_Reopened_DoesNotSetIsPostedIfNeverPosted()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.OnHold });

        var result = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Reopened });

        Assert.False(result.IsPosted);
        Assert.True(result.IsOpen);
    }

    [Fact]
    public async Task RecordEvent_Reopened_AfterUnrelatedClose_DoesNotSetIsPosted()
    {
        // Consistent with RecordEvent_Opened_DoesNotImplyPosted's principle: Reopened alone never
        // implies Posted, even outside an OnHold scenario.
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Closed });

        var result = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Reopened });

        Assert.False(result.IsPosted);
        Assert.True(result.IsOpen);
    }

    [Fact]
    public async Task RecordEvent_OnHold_DoesNotAffectIsOpen()
    {
        // Job.IsOpen defaults to true (see Job entity) and Create does not override it, so a
        // freshly-created job is already IsOpen == true before any event is recorded; there is
        // no false-to-true transition to sanity-check here (unlike the spec draft's placeholder
        // assumption). The essential behavior under test is that OnHold leaves IsOpen alone while
        // clearing IsPosted.
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        var result = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.OnHold });

        Assert.True(result.IsOpen);
        Assert.False(result.IsPosted);
    }

    // TIER0-CHUNK21-SPEC.md §0 Decision 17, §8, §11 — a Posted JobEvent captures a
    // JobPostingSnapshot of the job's public-facing content as it appeared at that moment.

    [Fact]
    public async Task RecordEvent_Posted_WritesOneJobPostingSnapshotWithTheJobsCurrentContent()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer", Description = "Build things", Location = "Remote" });

        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        using var context = OpenTenantContext();
        var snapshot = Assert.Single(context.JobPostingSnapshot.Where(x => x.JobId == job.Id));
        Assert.Equal("Engineer", snapshot.Title);
        Assert.Equal("Build things", snapshot.Description);
        Assert.Equal("Remote", snapshot.Location);
    }

    [Fact]
    public async Task RecordEvent_ARepostAfterAnEdit_WritesASecondDistinctSnapshot_GetPostingHistoryReturnsBothNewestFirst()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        await service.Update(job.Id, new UpdateJobModel { Title = "Senior Engineer" });
        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        var history = (await service.GetPostingHistory(job.Id)).Items;

        Assert.Equal(2, history.Count);
        Assert.Equal("Senior Engineer", history[0].Title); // newest first
        Assert.Equal("Engineer", history[1].Title);
    }

    [Fact]
    public async Task RecordEvent_ANonPostedEvent_WritesNoJobPostingSnapshot()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Closed });
        // A plain content edit with no Posted event must not capture anything either — "the
        // posting as it appeared [to candidates]" is what went live, not every draft edit.
        await service.Update(job.Id, new UpdateJobModel { Title = "Engineer II" });

        using var context = OpenTenantContext();
        Assert.Empty(context.JobPostingSnapshot.Where(x => x.JobId == job.Id));
    }

    // TIER0-CHUNK23-SPEC.md §0 Decisions 4-7/12 — CompensationMin/Max/Currency/Period.

    private void SetRequireCompensationRangeForPosting(bool value)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }
        company.RequireCompensationRangeForPosting = value;
        context.SaveChanges();
    }

    [Fact]
    public async Task Create_PersistsAllFourCompensationFieldsWhenFullySupplied()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.Create(new CreateJobModel
        {
            Title = "Engineer",
            CompensationMin = 120000,
            CompensationMax = 150000,
            CompensationCurrency = "USD",
            CompensationPeriod = CompensationPeriodConstants.Annual,
        });

        Assert.Equal(120000, job.CompensationMin);
        Assert.Equal(150000, job.CompensationMax);
        Assert.Equal("USD", job.CompensationCurrency);
        Assert.Equal(CompensationPeriodConstants.Annual, job.CompensationPeriod);
    }

    [Fact]
    public async Task Create_LeavesAllFourCompensationFieldsNullWhenNoneSupplied()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        Assert.Null(job.CompensationMin);
        Assert.Null(job.CompensationMax);
        Assert.Null(job.CompensationCurrency);
        Assert.Null(job.CompensationPeriod);
    }

    [Fact]
    public async Task Update_PersistsAllFourCompensationFieldsWhenFullySupplied()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        var updated = await service.Update(job.Id, new UpdateJobModel
        {
            Title = "Engineer",
            CompensationMin = 28,
            CompensationMax = 34,
            CompensationCurrency = "USD",
            CompensationPeriod = CompensationPeriodConstants.Hourly,
        });

        Assert.Equal(28, updated.CompensationMin);
        Assert.Equal(34, updated.CompensationMax);
        Assert.Equal("USD", updated.CompensationCurrency);
        Assert.Equal(CompensationPeriodConstants.Hourly, updated.CompensationPeriod);
    }

    [Fact]
    public async Task Update_LeavesAllFourCompensationFieldsNullWhenNoneSupplied()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        var updated = await service.Update(job.Id, new UpdateJobModel { Title = "Engineer" });

        Assert.Null(updated.CompensationMin);
        Assert.Null(updated.CompensationMax);
        Assert.Null(updated.CompensationCurrency);
        Assert.Null(updated.CompensationPeriod);
    }

    [Fact]
    public async Task Create_AcceptsCompensationMinEqualToCompensationMax()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.Create(new CreateJobModel
        {
            Title = "Engineer",
            CompensationMin = 50,
            CompensationMax = 50,
            CompensationCurrency = "USD",
            CompensationPeriod = CompensationPeriodConstants.Hourly,
        });

        Assert.Equal(50, job.CompensationMin);
        Assert.Equal(50, job.CompensationMax);
    }

    [Fact]
    public async Task Update_AcceptsCompensationMinEqualToCompensationMax()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        var updated = await service.Update(job.Id, new UpdateJobModel
        {
            Title = "Engineer",
            CompensationMin = 50,
            CompensationMax = 50,
            CompensationCurrency = "USD",
            CompensationPeriod = CompensationPeriodConstants.Hourly,
        });

        Assert.Equal(50, updated.CompensationMin);
        Assert.Equal(50, updated.CompensationMax);
    }

    // The test that actually matters (TIER0-CHUNK23-SPEC.md §11's own session-split note): proving
    // CreateJobModel/UpdateJobModel.Validate() itself rejects a partial range BEFORE the service
    // body does anything — not merely that the call eventually throws. Asserted here by confirming
    // no Job row (Create) / no field change (Update) ever reached the database, which could only
    // happen if model.Validate() aborted the method before TenantContext.Job.Add/SaveChangesAsync
    // ran (CONVENTIONS.md A5 — "invalid input never reaches the rest of the method body").

    [Fact]
    public async Task Create_RejectsAPartialCompensationRange_ViaModelValidationBeforeAnyPersistence()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(new CreateJobModel
        {
            Title = "Engineer",
            CompensationMin = 100000, // everything else left null - a partial range
        }));

        using var context = OpenTenantContext();
        Assert.Empty(context.Job.Where(x => x.Title == "Engineer"));
    }

    [Fact]
    public async Task Update_RejectsAPartialCompensationRange_ViaModelValidationBeforeAnyPersistence()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Original Title" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(job.Id, new UpdateJobModel
        {
            Title = "Changed Title",
            CompensationCurrency = "USD", // everything else left null - a partial range
        }));

        using var context = OpenTenantContext();
        var entity = context.Job.Single(x => x.Id == job.Id);
        // Proves Update's body (including the Title write) never ran - model.Validate() aborted
        // it first, not just that the overall call happened to throw.
        Assert.Equal("Original Title", entity.Title);
        Assert.Null(entity.CompensationCurrency);
    }

    [Theory]
    [InlineData(100, 50, "USD")]   // Min > Max
    [InlineData(-1, 50, "USD")]    // negative Min
    [InlineData(10, -1, "USD")]    // negative Max
    [InlineData(10, 50, "US")]     // Currency too short
    [InlineData(10, 50, "USDX")]   // Currency too long
    public async Task Create_RejectsAnInvalidCompensationRange(decimal min, decimal max, string currency)
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(new CreateJobModel
        {
            Title = "Engineer",
            CompensationMin = min,
            CompensationMax = max,
            CompensationCurrency = currency,
            CompensationPeriod = CompensationPeriodConstants.Annual,
        }));
    }

    [Theory]
    [InlineData(100, 50, "USD")]   // Min > Max
    [InlineData(-1, 50, "USD")]    // negative Min
    [InlineData(10, -1, "USD")]    // negative Max
    [InlineData(10, 50, "US")]     // Currency too short
    [InlineData(10, 50, "USDX")]   // Currency too long
    public async Task Update_RejectsAnInvalidCompensationRange(decimal min, decimal max, string currency)
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(job.Id, new UpdateJobModel
        {
            Title = "Engineer",
            CompensationMin = min,
            CompensationMax = max,
            CompensationCurrency = currency,
            CompensationPeriod = CompensationPeriodConstants.Annual,
        }));
    }

    [Fact]
    public async Task RecordEvent_Posted_SucceedsOnAFullCompensationRange_WhenRequireCompensationRangeForPostingIsTrue()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel
        {
            Title = "Engineer",
            CompensationMin = 120000,
            CompensationMax = 150000,
            CompensationCurrency = "USD",
            CompensationPeriod = CompensationPeriodConstants.Annual,
        });
        SetRequireCompensationRangeForPosting(true);

        var posted = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        Assert.True(posted.IsPosted);
    }

    [Fact]
    public async Task RecordEvent_Posted_ThrowsOnNoCompensationRange_WhenRequireCompensationRangeForPostingIsTrue()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });
        SetRequireCompensationRangeForPosting(true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted }));
    }

    [Fact]
    public async Task RecordEvent_Posted_ThrowsOnAPartialCompensationRange_WhenRequireCompensationRangeForPostingIsTrue()
    {
        // Asserts RecordEvent's OWN guard independently of the model layer (TIER0-CHUNK23-SPEC.md
        // §11's own session-split note): a partial range should be unreachable via
        // CreateJobModel/UpdateJobModel.Validate(), so this writes one directly onto the entity,
        // bypassing the model layer entirely, to prove the service-level check does not merely
        // trust that the model layer already caught it.
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        using (var context = OpenTenantContext())
        {
            var entity = context.Job.Single(x => x.Id == job.Id);
            entity.CompensationMin = 100000; // Max/Currency/Period left null - a partial range
            context.SaveChanges();
        }
        SetRequireCompensationRangeForPosting(true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted }));
    }

    [Fact]
    public async Task RecordEvent_Posted_SucceedsRegardlessOfCompensationRange_WhenRequireCompensationRangeForPostingIsFalse()
    {
        // Default false - zero behaviour change for every tenant that hasn't opted in.
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        var posted = await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        Assert.True(posted.IsPosted);
    }

    [Fact]
    public async Task RecordEvent_Posted_WritesAJobPostingSnapshotCarryingTheCompensationRange()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel
        {
            Title = "Engineer",
            CompensationMin = 120000,
            CompensationMax = 150000,
            CompensationCurrency = "USD",
            CompensationPeriod = CompensationPeriodConstants.Annual,
        });

        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        using var context = OpenTenantContext();
        var snapshot = Assert.Single(context.JobPostingSnapshot.Where(x => x.JobId == job.Id));
        Assert.Equal(120000, snapshot.CompensationMin);
        Assert.Equal(150000, snapshot.CompensationMax);
        Assert.Equal("USD", snapshot.CompensationCurrency);
        Assert.Equal(CompensationPeriodConstants.Annual, snapshot.CompensationPeriod);
    }

    [Fact]
    public async Task RecordEvent_Posted_WithNoCompensationRange_StillWritesASnapshotWithAllFourFieldsNull()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "Engineer" });

        await service.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        using var context = OpenTenantContext();
        var snapshot = Assert.Single(context.JobPostingSnapshot.Where(x => x.JobId == job.Id));
        Assert.Null(snapshot.CompensationMin);
        Assert.Null(snapshot.CompensationMax);
        Assert.Null(snapshot.CompensationCurrency);
        Assert.Null(snapshot.CompensationPeriod);
    }
}
