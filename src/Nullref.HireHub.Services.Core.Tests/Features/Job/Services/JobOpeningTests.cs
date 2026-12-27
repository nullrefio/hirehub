using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Job.Services;

/// <summary>
/// Covers Opening — the single authorised headcount slot on a Job (TIER0-CHUNK4-SPEC.md §3.4) —
/// and the two Company-settings gates it enables (§0/§7): JobService.RecordEvent's Opened-event
/// gate and TicketService.MoveStage's Hired-stage-transition gate (the latter covered in
/// TicketServiceTests, since it's TicketService's own method).
/// </summary>
public class JobOpeningTests : TestBase
{
    private Guid SeedJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private void SetCompanySettings(bool requireOpeningsForJobs = false, bool requireOpeningsForHires = false)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }
        company.RequireOpeningsForJobs = requireOpeningsForJobs;
        company.RequireOpeningsForHires = requireOpeningsForHires;
        context.SaveChanges();
    }

    [Fact]
    public async Task CreateOpening_AssignsAUniqueSequentialOpeningCode()
    {
        var jobId = SeedJob();
        var service = GetService<JobService>(GetJobAuthorizationService());

        var first = await service.CreateOpening(jobId, new CreateOpeningModel());
        var second = await service.CreateOpening(jobId, new CreateOpeningModel());

        Assert.NotEqual(first.OpeningCode, second.OpeningCode);
        Assert.StartsWith("OPN-", first.OpeningCode);
        Assert.Equal(OpeningApprovalStatusConstants.Pending, first.ApprovalStatus);
    }

    [Fact]
    public async Task ApproveOpening_SetsApprovalStatusApprovedAtApprovedByAndOpenedAt()
    {
        var jobId = SeedJob();
        var callerId = SignInAsUserWithPermissions(PermissionConstants.ApproveOpenings);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var opening = await service.CreateOpening(jobId, new CreateOpeningModel());

        var approved = await service.ApproveOpening(jobId, new ApproveOpeningJobModel { OpeningId = opening.Id });

        Assert.Equal(OpeningApprovalStatusConstants.Approved, approved.ApprovalStatus);
        Assert.NotNull(approved.ApprovedAt);
        Assert.Equal(callerId, approved.ApprovedByUserId);
        Assert.NotNull(approved.OpenedAt);
    }

    [Fact]
    public async Task RejectOpening_SetsApprovalStatusRejectedAndReason_LeavesClosedAtNull()
    {
        var jobId = SeedJob();
        var service = GetService<JobService>(GetJobAuthorizationService());
        var opening = await service.CreateOpening(jobId, new CreateOpeningModel());

        var rejected = await service.RejectOpening(jobId, new RejectOpeningModel { OpeningId = opening.Id, Reason = "Headcount frozen" });

        Assert.Equal(OpeningApprovalStatusConstants.Rejected, rejected.ApprovalStatus);
        Assert.Equal("Headcount frozen", rejected.CloseReason);
        Assert.Null(rejected.ClosedAt);
    }

    [Fact]
    public async Task CloseOpening_SetsClosedAtAndReason()
    {
        var jobId = SeedJob();
        var service = GetService<JobService>(GetJobAuthorizationService());
        var opening = await service.CreateOpening(jobId, new CreateOpeningModel());
        await service.ApproveOpening(jobId, new ApproveOpeningJobModel { OpeningId = opening.Id });

        var closed = await service.CloseOpening(jobId, new CloseOpeningModel { OpeningId = opening.Id, CloseReason = "No longer needed" });

        Assert.NotNull(closed.ClosedAt);
        Assert.Equal("No longer needed", closed.CloseReason);
    }

    [Fact]
    public async Task RecordEvent_Opened_SucceedsWithNoApprovedOpening_WhenRequireOpeningsForJobsIsFalse()
    {
        var jobId = SeedJob();
        SetCompanySettings(requireOpeningsForJobs: false);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.RecordEvent(jobId, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        Assert.True(job.IsOpen);
    }

    [Fact]
    public async Task RecordEvent_Opened_ThrowsWithNoApprovedOpening_WhenRequireOpeningsForJobsIsTrue()
    {
        var jobId = SeedJob();
        SetCompanySettings(requireOpeningsForJobs: true);
        var service = GetService<JobService>(GetJobAuthorizationService());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RecordEvent(jobId, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened }));
    }

    [Fact]
    public async Task RecordEvent_Opened_SucceedsOnceAnOpeningIsApproved_WhenRequireOpeningsForJobsIsTrue()
    {
        var jobId = SeedJob();
        SetCompanySettings(requireOpeningsForJobs: true);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var opening = await service.CreateOpening(jobId, new CreateOpeningModel());
        await service.ApproveOpening(jobId, new ApproveOpeningJobModel { OpeningId = opening.Id });

        var job = await service.RecordEvent(jobId, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });

        Assert.True(job.IsOpen);
    }
}
